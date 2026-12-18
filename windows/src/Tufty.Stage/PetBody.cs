using Tufty.Core;

namespace Tufty.Stage;

/// 桌宠的身体：位置、速度、重力、走路、躲边定位、拖拽和甩出去。
///
/// 照着 Mac 版 Sources/PetStage/PetBody.swift 一行一行翻的。只管「怎么动」，不决定「想干什么」（那是 PetBrain 的事）。
/// 纯计算，不碰窗口和系统：屏幕、身体外形每帧由外面传进来，所以可以单元测试。
///
/// 和 Mac 不一样的地方只有单位：Mac 上一个「点」在每块屏幕上一样大；Windows 用真实像素，每块屏幕的缩放可能不一样。
/// 所以 Mac 里的数都换算成像素：
/// - 速度、重力、手势的门槛（Mac 不跟着桌宠大小变的）× Px（这块屏幕的缩放）
/// - 离屏幕边多远、躲边露多少、跳多高（Mac 乘了桌宠大小的）× Unit（屏幕缩放 × 桌宠大小）
/// 换到另一块屏幕时两个都在半秒里平滑变过去（脚底不动，所以大小不会「跳」）。缩放 100% 时和 Mac 一模一样
public sealed class PetBody
{
    public Vec Feet { get; private set; }
    public Vec Vel { get; private set; }
    public double Facing { get; private set; } = 1;
    public double WalkPhase { get; private set; }
    public double Squash { get; private set; } = 1;
    double squashV, swingV;
    public double Swing { get; private set; }

    // 躲边
    /// 1 = 右边，-1 = 左边
    public double DockSide { get; private set; } = 1;
    /// 贴在边上的高度（甩上去的可以挂在半空）
    public double DockY { get; private set; }
    /// 被甩向哪边、正飞过去：1 右，-1 左，0 没有
    public double SnapSide { get; private set; }
    /// 正在从屏幕外滑回来
    public bool ExitingDock { get; private set; }
    /// 躲边时探出来的程度 0…1
    public double Reveal { get; private set; }

    // 站在别的窗口顶边上
    /// 窗口号；null = 站在屏幕底（或在空中）
    public nint? StandingOn { get; private set; }
    double standWindowX;
    /// 脚下这段窗口顶边（站在地上时 null）
    public Platform? Perch { get; private set; }

    // 拖拽
    Vec dragOffset, dragStart;
    double dragStartTS;
    readonly List<(Vec P, double TS)> dragSamples = [];

    /// 桌宠大小（设置里的「桌宠大小」）
    public double PetSize = 1;
    /// 现在的长度单位（屏幕缩放 × 桌宠大小），平滑地跟着脚下那块屏幕变
    public double Unit { get; private set; } = 1;
    /// 一个「点」是几个像素（屏幕缩放，平滑地变）
    public double Px => Unit / PetSize;
    double unitFrom = 1, unitTo = 1, unitT = 1;
    /// 换屏幕时大小变过去要多久（秒）：先慢、中间快、最后慢（按倍数算，100%→200% 和 200%→100% 一样顺）
    public const double UnitDuration = 0.45;

    public const double Gravity = 2400;

    /// 设置里改了大小：马上变（Mac 也是马上变），脚底不动
    public void SetPetSize(double size, ScreenInfo screen)
    {
        PetSize = size;
        Unit = unitFrom = unitTo = screen.Scale * size;
        unitT = 1;
    }

    /// 这一帧用的单位：跟着这块屏幕的缩放平滑地变
    void UpdateUnit(double dt, ScreenInfo screen)
    {
        double target = screen.Scale * PetSize;
        if (target != unitTo) { unitFrom = Unit; unitTo = target; unitT = 0; }
        if (unitT >= 1) return;
        unitT = Math.Min(1, unitT + dt / UnitDuration);
        double k = unitT * unitT * (3 - 2 * unitT);
        Unit = unitT >= 1 ? unitTo : Math.Exp(Math.Log(unitFrom) + (Math.Log(unitTo) - Math.Log(unitFrom)) * k);
    }

    // MARK: 每帧

    /// 按大脑当前的状态移动一帧，返回这一帧发生的物理事件
    /// - screen：现在算在哪块屏幕上（Visible = 去掉任务栏的可用区域，Mac 的 visibleFrame）
    /// - shape：身体外形，相对脚底的矩形（头 ∪ 身体），已经乘过 Unit
    /// - now：单调时钟（用来算拖拽速度）
    /// - platforms：能站的窗口顶边（「在窗口上玩」关掉时是空的）
    /// - frameOf：站在窗口上时每帧读一次那个窗口现在的外框（拖窗口时跟得紧）；null = 只用 platforms
    public List<BodyEvent> Step(double dt, double now, PetMode mode, WalkGoal? goal, ScreenInfo screen, Box shape,
                                double walkSpeed = 58, double? foodX = null, bool wantsReveal = false,
                                IReadOnlyList<Platform>? platforms = null, Func<nint, Box?>? frameOf = null)
    {
        UpdateUnit(dt, screen);
        double s = Unit, px = Px;
        platforms ??= [];
        goal ??= new WalkGoal.Wander(0);
        var events = new List<BodyEvent>();
        var vf = screen.Visible;
        double floor = vf.MinY, ground = floor;

        // 站在窗口上：窗口挪了就跟着挪；窗口没了 / 走出了顶边 → 脚下悬空，掉下去
        Perch = null;
        if (StandingOn is nint id)
        {
            var mine = platforms.Where(p => p.Window == id).ToList();
            Box? live = frameOf?.Invoke(id);
            if (mode is PetMode.Dragging or PetMode.Falling or PetMode.Docked || mine.Count == 0 || (frameOf != null && live == null))
            {
                StandingOn = null;
            }
            else
            {
                // 每帧读到的窗口外框比「一秒几次」的窗口顶边列表新：顶边各段跟着窗口挪
                double wx = live?.MinX ?? mine[0].WindowX, wy = live?.MaxY ?? mine[0].Y;
                Feet = Feet with { X = Feet.X + wx - standWindowX };
                standWindowX = wx;
                var on = mine.Select(p => p with { MinX = p.MinX + wx - p.WindowX, MaxX = p.MaxX + wx - p.WindowX, Y = wy, WindowX = wx })
                    .Where(p => p.Contains(Feet.X, 4)).Cast<Platform?>().FirstOrDefault();
                if (on is { } p) { Perch = p; ground = p.Y; }
                else StandingOn = null;
            }
        }

        // 落在 y 这个高度上（地面或窗口顶边）
        void Land(double y, Platform? p)
        {
            Feet = Feet with { Y = y };
            double impact = -Vel.Y / px;
            squashV -= Math.Min(impact, 1850) * 0.0048;
            if (impact > 450)
            {
                Vel = new Vec(Vel.X * 0.6, impact * 0.32 * px);       // 弹一下
                events.Add(new BodyEvent.Landed(impact, false));
            }
            else
            {
                Vel = default;
                events.Add(new BodyEvent.Landed(impact, true));
                mode = PetMode.Idle;
                if (p is { } q) { StandingOn = q.Window; standWindowX = q.WindowX; Perch = q; ground = q.Y; }
            }
        }

        switch (mode)
        {
            case PetMode.Dragging:
                break;

            case PetMode.Falling when SnapSide != 0:
                // 被甩向边上：重力很小、横向保持高速，像被「吸」过去；撞到边就贴住
                Vel = new Vec(SnapSide * Math.Max(Math.Abs(Vel.X), 1100 * px), Vel.Y - 600 * px * dt);
                Feet += Vel * dt;
                if (Feet.Y > vf.MaxY - 200 * s) { Feet = Feet with { Y = vf.MaxY - 200 * s }; Vel = Vel with { Y = Math.Min(Vel.Y, 0) }; }
                if (Feet.Y <= floor) { Feet = Feet with { Y = floor }; Vel = Vel with { Y = 0 }; }   // 先落地了就贴着地面滑过去
                if ((SnapSide < 0 && Feet.X <= vf.MinX + 40 * s) || (SnapSide > 0 && Feet.X >= vf.MaxX - 40 * s))
                {
                    squashV -= 2.5;
                    Dock(SnapSide, Feet.Y, screen);
                    events.Add(new BodyEvent.Docked());
                    mode = PetMode.Docked;
                }
                break;

            case PetMode.Falling:
            {
                double prevY = Feet.Y;
                Vel = Vel with { Y = Vel.Y - Gravity * px * dt };
                Feet += Vel * dt;
                if (Feet.X < vf.MinX + 40 * s) { Feet = Feet with { X = vf.MinX + 40 * s }; Vel = Vel with { X = Math.Abs(Vel.X) * 0.5 }; }
                if (Feet.X > vf.MaxX - 40 * s) { Feet = Feet with { X = vf.MaxX - 40 * s }; Vel = Vel with { X = -Math.Abs(Vel.X) * 0.5 }; }
                if (Feet.Y > vf.MaxY - 200 * s) { Feet = Feet with { Y = vf.MaxY - 200 * s }; Vel = Vel with { Y = Math.Min(Vel.Y, 0) }; }
                // 往下掉的时候穿过某个窗口的顶边 → 落在上面（穿过好几个时落在最高的那个）
                Platform? hit = null;
                if (Vel.Y < 0)
                    foreach (var p in platforms)
                        if (prevY >= p.Y - 0.5 && Feet.Y <= p.Y && p.Contains(Feet.X) && (hit == null || p.Y > hit.Value.Y)) hit = p;
                if (hit is { } h) Land(h.Y, h);
                else if (Feet.Y <= floor) Land(floor, null);
                break;
            }

            case PetMode.Walking or PetMode.Rolling:
            {
                double? target;
                if (goal is WalkGoal.Food && Perch != null)
                {
                    // 地上的食物要先下来才能吃（Mac 审计加的）：离开这条顶边，往下掉一点，免得下一帧又落回去
                    StandingOn = null;
                    Perch = null;
                    ground = floor;
                    Feet = Feet with { Y = Feet.Y - 1 };
                    target = null;
                }
                else target = goal switch
                {
                    WalkGoal.Wander w => w.X,
                    WalkGoal.Snuggle n => n.X,
                    // 食物在屏幕边上：走到离边 40 点的地方就够得着（不往屏幕外走）
                    WalkGoal.Food => foodX is double fx ? Math.Clamp(fx, vf.MinX + 40 * s, Math.Max(vf.MinX + 40 * s, vf.MaxX - 40 * s)) : null,
                    _ => DockSide > 0 ? vf.MaxX - 50 * s : vf.MinX + 50 * s,
                };
                if (target is not double tx) break;
                double dx = tx - Feet.X;
                if (goal is WalkGoal.Food && Math.Abs(dx) < 24 * px && Math.Abs(Feet.Y - floor) < 3 * px)
                {
                    events.Add(new BodyEvent.ReachedFood());
                }
                else if (Math.Abs(dx) < 2)
                {
                    if (goal is WalkGoal.Dock)
                    {
                        Dock(DockSide, floor, screen);
                        events.Add(new BodyEvent.Docked());
                        mode = PetMode.Docked;
                    }
                    else events.Add(new BodyEvent.Arrived());
                }
                else
                {
                    Facing = dx > 0 ? 1 : -1;
                    double distance = Math.Min(Math.Abs(dx), walkSpeed * px * dt);
                    Feet = Feet with { X = Feet.X + Facing * distance };
                    WalkPhase += distance / (14 * Math.Max(0.1, s));
                }
                break;
            }

            case PetMode.Docked:
            {
                StandingOn = null;
                // 缩进屏幕外，只露一点；鼠标靠近或偷看时多探出来
                Reveal += ((wantsReveal ? 1 : 0) - Reveal) * Math.Min(1, dt * 8);
                double visible = (30 + Reveal * 60) * s;      // 露在屏幕里的宽度
                double desired = DockSide > 0 ? vf.MaxX - visible - shape.MinX : vf.MinX + visible - shape.MaxX;
                Feet = Feet with { X = Feet.X + (desired - Feet.X) * Math.Min(1, dt * 7) };
                DockY = Math.Max(DockY, floor);
                Feet = Feet with { Y = DockY };
                break;
            }
        }

        // 不在空中时始终贴地（任务栏变了、换屏幕等）
        if (mode is not (PetMode.Dragging or PetMode.Falling or PetMode.Docked))
        {
            if (StandingOn == null) { Perch = null; ground = floor; }
            double lo = vf.MinX + 40 * s, hi = vf.MaxX - 40 * s;
            if (ExitingDock)
            {
                // 从屏幕外滑回来，而不是瞬移；挂在半空的要先滑回屏幕里再掉下去
                if (Feet.X < lo) Feet = Feet with { X = Math.Min(lo, Feet.X + 240 * px * dt) };
                else if (Feet.X > hi) Feet = Feet with { X = Math.Max(hi, Feet.X - 240 * px * dt) };
                else ExitingDock = false;
            }
            else
            {
                Feet = Feet with { X = Math.Min(Math.Max(Feet.X, lo), hi) };
            }
            if (Perch != null)
            {
                Feet = Feet with { Y = ground };       // 窗口往上 / 往下挪了：跟着走
            }
            else
            {
                if (!ExitingDock && Feet.Y > ground + 1)
                {
                    // 从窗口边上走下去：带着走路的速度往前掉，划一道弧
                    Vel = new Vec(mode is PetMode.Walking or PetMode.Rolling ? Facing * walkSpeed * px : 0, 0);
                    events.Add(new BodyEvent.LostGround());
                }
                Feet = Feet with { Y = Math.Max(Feet.Y, ground) };
            }
        }

        // 只改变渲染量，不把视觉余摆写回抓取点和抛出速度。
        if (Squash != 1 || squashV != 0)
            Squash = Math.Clamp(Spring(Squash, ref squashV, 1, 10, 18, dt), 0.72, 1.16);
        if (mode == PetMode.Dragging || Swing != 0 || swingV != 0)
        {
            double target = mode == PetMode.Dragging ? Math.Clamp(DragVelocity(now).X / px / 850, -1, 1) : 0;
            Swing = Math.Clamp(Spring(Swing, ref swingV, target, 12, 15, dt), -1, 1);
        }
        return events;
    }

    static double Spring(double value, ref double speed, double target, double decay, double frequency, double dt)
    {
        double offset = value - target, damp = Math.Exp(-decay * dt);
        var (sin, cos) = Math.SinCos(frequency * dt);
        double b = (speed + decay * offset) / frequency;
        value = target + damp * (offset * cos + b * sin);
        speed = damp * (speed * cos - (frequency * offset + decay * b) * sin);
        if (Math.Abs(value - target) < .0001 && Math.Abs(speed) < .001) { speed = 0; return target; }
        return value;
    }

    // MARK: 大脑的指令

    /// 直接放到某个位置（启动、召回）；清掉躲边和飞行状态。大小马上换成这块屏幕的
    public void Place(Vec p, ScreenInfo screen)
    {
        Feet = p;
        Swing = swingV = 0;
        dragSamples.Clear();
        StandingOn = null; Perch = null;
        Vel = default;
        SnapSide = 0;
        ExitingDock = false;
        Reveal = 0;
        Unit = unitFrom = unitTo = screen.Scale * PetSize;
        unitT = 1;
    }

    public void Impulse(double amount) => squashV += amount;
    /// 原地往上蹦（vy 是「点 / 秒」）
    public void Hop(double vy) => Vel = new Vec(0, vy * Px);

    /// 转过去朝着某个 x（打招呼时面对面）
    public void Face(double x)
    {
        if (Math.Abs(x - Feet.X) > 1) Facing = x > Feet.X ? 1 : -1;
    }

    /// 脚踩在地上或者窗口顶边上（不在空中）
    public bool OnSurface(ScreenInfo screen) => Perch != null || Feet.Y - screen.Visible.MinY < 3;

    /// 站在地上时，附近有没有跳得上去的窗口顶边：返回落脚点（离得最近的那个）
    public Vec? JumpTarget(IReadOnlyList<Platform> platforms, ScreenInfo screen)
    {
        if (StandingOn != null || Feet.Y - screen.Visible.MinY >= 3) return null;
        double s = Unit, margin = 50 * s;
        Vec? best = null;
        double bestScore = double.MaxValue;
        foreach (var p in platforms)
        {
            double rise = p.Y - Feet.Y;
            if (rise < 80 * s || rise > 420 * s || p.MaxX - p.MinX < 2 * margin) continue;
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
        double g = Gravity * Px;
        double apex = Math.Max(Feet.Y, target.Y) + 70 * Unit;
        double up = Math.Sqrt(2 * g * (apex - Feet.Y));
        double time = up / g + Math.Sqrt(2 * (apex - target.Y) / g);
        Vel = new Vec((target.X - Feet.X) / time, up);
        if (Math.Abs(target.X - Feet.X) > 1) Facing = target.X > Feet.X ? 1 : -1;
        squashV -= 1.2;
    }

    public void PrepareDock(double side) => DockSide = side;

    public void Undock()
    {
        ExitingDock = true;
        Reveal = 0;
    }

    /// 立刻吸附到某一侧（在 y 这个高度），之后 Docked 状态会平滑地缩进屏幕外
    public void Dock(double side, double y, ScreenInfo screen)
    {
        var vf = screen.Visible;
        DockSide = side;
        DockY = Math.Min(Math.Max(y, vf.MinY), vf.MaxY - 200 * Unit);
        Facing = -side;
        Reveal = 0;
        SnapSide = 0;
        Vel = default;
        ExitingDock = false;
    }

    // MARK: 拖拽

    public void BeginDrag(Vec mouse, double now)
    {
        StandingOn = null; Perch = null;
        dragOffset = Feet - mouse;
        dragStart = mouse; dragStartTS = now;
        dragSamples.Clear();
        dragSamples.Add((mouse, now));
        SnapSide = 0;
        ExitingDock = false;
    }

    public void DragMoved(Vec mouse, double now)
    {
        Feet = mouse + dragOffset;
        dragSamples.Add((mouse, now));
        dragSamples.RemoveAll(d => now - d.TS > 0.12);
    }

    /// 松开鼠标：判断是点一下、在边上松手、朝边上甩，还是普通地扔出去，并设置好对应的速度 / 吸附
    /// - screen：松手位置所在的屏幕
    /// - blocked：这一侧是否连着另一块屏幕（连着就不吸附）
    public ReleaseOutcome Release(Vec mouse, double now, ScreenInfo screen, Box shape, Func<double, bool> blocked)
    {
        double px = Px;
        var vf = screen.Visible;
        if ((mouse - dragStart).Length < 4 * px && now - dragStartTS < 0.35) return new ReleaseOutcome.Poke();
        var v = DragVelocity(now);
        double sp = v.Length / px;                      // 按「点 / 秒」比（和 Mac 的门槛一样）
        if (sp > 2600) { v *= 2600 / sp; sp = 2600; }

        // 边缘吸附 ①：直接松手在屏幕边上 → 立刻贴住
        double leftGap = (Feet.X + shape.MinX) - vf.MinX, rightGap = vf.MaxX - (Feet.X + shape.MaxX);
        foreach (double side in new[] { -1.0, 1.0 })
        {
            if ((side < 0 ? leftGap : rightGap) < 24 * px && !blocked(side))
            {
                Dock(side, Feet.Y, screen);
                return new ReleaseOutcome.DockedAtEdge();
            }
        }
        // 边缘吸附 ②：朝边上用力一甩（横向为主）→ 飞过去贴住
        if (Math.Abs(v.X) > 900 * px && Math.Abs(v.X) > Math.Abs(v.Y) * 0.7)
        {
            double side = v.X > 0 ? 1 : -1;
            if (!blocked(side))
            {
                SnapSide = side;
                Vel = v;
                return new ReleaseOutcome.Flung();
            }
        }
        Vel = v;
        return new ReleaseOutcome.Thrown(sp);
    }

    /// 最近 0.12 秒里鼠标的平均速度（像素 / 秒）；停下来超过 0.08 秒就当没在甩
    public Vec DragVelocity(double now)
    {
        if (dragSamples.Count == 0) return default;
        var (a, b) = (dragSamples[0], dragSamples[^1]);
        if (b.TS - a.TS <= 0.01 || now - b.TS >= 0.08) return default;
        return (b.P - a.P) * (1 / (b.TS - a.TS));
    }
}
