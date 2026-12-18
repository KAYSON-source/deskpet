using SkiaSharp;
using static Tufty.Stage.StickerArt;

namespace Tufty.Stage;

/// 照片贴纸部件，局部坐标 Y 向上。身体装饰随部件缓存，猫耳跟随头部矩阵。
static class PhotoDetails
{
    static readonly SKColor Cocoa = new(125, 64, 36), Gold = new(255, 194, 61), Coral = new(235, 74, 79);

    public static void Star(SKCanvas c)
    {
        using var star = Path(p =>
        {
            p.MoveTo(0, 37.3f);
            for (int i = 1; i < 10; i++)
            {
                float a = i * MathF.PI / 5, r = i % 2 == 0 ? 5.1f : 2.65f;
                p.LineTo(MathF.Sin(a) * r, 32.2f + MathF.Cos(a) * r);
            }
            p.Close();
        });
        Gradient(c, star, new SKColor(255, 245, 148), Gold);
        Stroke(c, star, Cocoa.WithAlpha(128), .6f);
    }

    public static void Berry(SKCanvas c)
    {
        c.Save();
        c.Translate(10, 28);
        c.Scale(1.18f);
        c.RotateRadians(.28f);
        using var fruit = Path(p =>
        {
            p.MoveTo(0, -6);
            p.CubicTo(-4, -6, -10, 6, 0, 4);
            p.CubicTo(10, 6, 4, -6, 0, -6);
            p.Close();
        });
        Gradient(c, fruit, new SKColor(255, 166, 166), Coral);
        Stroke(c, fruit, Cocoa, .85f);
        using var leaf = Oval(-1.65f, -1, 3.3f, 5.5f);
        for (int i = -1; i <= 1; i++)
        {
            FillOval(c, SKRect.Create(i * 2.5f - .5f, i == 0 ? -3 : -1, 1.1f, 1.6f), Gold);
            c.Save();
            c.Translate(0, 3);
            c.RotateRadians(i * 1.28f);
            Fill(c, leaf, new SKColor(135, 173, 69));
            Stroke(c, leaf, Cocoa, .55f);
            c.Restore();
        }
        c.Restore();
    }

    public static void Bell(SKCanvas c)
    {
        using var band = Path(p => { p.MoveTo(-21, 45); p.QuadTo(0, 37, 21, 45); });
        Stroke(c, band, Cocoa, 5);
        Stroke(c, band, Coral, 3.5f);
        Stroke(c, band, SKColors.White.WithAlpha(77), .85f);
        using var ring = Oval(-5, 32, 10, 10);
        Gradient(c, ring, new SKColor(255, 242, 148), Gold);
        Stroke(c, ring, Cocoa, 1);
        FillOval(c, SKRect.Create(-1.2f, 34, 2.4f, 2.4f), Cocoa);
        FillRect(c, SKRect.Create(-.5f, 32, 1, 3), Cocoa);
        FillOval(c, SKRect.Create(-2.8f, 38, 3, 1.5f), SKColors.White);
    }

    static SKPath Ear() => Path(p =>
    {
        p.MoveTo(9, 82);
        p.QuadTo(25, 98, 39, 96);
        p.CubicTo(46, 95, 45, 76, 41, 64);
        p.Close();
    });

    // 头部归一化坐标 x 为 -50…50，y 为 56…104，连同白边一次性绘制。
    public static SKImage Ears()
    {
        using var ear = Ear();
        using var surface = SKSurface.Create(new SKImageInfo(600, 288));
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(6);
        c.Translate(50, 104);
        for (int i = -1; i <= 1; i += 2)
        {
            c.Save();
            c.Scale(i, -1);
            Stroke(c, ear, SKColors.White, 6);
            Gradient(c, ear, new SKColor(255, 212, 117), new SKColor(255, 148, 48));
            Stroke(c, ear, Cocoa, 1.5f);
            c.Translate(13, 31);
            c.Scale(.60f, .62f);
            Gradient(c, ear, new SKColor(255, 122, 102), new SKColor(255, 217, 171));
            Stroke(c, ear, Cocoa, 1.5f);
            c.Restore();
        }
        return surface.Snapshot();
    }
}
