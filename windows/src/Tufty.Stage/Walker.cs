namespace Tufty.Stage.Prototype;

// W0 小样的身体（只在小样 TuftyProto 里用）。真正的桌宠用 PetBody（W3 照 Mac 版 PetBody 全部翻过来的）

/// 小样用的身体状态（Mac 版 PetMode 里用得到的几种）
public enum Mode { Idle, Walking, Falling, Sitting, Dragging }

public enum BodyEvent
{
    Arrived,        // 走到了
    LostGround,     // 脚下没东西了（从窗口边走下去、窗口没了、走到更低的屏幕上）
    Landed,         // 落地站稳了
    Bounced,        // 落地弹了一下（还在空中）
    Jumped,         // 自己跳起来了（走到更高的屏幕边上，跳上去）
    ScreenChanged,  // 换到了另一块屏幕
}

/// 这一帧外面的世界：屏幕、能站的窗口顶边
public sealed class World
{
    public IReadOnlyList<ScreenInfo> Screens = [];
    public IReadOnlyList<Platform> Platforms = [];
    /// 能不能走到别的屏幕上去（跨屏小样打开；Mac 版现在是不走过去的）
    public bool CrossScreens;
    /// 站在某个窗口上时，每帧读一次那个窗口现在的外框（窗口被拖着走时跟得紧）。null = 只用 Platforms
    public Func<nint, Box?>? FrameOf;
}

/// 桌宠的身体：位置、速度、重力、走路、站在窗口上、拖拽和扔出去。
///
/// 照着 Mac 版 PetBody 翻的（只翻了小样用得到的部分，W3 再全部翻）。
/// 不同的地方：
/// - 长度和速度都乘上 Unit（屏幕缩放 × 桌宠大小）。Mac 上一个点在每块屏幕上一样大，Windows 上每块屏幕的缩放可能不一样
/// - 能走到旁边的屏幕上去：旁边的地面低就掉下去，高一点就跳上去，太高就停在边上
/// - 换屏幕时 Unit 在半秒多一点里平滑变过去（每帧最多变 7%），脚底不动，所以大小不会「跳」
public sealed class Walker
{
    public Vec Feet { get; private set; }
    public Vec Vel { get; private set; }
    public double Facing { get; private set; } = 1;
    public double WalkPhase { get; private set; }
    public double Squash { get; private set; } = 1;
    double squashV;
    public double Swing { get; private set; }

    public nint? StandingOn { get; private set; }
    double standWindowX;
    public Platform? Perch { get; private set; }

    /// 现在算在哪块屏幕上（走到两块屏幕的缝里时不乱换）
    public ScreenInfo? Screen { get; private set; }
    /// 现在的缩放（屏幕缩放 × 桌宠大小），平滑地跟着 TargetUnit 变
    public double Unit { get; private set; } = 1;
    public double TargetUnit => (Screen?.Scale ?? 1) * PetSize;
    /// 桌宠大小（设置里的「桌宠大小」）
    public double PetSize = 1;

    public const double Gravity = 2400, WalkSpeed = 58;
    /// 换屏幕时大小变过去要多久（秒）：先慢、中间快、最后慢（按倍数算，所以 100%→200% 和 200%→100% 一样顺）。
    /// 差 3 倍时每帧最多变 6%，差 1.5 倍时 2.3%
    public const double UnitDuration = 0.45;
    double unitFrom = 1, unitTo = 1, unitT = 1;
    /// 一次最高跳多高（点）：跳上窗口 / 跳上旁边地面更高的屏幕
    public const double MaxRise = 420, MaxScreenStep = 600;

    // 拖拽
    Vec dragOffset, dragStart;
    double dragStartTS;
    readonly List<(Vec p, double ts)> dragSamples = [];

    /// 直接放到某个位置（启动、召回）
    public void Place(Vec p, World w)
    {
        Feet = p;
        Vel = default;
        StandingOn = null; Perch = null;
        Screen = Stage.Screens.At(w.Screens, p);
        Unit = unitFrom = unitTo = TargetUnit;
        unitT = 1;
    }

    public void Hop(double vy) => Vel = new Vec(0, vy * Unit);
    public void Impulse(double s) => squashV += s;

    /// 按当前状态移动一帧，返回这一帧发生的事
    public List<BodyEvent> Step(double dt, double now, Mode mode, double? targetX, World w)
    {
        var events = new List<BodyEvent>();
        if (w.Screens.Count == 0) return events;
        Screen ??= Stage.Screens.At(w.Screens, Feet);
        // 屏幕换了（拔掉、改缩放）：拿新的那份
        Screen = w.Screens.FirstOrDefault(s => s.Handle == Screen.Handle) ?? Stage.Screens.At(w.Screens, Feet);

        // 缩放平滑地变到这块屏幕的（脚底是支点，所以只是原地变大变小）
        double target = TargetUnit;
        if (target != unitTo) { unitFrom = Unit; unitTo = target; unitT = 0; }
        if (unitT < 1)
        {
            unitT = Math.Min(1, unitT + dt / UnitDuration);
            double k = unitT * unitT * (3 - 2 * unitT);
            Unit = unitT >= 1 ? unitTo : Math.Exp(Math.Log(unitFrom) + (Math.Log(unitTo) - Math.Log(unitFrom)) * k);
        }
        double s = Unit;

        var vf = Screen.Visible;
        double floor = vf.MinY, ground = floor;

        // 站在窗口上：窗口挪了就跟着挪；窗口没了 / 走出了顶边 → 脚下悬空，掉下去
        Perch = null;
        if (StandingOn is nint id)
        {
            var mine = w.Platforms.Where(p => p.Window == id).ToList();
            Box? live = w.FrameOf?.Invoke(id);
            if (mode is Mode.Dragging or Mode.Falling || mine.Count == 0 || (w.FrameOf != null && live == null))
            {
                StandingOn = null;
            }
            else
            {
                // 每帧读到的窗口外框比「一秒几次」的窗口顶边列表新：顶边各段跟着窗口挪
                double wx = live?.MinX ?? mine[0].WindowX, wy = live?.MaxY ?? mine[0].Y;
                Feet = Feet with { X = Feet.X + wx - standWindowX };
                standWindowX = wx;
                var segs = mine.Select(p => p with { MinX = p.MinX + wx - p.WindowX, MaxX = p.MaxX + wx - p.WindowX, Y = wy, WindowX = wx });
                var on = segs.Where(p => p.Contains(Feet.X, 4)).Cast<Platform?>().FirstOrDefault();
                if (on is { } p) { Perch = p; ground = p.Y; }
                else StandingOn = null;
            }
        }

        void Land(double y, Platform? p)
        {
            Feet = Feet with { Y = y };
            double impact = -Vel.Y / s;
            squashV -= Math.Min(impact, 2200) * 0.0035;
            if (impact > 450)
            {
                Vel = new Vec(Vel.X * 0.6, impact * 0.32 * s);     // 弹一下
                events.Add(BodyEvent.Bounced);
            }
            else
            {
                Vel = default;
                events.Add(BodyEvent.Landed);
                mode = Mode.Idle;
                if (p is { } q) { StandingOn = q.Window; standWindowX = q.WindowX; Perch = q; ground = q.Y; }
            }
        }

        // 左右两边能不能走过去（旁边连着一块地面不比脚高的屏幕）
        ScreenInfo? Next(int side) => w.CrossScreens ? Stage.Screens.Neighbor(w.Screens, Screen, side, Feet.Y) : null;
        bool Passable(int side, bool inAir)
        {
            var n = Next(side);
            if (n == null) return false;
            // 在空中往上飞的时候也让它过去（跳上更高的屏幕）
            return n.Floor <= Feet.Y + 1 || (inAir && Vel.Y > 0);
        }
        // 离屏幕左右边留多远：边上没有别的屏幕时和 Mac 一样留 40 点；
        // 连着一块走得过去的屏幕就不留；连着一块更高、跳得上去的留 10 点（走到那儿起跳）
        double Margin(int side)
        {
            var n = Next(side);
            if (n == null) return 40 * s;
            if (n.Floor <= Feet.Y + 1) return 0;
            return n.Floor - Feet.Y <= MaxScreenStep * s ? 10 * s : 40 * s;
        }

        switch (mode)
        {
            case Mode.Dragging:
            {
                var v = DragVelocity(now);
                Swing += (Math.Clamp(v.X / s / 1200, -1, 1) - Swing) * Math.Min(1, dt * 10);
                break;
            }
            case Mode.Falling:
            {
                double prevY = Feet.Y;
                Vel = Vel with { Y = Vel.Y - Gravity * s * dt };
                Feet += Vel * dt;
                // 碰到屏幕左右边弹回来。边上连着别的屏幕时：不硬拉回 40 点（会一下子跳过去），只是不让它再往外飞
                foreach (int side in new[] { -1, 1 })
                {
                    if (Passable(side, true)) continue;
                    double edge = side > 0 ? vf.MaxX : vf.MinX;
                    double limit = edge - side * (Next(side) == null ? 40 * s : 0);
                    if ((Feet.X - limit) * side > 0) { Feet = Feet with { X = limit }; Vel = Vel with { X = -side * Math.Abs(Vel.X) * 0.5 }; }
                    else if (Next(side) != null && (Feet.X - (edge - side * Margin(side))) * side > 0 && Vel.X * side > 0) Vel = Vel with { X = -Vel.X * 0.5 };
                }
                if (Feet.Y > vf.MaxY - 200 * s && Screen.Frame.Contains(Feet)) { Feet = Feet with { Y = vf.MaxY - 200 * s }; Vel = Vel with { Y = Math.Min(Vel.Y, 0) }; }
                if (SwitchScreen(w)) { events.Add(BodyEvent.ScreenChanged); vf = Screen.Visible; floor = ground = vf.MinY; }
                // 往下掉的时候穿过某个窗口的顶边 → 落在上面
                Platform? hit = null;
                if (Vel.Y < 0)
                    foreach (var p in w.Platforms)
                        if (prevY >= p.Y - 0.5 && Feet.Y <= p.Y && p.Contains(Feet.X) && (hit == null || p.Y > hit.Value.Y)) hit = p;
                if (hit is { } h) Land(h.Y, h);
                else if (Feet.Y <= floor) Land(floor, null);
                break;
            }
            case Mode.Walking:
            {
                if (targetX is not double tx) break;
                double dx = tx - Feet.X;
                if (Math.Abs(dx) < 2) { events.Add(BodyEvent.Arrived); break; }
                Facing = dx > 0 ? 1 : -1;
                int side = (int)Facing;
                // 走向更高的屏幕：走到边上跳上去；太高就停在边上
                var n = Next(side);
                double edge = side > 0 ? vf.MaxX : vf.MinX;
                if (n != null && Perch == null && n.Floor > Feet.Y + 1 && Math.Abs(tx - Feet.X) > Math.Abs(edge - Feet.X))
                {
                    double rise = n.Floor - Feet.Y;
                    bool canJump = rise <= MaxScreenStep * s;
                    if (canJump && Math.Abs(edge - Feet.X) <= 12 * s)
                    {
                        Jump(new Vec(edge + side * 50 * s, n.Floor));
                        events.Add(BodyEvent.Jumped);
                        mode = Mode.Falling;
                        break;
                    }
                    if (!canJump && Math.Abs(edge - side * 40 * s - Feet.X) < 2) { events.Add(BodyEvent.Arrived); break; }
                    // 跳得上去：一直走到离边 10 点的地方再跳
                    double stop = canJump ? edge - side * 10 * s : edge - side * 40 * s;
                    double step = Math.Min(Math.Abs(stop - Feet.X), WalkSpeed * s * dt);
                    Feet = Feet with { X = Feet.X + side * step };
                    WalkPhase += dt * WalkSpeed / 16;
                    break;
                }
                Feet = Feet with { X = Feet.X + Facing * Math.Min(Math.Abs(dx), WalkSpeed * s * dt) };
                WalkPhase += dt * WalkSpeed / 16;
                if (SwitchScreen(w)) { events.Add(BodyEvent.ScreenChanged); vf = Screen.Visible; floor = vf.MinY; if (StandingOn == null) ground = floor; }
                break;
            }
        }

        // 不在空中时始终贴地（任务栏变了、换屏幕等）
        if (mode is not (Mode.Dragging or Mode.Falling))
        {
            if (StandingOn == null) { Perch = null; ground = floor; }
            foreach (int side in new[] { -1, 1 })
            {
                if (Passable(side, false) && Perch == null) continue;
                double limit = (side > 0 ? vf.MaxX : vf.MinX) - side * Margin(side);
                if ((Feet.X - limit) * side <= 0) continue;
                // 边上没有别的屏幕：和 Mac 一样直接夹住。连着别的屏幕（刚从那边过来、落在边上）：滑回来，不瞬移
                Feet = Feet with { X = Next(side) == null ? limit : Feet.X - side * Math.Min((Feet.X - limit) * side, 240 * s * dt) };
            }
            if (Perch != null)
            {
                Feet = Feet with { Y = ground };       // 窗口往上 / 往下挪了：跟着走
            }
            else
            {
                if (Feet.Y > ground + 1)
                {
                    // 从窗口边上走下去、走到更低的屏幕上：带着走路的速度往前掉，划一道弧
                    Vel = new Vec(mode == Mode.Walking ? Facing * WalkSpeed * s : 0, 0);
                    events.Add(BodyEvent.LostGround);
                }
                Feet = Feet with { Y = Math.Max(Feet.Y, ground) };
            }
        }
        else if (mode == Mode.Dragging && SwitchScreen(w, anyHeight: true))
        {
            events.Add(BodyEvent.ScreenChanged);
        }

        // 挤压弹簧
        squashV += (-(Squash - 1) * 320 - squashV * 13) * dt;
        Squash = Math.Clamp(Squash + squashV * dt, 0.62, 1.35);
        if (mode != Mode.Dragging) Swing *= Math.Max(0, 1 - dt * 4);
        return events;
    }

    /// 脚走进了另一块屏幕，而且在那块屏幕的地面以上 → 算到那块屏幕上。
    /// 拖着的时候不管高低（拖到哪块屏幕就是哪块）
    bool SwitchScreen(World w, bool anyHeight = false)
    {
        if (Screen == null || Screen.Frame.Contains(Feet, tol: 1) && (anyHeight || Feet.Y >= Screen.Floor - 1)) return false;
        foreach (var o in w.Screens)
        {
            if (o.Handle == Screen.Handle || !o.Frame.Contains(Feet, tol: 1)) continue;
            if (!anyHeight && Feet.Y < o.Floor - 1) continue;
            Screen = o;
            return true;
        }
        return false;
    }

    /// 站在地上时，附近有没有跳得上去的窗口顶边：返回落脚点（离得最近的那个）
    public Vec? JumpTarget(IReadOnlyList<Platform> platforms)
    {
        if (Screen == null || StandingOn != null || Feet.Y - Screen.Floor >= 3) return null;
        double s = Unit, margin = 50 * s;
        Vec? best = null; double bestScore = double.MaxValue;
        foreach (var p in platforms)
        {
            double rise = p.Y - Feet.Y;
            if (rise < 80 * s || rise > MaxRise * s || p.MaxX - p.MinX < 2 * margin) continue;
            double x = Math.Min(Math.Max(Feet.X + Facing * 60 * s, p.MinX + margin), p.MaxX - margin);
            if (Math.Abs(x - Feet.X) > 420 * s) continue;
            double score = Math.Abs(x - Feet.X) + rise * 0.5;
            if (score < bestScore) { bestScore = score; best = new Vec(x, p.Y); }
        }
        return best;
    }

    /// 跳到 target（脚底落点）：抛物线最高点比起跳点和落点都高一截，落下来时正好落在 target
    public void Jump(Vec target)
    {
        double g = Gravity * Unit;
        double apex = Math.Max(Feet.Y, target.Y) + 70 * Unit;
        double up = Math.Sqrt(2 * g * (apex - Feet.Y));
        double time = up / g + Math.Sqrt(2 * (apex - target.Y) / g);
        Vel = new Vec((target.X - Feet.X) / time, up);
        if (Math.Abs(target.X - Feet.X) > 1) Facing = target.X > Feet.X ? 1 : -1;
        StandingOn = null; Perch = null;
        squashV -= 1.2;
    }

    // MARK: 拖拽

    public void BeginDrag(Vec mouse, double now)
    {
        StandingOn = null; Perch = null;
        dragOffset = Feet - mouse;
        dragStart = mouse; dragStartTS = now;
        dragSamples.Clear();
        dragSamples.Add((mouse, now));
    }

    public void DragMoved(Vec mouse, double now)
    {
        Feet = mouse + dragOffset;
        dragSamples.Add((mouse, now));
        dragSamples.RemoveAll(d => now - d.ts > 0.12);
    }

    /// 松手：点一下（true）还是扔出去（false，带着甩的速度往下掉）
    public bool Release(Vec mouse, double now)
    {
        if ((mouse - dragStart).Length < 4 && now - dragStartTS < 0.35) return true;
        var v = DragVelocity(now);
        double sp = v.Length, max = 2600 * Unit;
        if (sp > max) v *= max / sp;
        Vel = v;
        return false;
    }

    public Vec DragVelocity(double now)
    {
        if (dragSamples.Count < 2) return default;
        var (a, b) = (dragSamples[0], dragSamples[^1]);
        if (b.ts - a.ts <= 0.01 || now - b.ts >= 0.08) return default;
        return (b.p - a.p) * (1 / (b.ts - a.ts));
    }

    /// 脚踩在地上或者窗口顶边上（不在空中）
    public bool OnSurface => Perch != null || (Screen != null && Feet.Y - Screen.Floor < 3);
}
