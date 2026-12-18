using Tufty.Core;

namespace Tufty.Stage.Tests;

public class PointerFailureTests
{
    readonly ScreenInfo main = new(1, "main", new(0,0,1920,1080), new(0,0,1920,1080),96,true,60);
    readonly ScreenInfo left = new(2, "left", new(-1920,0,0,1080), new(-1920,0,0,1080),144,false,60);

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void FailureDiscardsEvenPlausibleNativeOutput(int dpi)
    {
        var lower = main with { Frame = new(0,-1080,1920,0), Visible = new(0,-1040,1920,0) };
        var upper = main with { Handle = 3, Dpi = dpi, Primary = false };
        ScreenInfo[] screens = [left,lower,upper];
        var missing = Win32Desktop.DecodeCursor(0, new(900,600));
        Assert.Null(missing);
        Assert.Null(Win32Desktop.DecodeCursor(0, new(0,0)));
        var origin = Win32Desktop.DecodeCursor(1, new(0,0));
        Assert.Equal(new Vec(0,0), origin);
        Assert.Equal(new Vec(90,-220), RecallTarget.Resolve(screens,0,3,origin,true));
        Assert.Equal(new Vec(960,1080-220*upper.Scale), RecallTarget.Resolve(screens,0,3,missing,true,.7));
        Assert.Equal(new Vec(-960,750), RecallTarget.Resolve(screens,2,3,missing,false,.7));
        Assert.Equal(new Vec(960,-220), RecallTarget.Resolve(screens,0,99,missing,true,.7));
        Assert.Equal(new Vec(960,860), RecallTarget.Resolve([main],0,1,new(3000,2000),true,.7));
        Assert.Equal(new Vec(960,860), RecallTarget.Resolve([main],0,1,new(double.NaN,0),true,.7));
        Assert.Null(RecallTarget.Resolve([],0,3,missing,true));
        Assert.Null(RecallTarget.Resolve([main with { Visible = default }],0,3,missing,true));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void FailedPointerLandsOnSourceOrPrimary(int dpi)
    {
        var target = left with { Dpi = dpi, Visible = new(-1860,40,0,1080) };
        foreach (double size in new[] { .7, 1, 1.5 })
        foreach (bool disconnected in new[] { false, true })
        {
            var desk = new FakeDesktop(target, main);
            using var stage = new Stage(new EventBus(), desk) { PetScale = size };
            var actor = stage.Add(null, "A", null, PetStyle.Hoodie);
            var screen = disconnected ? main : target;
            var point = RecallTarget.Resolve(desk.Screens, 0, disconnected ? 99 : 2, null, true, size)!.Value;
            Assert.Equal(screen.Visible.MidX, point.X);
            Assert.Equal(screen.Visible.MaxY - Math.Min(screen.Visible.Height / 2, 220 * screen.Scale * Math.Max(1, size)), point.Y);
            actor.Recall(point);
            desk.Run(stage, 4, () => Math.Abs(actor.Feet.Y - screen.Floor) <= 1);
            Assert.InRange(Math.Abs(actor.Feet.Y - screen.Floor), 0, 1);
            Assert.Equal(screen.Handle, Screens.At(desk.Screens, actor.Feet).Handle);
        }
    }

    [Fact]
    public void FailedReadsAndHeldButtonsDoNotReplay()
    {
        var p = new SystemPointer();
        Vec at = new(800,500);
        Assert.Equal(PointerClick.Single, Assert.Single(p.Sample(0,at,1,0).Clicks));
        for (int i=0; i<25; i++)
        {
            var input = p.Sample(.01+i*.001,null,-1,-1);
            Assert.False(input.Valid);
            Assert.Empty(input.Clicks);
        }
        foreach (short bits in new short[] { -1, short.MinValue, 1 })
        {
            var input = p.Sample(.05,at,bits,bits);
            Assert.True(input.Valid);
            Assert.False(input.ButtonDown);
            Assert.Empty(input.Clicks);
        }
        Assert.Equal(PointerClick.Single, Assert.Single(p.Sample(.08,at,1,0).Clicks));
    }

    sealed class Route : IPointerSource
    {
        public PointerInput Input = new(new Vec(600,500));
        public PointerInput Read(double now) => Input;
        public void Stop() { }
    }

    [Fact]
    public void FollowerKeepsPositionAcrossFailureAndHiddenRecovery()
    {
        var desk = new FakeDesktop(main,left);
        var ptr = new Route();
        using var stage = new Stage(new EventBus(),desk) { TagalongPointer = () => ptr };
        var actor = stage.Add(null,"A",null,PetStyle.Hoodie);
        stage.SetFollower(actor);
        desk.Run(stage,2);
        var tag = stage.Tagalong!;
        var at = tag.Feet;
        ptr.Input = PointerInput.Missing;
        desk.Run(stage,.7);
        Assert.Equal(at,tag.Feet);
        stage.SetConcealed(true);
        ptr.Input = new PointerInput(new Vec(600,500), PointerClick.Double);
        desk.Run(stage,.2);
        Assert.False(tag.Shown);
        stage.SetConcealed(false);
        desk.Run(stage,1.0/60);
        Assert.Null(tag.Motion.Action);
        ptr.Input = new PointerInput(new Vec(-650,600));
        desk.Run(stage,2);
        Assert.True(left.Visible.Contains(tag.Feet));
        Assert.Equal(left.Scale,tag.Motion.Unit);
    }

    [Fact]
    public void MissingSourcePrefersAvailablePrimary()
    {
        Assert.Equal(new Vec(960,860), RecallTarget.Resolve([left,main],0,9,new(3000,2000),true,.7));
    }

    [Fact]
    public void ExplicitScreenSurvivesPointerFlag()
    {
        Assert.Equal(new Vec(-960,750), RecallTarget.Resolve([main,left],2,1,new(800,800),true,.7));
    }

    [Fact]
    public void FollowerIgnoresGapAndDoesNotReplayClicks()
    {
        var desk = new FakeDesktop(main);
        var ptr = new ScriptedPointer();
        using var stage = new Stage(new EventBus(),desk) { TagalongPointer = () => ptr };
        var actor = stage.Add(null,"A",null,PetStyle.Hoodie);
        stage.SetFollower(actor);
        desk.Run(stage,2);
        var follower = stage.Tagalong!;
        var at = follower.Feet;
        ptr.At = new(3000,2000);
        ptr.Clicks.Add(PointerClick.Single);
        desk.Run(stage,.25);
        Assert.Equal(at,follower.Feet);
        Assert.Null(follower.Motion.Action);
        ptr.At = new(700,500);
        ptr.Clicks.Add(PointerClick.Right);
        desk.Run(stage,.1);
        Assert.Null(follower.Motion.Action);
    }
}
