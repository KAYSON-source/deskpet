using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 道具（Mac PropArt / PropLayers / propSpot）
public class PropsTests
{
    static readonly Prop[] All = [new Prop.Fan(), new Prop.Sign("10:30\n周会"), new Prop.File("报告.pdf", @"C:\nope\报告.pdf"), new Prop.Keyboard(), new Prop.Book()];

    static Prop? DrawWith(IPetLook look, Prop p, PetMode mode)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 400, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var layer = new PropLayer();
        var c = surface.Canvas;
        var feet = new SKPoint(200, 380);
        var st = new RigState { Mode = mode, ModeTime = 1, T = 0.3, Facing = 1, Squash = 1, Reveal = 1, Holding = p.Kind.Shown(mode) ? p.Kind : null };
        look.Draw(c, feet, 1, st);
        layer.Draw(c, look, SKMatrix.CreateTranslation(feet.X, feet.Y).PreConcat(SKMatrix.CreateScale(1, -1)), p, mode, st.T, 1);
        return layer.Shown;
    }

    /// 坐着什么都拿得住；睡着、被拎着、打滚时先收起来；站着只拿扇子、牌子、文件（和 Mac 一样）
    [Fact]
    public void ShownOnlyInPosesThatCanHoldIt()
    {
        foreach (var style in new[] { PetStyle.Hoodie, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper })
        {
            using var look = PetLooks.Make(style, null, PetDefaults.Shirt, PetDefaults.Skin);
            foreach (var p in All)
            {
                Assert.Equal(p, DrawWith(look, p, PetMode.Sitting));
                Assert.Null(DrawWith(look, p, PetMode.Sleeping));
                Assert.Null(DrawWith(look, p, PetMode.Dragging));
                Assert.Equal(p.Kind is PropKind.Fan or PropKind.Sign or PropKind.File, DrawWith(look, p, PetMode.Idle) != null);
            }
        }
    }

    /// 拿在哪：扇子在身子左边、牌子在右边、键盘在地上；纸片人没有手，扇子贴在脸旁边
    [Fact]
    public void SpotsMatchMac()
    {
        using var hoodie = PetLooks.Make(PetStyle.Hoodie, null, PetDefaults.Shirt, PetDefaults.Skin);
        var fan = hoodie.SpotFor(PropKind.Fan);
        Assert.Equal(-38 - 13, fan.X, 3);
        Assert.Equal(0.3, fan.Angle, 3);
        Assert.Equal(38 + 12, hoodie.SpotFor(PropKind.Sign).X, 3);
        Assert.True(hoodie.SpotFor(PropKind.Keyboard) is { Grounded: true, Y: -14 });
        using var paper = PetLooks.Make(PetStyle.Paper, null, PetDefaults.Shirt, PetDefaults.Skin);
        var pf = paper.SpotFor(PropKind.Fan);
        Assert.True(pf.X < 0 && pf.Y > paper.HitRect.Height * 0.4, $"{pf}");
    }

    /// 牌子按字宽变宽，最宽 118 点；两行比一行高
    [Fact]
    public void SignFitsText()
    {
        using var shortSign = PropArt.Render(new Prop.Sign("好"), 2);
        using var longSign = PropArt.Render(new Prop.Sign("这是一句非常非常非常长的话，牌子装不下"), 2);
        using var twoLines = PropArt.Render(new Prop.Sign("10:30\n周会"), 2);
        Assert.True(longSign.Rect.Width > shortSign.Rect.Width);
        Assert.True(longSign.Rect.Width < 118 + 14 + 2 * (PropArt.Outline + 2) + 1, $"{longSign.Rect.Width}");
        Assert.True(twoLines.Rect.Height > shortSign.Rect.Height);
    }

    /// 太长的文件名：先缩小字号，再截掉中间，扩展名还在
    [Fact]
    public void LongFileNameKeepsExtension()
    {
        var art = new TextArt("2026年第四季度产品规划最终版本(定稿)(1)(2).docx", 9, SKFontStyleWeight.SemiBold, SKColors.Black, 74);
        Assert.True(art.Width <= 74.5, $"{art.Width}");
        Assert.EndsWith(".docx", art.Text);
        Assert.Contains("…", art.Text);
        var shortName = new TextArt("a.pdf", 9, SKFontStyleWeight.SemiBold, SKColors.Black, 74);
        Assert.Equal("a.pdf", shortName.Text);
    }
}
