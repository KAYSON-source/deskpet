using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;

namespace Tufty.Studio.Tests;

/// 和 Mac 版 Tests/PetStudioTests/ImageKitTests.swift 一一对应
public class ImageKitTests
{
    /// 100×80 透明画布，中间画一块 40×20 的实心色块（左上角原点：x 30…70，y 20…40）
    static Pixels Blob(SKColor? color = null) => ImageKit.Render(100, 80, c =>
    {
        using var p = new SKPaint { Color = color ?? new SKColor(51, 102, 230) };
        c.DrawRect(SKRect.Create(30, 20, 40, 20), p);
    });

    static byte Alpha(Pixels px, int x, int y) => px.Data[(y * px.W + x) * 4 + 3];

    [Fact]
    public void AlphaBoundsAndTrimFindTheSubject()
    {
        Assert.Equal(new SKRectI(30, 20, 70, 40), ImageKit.AlphaBounds(Blob()));
        var t = ImageKit.Trim(Blob());
        Assert.NotNull(t);
        Assert.Equal((40, 20), (t.W, t.H));
        Assert.Null(ImageKit.Trim(ImageKit.Render(10, 10, _ => { })));      // 全透明：什么都没有
    }

    [Fact]
    public void ScaledOnlyShrinks()
    {
        var s = ImageKit.Scaled(ImageKit.Render(400, 200, _ => { }), 100);
        Assert.Equal((100, 50), (s.W, s.H));
        Assert.Equal(100, ImageKit.Scaled(Blob(), 500).W);                     // 小图不放大
    }

    /// 贴纸描边：画布四周各加 2r，原来透明、紧挨着主体的地方变成不透明的白边
    [Fact]
    public void StickerAddsWhiteOutline()
    {
        const int r = 4;
        var px = ImageKit.Sticker(Blob(), r);
        Assert.Equal((100 + 16, 80 + 16), (px.W, px.H));
        // 色块左边缘外 2 像素（原图 x=28, y=30）→ 现在在 (28+8, 30+8)，应该是白边
        int i = ((30 + 8) * px.W + (28 + 8)) * 4;
        Assert.True(px.Data[i + 3] > 240, $"白边透明度 {px.Data[i + 3]}");
        Assert.True(px.Data[i] > 240 && px.Data[i + 1] > 240 && px.Data[i + 2] > 240);
        // 色块中心还是原来的蓝色
        int c = ((30 + 8) * px.W + (50 + 8)) * 4;
        Assert.True(px.Data[c + 2] > 200 && px.Data[c] < 80);
        // 离得很远的角落还是透明的（只有一点点投影）
        Assert.True(Alpha(px, 0, 0) < 10);
    }

    [Fact]
    public void AverageColorSkipsExcludedColor()
    {
        // 左半块肤色、右半块红衣服
        var skin = new Rgb(1.0, 0.85, 0.72); var shirt = new Rgb(0.85, 0.1, 0.1);
        static SKColor C(Rgb x) => new((byte)Math.Round(x.R * 255), (byte)Math.Round(x.G * 255), (byte)Math.Round(x.B * 255));
        var px = ImageKit.Render(60, 40, c =>
        {
            using var a = new SKPaint { Color = C(skin) }; c.DrawRect(SKRect.Create(0, 0, 30, 40), a);
            using var b = new SKPaint { Color = C(shirt) }; c.DrawRect(SKRect.Create(30, 0, 30, 40), b);
        });
        var got = ImageKit.AverageColor(px, SKRect.Create(0, 0, 60, 40), skin);
        Assert.NotNull(got);
        Assert.True(Math.Abs(got.Value.R - shirt.R) < 0.03 && Math.Abs(got.Value.G - shirt.G) < 0.03);
        Assert.Null(ImageKit.AverageColor(ImageKit.Render(20, 20, _ => { }), SKRect.Create(0, 0, 20, 20)));
    }
}
