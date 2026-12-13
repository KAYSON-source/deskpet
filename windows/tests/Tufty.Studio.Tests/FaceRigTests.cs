using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;

namespace Tufty.Studio.Tests;

/// 和 Mac 版 Tests/PetStudioTests/FaceRigTests.swift 一一对应（同一张画出来的脸、同样的关键点、同样的门槛）
public class FaceRigTests
{
    /// 一张画出来的脸：肤色椭圆、两只深色眼睛、眉毛、红嘴唇。关键点直接给（不跑模型）。坐标左上原点
    static (Pixels, FaceRig.Landmarks) DrawnFace()
    {
        var img = ImageKit.Render(200, 220, c =>
        {
            using var skin = new SKPaint { Color = Col(0.93, 0.76, 0.64), IsAntialias = true };
            c.DrawOval(SKRect.Create(20, 10, 160, 200), skin);
            using var eye = new SKPaint { Color = Col(0.08, 0.08, 0.08), IsAntialias = true };
            c.DrawOval(SKRect.Create(52, 86, 34, 16), eye);                 // 左眼：中心 (69, 94)
            c.DrawOval(SKRect.Create(114, 86, 34, 16), eye);                // 右眼：中心 (131, 94)
            using var brow = new SKPaint { Color = Col(0.2, 0.2, 0.2) };
            c.DrawRect(SKRect.Create(50, 64, 38, 6), brow);                 // 眉毛（y 64…70）
            c.DrawRect(SKRect.Create(112, 64, 38, 6), brow);
            using var lip = new SKPaint { Color = Col(0.75, 0.3, 0.32), IsAntialias = true };
            c.DrawOval(SKRect.Create(72, 150, 56, 20), lip);                // 嘴唇：中心 (100, 160)
        });
        static SKPoint[] Eye(float cx) => [.. Enumerable.Range(0, 8).Select(i =>
        {
            float a = i / 8f * 2 * MathF.PI;
            return new SKPoint(cx + 17 * MathF.Cos(a), 94 - 8 * MathF.Sin(a));
        })];
        static SKPoint[] Lips(float ry) => [.. Enumerable.Range(0, 10).Select(i =>
        {
            float a = i / 10f * 2 * MathF.PI;
            return new SKPoint(100 + 28 * MathF.Cos(a), 160 - ry * MathF.Sin(a));
        })];
        var contour = Enumerable.Range(0, 11).Select(i =>
        {
            float a = MathF.PI + i / 10f * MathF.PI;                         // 下半个椭圆
            return new SKPoint(100 + 80 * MathF.Cos(a), 110 - 100 * MathF.Sin(a));
        }).ToArray();
        var lm = new FaceRig.Landmarks([Eye(69), Eye(131)],
            [[new(50, 67), new(88, 67)], [new(112, 67), new(150, 67)]], Lips(10), Lips(1), contour);
        return (img, lm);
    }

    static SKColor Col(double r, double g, double b) => new((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));

    static (float r, float g, float b, float a) Rgba(Pixels px, int x, int y)
    {
        int i = (y * px.W + x) * 4;
        return (px.Data[i] / 255f, px.Data[i + 1] / 255f, px.Data[i + 2] / 255f, px.Data[i + 3] / 255f);
    }

    static float Lum((float r, float g, float b, float a) c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

    /// 9 张都和头一样大，第一张就是原图，外轮廓（透明度）一张都不变
    [Fact]
    public void FaceFramesKeepOutline()
    {
        var (head, lm) = DrawnFace();
        var f = FaceRig.Make(head, lm);
        Assert.NotNull(f);
        Assert.Equal(9, f.Images.Length);
        Assert.Same(head, f.Image(FaceEyes.Open, FaceMouth.Closed));
        var a0 = head.Data.Where((_, i) => i % 4 == 3).ToArray();
        foreach (var img in f.Images)
        {
            Assert.Equal((head.W, head.H), (img.W, img.H));
            Assert.Equal(a0, img.Data.Where((_, i) => i % 4 == 3).ToArray());
        }
    }

    /// 闭眼：眼睛中间被眼皮（肤色）盖住；半闭：上半截盖住、下半截还露着
    [Fact]
    public void ClosedEyesAreCoveredBySkin()
    {
        var (head, lm) = DrawnFace();
        var f = FaceRig.Make(head, lm)!;
        Assert.True(Lum(Rgba(head, 69, 94)) < 0.2f);
        Assert.True(Lum(Rgba(f.Image(FaceEyes.Closed, FaceMouth.Closed), 69, 94)) > 0.6f, "闭眼后眼睛中间应该是皮肤");
        Assert.True(Lum(Rgba(f.Image(FaceEyes.Closed, FaceMouth.Closed), 131, 93)) > 0.6f);
        Assert.True(Lum(Rgba(f.Image(FaceEyes.Half, FaceMouth.Closed), 69, 90)) > 0.6f, "半闭：上半截盖住");
        Assert.True(Lum(Rgba(f.Image(FaceEyes.Half, FaceMouth.Closed), 69, 99)) < 0.3f, "半闭：下半截还露着");
        // 闭上后在下眼皮那儿有一道睫毛线
        float lash = Enumerable.Range(98, 7).Min(y => Lum(Rgba(f.Image(FaceEyes.Closed, FaceMouth.Closed), 69, y)));
        Assert.True(lash < 0.35f, $"睫毛线最暗 {lash}");
    }

    /// 张嘴：嘴缝那儿变成深色的嘴里，张大的比微张的开得多；下巴尖不动
    [Fact]
    public void MouthOpensDownward()
    {
        var (head, lm) = DrawnFace();
        var f = FaceRig.Make(head, lm)!;
        int DarkRows(Pixels img) => Enumerable.Range(150, 36).Count(y => Lum(Rgba(img, 100, y)) < 0.25f);
        Assert.Equal(0, DarkRows(head));
        int small = DarkRows(f.Image(FaceEyes.Open, FaceMouth.Small)), big = DarkRows(f.Image(FaceEyes.Open, FaceMouth.Big));
        Assert.True(small >= 2, $"微张：{small} 行");
        Assert.True(big > small, $"张大 {big} 行，微张 {small} 行");
        Assert.Equal(Lum(Rgba(head, 100, 205)), Lum(Rgba(f.Image(FaceEyes.Open, FaceMouth.Big), 100, 205)));
    }

    /// 脸太小（眼睛不到几个像素）就不做表情
    [Fact]
    public void TinyFaceHasNoExpressions()
    {
        var (head, lm) = DrawnFace();
        var tiny = lm with { Eyes = [.. lm.Eyes.Select(e => e.Select(p => new SKPoint(69 + (p.X - 69) * 0.1f, 94 + (p.Y - 94) * 0.1f)).ToArray())] };
        Assert.Null(FaceRig.Make(head, tiny));
    }
}
