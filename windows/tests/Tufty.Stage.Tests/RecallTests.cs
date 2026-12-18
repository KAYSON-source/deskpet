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
    public void PointerAndNormalHaveDifferentTopMargins()
    {
        var s = main with { Frame = new(0,0,1920,1080), Visible = new(0,0,1920,1080) };
        Vec point = new(900,1070);
        Assert.Equal(new Vec(963,926), RecallTarget.Resolve([s],0,1,point,true,.7));
        Assert.Equal(new Vec(960,860), RecallTarget.Resolve([s],1,0,point,false,.7));
        Assert.Equal(new Vec(960,860), RecallTarget.Resolve([s],0,1,new(3000,2000),true,.7));
        var tiny = s with { Visible = new(30,10,50,40) };
        Assert.Equal(new Vec(40,25), RecallTarget.Resolve([tiny],0,1,point,true,1.5));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void RecallAtTopFitsAndLandsOnTarget(int dpi)
    {
        var target = left with { Dpi = dpi };
        foreach (double scale in new[] { .7, 1, 1.5 })
        foreach (bool hat in new[] { false, true })
        {
            var desk = new FakeDesktop(main, target);
            var stage = new Stage(new Tufty.Core.EventBus(), desk) { PetScale = scale };
            var a = stage.Add(null, "A", null, Tufty.Core.PetStyle.Hoodie);
            if (hat) a.SetOutfit(new Tufty.Core.Outfit(Tufty.Core.HatKind.Party));
            var p = RecallTarget.Resolve(desk.Screens,0,1,new(-1000,-1),true,scale)!.Value;
            Assert.Equal(-1000 + 90 * target.Scale * scale, p.X, 6);
            Assert.Equal(-Math.Min(540, 220 * target.Scale * scale), p.Y, 6);
            a.Recall(p);
            a.Hush(); // 只量角色和装扮的像素，不把上方的召回气泡当成身体。
            desk.Run(stage, 1.0 / 60);
            Assert.True(a.BodyFrame.MaxY <= target.Visible.MaxY, $"{dpi} {scale}: {a.BodyFrame}");
            using var image = desk.Created.Single(w => w.Handle == a.WindowHandle).Snapshot()!;
            using var pixels = SkiaSharp.SKBitmap.FromImage(image);
            int outside = Math.Clamp((int)a.WindowFrame.MaxY, 0, pixels.Height);
            for (int y = 0; y < outside; y++)
                for (int x = 0; x < pixels.Width; x++)
                    if (pixels.GetPixel(x,y).Alpha > 8) Assert.Fail($"hat clipped: {dpi} {scale} {x},{y}");
            desk.Run(stage, 4, () => Math.Abs(a.Feet.Y - target.Floor) <= 1);
            Assert.InRange(Math.Abs(a.Feet.Y - target.Floor), 0, 1);
            Assert.Equal(target.Handle, Screens.At(desk.Screens,a.Feet).Handle);
        }
    }

    [Theory]
    [InlineData(96, .7)]
    [InlineData(144, 1)]
    [InlineData(192, 1.5)]
    public void RecallAllowsRoomForPaperPartyHat(int dpi, double scale)
    {
        var target = left with { Dpi = dpi };
        var desk = new FakeDesktop(main, target);
        using var stage = new Stage(new Tufty.Core.EventBus(), desk) { PetScale = scale };
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(140, 200));
        surface.Canvas.Clear(SkiaSharp.SKColors.Transparent);
        using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Teal };
        surface.Canvas.DrawRect(40, 5, 60, 75, paint);
        surface.Canvas.DrawRect(10, 80, 120, 115, paint);
        using var image = surface.Snapshot();
        var a = stage.Add(Guid.NewGuid(), "A", image, Tufty.Core.PetStyle.Paper, body: image);
        a.SetOutfit(new Tufty.Core.Outfit(Tufty.Core.HatKind.Party));
        a.Recall(RecallTarget.Resolve(desk.Screens, 0, 1, new(-1000, -1), true, scale)!.Value);
        a.Hush();
        desk.Run(stage, 1.0 / 60);
        using var frame = desk.Created.Single(w => w.Handle == a.WindowHandle).Snapshot()!;
        using var pixels = SkiaSharp.SKBitmap.FromImage(frame);
        int outside = Math.Clamp((int)a.WindowFrame.MaxY, 0, pixels.Height);
        var span = pixels.GetPixelSpan();
        for (int i = 3; i < outside * pixels.RowBytes; i += 4)
            if (span[i] > 8) Assert.Fail($"party hat clipped at {dpi} dpi, scale {scale}");
        desk.Run(stage, 4, () => Math.Abs(a.Feet.Y - target.Floor) <= 1);
        Assert.InRange(Math.Abs(a.Feet.Y - target.Floor), 0, 1);
        Assert.Equal(target.Handle, Screens.At(desk.Screens, a.Feet).Handle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpperFloorHoldsAfterLandingInEitherScreenOrder(bool upperFirst)
    {
        var upper = top with { Visible = top.Frame };
        var desk = upperFirst ? new FakeDesktop(upper, main) : new FakeDesktop(main, upper);
        using var stage = new Stage(new Tufty.Core.EventBus(), desk);
        var actor = stage.Add(null, "A", null, Tufty.Core.PetStyle.Hoodie);
        var p = RecallTarget.Resolve(desk.Screens, 0, main.Handle, new(450, 1080), true)!.Value;
        actor.Recall(p);
        actor.Hush();
        desk.Run(stage, 4, () => Math.Abs(actor.Feet.Y - upper.Floor) <= 1);
        Assert.InRange(Math.Abs(actor.Feet.Y - upper.Floor), 0, 1);
        desk.Run(stage, 1);
        Assert.InRange(Math.Abs(actor.Feet.Y - upper.Floor), 0, 1);
        Assert.Equal(upper.Handle, Screens.AtFeet(desk.Screens, actor.Feet).Handle);
        Assert.Equal(upper.Handle, Screens.AtFeet(desk.Screens, new(450, .25)).Handle);
        Assert.Equal(main.Handle, Screens.AtFeet(desk.Screens, new(450, -.25)).Handle);
        // 同一条接缝上的指针仍属于下屏。
        Assert.True(RecallTarget.Resolve(desk.Screens, 0, upper.Handle, new(450, 0), true)!.Value.Y < 0);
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
