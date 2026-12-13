using Tufty.Core;
using Tufty.Stage;
using Xunit;

namespace Tufty.Stage.Tests;

/// 照着 Mac 版 Tests/PetStageTests/PlatformTests.swift 翻的：坐标一样（y 朝上，屏幕 1440×875，缩放 100%）
public class PlatformTests
{
    const double Frame = 1.0 / 60;
    static readonly Box ScreenBox = new(0, 0, 1440, 875);
    static readonly ScreenInfo Screen = new(1, "TEST", ScreenBox, ScreenBox, 96, true, 60);

    static PlatformFinder.Win W(nint id, double x, double y, double w, double h) => new(id, new Box(x, y, x + w, y + h));
    static List<Platform> Find(params PlatformFinder.Win[] w) => PlatformFinder.Find(w, [ScreenBox], 200);

    // MARK: 找窗口顶边

    [Fact]
    public void WindowTopIsAPlatform() =>
        Assert.Equal([new Platform(1, 500, 100, 700, 100)], Find(W(1, 100, 200, 600, 300)));

    [Fact]
    public void FrontWindowCutsTheTopEdge()
    {
        // 前面的窗口挡住了后面窗口顶边的中间一段 → 剩左右两段
        var p = Find(W(1, 300, 300, 200, 400), W(2, 100, 200, 600, 300)).Where(p => p.Window == 2);
        Assert.Equal([(100.0, 300.0), (500.0, 700.0)], p.Select(p => (p.MinX, p.MaxX)));
    }

    [Fact]
    public void FrontWindowBelowTheEdgeDoesNotCutIt() =>
        Assert.Single(Find(W(1, 300, 100, 200, 200), W(2, 100, 200, 600, 300)), p => p.Window == 2);

    [Fact]
    public void TinyOrTooHighWindowsAreSkipped() =>
        Assert.Empty(Find(
            W(1, 100, 200, 80, 300),      // 太窄
            W(2, 100, 200, 600, 600),     // 顶在 800，头会顶到屏幕顶
            W(3, 100, -500, 600, 505)));  // 顶在 5，几乎就是地面

    [Fact]
    public void LeftoverSliversAreSkipped() =>
        Assert.DoesNotContain(Find(W(1, 140, 300, 600, 400), W(2, 100, 200, 600, 300)), p => p.Window == 2);

    [Fact]
    public void EdgeIsClippedToTheScreen()
    {
        var p = Find(W(1, -200, 200, 600, 300)).First();
        Assert.Equal((0.0, 400.0), (p.MinX, p.MaxX));
    }

    [Fact]
    public void PlatformsScaleWithTheScreen()
    {
        // 缩放 200% 时，宽 150 像素的窗口（= 75 点）太窄，站不了
        Assert.Empty(PlatformFinder.Find([W(1, 100, 200, 150, 300)], [ScreenBox], 200, unit: 2));
        Assert.Single(PlatformFinder.Find([W(1, 100, 200, 150, 300)], [ScreenBox], 200, unit: 1));
    }

    // MARK: 站在窗口上（照 Mac 的 PetBody；W0 小样的 Walker 换成了真正的 PetBody）

    static readonly Box Shape = new(-50, 0, 50, 150);

    static List<BodyEvent> Step(PetBody b, PetMode mode, IReadOnlyList<Platform> platforms, WalkGoal? goal = null, double seconds = Frame,
                                Func<BodyEvent, bool>? until = null, Func<nint, Box?>? frameOf = null)
    {
        var all = new List<BodyEvent>();
        for (int i = 0; i < Math.Max(1, (int)Math.Round(seconds / Frame)); i++)
        {
            var e = b.Step(Frame, 0, mode, goal, Screen, Shape, platforms: platforms, frameOf: frameOf);
            all.AddRange(e);
            if (until != null && e.Any(until)) break;
        }
        return all;
    }

    static bool Settled(BodyEvent e) => e is BodyEvent.Landed { Settled: true };

    static readonly Platform Desk = new(7, 400, 300, 800, 300);

    /// 从上面掉下来，掉在窗口顶边上
    static PetBody PerchedBody(double x = 500)
    {
        var b = new PetBody();
        b.Place(new Vec(x, 600), Screen);
        Step(b, PetMode.Falling, [Desk], seconds: 3, until: Settled);
        return b;
    }

    [Fact]
    public void FallingPetLandsOnWindowTop()
    {
        var b = PerchedBody();
        Assert.Equal(400, b.Feet.Y);
        Assert.Equal((nint)7, b.StandingOn);
        Assert.Equal(Desk, b.Perch);
    }

    [Fact]
    public void MissingTheWindowFallsToTheFloor()
    {
        var b = new PetBody();
        b.Place(new Vec(1000, 600), Screen);
        Step(b, PetMode.Falling, [Desk], seconds: 3, until: Settled);
        Assert.Equal(0, b.Feet.Y);
        Assert.Null(b.StandingOn);
    }

    [Fact]
    public void JumpingUpThroughTheEdgeDoesNotLandOnTheWayUp()
    {
        var b = new PetBody();
        b.Place(new Vec(500, 0), Screen);
        b.Hop(1500);   // 从窗口前面往上蹦，穿过顶边：上去的时候不算落地，下来时才落在上面
        var e = Step(b, PetMode.Falling, [Desk], seconds: 3, until: Settled);
        Assert.Equal((nint)7, b.StandingOn);
        Assert.Equal(400, b.Feet.Y);
        Assert.Single(e, Settled);
    }

    [Fact]
    public void RidesAlongWhenTheWindowMoves()
    {
        var b = PerchedBody();
        var moved = Desk with { WindowX = Desk.WindowX + 120, MinX = Desk.MinX + 120, MaxX = Desk.MaxX + 120, Y = Desk.Y + 50 };
        Assert.Empty(Step(b, PetMode.Idle, [moved]));
        Assert.Equal(new Vec(620, 450), b.Feet);
        moved = moved with { Y = moved.Y - 150 };    // 窗口往下挪：跟着下去，不会掉
        Assert.Empty(Step(b, PetMode.Idle, [moved]));
        Assert.Equal(300, b.Feet.Y);
    }

    /// Windows 多的：每帧读到的窗口外框比窗口顶边列表新，跟着外框走；外框读不到（窗口关了）就掉
    [Fact]
    public void RidesAlongUsingTheLiveFrame()
    {
        var b = PerchedBody();
        Assert.Empty(Step(b, PetMode.Idle, [Desk], frameOf: _ => new Box(300 + 50, 100, 800 + 50, 400 + 30)));
        Assert.Equal(new Vec(550, 430), b.Feet);
        Assert.Contains(new BodyEvent.LostGround(), Step(b, PetMode.Idle, [Desk], frameOf: _ => null));
    }

    [Fact]
    public void WalkingOffTheEdgeFalls()
    {
        var b = PerchedBody(760);
        var e = Step(b, PetMode.Walking, [Desk], goal: new WalkGoal.Wander(1000), seconds: 3, until: e => e is BodyEvent.LostGround);
        Assert.Contains(new BodyEvent.LostGround(), e);
        Assert.Null(b.StandingOn);
        Assert.True(b.Feet.X > 800);
        Assert.True(b.Vel.X > 0);            // 带着走路的速度往前掉
        double edgeX = b.Feet.X;
        Step(b, PetMode.Falling, [Desk], seconds: 3, until: Settled);
        Assert.Equal(0, b.Feet.Y);
        Assert.True(b.Feet.X > edgeX + 5);
    }

    [Fact]
    public void WindowClosedFalls()
    {
        var b = PerchedBody();
        Assert.Contains(new BodyEvent.LostGround(), Step(b, PetMode.Sitting, []));
        Assert.Null(b.Perch);
    }

    [Fact]
    public void CoveredByAnotherWindowFalls()
    {
        var b = PerchedBody(500);
        // 别的窗口挡住了它脚下那段：剩下两段都不在脚下
        var left = new Platform(7, 400, 300, 420, 300);
        var right = new Platform(7, 400, 640, 800, 300);
        Assert.Contains(new BodyEvent.LostGround(), Step(b, PetMode.Idle, [left, right]));
    }

    [Fact]
    public void DraggingOffTheWindowForgetsIt()
    {
        var b = PerchedBody();
        b.BeginDrag(new Vec(500, 450), 0);
        Assert.Null(b.StandingOn);
    }

    [Fact]
    public void JumpTargetIsANearbyHigherEdge()
    {
        var b = new PetBody();
        b.Place(new Vec(500, 0), Screen);
        var low = new Platform(1, 300, 300, 800, 300);
        var tooHigh = new Platform(2, 600, 300, 800, 300);
        var far = new Platform(3, 300, 1200, 1400, 1200);
        Assert.Null(b.JumpTarget([tooHigh, far], Screen));
        var t = b.JumpTarget([tooHigh, far, low], Screen);
        Assert.NotNull(t);
        Assert.Equal(300, t.Value.Y);
        Assert.InRange(t.Value.X, 350, 750);
    }

    [Fact]
    public void JumpLandsOnTheTarget()
    {
        var b = new PetBody();
        b.Place(new Vec(400, 0), Screen);
        var p = new Platform(1, 320, 500, 900, 500);
        var t = b.JumpTarget([p], Screen)!.Value;
        b.Jump(t);
        Step(b, PetMode.Falling, [p], seconds: 3, until: Settled);
        Assert.Equal((nint)1, b.StandingOn);
        Assert.True(Math.Abs(b.Feet.X - t.X) < 60);
    }

    [Fact]
    public void NoJumpWhileAlreadyOnAWindow()
    {
        var b = PerchedBody();
        var higher = new Platform(9, 600, 300, 800, 300);
        Assert.Null(b.JumpTarget([Desk, higher], Screen));
    }

    [Fact]
    public void RollingMovesLikeWalking()
    {
        var b = new PetBody();
        b.Place(new Vec(500, 0), Screen);
        var e = Step(b, PetMode.Rolling, [], goal: new WalkGoal.Wander(700), seconds: 6, until: e => e is BodyEvent.Arrived);
        Assert.Contains(new BodyEvent.Arrived(), e);
        Assert.True(Math.Abs(b.Feet.X - 700) < 2 && b.WalkPhase > 0);
    }
}
