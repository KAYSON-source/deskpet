using Tufty.Core;

namespace Tufty.Stage.Tests;

/// W3.2 任务栏当地面：任务栏在下 / 左 / 右 / 上、自动隐藏、全屏。都在假桌面上跑
public class GroundTests
{
    static readonly Box Full = new(0, 0, 1440, 900);
    static ScreenInfo Screen(Box visible, nint id = 1, bool primary = true, Box? frame = null) =>
        new(id, $"S{id}", frame ?? Full, visible, 96, primary, 60);
    static TaskbarInfo Bar(Taskbar.Edge e, bool autoHide = false) => new(e, autoHide);

    // MARK: 纯规则

    [Fact]
    public void BottomTaskbarIsTheFloor()
    {
        var s = Screen(new Box(0, 48, 1440, 900));
        var g = Ground.Adjust([s], Bar(Taskbar.Edge.Bottom), null);
        Assert.Equal(48, g[0].Floor);
        Assert.Equal(s.Visible, g[0].Visible);
    }

    [Theory]
    [InlineData(Taskbar.Edge.Left)]
    [InlineData(Taskbar.Edge.Right)]
    [InlineData(Taskbar.Edge.Top)]
    public void SideOrTopTaskbarLeavesTheScreenBottomAsFloor(Taskbar.Edge e)
    {
        var v = e switch
        {
            Taskbar.Edge.Left => new Box(62, 0, 1440, 900),
            Taskbar.Edge.Right => new Box(0, 0, 1378, 900),
            _ => new Box(0, 0, 1440, 852),
        };
        var g = Ground.Adjust([Screen(v)], Bar(e), null);
        Assert.Equal(0, g[0].Floor);
        Assert.Equal(v, g[0].Visible);                // 系统给的可用区域已经去掉了任务栏，不用再动
    }

    [Theory]
    [InlineData(Taskbar.Edge.Bottom, 0, 2, 1440, 900)]
    [InlineData(Taskbar.Edge.Top, 0, 0, 1440, 898)]
    [InlineData(Taskbar.Edge.Left, 2, 0, 1440, 900)]
    [InlineData(Taskbar.Edge.Right, 0, 0, 1438, 900)]
    public void AutoHideTaskbarEdgeKeepsTwoPixelsFree(Taskbar.Edge e, double x0, double y0, double x1, double y1)
    {
        var g = Ground.Adjust([Screen(Full)], Bar(e, autoHide: true), null);
        Assert.Equal(new Box(x0, y0, x1, y1), g[0].Visible);
    }

    [Fact]
    public void AutoHideDoesNotShrinkTwiceWhenSpaceIsAlreadyReserved()
    {
        var v = new Box(0, 30, 1440, 900);            // 别的工具栏已经在底下占了地方
        Assert.Equal(v, Ground.Adjust([Screen(v)], Bar(Taskbar.Edge.Bottom, true), null)[0].Visible);
    }

    [Fact]
    public void FullscreenScreenUsesTheWholeScreenOthersUntouched()
    {
        var side = Screen(new Box(1440, 40, 3360, 1080), 2, false, new Box(1440, 0, 3360, 1080));
        var g = Ground.Adjust([Screen(new Box(0, 48, 1440, 900)), side], Bar(Taskbar.Edge.Bottom), 1);
        Assert.Equal(Full, g[0].Visible);
        Assert.Equal(side.Visible, g[1].Visible);
    }

    [Fact]
    public void FindsWhichScreenIsFullscreen()
    {
        var side = Screen(new Box(1440, 0, 3360, 1080), 2, false, new Box(1440, 0, 3360, 1080));
        ScreenInfo[] all = [Screen(new Box(0, 48, 1440, 900)), side];
        Assert.Equal((nint)2, Ground.FullscreenOn(new Box(1440, 0, 3360, 1080), all));
        Assert.Equal((nint)1, Ground.FullscreenOn(new Box(-1, -1, 1441, 901), all));
        Assert.Null(Ground.FullscreenOn(new Box(0, 48, 1440, 900), all));      // 盖满可用区域（最大化）不算
        Assert.Null(Ground.FullscreenOn(null, all));
    }

    /// 系统回答的数字（shellapi.h）：只有 2 全屏程序、3 全屏游戏、4 演示 算全屏；5 是平常
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    public void OnlyFullscreenStatesCount(int state, bool fullscreen) =>
        Assert.Equal(fullscreen, Interop.Native.IsFullscreenState(state));

    // MARK: 整个舞台

    static (Stage Stage, FakeDesktop Desk) Make(Box visible, TaskbarInfo? bar)
    {
        var desk = new FakeDesktop(Screen(visible)) { Taskbar = bar };
        var stage = new Stage(new EventBus(), desk) { AutoHide = false };
        return (stage, desk);
    }

    static bool Settled(PetActor a, double floor) => Math.Abs(a.Feet.Y - floor) < 1 && a.Mode != PetMode.Falling;

    [Fact]
    public void PetStandsOnBottomTaskbar()
    {
        var (stage, desk) = Make(new Box(0, 48, 1440, 900), Bar(Taskbar.Edge.Bottom));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => Settled(a, 48));
        Assert.True(Settled(a, 48), $"{a.Feet}");
    }

    [Fact]
    public void LeftTaskbarPetStandsOnScreenBottomAndStaysBesideTheBar()
    {
        var (stage, desk) = Make(new Box(62, 0, 1440, 900), Bar(Taskbar.Edge.Left));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => Settled(a, 0));
        Assert.True(Settled(a, 0), $"{a.Feet}");
        a.Force(PetMode.Walking, 60, -500);           // 往任务栏那边走
        desk.Run(stage, 12, () => a.Mode != PetMode.Walking);
        // 和 Mac 一样：脚离可用区域的边 40 点（头可能探出去一点，程序坞在旁边时 Mac 也是这样）
        Assert.True(a.Feet.X >= 62 + 40 - 0.5, $"脚 {a.Feet} 没走到任务栏上");
        // 躲到边上：躲在任务栏旁边，露 30 点
        a.ToggleHide();
        desk.Run(stage, 15, () => a.Mode == PetMode.Docked);
        desk.Run(stage, 1);
        Assert.Equal(PetMode.Docked, a.Mode);
        Assert.True(a.BodyFrame.MaxX - 62 is >= 25 and <= 35, $"身子 {a.BodyFrame} 脚 {a.Feet}");
        var docked = a.Feet;
        stage.ScreensChanged();
        Assert.Equal(PetMode.Docked, a.Mode);
        Assert.Equal(docked, a.Feet);
    }

    [Fact]
    public void TopTaskbarPetsDropInBelowIt()
    {
        var (stage, desk) = Make(new Box(0, 0, 1440, 852), Bar(Taskbar.Edge.Top));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie, dropIn: true);
        Assert.True(a.BodyFrame.MaxY <= 852, $"{a.BodyFrame} 从任务栏下面掉下来");
        desk.Run(stage, 5, () => Settled(a, 0));
        Assert.True(Settled(a, 0));
    }

    [Fact]
    public void AutoHideBottomTaskbarPetLeavesTheRevealStripFree()
    {
        var (stage, desk) = Make(Full, Bar(Taskbar.Edge.Bottom, autoHide: true));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => Settled(a, 2));
        Assert.True(Settled(a, 2), $"{a.Feet}");
        Assert.True(a.BodyFrame.MinY >= 2, $"身子 {a.BodyFrame} 挡住了最底下那条");
    }

    [Fact]
    public void FullscreenDropsPetsAndFoodToScreenBottomThenBackOntoTheTaskbar()
    {
        var (stage, desk) = Make(new Box(0, 48, 1440, 900), Bar(Taskbar.Edge.Bottom));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => Settled(a, 48));
        a.Force(PetMode.Idle, 60);
        stage.SpawnFood(new Vec(300, 200));
        desk.Run(stage, 2, () => stage.Foods.All(f => f.OnGround));
        Assert.Equal(48, stage.Foods[0].Pos.Y, 0.5);

        desk.Fullscreen = Full;                       // 看视频，全屏
        desk.Run(stage, 3, () => Settled(a, 0) && stage.Foods[0].OnGround && stage.Foods[0].Pos.Y < 1);
        Assert.True(Settled(a, 0), $"桌宠落到屏幕底边 {a.Feet}");
        Assert.True(stage.Foods[0].OnGround && stage.Foods[0].Pos.Y < 1, $"食物也落下来 {stage.Foods[0].Pos}");
        Assert.True(stage.Quiet.Reason == QuietReason.Fullscreen);

        desk.Fullscreen = null;                       // 退出全屏
        desk.Run(stage, 2, () => Settled(a, 48));
        Assert.True(Settled(a, 48), $"回到任务栏上 {a.Feet}");
        desk.Run(stage, 0.1);
        Assert.Equal(48, stage.Foods[0].Pos.Y, 0.5);
        Assert.False(stage.Quiet.IsQuiet);
    }

    [Fact]
    public void TaskbarChangesArePickedUpEvenIfTheUsableAreaStaysTheSame()
    {
        // 自动隐藏的任务栏从下面挪到左边：可用区域都是整块屏幕，系统不会说屏幕变了
        var (stage, desk) = Make(Full, Bar(Taskbar.Edge.Bottom, autoHide: true));
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => Settled(a, 2));
        desk.Taskbar = Bar(Taskbar.Edge.Left, autoHide: true);
        desk.Run(stage, 2, () => Settled(a, 0));
        Assert.True(Settled(a, 0), $"{a.Feet}");
        Assert.Equal(2, stage.Ground[0].Visible.MinX);
    }
}
