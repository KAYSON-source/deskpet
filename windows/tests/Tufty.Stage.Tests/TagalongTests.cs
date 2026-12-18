namespace Tufty.Stage.Tests;

/// 鼠标跟班（照着 Mac 版 Tests/PetStageTests/TagalongTests.swift 翻）：用编好的指针路线跑，不动真鼠标。
/// 坐标和 Mac 一样（y 朝上，Unit = 1），答案也一样；最后几个是 Windows 多的（屏幕缩放 150%）
public class TagalongTests
{
    const double Frame = 1.0 / 60;
    /// 一块屏幕的可用区域（底下留了任务栏）
    static readonly Box Screen = Box.FromXYWH(0, 80, 1440, 770);
    /// 右边再接一块
    static readonly Box Right = Box.FromXYWH(1440, 0, 1920, 1050);
    static readonly Vec Size = new(70, 90);

    static bool Inside(Box r, Vec p) => p.X >= r.MinX && p.X < r.MaxX && p.Y >= r.MinY && p.Y < r.MaxY;
    static bool Contains(Box outer, Box inner) =>
        inner.MinX >= outer.MinX && inner.MaxX <= outer.MaxX && inner.MinY >= outer.MinY && inner.MaxY <= outer.MaxY;

    /// 跑一段，每一帧检查：箭头尖没被挡住、身体在屏幕里。返回 (时间, 事件)
    static List<(double T, TagEvent E)> Run(Tagalong t, double seconds, Func<double, PointerInput> path, double from = 0, Box[]? screens = null)
    {
        screens ??= [Screen];
        var outList = new List<(double, TagEvent)>();
        double now = from;
        while (now < from + seconds - 1e-9)
        {
            now += Frame;
            var p = path(now);
            foreach (var e in t.Step(Frame, now, p, screens)) outList.Add((now, e));
            TipFree(t, p.Location, now);
            Assert.True(screens.Any(s => Contains(s.Inset(-1, -1), t.Box)), $"身体跑出屏幕 {t.Box} @{now}");
        }
        return outList;
    }

    static void TipFree(Tagalong t, Vec tip, double now)
    {
        double m = Tagalong.TipMargin * t.Unit - 0.01;
        Assert.False(Inside(t.Box.Inset(-m, -m), tip), $"挡住了箭头尖 tip={tip} box={t.Box} @{now}");
    }

    static Func<double, PointerInput> Still(Vec p) => _ => new PointerInput(p);

    /// 从 a 匀速走到 b（用 d 秒，从 t0 开始），之后停在 b
    static Func<double, PointerInput> Line(Vec a, Vec b, double d, double start = 0) => t =>
    {
        double k = Math.Min(1, Math.Max(0, (t - start) / d));
        return new PointerInput(new Vec(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k));
    };

    static List<TagEvent> Events(List<(double T, TagEvent E)> list) => list.Select(x => x.E).ToList();
    static bool IsTeleport(TagEvent e) => e is TagEvent.Teleported;

    // 实窗曾在绕行矩形的左上角停留五秒。起点和终点分居箭头两侧。
    [Theory]
    [InlineData(1, 60)]
    [InlineData(1.25, 30)]
    [InlineData(1.5, 120)]
    [InlineData(2, 60)]
    public void CanLeaveOppositeDetourCorner(double scale, int fps)
    {
        var tip = new Vec(600, 500);
        var t = new Tagalong(new Vec(34.8, 60.9) * scale) { Unit = scale, CursorSize = new Vec(17, 24) * scale };
        t.Place(tip + new Vec(-33.4, 16) * scale, 0);
        for (int i = 1; i <= 5 * fps; i++)
        {
            t.Step(1.0 / fps, (double)i / fps, new PointerInput(tip), [Screen]);
            TipFree(t, tip, (double)i / fps);
        }
        Assert.Equal(TagPose.Sit, t.Pose);
        Assert.True((t.Feet - t.Spot(tip)).Length < 1);
    }

    // 在目标屏的物理像素中逐帧检查。左屏负坐标，右屏和左屏共用一条边。
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void OppositeCornerMakesProgress(int fps)
    {
        foreach (double u in new[] { 1, 1.25, 1.5, 2 })
        foreach (double extra in new[] { 0, 16 * (u - 1), 40, 100 })
        {
            double pad = Tagalong.TipMargin + 6 + extra;
            CheckRoute(u, fps, new(600, 500), new(600 - 17.4 - pad, 500 + pad), extra == 40);
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void ClippedCornerStillReachesPointer(int fps)
    {
        foreach (double u in new[] { 1, 1.25, 1.5, 2 })
        foreach (bool reduced in new[] { false, true })
        {
            CheckRoute(u, fps, new(62, 78), new(50, 15), reduced);
            CheckRoute(u, fps, new(1380, 812), new(1400, 830), reduced);
            CheckRoute(u, fps, new(1350, 500), new(1480, 540), reduced);
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void DetourGridSettles(int fps)
    {
        Vec[] starts = [new(50, 15), new(1390, 15), new(50, 820), new(1390, 820), new(720, 450)];
        foreach (double x in new double[] { 1, 24, 48, 62, 72, 90, 720, 1350, 1368, 1378, 1392, 1416, 1439 })
        foreach (double y in new double[] { 1, 24, 60, 78, 90, 450, 810, 822, 840, 876, 899 })
        foreach (var start in starts)
            CheckRoute(1, fps, new(x, y), start, false);
    }

    // 起点已贴住左边界。即使最后能坐下，也不应先朝不可达的屏外拐角加速。
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void ClippedCornerDoesNotSteerIntoLeftEdge(double u)
    {
        var t = new Tagalong(new Vec(34.8, 60.9) * u) { Unit = u, CursorSize = new Vec(17, 24) * u };
        t.Place(new Vec(21.4, 4) * u, 0);
        var tip = new Vec(49, 75) * u;
        t.Step(Frame, Frame, new PointerInput(tip), [Box.FromXYWH(0, 0, 1440 * u, 900 * u)]);
        Assert.True(t.Vel.X >= 0, $"向屏幕外加速 {t.Vel}");
        Assert.True(t.Vel.Y > 0);
        TipFree(t, tip, Frame);
    }

    static void CheckRoute(double u, int fps, Vec tip, Vec start, bool reduced)
    {
        var area = Box.FromXYWH(-1440 * u, 0, 1440 * u, 900 * u);
        Box[] screens = [area, Box.FromXYWH(0, 0, 1920, 1080)];
        Vec Pixel(Vec p) => new((p.X - 1440) * u, p.Y * u);
        var t = new Tagalong(new Vec(34.8, 60.9) * u)
        {
            Unit = u, CursorSize = new Vec(17, 24) * u, ReduceMotion = reduced
        };
        var input = new PointerInput(Pixel(tip));
        t.Place(Pixel(start), 0);
        for (int i = 1; i <= fps * 5; ++i)
        {
            double now = (double)i / fps;
            var events = t.Step(1.0 / fps, now, input, screens);
            Assert.DoesNotContain(events, IsTeleport);
            TipFree(t, input.Location, now);
            Assert.True(Contains(area, t.Box));
            if (reduced) Assert.Equal(0, t.Lift);
        }
        Assert.True(t.Pose == TagPose.Sit && (t.Feet - t.Spot(input.Location)).Length < 1,
            $"tip={tip} start={start} scale={u} fps={fps} feet={t.Feet} pose={t.Pose}");
    }

    // MARK: 出现、追、坐下

    /// 第一帧直接出现在指针右下，挡不住箭头
    [Fact]
    public void AppearsBesideTip()
    {
        var t = new Tagalong(Size);
        var tip = new Vec(600, 500);
        t.Step(Frame, 0, new PointerInput(tip), [Screen]);
        Assert.True(t.Placed && t.Pose == TagPose.Sit);
        Assert.True(t.Box.MinX > tip.X && t.Box.MaxY < tip.Y);          // 右下
        Assert.Equal(t.Spot(tip), t.Feet);
        TipFree(t, tip, 0);
    }

    /// 指针横着划过去：先跑（离得远时冲刺），停下后追上、站一下、坐下（只坐一次）
    [Fact]
    public void ChasesThenSits()
    {
        var t = new Tagalong(Size);
        Vec a = new(200, 500), b = new(1100, 450);
        t.Step(Frame, 0, new PointerInput(a), [Screen]);
        var poses = new HashSet<TagPose>();
        double? arrivedAt = null;
        double now = 0;
        var path = Line(a, b, 0.5);
        var evs = new List<(double T, TagEvent E)>();
        while (now < 3)
        {
            now += Frame;
            evs.AddRange(t.Step(Frame, now, path(now), [Screen]).Select(e => (now, e)));
            poses.Add(t.Pose);
            if (arrivedAt == null && now > 0.5 && t.Feet == t.Spot(b)) arrivedAt = now;
        }
        Assert.Contains(TagPose.Dash, poses);
        Assert.Contains(TagPose.Run, poses);
        Assert.NotNull(arrivedAt);
        Assert.True(arrivedAt < 1.3, $"指针停下 {arrivedAt - 0.5} 秒后才追上");
        var sat = evs.Where(x => x.E is TagEvent.SatDown).ToList();
        Assert.Single(sat);
        Assert.True(sat[0].T - arrivedAt >= 0.55);       // 站一下再坐
        Assert.True(t.Pose == TagPose.Sit && t.Facing == -1);   // 坐在右边、朝着指针
        Assert.Equal(0, t.Lift);
    }

    /// 坐着时指针只挪一点点：蹭过去，不站起来
    [Fact]
    public void ScootsWithoutStandingUp()
    {
        var t = new Tagalong(Size);
        var a = new Vec(600, 500);
        Run(t, 2, Still(a));
        Assert.Equal(TagPose.Sit, t.Pose);
        var poses = new HashSet<TagPose>();
        double now = 2;
        var to = new Vec(610, 494);
        var path = Line(a, to, 0.3, start: 2);
        while (now < 3.5) { now += Frame; t.Step(Frame, now, path(now), [Screen]); poses.Add(t.Pose); }
        Assert.Equal([TagPose.Sit], poses);
        Assert.True((t.Feet - t.Spot(to)).Length < 1);
    }

    /// 按住鼠标拖着走：小跑帮忙搬
    [Fact]
    public void CarriesWhileDragging()
    {
        var t = new Tagalong(Size);
        var path = Line(new Vec(300, 400), new Vec(900, 600), 1);
        Run(t, 0.8, now => path(now) with { ButtonDown = true });
        Assert.Equal(TagPose.Carry, t.Pose);
    }

    // MARK: 不挡箭头

    /// 各种乱七八糟的路线（包括直接往它身上撞），每一帧箭头尖都没被挡住、身体都在屏幕里
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)]
    [InlineData(7)] [InlineData(8)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    public void NeverCoversTip(int seed)
    {
        var rng = new Random(seed);
        var t = new Tagalong(seed % 3 == 0 ? new Vec(110, 140) : Size);
        if (seed % 4 == 0) t.CursorSize = new Vec(40, 56);   // 系统设置里把指针调大了
        // 一串随机的点，有的在屏幕角上；每段走 0.05…0.8 秒，有的停一下
        var pts = new List<(double T, Vec P)> { (0, new Vec(700, 400)) };
        double now = 0;
        for (int i = 0; i < 40; i++)
        {
            now += 0.05 + rng.NextDouble() * 0.75;
            bool corner = rng.Next(6) == 0;
            var p = corner ? new Vec(rng.Next(2) == 0 ? Screen.MinX + 2 : Screen.MaxX - 2, rng.Next(2) == 0 ? Screen.MinY + 2 : Screen.MaxY - 2)
                           : new Vec(Screen.MinX + rng.NextDouble() * Screen.Width, Screen.MinY + rng.NextDouble() * Screen.Height);
            pts.Add((now, p));
            if (rng.Next(2) == 0) { now += 0.3; pts.Add((now, p)); }
        }
        Run(t, now, s =>
        {
            int i = pts.FindLastIndex(x => x.T <= s);
            if (i < 0) i = 0;
            if (i + 1 >= pts.Count) return new PointerInput(pts[i].P);
            var (a, b) = (pts[i], pts[i + 1]);
            double k = (s - a.T) / (b.T - a.T);
            return new PointerInput(new Vec(a.P.X + (b.P.X - a.P.X) * k, a.P.Y + (b.P.Y - a.P.Y) * k));
        });
    }

    /// 指针往回直直地戳进它身体：被挤开（只报一次「被撞了」），箭头尖一直露着
    [Fact]
    public void GetsBumpedOutOfTheWay()
    {
        var t = new Tagalong(Size);
        var a = new Vec(600, 500);
        Run(t, 1.5, Still(a));
        var center = new Vec(t.Box.MidX, t.Box.MidY);
        var evs = Run(t, 0.3, Line(a, center, 0.05, start: 1.5), from: 1.5);
        Assert.Single(Events(evs), e => e is TagEvent.Bumped);
    }

    // MARK: 屏幕边

    /// 靠近右边换到左边、靠近底下换到上面；回来要多留点空，在边上抖不会来回换
    [Fact]
    public void SwitchesSideNearEdges()
    {
        var t = new Tagalong(Size);
        Run(t, 1, Still(new Vec(700, 500)));
        Assert.Equal((1.0, -1.0), t.Side);
        Run(t, 1.5, Line(new Vec(700, 500), new Vec(Screen.MaxX - 30, Screen.MinY + 40), 0.5, start: 1), from: 1);
        Assert.Equal((-1.0, 1.0), t.Side);
        Assert.True(t.Box.MaxX < Screen.MaxX - 30 && t.Box.MinY > Screen.MinY + 40);       // 在指针左上
        // 在右边那条线附近来回抖 3 个点：不来回换
        double edgeX = Screen.MaxX - 4 - 70 - 17 * 0.6;
        var evs = Run(t, 3, now => new PointerInput(new Vec(edgeX + 3 * Math.Sin(now * 20), 500)), from: 2.5);
        Assert.True(Events(evs).Count(e => e is TagEvent.SwitchedSide) <= 2);    // 上下换一次、左右最多一次
        // 回到屏幕中间：回到右下
        Run(t, 1.5, Line(new Vec(edgeX, 500), new Vec(700, 500), 0.3, start: 5.5), from: 5.5);
        Assert.Equal((1.0, -1.0), t.Side);
    }

    /// 指针在任务栏那一条（可用区域外面）：它待在可用区域里，不跑到任务栏上
    [Fact]
    public void StaysInVisibleArea()
    {
        var t = new Tagalong(Size);
        Run(t, 2, Still(new Vec(700, 30)));
        Assert.True(Contains(Screen, t.Box));
    }

    // MARK: 换屏幕

    /// 指针一下子跳到另一块屏幕：「噗」地出现在那边；慢慢划过去就跑过去
    [Fact]
    public void TeleportsAcrossScreens()
    {
        var t = new Tagalong(Size);
        Run(t, 1, Still(new Vec(400, 500)), screens: [Screen, Right]);
        var evs = Run(t, 1, Still(new Vec(2800, 700)), from: 1, screens: [Screen, Right]);
        Assert.Contains(new TagEvent.Teleported(new Vec(400 + 17 * 0.6 + 35, 500 - 24 * 0.8 - 90)), Events(evs));
        Assert.True(Contains(Right, t.Box));
        // 慢慢划回来（贴着两块屏幕的缝）：跑过去，不瞬移
        var evs2 = Run(t, 3, Line(new Vec(1600, 500), new Vec(1300, 500), 1.5, start: 2.2), from: 2, screens: [Screen, Right]);
        Assert.DoesNotContain(Events(evs2), IsTeleport);   // 同一块屏幕上跳 1200 也是跑过去
    }

    // MARK: 停着：坐、趴、睡、醒

    [Fact]
    public void LiesDownThenSleepsThenWakes()
    {
        var t = new Tagalong(Size);
        var a = new Vec(700, 500);
        var evs = Run(t, 29, Still(a));
        Assert.Equal(TagPose.Sit, t.Pose);
        evs.AddRange(Run(t, 2, Still(a), from: 29));
        Assert.True(t.Pose == TagPose.Lie && Events(evs).Contains(new TagEvent.Yawned()));
        evs.AddRange(Run(t, 90, Still(a), from: 31));
        Assert.True(t.Pose == TagPose.Sleep && Events(evs).Count(e => e is TagEvent.FellAsleep) == 1);
        // 手碰了一下桌子（3 个点）：不醒
        Run(t, 1, Still(new Vec(703, 500)), from: 121);
        Assert.Equal(TagPose.Sleep, t.Pose);
        // 真的动了：吓一跳醒过来
        var wake = Run(t, 0.2, Line(new Vec(703, 500), new Vec(760, 500), 0.15, start: 122), from: 122);
        Assert.Contains(new TagEvent.Woke(), Events(wake));
        Assert.True(t.Action == TagAction.Startle || t.Pose != TagPose.Sleep);
    }

    /// 趴着时按一下鼠标：坐起来，重新计时
    [Fact]
    public void ClickWakesFromLying()
    {
        var t = new Tagalong(Size);
        var a = new Vec(700, 500);
        Run(t, 31, Still(a));
        Assert.Equal(TagPose.Lie, t.Pose);
        t.Step(Frame, 31 + Frame, new PointerInput(a, PointerClick.Single), [Screen]);
        Assert.True(t.Pose == TagPose.Sit && t.Action == TagAction.Hop);
        Run(t, 20, Still(a), from: 31 + Frame);
        Assert.Equal(TagPose.Sit, t.Pose);                         // 30 秒从按的那下重新算
    }

    /// 睡着时按鼠标：醒过来（不是蹦一下）
    [Fact]
    public void ClickWakesFromSleep()
    {
        var t = new Tagalong(Size);
        var a = new Vec(700, 500);
        Run(t, 121, Still(a));
        Assert.Equal(TagPose.Sleep, t.Pose);
        var e = t.Step(Frame, 121 + Frame, new PointerInput(a, PointerClick.Single), [Screen]);
        Assert.Equal([new TagEvent.Woke()], e);
        Assert.True(t.Action == TagAction.Startle && t.Pose == TagPose.Sit);
    }

    // MARK: 按鼠标

    [Fact]
    public void ReactsToClicks()
    {
        var t = new Tagalong(Size);
        var a = new Vec(700, 500);
        Run(t, 2, Still(a));
        // 单击：蹦起来又落下
        t.Step(Frame, 2 + Frame, new PointerInput(a, PointerClick.Single), [Screen]);
        Assert.Equal(TagAction.Hop, t.Action);
        double top = 0, now = 2 + Frame;
        while (now < 2.6) { now += Frame; t.Step(Frame, now, new PointerInput(a), [Screen]); top = Math.Max(top, t.Lift); }
        Assert.True(top > Size.Y * 0.15 && t.Action == null && t.Lift < 1);
        // 双击（先来一下单击）：转圈，不被后面那下单击打断
        t.Step(Frame, now + Frame, new PointerInput(a, PointerClick.Single), [Screen]);
        t.Step(Frame, now + 2 * Frame, new PointerInput(a, PointerClick.Double, PointerClick.Single), [Screen]);
        Assert.Equal(TagAction.Spin, t.Action);
        Run(t, 1, Still(a), from: now + 2 * Frame);
        Assert.Null(t.Action);
        // 右键：歪头
        t.Step(Frame, now + 3, new PointerInput(a, PointerClick.Right), [Screen]);
        Assert.True(t.Action == TagAction.Tilt && t.Lift == 0);
    }

    /// 关了动画效果：不蹦不转（跑起来也不颠）
    [Fact]
    public void ReduceMotion()
    {
        var t = new Tagalong(Size) { ReduceMotion = true };
        var a = new Vec(300, 500);
        double maxLift = 0, now = 0;
        var path = Line(a, new Vec(1100, 500), 0.6);
        while (now < 1.5) { now += Frame; t.Step(Frame, now, path(now), [Screen]); maxLift = Math.Max(maxLift, t.Lift); }
        t.Step(Frame, now + Frame, new PointerInput(new Vec(1100, 500), PointerClick.Double), [Screen]);
        Assert.Equal(TagAction.Tilt, t.Action);
        t.Step(Frame, now + 2 * Frame, new PointerInput(new Vec(1100, 500), PointerClick.Single), [Screen]);
        maxLift = Math.Max(maxLift, t.Lift);
        Assert.Equal(0, maxLift);
    }

    // MARK: 晃晕

    /// 快速来回晃指针：晕 2.5 秒，晕的时候不追；接着晃也不会马上又晕
    [Fact]
    public void GetsDizzyFromShaking()
    {
        var t = new Tagalong(Size);
        Run(t, 1, Still(new Vec(700, 500)));
        Func<double, PointerInput> shake = now => new PointerInput(new Vec(700 + 150 * Math.Sin((now - 1) * 2 * Math.PI * 3), 500));
        var evs = Run(t, 1.5, shake, from: 1);
        var first = evs.FirstOrDefault(x => x.E is TagEvent.Dizzy);
        Assert.NotNull(first.E);
        double dizzyAt = first.T;
        Assert.True(dizzyAt < 2.3);
        Assert.Equal(TagPose.Dizzy, t.Pose);
        var more = Run(t, 4, shake, from: 2.5);
        Assert.DoesNotContain(Events(more), e => e is TagEvent.Dizzy);                    // 冷却中
        Assert.Single(Events(more), e => e is TagEvent.Recovered);
        double rec = more.First(x => x.E is TagEvent.Recovered).T;
        Assert.True(Math.Abs(rec - dizzyAt - 2.5) < 0.1);
    }

    /// 慢慢来回挪（在找东西）：不晕
    [Fact]
    public void SlowBackAndForthIsFine()
    {
        var t = new Tagalong(Size);
        var evs = Run(t, 6, now => new PointerInput(new Vec(700 + 150 * Math.Sin(now * 2), 500)));
        Assert.DoesNotContain(Events(evs), e => e is TagEvent.Dizzy);
    }

    // MARK: 边角情况

    [Fact]
    public void IgnoresBadInput()
    {
        var t = new Tagalong(Size);
        Assert.Empty(t.Step(Frame, 0, new PointerInput(default(Vec)), []));
        Assert.False(t.Placed);
        t.Step(0, 0, new PointerInput(new Vec(100, 100)), [Screen]);
        Assert.False(t.Placed);
        t.Step(Frame, 0, new PointerInput(new Vec(100, 500)), [Screen]);
        // 卡了 5 秒才来下一帧（电脑睡醒）：只走 0.1 秒那么多，不飞出去
        var before = t.Feet;
        t.Step(5, 5, new PointerInput(new Vec(900, 500)), [Screen]);
        Assert.True((t.Feet - before).Length <= Tagalong.DashSpeed * 0.1 + 1);
        Assert.True(Contains(Screen, t.Box));
    }

    /// 指针调大了：离得更远
    [Fact]
    public void RespectsCursorSize()
    {
        var t = new Tagalong(Size);
        var tip = new Vec(700, 500);
        var normal = t.Spot(tip);
        t.CursorSize = new Vec(34, 48);
        var big = t.Spot(tip);
        Assert.True(big.X > normal.X && big.Y < normal.Y);
    }

    // MARK: 从桌面上出发（打开跟班时）

    /// 从桌面上那只的位置出发：跑过去，不是直接出现；路上不挡箭头尖，到了站一下再坐下
    [Fact]
    public void RunsFromDeskSpot()
    {
        var t = new Tagalong(Size);
        var desk = new Vec(300, 80);                 // 桌面上那只站在屏幕底下
        var tip = new Vec(1000, 600);
        t.Place(desk, 0);
        Assert.True(t.Placed && t.Feet == desk && t.Pose == TagPose.Stand);
        var evs = Run(t, 0.1, Still(tip));
        Assert.True(t.Pose is TagPose.Run or TagPose.Dash);
        Assert.True((t.Feet - desk).Length > 1);
        evs.AddRange(Run(t, 2.5, Still(tip), from: 0.1));
        Assert.DoesNotContain(Events(evs), IsTeleport);
        Assert.Equal(t.Spot(tip), t.Feet);
        Assert.Equal(TagPose.Sit, t.Pose);
    }

    /// 桌面上那只在另一块屏幕上、离得很远：直接出现在指针旁边（「噗」）
    [Fact]
    public void FromOtherScreenTeleports()
    {
        var t = new Tagalong(Size);
        t.Place(new Vec(2400, 40), 0);
        var evs = Run(t, 0.2, Still(new Vec(300, 500)), screens: [Screen, Right]);
        Assert.Contains(Events(evs), IsTeleport);
    }

    // MARK: Windows 多的：屏幕缩放 150%

    /// 缩放 150%：所有长度、速度都是 1.5 倍，路线放大 1.5 倍，结果也正好放大 1.5 倍（和 100% 时一模一样的动作）
    [Fact]
    public void ScaledScreenBehavesTheSame()
    {
        const double k = 1.5;
        static Box S(Box b) => new(b.MinX * k, b.MinY * k, b.MaxX * k, b.MaxY * k);
        var a = new Tagalong(Size);
        var b = new Tagalong(Size * k) { Unit = k, CursorSize = new Vec(17 * k, 24 * k) };
        var path = Line(new Vec(200, 500), new Vec(1100, 450), 0.5);
        double now = 0;
        var ea = new List<TagEvent>(); var eb = new List<TagEvent>();
        while (now < 40)
        {
            now += Frame;
            var p = path(now);
            ea.AddRange(a.Step(Frame, now, p, [Screen]));
            eb.AddRange(b.Step(Frame, now, new PointerInput(p.Location * k), [S(Screen)]));
            Assert.True((a.Feet * k - b.Feet).Length < 0.01, $"@{now} {a.Feet * k} ≠ {b.Feet}");
            Assert.Equal(a.Pose, b.Pose);
        }
        Assert.Equal(ea.Count, eb.Count);
        Assert.Equal(TagPose.Lie, b.Pose);
    }

    /// 缩放 150% 的屏幕上乱跑：照样不挡箭头尖（离箭头尖 15 像素 = 10 点）
    [Fact]
    public void ScaledScreenNeverCoversTip()
    {
        const double k = 1.5;
        var big = new Box(0, 0, 2560 * 1.0, 1392);
        var t = new Tagalong(new Vec(105, 135)) { Unit = k, CursorSize = new Vec(26, 36) };
        var rng = new Random(7);
        double now = 0;
        Vec at = new(1200, 700), to = at;
        double segStart = 0, segLen = 0.3;
        while (now < 30)
        {
            now += Frame;
            if (now - segStart >= segLen) { at = to; to = new Vec(rng.NextDouble() * big.Width, rng.NextDouble() * big.Height); segStart = now; segLen = 0.05 + rng.NextDouble() * 0.6; }
            double f = Math.Min(1, (now - segStart) / segLen);
            var tip = new Vec(at.X + (to.X - at.X) * f, at.Y + (to.Y - at.Y) * f);
            t.Step(Frame, now, new PointerInput(tip), [big]);
            TipFree(t, tip, now);
            Assert.True(Contains(big.Inset(-1, -1), t.Box));
        }
    }
}
