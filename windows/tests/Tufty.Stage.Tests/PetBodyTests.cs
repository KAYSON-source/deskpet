using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 照着 Mac 版 Tests/PetStageTests/PetBodyTests.swift 翻的：坐标一样（y 朝上，屏幕 1440×875，缩放 100%）。
/// 后面几个是 Windows 多的：屏幕缩放不是 100% 时，像素里的数按缩放放大，结果和 Mac 一样
public class PetBodyTests
{
    const double Frame = 1.0 / 60;
    static readonly Box ScreenBox = new(0, 0, 1440, 875);
    static readonly ScreenInfo Screen = new(1, "TEST", ScreenBox, ScreenBox, 96, true, 60);
    static readonly Box Shape = new(-50, 0, 50, 150);      // 身体外形，相对脚底

    [Fact]
    public void StrideUsesTravelIncludingLastPartialStep()
    {
        foreach (double size in new[] { .7, 1, 1.5 })
        {
            var b = new PetBody();
            b.SetPetSize(size, Screen);
            b.Place(new(500, 0), Screen);
            b.Step(.05, 1, PetMode.Walking, new WalkGoal.Wander(503), Screen, Shape, walkSpeed: 140);
            Assert.Equal(503, b.Feet.X);
            Assert.Equal(3 / (14 * size), b.WalkPhase, 8);
        }
    }

    [Fact]
    public void LandingSpringMatchesAcrossRefreshRates()
    {
        var values = new List<double>();
        foreach (int hz in new[] { 30, 60, 120 })
        {
            var b = new PetBody();
            b.Place(new(450, 0), Screen);
            b.Impulse(-6);
            for (int i = 1; i <= hz; i++)
            {
                b.Step(1d / hz, (double)i / hz, PetMode.Idle, null, Screen, Shape);
                if (i == hz / 10) values.Add(b.Squash);
                Assert.InRange(b.Squash, .72, 1.16);
                Assert.Equal(0, b.Feet.Y);
            }
            Assert.InRange(b.Squash, .999, 1.001);
        }
        Assert.True(values[0] < .95 && values.Max() - values.Min() < 1e-8);
    }

    [Fact]
    public void SwingFollowsDragWithoutMovingGrabPoint()
    {
        var b = new PetBody();
        b.Place(new(520, 100), Screen);
        b.BeginDrag(new(520, 190), 0);
        for (int i = 1; i <= 12; i++)
        {
            double t = i * Frame, x = 520 + t * 650;
            b.DragMoved(new(x, 190), t);
            b.Step(Frame, t, PetMode.Dragging, null, Screen, Shape);
            Assert.Equal(new Vec(x, 100), b.Feet);
        }
        Assert.InRange(b.Swing, .5, 1);
        b.Release(new(650, 190), .2, Screen, Shape, _ => false);
        b.Step(Frame, .2 + Frame, PetMode.Falling, null, Screen, Shape);
        Assert.True(b.Swing > 0);
        b.Place(new(300, 0), Screen);
        Assert.Equal(0, b.Swing);
        Assert.Equal(1, b.Squash);
    }

    [Fact]
    public void PointerLookEasesOutAndIgnoresInvalidSamples()
    {
        var gaze = new PointerLook();
        var near = gaze.Sample(100, 120, Frame, true);
        Assert.True(near.X is > 0 and < 1 && near.Y is > 0 and < 1);
        Assert.Equal(-near.X, new PointerLook().Sample(-100, 120, Frame, true).X);
        var far = gaze.Sample(-500, 500, Frame, true);
        Assert.True(far.X > 0 && far.X < near.X);
        var invalid = gaze.Sample(double.NaN, double.PositiveInfinity, Frame, true);
        Assert.True(double.IsFinite(invalid.X) && double.IsFinite(invalid.Y));
        Assert.Equal(default, gaze.Sample(0, 0, 1, false));
    }

    /// 按某个状态连续跑，直到出现想要的事件（或超时）。返回期间所有事件
    static List<BodyEvent> Simulate(PetBody b, PetMode mode, double seconds, WalkGoal? goal = null, bool wantsReveal = false,
                                    ScreenInfo? screen = null, Box? shape = null, Func<BodyEvent, bool>? until = null)
    {
        var all = new List<BodyEvent>();
        for (int i = 0; i < (int)(seconds / Frame); i++)
        {
            var e = b.Step(Frame, 0, mode, goal, screen ?? Screen, shape ?? Shape, wantsReveal: wantsReveal);
            all.AddRange(e);
            if (until != null && e.Any(until)) break;
        }
        return all;
    }

    /// 从 from 拖到 to，用 duration 秒，然后松手
    static ReleaseOutcome Drag(PetBody b, Vec from, Vec to, double duration, Func<double, bool>? blocked = null, ScreenInfo? screen = null)
    {
        b.BeginDrag(from, 0);
        const int n = 6;
        for (int i = 1; i <= n; i++)
        {
            double k = (double)i / n;
            b.DragMoved(new Vec(from.X + (to.X - from.X) * k, from.Y + (to.Y - from.Y) * k), duration * k);
        }
        return b.Release(to, duration, screen ?? Screen, Shape, blocked ?? (_ => false));
    }

    static bool IsSettled(BodyEvent e) => e is BodyEvent.Landed { Settled: true };

    static PetBody At(double x, double y, ScreenInfo? screen = null)
    {
        var b = new PetBody();
        b.Place(new Vec(x, y), screen ?? Screen);
        return b;
    }

    // MARK: - 掉落

    [Fact]
    public void FallsBouncesThenSettles()
    {
        var b = At(700, 300);
        var landings = Simulate(b, PetMode.Falling, 3, until: IsSettled).OfType<BodyEvent.Landed>().ToList();
        Assert.Equal(2, landings.Count);                   // 从 300 高掉下：弹一次再落稳
        Assert.True(landings[0].Impact > 1100 && !landings[0].Settled);
        Assert.True(landings[^1].Settled);
        Assert.Equal(0, b.Feet.Y);
    }

    [Fact]
    public void StandingInMidAirStartsFalling()
    {
        var b = At(700, 300);
        Assert.Equal([new BodyEvent.LostGround()], b.Step(Frame, 0, PetMode.Idle, null, Screen, Shape));
    }

    // MARK: - 走路

    [Fact]
    public void WalksToTargetAtGivenSpeed()
    {
        var b = At(700, 0);
        double t = 0;
        while (b.Step(Frame, 0, PetMode.Walking, new WalkGoal.Wander(758), Screen, Shape, walkSpeed: 58).Count == 0)
        {
            t += Frame;
            if (t > 5) break;
        }
        Assert.True(Math.Abs(t - 1) < 0.1);               // 58 点 / 58 点每秒 ≈ 1 秒
        Assert.Equal(1, b.Facing);
    }

    [Fact]
    public void WalkingToDockEndsDocked()
    {
        var b = At(700, 0);
        b.PrepareDock(-1);
        var e = Simulate(b, PetMode.Walking, 20, goal: new WalkGoal.Dock(), until: e => e is BodyEvent.Docked);
        Assert.Equal(new BodyEvent.Docked(), e[^1]);
        Assert.True(b.DockSide == -1 && b.Facing == 1);   // 贴在左边，脸朝屏幕里
    }

    [Fact]
    public void ReachesFoodWithinBiteRange()
    {
        var b = At(700, 0);
        List<BodyEvent> got = [];
        for (int i = 0; i < 600; i++)
        {
            got = b.Step(Frame, 0, PetMode.Walking, new WalkGoal.Food(), Screen, Shape, walkSpeed: 95, foodX: 900);
            if (got.Count > 0) break;
        }
        Assert.Equal([new BodyEvent.ReachedFood()], got);
        Assert.True(Math.Abs(900 - b.Feet.X) < 24);
    }

    // MARK: - 躲边

    [Fact]
    public void DockedPetShowsOnlyASliver()
    {
        var b = At(1300, 0);
        b.Dock(1, 0, Screen);
        Simulate(b, PetMode.Docked, 3);
        Assert.True(Math.Abs(ScreenBox.MaxX - (b.Feet.X + Shape.MinX) - 30) < 1);
        Simulate(b, PetMode.Docked, 3, wantsReveal: true);
        Assert.True(Math.Abs(ScreenBox.MaxX - (b.Feet.X + Shape.MinX) - 90) < 1);   // 探头：露出 90
    }

    [Fact]
    public void BiggerPetPeeksOutMoreAndKeepsFurtherFromEdges()
    {
        var b = new PetBody();
        b.SetPetSize(1.5, Screen);
        var big = new Box(-75, 0, 75, 225);
        b.Place(new Vec(1300, 0), Screen);
        b.Dock(1, 0, Screen);
        for (int i = 0; i < 180; i++) b.Step(Frame, 0, PetMode.Docked, null, Screen, big);
        Assert.True(Math.Abs(ScreenBox.MaxX - (b.Feet.X + big.MinX) - 45) < 1);     // 30 × 1.5
        // 甩到高处挂着：离屏幕顶留出 1.5 倍
        b.Dock(1, 2000, Screen);
        Assert.Equal(ScreenBox.MaxY - 300, b.DockY);
        // 平时走路不会贴得太近屏幕边
        b.Place(new Vec(5, 0), Screen);
        for (int i = 0; i < 2; i++) b.Step(Frame, 0, PetMode.Idle, null, Screen, big);
        Assert.Equal(60, b.Feet.X);
    }

    [Fact]
    public void LeavingDockSlidesInsteadOfTeleporting()
    {
        var b = At(1300, 400);
        b.Dock(1, 400, Screen);                            // 挂在半空
        Simulate(b, PetMode.Docked, 3);
        double startX = b.Feet.X;
        Assert.True(startX > ScreenBox.MaxX - 40);
        b.Undock();
        var first = b.Step(Frame, 0, PetMode.Idle, null, Screen, Shape);
        Assert.Empty(first);                               // 还没滑回屏幕里，先不掉
        Assert.True(Math.Abs(startX - b.Feet.X - 4) < 0.01);   // 每帧 240/60 = 4 点
        var e = Simulate(b, PetMode.Idle, 3, until: e => e is BodyEvent.LostGround);
        Assert.Equal(new BodyEvent.LostGround(), e[^1]);   // 滑回来以后才往下掉
        Assert.True(b.Feet.X <= ScreenBox.MaxX - 40);
    }

    // MARK: - 拖拽 / 甩 / 戳

    [Fact]
    public void QuickClickIsPoke()
    {
        var b = At(700, 0);
        Assert.Equal(new ReleaseOutcome.Poke(), Drag(b, new Vec(700, 50), new Vec(702, 51), 0.1));
    }

    [Fact]
    public void ReleasingNearEdgeDocksThere()
    {
        var b = At(1200, 300);
        var r = Drag(b, new Vec(1200, 350), new Vec(1380, 350), 1.0);   // 慢慢拖到边上
        Assert.Equal(new ReleaseOutcome.DockedAtEdge(), r);
        Assert.True(b.DockSide == 1 && b.DockY == 300);
    }

    [Fact]
    public void ReleasingNearBlockedEdgeDoesNotDock()
    {
        var b = At(1200, 300);
        var r = Drag(b, new Vec(1200, 350), new Vec(1380, 350), 1.0, blocked: s => s > 0);
        Assert.IsType<ReleaseOutcome.Thrown>(r);
    }

    [Fact]
    public void FlingTowardEdgeFliesThereAndDocksAtThatHeight()
    {
        var b = At(700, 400);
        var r = Drag(b, new Vec(700, 450), new Vec(900, 450), 0.1);   // 2000 点/秒
        Assert.Equal(new ReleaseOutcome.Flung(), r);
        Assert.Equal(1, b.SnapSide);
        var e = Simulate(b, PetMode.Falling, 2, until: e => e is BodyEvent.Docked);
        Assert.Equal([new BodyEvent.Docked()], e);         // 中途没有落地
        Assert.True(b.DockSide == 1 && b.SnapSide == 0);
        Assert.True(b.DockY > 360 && b.DockY <= 400);      // 几乎在甩出去的高度贴住
    }

    [Fact]
    public void FlingTowardBlockedEdgeIsNormalThrow()
    {
        var b = At(700, 400);
        var r = Drag(b, new Vec(700, 450), new Vec(900, 450), 0.1, blocked: s => s > 0);
        Assert.Equal(new ReleaseOutcome.Thrown(2000), r with { });
        Assert.Equal(0, b.SnapSide);
    }

    [Fact]
    public void MostlyVerticalThrowIsNotFling()
    {
        var b = At(700, 200);
        var r = Drag(b, new Vec(700, 250), new Vec(800, 450), 0.1);   // 1000 横 / 2000 竖
        Assert.IsType<ReleaseOutcome.Thrown>(r);
    }

    [Fact]
    public void ThrowSpeedIsCapped()
    {
        var b = At(700, 200);
        Drag(b, new Vec(700, 250), new Vec(700, 750), 0.1);   // 5000 点/秒往上
        Assert.True(Math.Abs(b.Vel.Length - 2600) < 1);
    }

    // MARK: - Windows 多的：屏幕缩放

    static readonly Box ScreenBox2 = new(0, 0, 2880, 1750);
    static readonly ScreenInfo Screen200 = new(2, "TEST200", ScreenBox2, ScreenBox2, 192, true, 60);

    /// 缩放 200%：所有长度、速度都是 100% 时的两倍（像素），所以掉下、走路、躲边的样子一样
    [Fact]
    public void ScreenScaleDoublesEverythingInPixels()
    {
        var b = At(1400, 600, Screen200);
        var landings = Simulate(b, PetMode.Falling, 3, screen: Screen200, until: IsSettled).OfType<BodyEvent.Landed>().ToList();
        Assert.Equal(2, landings.Count);                   // 和 100% 时从 300 高掉下一样：弹一次再落稳
        Assert.True(landings[0].Impact > 1100);            // 冲击按「点」算，和 Mac 一样

        b = At(1400, 0, Screen200);
        double t = 0;
        while (b.Step(Frame, 0, PetMode.Walking, new WalkGoal.Wander(1516), Screen200, Shape, walkSpeed: 58).Count == 0 && t < 5) t += Frame;
        Assert.True(Math.Abs(t - 1) < 0.1);               // 116 像素 = 58 点，还是 1 秒

        var big = new Box(-100, 0, 100, 300);
        b = At(2600, 0, Screen200);
        b.Dock(1, 0, Screen200);
        for (int i = 0; i < 180; i++) b.Step(Frame, 0, PetMode.Docked, null, Screen200, big);
        Assert.True(Math.Abs(ScreenBox2.MaxX - (b.Feet.X + big.MinX) - 60) < 1);   // 露出 30 点 = 60 像素

        b = At(1400, 0, Screen200);
        Assert.Equal(new ReleaseOutcome.Poke(), Drag(b, new Vec(1400, 100), new Vec(1406, 102), 0.1, screen: Screen200));   // 6 像素 = 3 点：还算点一下
        b = At(1400, 0, Screen200);
        Assert.IsType<ReleaseOutcome.Thrown>(Drag(b, new Vec(1400, 100), new Vec(1400, 400), 0.1, screen: Screen200));      // 3000 像素/秒 = 1500 点/秒：不封顶
        Assert.True(Math.Abs(b.Vel.Length - 3000) < 1);
    }

    /// 走到缩放不一样的屏幕上：大小在半秒里平滑变过去，不会一下子跳
    [Fact]
    public void UnitChangesSmoothlyBetweenScreens()
    {
        var b = At(700, 0);
        Assert.Equal(1, b.Unit);
        double last = b.Unit, maxStep = 0;
        for (int i = 0; i < 60; i++)
        {
            b.Step(Frame, 0, PetMode.Idle, null, Screen200, Shape);
            maxStep = Math.Max(maxStep, b.Unit / last);
            last = b.Unit;
        }
        Assert.Equal(2, b.Unit, 6);
        Assert.InRange(maxStep, 1.0001, 1.05);            // 每帧最多变 5%
        b.SetPetSize(1.5, Screen200);                      // 设置里改大小：马上变
        Assert.Equal(3, b.Unit, 6);
        Assert.Equal(2, b.Px, 6);
    }
}
