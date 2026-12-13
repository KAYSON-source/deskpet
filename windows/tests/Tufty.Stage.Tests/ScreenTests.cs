using Tufty.Stage;
using Tufty.Stage.Prototype;
using Xunit;

namespace Tufty.Stage.Tests;

/// 多块屏幕：找屏幕、找旁边的屏幕、走过去（掉下去 / 跳上去 / 太高停住）、大小平滑地变
public class ScreenTests
{
    const double Dt = 1.0 / 60;

    static ScreenInfo S(nint id, Box frame, double floor, int dpi, bool primary = false) =>
        new(id, $"S{id}", frame, frame with { MinY = floor }, dpi, primary, 60);

    // 左边一块 100%（任务栏高 40），右边一块 150%，地面低一点
    static readonly ScreenInfo Left = S(1, new Box(0, 0, 1000, 800), 40, 96, primary: true);
    static readonly ScreenInfo RightLower = S(2, new Box(1000, 0, 2000, 800), 0, 144);
    static readonly ScreenInfo RightHigher = S(3, new Box(1000, 260, 2000, 1100), 300, 144);
    static readonly ScreenInfo RightTooHigh = S(4, new Box(1000, 700, 2000, 1700), 700, 96);

    static World World(params ScreenInfo[] s) => new() { Screens = s, CrossScreens = true };

    [Fact]
    public void AtFindsTheScreenUnderThePoint()
    {
        ScreenInfo[] all = [Left, RightLower];
        Assert.Equal(Left, Screens.At(all, new Vec(500, 400)));
        Assert.Equal(RightLower, Screens.At(all, new Vec(1500, 400)));
        Assert.Equal(RightLower, Screens.At(all, new Vec(2600, 400)));   // 哪块都不在：取最近的
    }

    [Fact]
    public void NeighborIsTheTouchingScreen()
    {
        ScreenInfo[] all = [Left, RightLower];
        Assert.Equal(RightLower, Screens.Neighbor(all, Left, 1, 40));
        Assert.Null(Screens.Neighbor(all, Left, -1, 40));
        Assert.Equal(Left, Screens.Neighbor(all, RightLower, -1, 0));
        // 旁边那块的地面比脚高很多：还是算挨着（由身体决定跳不跳得上去）
        Assert.Equal(RightTooHigh, Screens.Neighbor([Left, RightTooHigh], Left, 1, 40));
    }

    /// 一直往 tx 走：掉下去 / 跳起来就换成「在空中」，落地了接着走
    static (List<BodyEvent> events, List<double> units, List<Vec> feet) WalkTo(Walker b, World w, double tx, double seconds = 40)
    {
        var mode = Mode.Walking;
        var events = new List<BodyEvent>();
        var units = new List<double> { b.Unit };
        var feet = new List<Vec> { b.Feet };
        for (double t = 0; t < seconds; t += Dt)
        {
            var e = b.Step(Dt, t, mode, tx, w);
            events.AddRange(e);
            units.Add(b.Unit); feet.Add(b.Feet);
            if (e.Contains(BodyEvent.Jumped) || e.Contains(BodyEvent.LostGround)) mode = Mode.Falling;
            else if (e.Contains(BodyEvent.Landed)) mode = Mode.Walking;
            else if (e.Contains(BodyEvent.Arrived) && mode == Mode.Walking) break;
        }
        return (events, units, feet);
    }

    static double MaxStepChange(List<double> u) => u.Zip(u.Skip(1), (a, b) => Math.Abs(b / a - 1)).Max();
    static double MaxMove(List<Vec> f) => f.Zip(f.Skip(1), (a, b) => (b - a).Length).Max();

    [Fact]
    public void WalksOntoALowerScreenWithADifferentScale()
    {
        var w = World(Left, RightLower);
        var b = new Walker();
        b.Place(new Vec(800, 40), w);
        var (events, units, feet) = WalkTo(b, w, 1500);
        Assert.Equal(RightLower, b.Screen);
        Assert.Equal(0, b.Feet.Y);
        Assert.True(Math.Abs(b.Feet.X - 1500) < 2);
        Assert.Equal(1.5, b.Unit);
        Assert.Contains(BodyEvent.ScreenChanged, events);
        Assert.True(MaxStepChange(units) <= 0.08, $"每帧大小最多变 {MaxStepChange(units):P1}");
        Assert.True(MaxMove(feet) < 40, $"一帧最多挪了 {MaxMove(feet):0.0} 像素");

        // 再走回来：地面高 40，跳上去
        (events, units, feet) = WalkTo(b, w, 500);
        Assert.Equal(Left, b.Screen);
        Assert.Equal(40, b.Feet.Y);
        Assert.Equal(1.0, b.Unit);
        Assert.Contains(BodyEvent.Jumped, events);
        Assert.True(MaxStepChange(units) <= 0.08);
        Assert.True(MaxMove(feet) < 40);
    }

    [Fact]
    public void JumpsUpToAHigherScreen()
    {
        var w = World(Left, RightHigher);
        var b = new Walker();
        b.Place(new Vec(800, 40), w);
        var (events, _, _) = WalkTo(b, w, 1500);
        Assert.Contains(BodyEvent.Jumped, events);
        Assert.Equal(RightHigher, b.Screen);
        Assert.Equal(300, b.Feet.Y);
        Assert.True(Math.Abs(b.Feet.X - 1500) < 2);
    }

    [Fact]
    public void StopsAtTheEdgeWhenTheNextScreenIsTooHigh()
    {
        var w = World(Left, RightTooHigh);
        var b = new Walker();
        b.Place(new Vec(800, 40), w);
        var (events, _, _) = WalkTo(b, w, 1500);
        Assert.DoesNotContain(BodyEvent.Jumped, events);
        Assert.Equal(Left, b.Screen);
        Assert.InRange(b.Feet.X, 958, 960);        // 停在离边 40 点的地方（差 2 像素以内算到），和没有旁边屏幕时一样
        Assert.Equal(40, b.Feet.Y);
    }

    [Fact]
    public void WithoutCrossingStopsAtTheEdge()
    {
        var w = World(Left, RightLower);
        w.CrossScreens = false;
        var b = new Walker();
        b.Place(new Vec(800, 40), w);
        WalkTo(b, w, 1500, seconds: 10);
        Assert.Equal(Left, b.Screen);
        Assert.True(b.Feet.X <= 960);
    }

    [Theory]
    [InlineData(1.0, 3.0)]
    [InlineData(3.0, 1.0)]
    [InlineData(1.0, 1.5)]
    public void SizeChangesSmoothlyAndArrives(double from, double to)
    {
        var w = World(Left);
        var b = new Walker { PetSize = from };
        b.Place(new Vec(500, 40), w);
        Assert.Equal(from, b.Unit);
        b.PetSize = to;
        var units = new List<double> { b.Unit };
        for (int i = 0; i < 60; i++) { b.Step(Dt, i * Dt, Mode.Idle, null, w); units.Add(b.Unit); }
        Assert.Equal(to, b.Unit);
        Assert.True(MaxStepChange(units) <= 0.08, $"每帧大小最多变 {MaxStepChange(units):P1}");
        Assert.Equal(40, b.Feet.Y);                // 脚底不动
        Assert.Equal(500, b.Feet.X);
    }
}
