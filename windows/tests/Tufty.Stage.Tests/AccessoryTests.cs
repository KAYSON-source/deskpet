using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 装扮（Mac Tests/PetRenderTests/AccessoryTests.swift 照搬）
public class AccessoryTests
{
    /// 合成的头：200×240 的图上一个半径 80 的实心圆（圆心 100,110；最上面 y = 30），眼睛在 y = 110
    const double HeadR = 80;
    static SKImage Head()
    {
        using var s = SKSurface.Create(new SKImageInfo(200, 240, SKColorType.Bgra8888, SKAlphaType.Premul));
        s.Canvas.Clear(SKColors.Transparent);
        using var p = new SKPaint { Color = new SKColor(230, 191, 153), IsAntialias = true };
        s.Canvas.DrawCircle(100, 110, (float)HeadR, p);
        return s.Snapshot();
    }
    static readonly FaceAnchors Level = new(new PointD(70, 110), new PointD(130, 110), new PointD(100, 188), 150);

    static bool Same(Outfit a, Outfit b) => a.Hat == b.Hat && a.Glasses == b.Glasses && a.Neck == b.Neck;

    /// 眼镜正好在两眼中间，宽度跟着眼距；脖子上的在下巴下面
    [Fact]
    public void AccessoryFitFollowsFace()
    {
        using var img = Head();
        var f = AccessoryFit.Fit(img, Level, HatKind.Beanie, 0.8);
        Assert.Equal(Level.EyeCenter.X, f.Glasses!.Value.X);
        Assert.Equal(Level.EyeCenter.Y, f.Glasses!.Value.Y);
        Assert.Equal(60, f.Glasses!.Value.Width, 6);
        Assert.InRange(f.Neck.Y, 188, 194.999);
        Assert.Equal(120, f.Neck.Width, 6);
        Assert.Equal(0, f.Hat.Angle);
    }

    /// 帽檐：在头顶和眼睛之间，宽度等于那一行头的宽度；毛线帽比派对帽戴得低
    [Fact]
    public void HatSitsOnHead()
    {
        using var img = Head();
        var beanie = AccessoryFit.Fit(img, Level, HatKind.Beanie, 1).Hat;
        var party = AccessoryFit.Fit(img, Level, HatKind.Party, 1).Hat;
        Assert.True(beanie.Y > 30 && beanie.Y < 110);
        Assert.True(party.Y > 29 && party.Y < beanie.Y);
        Assert.True(Math.Abs(beanie.X - 100) < 2);
        double dy = 110 - beanie.Y;
        double chord = 2 * Math.Sqrt(HeadR * HeadR - dy * dy);
        Assert.True(Math.Abs(beanie.Width - chord) < 4, $"帽檐 {beanie.Width}，那一行头宽 {chord}");
    }

    /// 没找到眼睛：不戴眼镜，帽子和脖子上的照样找得到地方
    [Fact]
    public void AccessoryFitWithoutFace()
    {
        using var img = Head();
        var f = AccessoryFit.Fit(img, null, HatKind.Cap, 1);
        Assert.Null(f.Glasses);
        Assert.True(Math.Abs(f.Hat.X - 100) < 3);
        Assert.True(f.Hat.Y > 30 && f.Hat.Y < 110);
        Assert.True(f.Neck.Y > 180);
    }

    /// 头歪了：眼镜、帽子、围巾跟着一起歪
    [Fact]
    public void AccessoriesTiltWithHead()
    {
        var tilted = new FaceAnchors(new PointD(70, 100), new PointD(130, 120), new PointD(95, 188), 150);
        using var img = Head();
        var f = AccessoryFit.Fit(img, tilted, HatKind.Crown, 1);
        Assert.True(f.Glasses!.Value.Angle > 0.3);
        Assert.Equal(f.Glasses!.Value.Angle, f.Hat.Angle);
        Assert.Equal(f.Glasses!.Value.Angle, f.Neck.Angle);
    }

    /// 每一款都画得出来，大小跟着要求的宽度走
    [Fact]
    public void AccessoryArtScales()
    {
        foreach (var k in Enum.GetValues<HatKind>())
        {
            using var s = AccessoryArt.Hat(k, 100, 2);
            using var b = AccessoryArt.Hat(k, 200, 2);
            Assert.True(s.Rect.Width > 60 && s.Rect.Width < 160, $"{k} 宽 {s.Rect.Width}");
            Assert.True(Math.Abs(b.Rect.Width / s.Rect.Width - 2) < 0.15, $"{k}");
        }
        foreach (var k in Enum.GetValues<GlassesKind>())
        {
            using var s = AccessoryArt.Glasses(k, 60, 2);
            Assert.True(s.Rect.Width > 90 && s.Rect.Width < 150, $"{k} 宽 {s.Rect.Width}");
        }
        foreach (var k in Enum.GetValues<NeckKind>())
        {
            using var s = AccessoryArt.Neck(k, 100, 2);
            Assert.True(s.Rect.Width > 30 && s.Rect.Width < 140, $"{k} 宽 {s.Rect.Width}");
        }
    }

    static IPetLook Look(PetStyle st, FaceAnchors? anchors, SKImage img)
    {
        var face = new FaceFrames(Enumerable.Repeat(img, 9).ToList(), anchors);
        return PetLooks.Make(st, img, PetDefaults.Shirt, PetDefaults.Skin, img, face, face);
    }

    static void DrawOnce(IPetLook look)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 400, SKColorType.Bgra8888, SKAlphaType.Premul));
        look.Draw(surface.Canvas, new SKPoint(200, 380), 1, new RigState { Mode = PetMode.Idle, T = 0.45, Facing = 1, Squash = 1, Reveal = 1 });
    }

    /// 每种造型都戴得上；找不到眼睛的只是不戴眼镜；摘掉就都不画
    [Fact]
    public void EveryStyleWearsOutfit()
    {
        var o = new Outfit(HatKind.Beanie, GlassesKind.Heart, NeckKind.Bowtie);
        using var img = Head();
        foreach (var st in new[] { PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper })
        {
            using var look = Look(st, Level, img);
            look.Outfit = o;
            DrawOnce(look);
            Assert.True(Same(look.OutfitShown, o), $"{st.RawValue}: {look.OutfitShown.Summary}");
            look.Outfit = new Outfit();
            DrawOnce(look);
            Assert.True(look.OutfitShown.IsEmpty, st.RawValue);
            using var blind = Look(st, null, img);
            blind.Outfit = o;
            DrawOnce(blind);
            Assert.True(Same(blind.OutfitShown, new Outfit(HatKind.Beanie, null, NeckKind.Bowtie)), $"{st.RawValue}: {blind.OutfitShown.Summary}");
        }
    }

    /// 全身照也戴着（派对帽从头顶冒出来，图变高）
    [Fact]
    public void PortraitWearsOutfit()
    {
        using var img = Head();
        using var look = Look(PetStyle.Paper, Level, img);
        using var bare = Portrait.Render(look, 1)!;
        look.Outfit = new Outfit(HatKind.Party);
        using var dressed = Portrait.Render(look, 1)!;
        Assert.True(dressed.Height > bare.Height, $"{bare.Height} → {dressed.Height}");
    }
}
