namespace Tufty.Stage.Tests;

public class RecallTests
{
    readonly ScreenInfo main = new(1, "main", new(0,-1080,1920,0), new(0,-1040,1920,0),96,true,60);
    readonly ScreenInfo left = new(2, "left", new(-2000,-1080,0,0), new(-1940,-1080,0,0),192,false,60);
    readonly ScreenInfo top = new(3, "top", new(0,0,1920,1080), new(0,0,1920,1020),144,false,60);

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void PointerRespectsWindowsPixelBoundaries(int dpi)
    {
        var upper = top with { Dpi = dpi, Visible = top.Frame };
        var lower = main with { Visible = main.Frame };
        foreach (var y in new[] { -1080, -1079, -1, 0, 1, 1079 })
        {
            var cursor = Box.FromScreen(new Interop.POINT(400, y));
            foreach (ScreenInfo[] screens in new ScreenInfo[][] { [lower, upper], [upper, lower] })
            {
                var feet = RecallTarget.Resolve(screens, 0, 1, cursor, true)!.Value;
                Assert.Equal(y < 0, feet.Y > 0);
            }
        }
        foreach (int x in new[] { -2000, -1, 0, 1919 })
        {
            var feet = RecallTarget.Resolve([left, main], 0, 1, new(x, -1060), true)!.Value;
            Assert.Equal(x < 0, feet.X < 0);
            Assert.True((x < 0 ? left : main).Visible.Contains(feet));
        }
    }

    [Fact]
    public void PriorityAndDisconnect()
    {
        ScreenInfo[] screens = [main,left,top];
        Vec cursor = new(-100,-50);
        Assert.Equal(new Vec(960,690), RecallTarget.Resolve(screens,3,1,cursor,false));
        Assert.Equal(new Vec(960,-220), RecallTarget.Resolve(screens,4,1,cursor,false));
        Assert.Equal(new Vec(-970,-440), RecallTarget.Resolve(screens,0,4,cursor,false));
        Assert.Equal(new Vec(960,-220), RecallTarget.Resolve(screens,0,4,new(0,3000),false));
        Assert.Null(RecallTarget.Resolve([],0,0,cursor,true));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void PointerUsesPhysicalWorkArea(int dpi)
    {
        var s = left with { Dpi = dpi };
        var p = RecallTarget.Resolve([main,s],0,1,new(-1999,-1079),true)!.Value;
        Assert.True(s.Visible.Contains(p));
        Assert.Equal(s.Visible.MinX + 90*s.Scale, p.X);
        Assert.Equal(new Vec(-1000 + 90*s.Scale,-600 - 20*s.Scale), RecallTarget.Resolve([main,s],0,1,new(-1000,-600),true));
    }
}
