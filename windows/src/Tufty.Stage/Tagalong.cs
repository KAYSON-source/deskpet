namespace Tufty.Stage;

// 鼠标跟班：缩小的桌宠跟着鼠标指针跑。这里只管「怎么动」（照着 Mac 版 Sources/PetStage/Tagalong.swift 逐行翻）。
//
// 纯计算：指针在哪、按了什么、屏幕多大都从外面传进来，所以能用编好的指针路线做单元测试，不用动真鼠标。
// 坐标是桌面坐标（y 朝上，见 Geometry.cs），Feet 是脚底中心，身体是脚底上方 Size 大小的一块。
// Mac 版的数是「点」；Windows 用真实像素，所以长度、速度都乘上 Unit（这块屏幕的缩放，96 DPI = 1）。Unit = 1 时和 Mac 完全一样

/// 鼠标按了什么（只知道按了，不知道点在哪个程序、点了什么）
public enum PointerClick { Single, Double, Right }

/// 一帧的指针输入
public readonly record struct PointerInput(Vec Location, IReadOnlyList<PointerClick> Clicks, bool ButtonDown = false)
{
    public bool Valid { get; init; } = true;
    public static PointerInput Missing => new(default(Vec)) { Valid = false };

    public PointerInput(Vec location) : this(location, [], false) { }
    public PointerInput(Vec location, params PointerClick[] clicks) : this(location, clicks, false) { }
}

/// 跟班现在的样子（一直持续的那种）
public enum TagPose
{
    Run,      // 追
    Dash,     // 离得远，冲刺
    Carry,    // 按住鼠标拖东西时，小跑跟着帮忙搬
    Stand,    // 刚追到：站一下喘口气，0.6 秒后坐下
    Sit,      // 指针停下来：坐在旁边
    Lie,      // 停了 30 秒：趴下
    Sleep,    // 停了 2 分钟：睡着
    Dizzy,    // 指针快速来回晃：晕了
}

/// 一下子的动作（做完就回到原来的样子）
public enum TagAction { Hop, Spin, Tilt, Startle }

/// 这一帧发生的事（用来冒气泡、放特效）
public abstract record TagEvent
{
    public sealed record SatDown : TagEvent;
    /// 停了 30 秒，趴下前打个哈欠
    public sealed record Yawned : TagEvent;
    public sealed record FellAsleep : TagEvent;
    public sealed record Woke : TagEvent;
    public sealed record Dizzy : TagEvent;
    public sealed record Recovered : TagEvent;
    /// 离得太远（换了屏幕），「噗」地一下出现在指针旁边
    public sealed record Teleported(Vec From) : TagEvent;
    /// 指针撞到它身上，它被挤开
    public sealed record Bumped : TagEvent;
    /// 换到指针的另一边（靠近屏幕边）
    public sealed record SwitchedSide : TagEvent;
}

public static class TagInfo
{
    /// 停着不动的几种（降帧率用）
    public static bool IsResting(this TagPose p) => p is TagPose.Sit or TagPose.Lie or TagPose.Sleep;

    /// 动作持续多久（秒）
    public static double Duration(this TagAction a) => a switch
    {
        TagAction.Hop => 0.45,
        TagAction.Spin => 0.7,
        TagAction.Tilt => 0.9,
        _ => 0.6,
    };
}

public sealed class Tagalong
{
    // MARK: 外面设的

    /// 身体大小（缩小后的桌宠；像素）
    public Vec Size;
    /// 指针箭头的大小（像素；系统设置里可以把指针调大）
    public Vec CursorSize = new(17, 24);
    /// 系统「显示动画」关了：不蹦不转
    public bool ReduceMotion;
    /// 一个「点」是几个像素（指针所在屏幕的缩放）。长度、速度都乘它
    public double Unit = 1;

    // MARK: 状态

    public Vec Feet { get; private set; }
    public Vec Vel { get; private set; }
    public double Facing { get; private set; } = 1;
    public TagPose Pose { get; private set; } = TagPose.Sit;
    public TagAction? Action { get; private set; }
    /// 动作做到哪儿了 0…1
    public double ActionProgress { get; private set; }
    /// 离地多高（跑起来一蹦一蹦、蹦一下）。画的时候往上挪这么多
    public double Lift { get; private set; }
    /// 跑步的相位（画腿用）
    public double RunPhase { get; private set; }
    /// 在指针的哪边：X 1 = 右，-1 = 左；Y -1 = 下，1 = 上
    public (double X, double Y) Side { get; private set; } = (1, -1);
    /// 放到屏幕上了没有（第一次直接出现在指针旁边）
    public bool Placed { get; private set; }

    double actionStart, standSince;
    /// 指针最后一次动 / 按（用来算停了多久）
    double lastActive;
    Vec? lastPointer;
    /// 睡着时指针在哪（离开一点点才算动了）
    Vec sleepPointer;
    // 晃晕
    double shakeSign;
    readonly List<double> reversals = [];
    double dizzyUntil, lastDizzy = -1e9, lastBump = -1e9;

    // MARK: 常数（点；用的时候乘 Unit）

    /// 离指针尖至少这么远（箭头指着的东西不被挡住）
    public const double TipMargin = 10;
    /// 离屏幕边留多少
    public const double EdgeMargin = 4;
    /// 回到喜欢的那边（右下）要多留这么多空，免得在边上来回换
    public const double SideHysteresis = 30;
    public const double RunSpeed = 900, DashSpeed = 1800, DashDistance = 200, Accel = 7000;
    /// 刹车的减速度：快到了按这个减速，正好停在位置上
    public const double Brake = 5000;
    /// 坐着 / 趴着时，指针挪了这么一点就蹭过去，不站起来
    public const double ScootDistance = 18;
    /// 换屏幕离这么远就直接出现；同一块屏幕离这么远也直接出现
    public const double TeleportOtherScreen = 500, TeleportSameScreen = 1800;
    public const double SitAfter = 0.6, LieAfter = 30, SleepAfter = 120;
    public const double DizzySpeed = 900, DizzyWindow = 1.2, DizzyFor = 2.5, DizzyCooldown = 8;
    public const int DizzyReversals = 4;

    double U => Unit;

    public Tagalong(Vec size) { Size = size; }

    /// 自测：假装指针已经停了这么久（不用真等 2 分钟）
    public void PretendIdle(double seconds, double now) => lastActive = Math.Min(lastActive, now - seconds);

    /// 从这儿出发（桌面上那只的位置）：下一帧开始跑向指针，不是直接出现在指针旁边。
    /// 离得太远（换屏幕 500 点以上、同一块屏幕 1800 点以上）还是直接出现
    public void Place(Vec p, double now)
    {
        Feet = p; Vel = default; Placed = true;
        Pose = TagPose.Stand; standSince = now; lastActive = now;
        Action = null; Lift = 0;
    }

    /// 身体占的那块（不算 Lift）
    public Box Box => Box.FromXYWH(Feet.X - Size.X / 2, Feet.Y, Size.X, Size.Y);

    /// 指针在 tip 时，它想待的位置（脚底）。按现在在哪边算，不管屏幕边
    public Vec Spot(Vec tip, (double X, double Y)? side = null)
    {
        var s = side ?? Side;
        double x = s.X > 0 ? tip.X + CursorSize.X * 0.6 + Size.X / 2      // 箭头往右下伸，右边要多让一点
                           : tip.X - TipMargin * U - 2 * U - Size.X / 2;
        double y = s.Y < 0 ? tip.Y - CursorSize.Y * 0.8 - Size.Y
                           : tip.Y + TipMargin * U + 2 * U;
        return new Vec(x, y);
    }

    // MARK: 每帧

    internal void Interrupt()
    {
        lastPointer = null;
        shakeSign = 0;
        reversals.Clear();
    }

    /// 按这一帧的指针走一步。screens 是每块屏幕的可用区域
    public List<TagEvent> Step(double rawDT, double now, PointerInput pointer, IReadOnlyList<Box> screens, Box? pointerArea = null)
    {
        var events = new List<TagEvent>();
        if (!pointer.Valid || rawDT <= 0 || (pointerArea ?? Screen(pointer.Location, screens)) is not { } area) return events;
        double dt = Math.Min(rawDT, 0.1);
        var tip = pointer.Location;

        // 指针动了多少
        var delta = lastPointer is { } lp ? tip - lp : default;
        lastPointer = tip;
        bool moved = delta.Length > 0.5;
        if (moved || pointer.Clicks.Count > 0) lastActive = now;

        // 待在哪边、目标位置
        if (ChooseSide(tip, area) && Placed) events.Add(new TagEvent.SwitchedSide());
        var target = Clamp(Spot(tip), area);

        if (!Placed)
        {
            Feet = target; Vel = default; Placed = true; lastActive = now;
            Pose = TagPose.Sit;
            Facing = tip.X >= Feet.X ? 1 : -1;
            return events;
        }

        // 太远了：直接出现在指针旁边
        double dist = (target - Feet).Length;
        var here = Screen(new Vec(Feet.X, Feet.Y + Size.Y / 2), screens);
        if ((here != area && dist > TeleportOtherScreen * U) || dist > TeleportSameScreen * U)
        {
            events.Add(new TagEvent.Teleported(Feet));
            Feet = target; Vel = default;
            if (Pose is TagPose.Sleep or TagPose.Lie or TagPose.Dizzy) Pose = TagPose.Sit;
        }

        // 晃晕
        events.AddRange(CheckShake(delta, dt, now));

        // 按了鼠标
        foreach (var c in pointer.Clicks)
        {
            if (Pose == TagPose.Sleep) Wake(now, events);
            else Start(c switch
            {
                PointerClick.Single => TagAction.Hop,
                PointerClick.Double => ReduceMotion ? TagAction.Tilt : TagAction.Spin,
                _ => TagAction.Tilt,
            }, now);
        }

        // 睡着时指针挪开一点才算醒（手碰一下桌子的抖动不算）
        if (Pose == TagPose.Sleep && (tip - sleepPointer).Length > 8 * U) Wake(now, events);

        Move(target, dt, now, pointer, area, events);
        Bump(tip, area, now, events);
        UpdateLift(dt, now);
        return events;
    }

    // MARK: 怎么走

    void Move(Vec target, double dt, double now, PointerInput pointer, Box area, List<TagEvent> events)
    {
        double dx = target.X - Feet.X, dy = target.Y - Feet.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        if (Pose == TagPose.Dizzy)
        {
            Vel *= Math.Max(0, 1 - dt * 6);
            Feet = Clamp(Feet + Vel * dt, area);
            if (now >= dizzyUntil)
            {
                Pose = TagPose.Sit;
                events.Add(new TagEvent.Recovered());
            }
            return;
        }
        if (Pose == TagPose.Sleep) { Vel = default; return; }

        // 坐着 / 趴着，指针只挪了一点：蹭过去，不站起来
        if (Pose is TagPose.Sit or TagPose.Lie && dist < ScootDistance * U)
        {
            double k = Math.Min(1, dt * 8);
            Feet = new Vec(Feet.X + dx * k, Feet.Y + dy * k);
            Vel = default;
            Facing = pointer.Location.X >= Feet.X ? 1 : -1;
            Rest(now, events);
            return;
        }

        if (dist < 2.5 * U)
        {
            // 到了：先站一下，停稳了再坐
            Feet = target; Vel = default;
            if (!Pose.IsResting() && Pose != TagPose.Stand) { Pose = TagPose.Stand; standSince = now; }
            Facing = pointer.Location.X >= Feet.X ? 1 : -1;
            Rest(now, events);
            return;
        }

        // 追：直线会挡住箭头尖就先绕到箭头旁边。离得远冲刺；快到了匀减速刹住（不磨蹭）。加速度有上限，不会一下子掉头
        var aim = Detour(Feet, target, pointer.Location, area);
        double ax = aim.X - Feet.X, ay = aim.Y - Feet.Y;
        double toAim = Math.Max(Math.Sqrt(ax * ax + ay * ay), 0.001);
        double left = toAim + (target - aim).Length;      // 还要跑多远
        bool dash = left > DashDistance * U;
        double cap = (dash ? DashSpeed : RunSpeed) * U;
        double want = Math.Min(cap, Math.Sqrt(2 * Brake * U * left));
        var desired = new Vec(ax / toAim * want, ay / toAim * want);
        double maxDV = Accel * U * dt;
        var dv = desired - Vel;
        double dvLen = dv.Length;
        if (dvLen > maxDV) dv = dv * (maxDV / dvLen);
        Vel += dv;
        var step = Vel * dt;
        if (step.Length >= toAim) step = new Vec(ax, ay);   // 不冲过头
        Feet = Clamp(Feet + step, area);

        double speed = Vel.Length;
        Pose = pointer.ButtonDown ? TagPose.Carry : dash || speed > 1000 * U ? TagPose.Dash : TagPose.Run;
        if (Math.Abs(Vel.X) > 30 * U) Facing = Vel.X > 0 ? 1 : -1;
        RunPhase += dt * Math.Min(speed / U, 600) / 30;   // 跑得再快腿也最多一秒三步多（太快看着像抽筋）
    }

    /// 停着：站一下 → 坐 → 30 秒趴下 → 2 分钟睡着
    void Rest(double now, List<TagEvent> events)
    {
        double still = now - lastActive;
        if (Pose == TagPose.Stand)
        {
            if (now - standSince < SitAfter) return;
            Pose = TagPose.Sit;
            events.Add(new TagEvent.SatDown());
        }
        if (still >= SleepAfter && Pose != TagPose.Sleep)
        {
            Pose = TagPose.Sleep;
            sleepPointer = lastPointer ?? default;
            events.Add(new TagEvent.FellAsleep());
        }
        else if (still >= LieAfter && Pose == TagPose.Sit)
        {
            Pose = TagPose.Lie;
            events.Add(new TagEvent.Yawned());
        }
        else if (still < LieAfter && Pose == TagPose.Lie)
        {
            Pose = TagPose.Sit;     // 按了一下鼠标：坐起来
        }
    }

    void Wake(double now, List<TagEvent> events)
    {
        Pose = TagPose.Sit;
        lastActive = now;
        Start(TagAction.Startle, now);
        events.Add(new TagEvent.Woke());
    }

    void Start(TagAction a, double now)
    {
        // 双击会先来一下单击：转圈接着蹦的后面做，不重新开始
        if (a == TagAction.Hop && Action == TagAction.Spin) return;
        Action = a;
        actionStart = now;
        ActionProgress = 0;
    }

    /// 脚底在这块里，身体就会挡住箭头尖
    Box TipZone(Vec tip)
    {
        double m = TipMargin * U;
        return Box.FromXYWH(tip.X - Size.X / 2 - m, tip.Y - Size.Y - m, Size.X + 2 * m, Size.Y + 2 * m);
    }

    /// 从 a 跑到 b 的直线会挡住箭头尖：先去箭头旁边的一个角（绕最近的那个）；不挡就直接去 b
    Vec Detour(Vec a, Vec b, Vec tip, Box area)
    {
        var zone = TipZone(tip);
        if (Inside(zone, a) || !Segment(a, b, zone)) return b;
        var r = zone.Inset(-6 * U, -6 * U);
        Vec[] corners = [new(r.MinX, r.MinY), new(r.MaxX, r.MinY), new(r.MinX, r.MaxY), new(r.MaxX, r.MaxY)];
        // 用实际能到达的脚底位置检查每段路径，避免贴边后仍朝屏外加速。
        for (int i = 0; i < corners.Length; ++i) corners[i] = Clamp(corners[i], area);
        double Len(Vec c) => (c - a).Length + (b - c).Length;
        var open = corners.Where(c => !Segment(a, c, zone)).ToArray();
        // 只按两段直线长度排序会反复选中脚下的角，即使它到终点仍穿过箭头。
        // 优先走两段都畅通的拐点。必须绕两个角时，先到能看见下一角的最近入口。
        var through = open.Where(c => !Segment(c, b, zone)).ToArray();
        if (through.Length > 0) return through.MinBy(Len);
        if (open.Length == 0) return b;
        var exits = corners.Where(c => !Segment(c, b, zone)).ToArray();
        double Route(Vec c) => (c - a).Length + exits.Where(e => !Segment(c, e, zone))
            .Select(e => (e - c).Length + (b - e).Length).DefaultIfEmpty(double.PositiveInfinity).Min();
        // 极窄屏没有可行路线时交给 Bump 兜底，不能反复追逐不可达的角。
        Vec best = b;
        double shortest = double.PositiveInfinity;
        foreach (var entry in open)
        {
            double distance = Route(entry);
            if (distance < shortest) { shortest = distance; best = entry; }
        }
        return best;
    }

    /// CGRect.contains 的样子：左、下边算在里面，右、上边不算
    static bool Inside(Box r, Vec p) => p.X >= r.MinX && p.X < r.MaxX && p.Y >= r.MinY && p.Y < r.MaxY;

    /// 线段 a→b 穿过 r 吗（Liang–Barsky）
    public static bool Segment(Vec a, Vec b, Box r)
    {
        double ddx = b.X - a.X, ddy = b.Y - a.Y;
        double t0 = 0, t1 = 1;
        foreach (var (p, q) in new[] { (-ddx, a.X - r.MinX), (ddx, r.MaxX - a.X), (-ddy, a.Y - r.MinY), (ddy, r.MaxY - a.Y) })
        {
            if (p == 0) { if (q < 0) return false; continue; }
            double t = q / p;
            if (p < 0) t0 = Math.Max(t0, t); else t1 = Math.Min(t1, t);
            if (t0 > t1) return false;
        }
        return true;
    }

    // MARK: 指针撞上来

    /// 指针尖不能被挡住：碰到了就把它挤到最近的一边（尽量不挤出屏幕）
    void Bump(Vec tip, Box area, double now, List<TagEvent> events)
    {
        double m = TipMargin * U;
        if (!Inside(Box.Inset(-m, -m), tip)) return;
        double w = Size.X, h = Size.Y;
        Vec[] options =
        [
            new(tip.X + m + 0.5 + w / 2, Feet.Y),       // 挤到右边
            new(tip.X - m - 0.5 - w / 2, Feet.Y),       // 左边
            new(Feet.X, tip.Y + m + 0.5),               // 上面
            new(Feet.X, tip.Y - m - 0.5 - h),           // 下面
        ];
        var big = area.Inset(-0.5, -0.5);
        bool Fits(Vec p) => p.X - w / 2 >= big.MinX && p.X + w / 2 <= big.MaxX && p.Y >= big.MinY && p.Y + h <= big.MaxY;
        double Cost(Vec p) => (p - Feet).Length;
        var inside = options.Where(Fits).ToArray();
        Feet = (inside.Length == 0 ? options : inside).MinBy(Cost);
        if (now - lastBump > 0.5) events.Add(new TagEvent.Bumped());
        lastBump = now;
    }

    // MARK: 晃晕

    IEnumerable<TagEvent> CheckShake(Vec delta, double dt, double now)
    {
        reversals.RemoveAll(r => now - r > DizzyWindow);
        double vx = delta.X / dt;
        if (Math.Abs(vx) >= DizzySpeed * U)
        {
            double s = vx > 0 ? 1 : -1;
            if (shakeSign != 0 && s != shakeSign) reversals.Add(now);
            shakeSign = s;
        }
        if (Pose is TagPose.Dizzy or TagPose.Sleep || reversals.Count < DizzyReversals || now - lastDizzy < DizzyCooldown) return [];
        Pose = TagPose.Dizzy;
        dizzyUntil = now + DizzyFor;
        lastDizzy = now;
        reversals.Clear();
        Action = null;
        return [new TagEvent.Dizzy()];
    }

    // MARK: 离地多高

    void UpdateLift(double dt, double now)
    {
        if (Action is { } a)
        {
            ActionProgress = Math.Min(1, (now - actionStart) / a.Duration());
            if (ActionProgress >= 1) { Action = null; ActionProgress = 0; }
        }
        if (ReduceMotion) { Lift = 0; return; }
        double h = Size.Y;
        if (Action is { } b)
        {
            double arc = Math.Sin(Math.PI * ActionProgress);
            Lift = b switch
            {
                TagAction.Hop => arc * h * 0.22,
                TagAction.Spin => arc * h * 0.10,
                TagAction.Startle => arc * h * 0.16,
                _ => 0,
            };
            return;
        }
        Lift = Pose switch
        {
            TagPose.Run or TagPose.Carry => Math.Abs(Math.Sin(RunPhase)) * h * 0.06,
            TagPose.Dash => Math.Abs(Math.Sin(RunPhase)) * h * 0.09,
            _ => Math.Max(0, Lift - dt * h * 2),     // 落回地上
        };
    }

    // MARK: 屏幕边

    /// 在指针的哪边：默认右下；那边放不下才换，回来要多留点空（不在边上来回跳）。换了返回 true
    bool ChooseSide(Vec tip, Box area)
    {
        var old = Side;
        double em = EdgeMargin * U;
        bool FitsX(double sx, double extra)
        {
            double x = Spot(tip, (sx, Side.Y)).X;
            return x - Size.X / 2 >= area.MinX + em + (sx < 0 ? extra : 0)
                && x + Size.X / 2 <= area.MaxX - em - (sx > 0 ? extra : 0);
        }
        bool FitsY(double sy, double extra)
        {
            double y = Spot(tip, (Side.X, sy)).Y;
            return y >= area.MinY + em + (sy < 0 ? extra : 0)
                && y + Size.Y <= area.MaxY - em - (sy > 0 ? extra : 0);
        }
        double hy = SideHysteresis * U;
        if (Side.X > 0) { if (!FitsX(1, 0) && FitsX(-1, 0)) Side = (-1, Side.Y); }
        else if (FitsX(1, hy) || !FitsX(-1, 0) && FitsX(1, 0)) Side = (1, Side.Y);
        if (Side.Y < 0) { if (!FitsY(-1, 0) && FitsY(1, 0)) Side = (Side.X, 1); }
        else if (FitsY(-1, hy) || !FitsY(1, 0) && FitsY(-1, 0)) Side = (Side.X, -1);
        return Side != old;
    }

    /// 脚底放在 p 时整个身体在屏幕里
    Vec Clamp(Vec p, Box area)
    {
        double m = EdgeMargin * U;
        double loX = area.MinX + m + Size.X / 2, hiX = area.MaxX - m - Size.X / 2;
        double loY = area.MinY + m, hiY = area.MaxY - m - Size.Y;
        return new Vec(loX <= hiX ? Math.Min(Math.Max(p.X, loX), hiX) : area.MidX,
                       loY <= hiY ? Math.Min(Math.Max(p.Y, loY), hiY) : area.MinY);
    }

    /// 指针在哪块屏幕上（指针跑到两块屏幕的缝里：最近的那块）
    public static Box? Screen(Vec p, IReadOnlyList<Box> screens)
    {
        foreach (var s in screens) if (Inside(s, p)) return s;
        return screens.Count == 0 ? null : screens.MinBy(s => s.Distance(p));
    }
}
