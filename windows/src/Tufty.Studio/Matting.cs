using SkiaSharp;

namespace Tufty.Studio;

/// 一张照片的像素：RGBA8 预乘，第 0 行是顶部（和 Mac 的 ImageKit.Pixels 一样）
public sealed record Pixels(int W, int H, byte[] Data)
{
    /// 读照片：按 EXIF 转正方向，最长边超过 maxSide 的缩小（和 Mac 一样 1600）
    public static Pixels Load(string path, int maxSide = 1600)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("读不了这张图");
        using var raw = SKBitmap.Decode(codec) ?? throw new InvalidDataException("读不了这张图");
        using var upright = Orient(raw, codec.EncodedOrigin);
        int w = upright.Width, h = upright.Height;
        double k = Math.Max(w, h) > maxSide ? (double)maxSide / Math.Max(w, h) : 1;
        int W = Math.Max(1, (int)Math.Round(w * k)), H = Math.Max(1, (int)Math.Round(h * k));
        var info = new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Transparent);
        using var img = SKImage.FromBitmap(upright);
        s.Canvas.DrawImage(img, SKRect.Create(0, 0, W, H), new SKSamplingOptions(SKCubicResampler.Mitchell));
        var data = new byte[W * H * 4];
        unsafe { fixed (byte* p = data) s.ReadPixels(info, (nint)p, W * 4, 0, 0); }
        return new Pixels(W, H, data);
    }

    static SKBitmap Orient(SKBitmap b, SKEncodedOrigin o)
    {
        bool swap = o is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var r = new SKBitmap(swap ? b.Height : b.Width, swap ? b.Width : b.Height, b.ColorType, b.AlphaType);
        using var c = new SKCanvas(r);
        float w = b.Width, h = b.Height;
        // 原图上的点 (u, v) 放到转正后的哪儿：x' = sx·u + kx·v + tx，y' = ky·u + sy·v + ty
        (float sx, float kx, float tx, float ky, float sy, float ty) m = o switch
        {
            SKEncodedOrigin.TopRight => (-1, 0, w, 0, 1, 0),        // 左右翻
            SKEncodedOrigin.BottomRight => (-1, 0, w, 0, -1, h),    // 转 180°
            SKEncodedOrigin.BottomLeft => (1, 0, 0, 0, -1, h),      // 上下翻
            SKEncodedOrigin.LeftTop => (0, 1, 0, 1, 0, 0),          // 沿对角线翻
            SKEncodedOrigin.RightTop => (0, -1, h, 1, 0, 0),        // 顺时针转 90°
            SKEncodedOrigin.RightBottom => (0, -1, h, -1, 0, w),    // 沿另一条对角线翻
            SKEncodedOrigin.LeftBottom => (0, 1, 0, -1, 0, w),      // 逆时针转 90°
            _ => (1, 0, 0, 0, 1, 0),
        };
        c.SetMatrix(new SKMatrix(m.sx, m.kx, m.tx, m.ky, m.sy, m.ty, 0, 0, 1));
        using (var img = SKImage.FromBitmap(b)) c.DrawImage(img, 0, 0, SKSamplingOptions.Default);
        return r;
    }

    /// SKImage → 像素（RGBA8 预乘）
    public static Pixels From(SKImage img)
    {
        var info = new SKImageInfo(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var data = new byte[img.Width * img.Height * 4];
        unsafe { fixed (byte* p = data) img.ReadPixels(info, (nint)p, img.Width * 4, 0, 0); }
        return new Pixels(img.Width, img.Height, data);
    }

    public SKImage ToImage()
    {
        var info = new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul);
        unsafe { fixed (byte* p = Data) { using var pm = new SKPixmap(info, (nint)p, W * 4); return SKImage.FromPixelCopy(pm); } }
    }

    public void SavePng(string path)
    {
        using var img = ToImage();
        using var d = img.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        d.SaveTo(f);
    }
}

/// 抠图里和模型无关的两步（和 Mac 版 Matting 对应）：合出粗蒙版、按照片颜色精修
public static class Matting
{
    /// 粗蒙版：人像分割的边缘比前景实例细得多（头发不是一坨），但它不分是谁、也不认动物和东西。
    /// 所以只取选中那个实例（往外放宽一圈）范围里的人像分割；
    /// 人像分割在这个实例里几乎没东西（拍的是猫、玩偶……）时，用前景实例
    public static Plane CoarseMask(Plane instance, Plane? person)
    {
        if (person == null) return instance;
        int w = instance.W, h = instance.H;
        int grow = Math.Max(6, Math.Max(w, h) / 40);
        var hard = instance.Map(v => v >= 0.5f ? 1 : 0);
        var near = MatteRefine.BoxMean(hard, grow);
        var o = new Plane(w, h);
        float instArea = 0, personArea = 0;
        for (int i = 0; i < o.V.Length; i++)
        {
            instArea += hard.V[i];
            if (near.V[i] > 0.001f) o.V[i] = person.V[i];
            personArea += o.V[i] >= 0.5f ? 1 : 0;
        }
        return personArea >= instArea * 0.3f ? o : instance;
    }

    /// 粗蒙版 → 抠好的图（RGBA 预乘）：边缘带里按颜色重算透明度，再估计发丝本来的颜色
    public static Pixels Refine(Pixels src, Plane coarse)
    {
        var (R, G, B, _) = MatteRefine.Planes(src.W, src.H, src.Data);
        int band = Math.Max(4, Math.Max(src.W, src.H) / 110);
        var alpha = MatteRefine.ColorMatte(R, G, B, coarse, band, spread: 2, lo: 0.1f, hi: 0.92f, hardFallback: true, connected: true);
        var (fr, fg, fb) = MatteRefine.EstimateForeground(R, G, B, alpha);
        return new Pixels(src.W, src.H, MatteRefine.Compose(fr, fg, fb, alpha));
    }
}
