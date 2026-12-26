using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 图片处理小工具（和 Mac 版 ImageKit 一样）：裁透明边、缩放、贴纸描边、取色。像素都是 RGBA8 预乘，第 0 行是顶部
public static class ImageKit
{
    static readonly SKSamplingOptions Linear = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// 不透明像素的包围盒（左上角原点的像素坐标）
    public static SKRectI? AlphaBounds(Pixels px, byte threshold = 12)
    {
        int minX = px.W, minY = px.H, maxX = -1, maxY = -1;
        var d = px.Data;
        for (int y = 0; y < px.H; y++)
        {
            int row = y * px.W * 4;
            bool hit = false;
            for (int x = 0; x < px.W; x++)
            {
                if (d[row + x * 4 + 3] <= threshold) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                hit = true;
            }
            if (hit) { if (y < minY) minY = y; maxY = y; }
        }
        return maxX < 0 ? null : new SKRectI(minX, minY, maxX + 1, maxY + 1);
    }

    /// 裁出一块（超出图的部分不要）
    public static Pixels Crop(Pixels px, SKRectI r)
    {
        r = SKRectI.Intersect(r, new SKRectI(0, 0, px.W, px.H));
        var o = new byte[r.Width * r.Height * 4];
        for (int y = 0; y < r.Height; y++)
            Buffer.BlockCopy(px.Data, ((r.Top + y) * px.W + r.Left) * 4, o, y * r.Width * 4, r.Width * 4);
        return new Pixels(r.Width, r.Height, o);
    }

    /// 裁掉四周透明的边（全透明 → null）
    public static Pixels? Trim(Pixels px) => AlphaBounds(px) is { } r ? Crop(px, r) : null;

    /// 长边超过 maxSide 的缩小（不放大）
    public static Pixels Scaled(Pixels px, double maxSide)
    {
        double s = maxSide / Math.Max(px.W, px.H);
        if (s >= 1) return px;
        int w = Math.Max(1, (int)(px.W * s)), h = Math.Max(1, (int)(px.H * s));
        return Render(w, h, c =>
        {
            using var img = px.ToImage();
            c.DrawImage(img, SKRect.Create(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        });
    }

    /// 给抠图加一圈白色「贴纸」描边 + 淡淡的投影，抠得不完美的边缘也会显得干净可爱。画布四周各加 2r
    public static Pixels Sticker(Pixels px, double outline, bool neck = false)
    {
        float r = (float)outline;
        int w = px.W, h = px.H, pad = (int)(r * 2);
        using var img = px.ToImage();
        // 剪影：形状不变，颜色全白
        var white = new byte[px.Data.Length];
        for (int i = 0; i < white.Length; i += 4) { byte a = px.Data[i + 3]; white[i] = white[i + 1] = white[i + 2] = a; white[i + 3] = a; }
        using var silhouette = new Pixels(w, h, white).ToImage();
        return Render(w + pad * 2, h + pad * 2, c =>
        {
            float o = pad;
            // Mac：阴影往下 1.5 像素、模糊 r × 1.2（Core Graphics 的模糊值大约是高斯 σ 的两倍）、黑色 28%
            using var shadow = SKImageFilter.CreateDropShadow(0, 1.5f, r * 0.6f, r * 0.6f, new SKColor(0, 0, 0, (byte)Math.Round(0.28 * 255)));
            using var layer = new SKPaint { ImageFilter = shadow };
            c.SaveLayer(layer);
            foreach (float radius in new[] { r, r * 0.5f })
                for (int i = 0; i < 28; i++)
                {
                    double a = i / 28.0 * 2 * Math.PI;
                    c.DrawImage(silhouette, o + (float)Math.Cos(a) * radius, o + (float)Math.Sin(a) * radius, Linear);
                }
            c.Restore();
            if (neck)
            {
                // 在照片覆盖前只淡化下巴中央的白描边及投影。保持原照片的预乘透明度。
                float radius = Math.Min(w * .24f, h * .23f);
                var center = new SKPoint(o + w / 2f, o + h);
                using var fade = SKShader.CreateRadialGradient(center, radius,
                    [SKColors.Black.WithAlpha(240), SKColors.Transparent], [.58f, 1f], SKShaderTileMode.Clamp);
                using var erase = new SKPaint { Shader = fade, BlendMode = SKBlendMode.DstOut };
                c.DrawCircle(center, radius, erase);
            }
            c.DrawImage(img, o, o, SKSamplingOptions.Default);
        });
    }

    /// 某个区域（左上角原点像素坐标）内不透明像素的平均颜色。
    /// excluding：跳过和这个颜色很接近的像素（比如取衣服颜色时跳过皮肤）。取到的像素太少 → null
    public static Rgb? AverageColor(Pixels px, SKRect rect, Rgb? excluding = null, double tolerance = 0.15)
    {
        var rr = SKRect.Intersect(rect, SKRect.Create(0, 0, px.W, px.H));
        if (rr.IsEmpty || rr.Width < 1 || rr.Height < 1) return null;
        // 和 Mac 的 CGRect.integral 一样：往外取整
        int x0 = (int)Math.Floor(rr.Left), y0 = (int)Math.Floor(rr.Top), x1 = (int)Math.Ceiling(rr.Right), y1 = (int)Math.Ceiling(rr.Bottom);
        double sr = 0, sg = 0, sb = 0, n = 0;
        double tol2 = tolerance * tolerance * 255 * 255;
        var d = px.Data;
        for (int y = y0; y < Math.Min(px.H, y1); y++)
            for (int x = x0; x < Math.Min(px.W, x1); x += 2)
            {
                int i = (y * px.W + x) * 4;
                if (d[i + 3] <= 220) continue;
                if (excluding is { } e)
                {
                    double dr = d[i] - e.R * 255, dg = d[i + 1] - e.G * 255, db = d[i + 2] - e.B * 255;
                    if ((dr * dr + dg * dg + db * db) / 3 < tol2) continue;
                }
                sr += d[i]; sg += d[i + 1]; sb += d[i + 2]; n++;
            }
        return n > 20 ? new Rgb(sr / n / 255, sg / n / 255, sb / n / 255) : null;
    }

    /// 脸部受光面的肤色（Mac ImageKit.skinColor）：按亮度排序，取 60%–85% 这一段的平均。
    /// 阴影、嘴唇、眉眼、胡子落在前面，高光落在后面
    public static Rgb? SkinColor(Pixels px, SKRect rect)
    {
        var r = SKRect.Intersect(rect, SKRect.Create(0, 0, px.W, px.H));
        if (r.IsEmpty || r.Width < 4 || r.Height < 4) return null;
        int x0 = (int)Math.Floor(r.Left), y0 = (int)Math.Floor(r.Top), x1 = (int)Math.Ceiling(r.Right), y1 = (int)Math.Ceiling(r.Bottom);
        // 每种亮度（0–255）记一格：个数和三个颜色的总和，省得排序几十万个像素
        var count = new long[256];
        double[] sr = new double[256], sg = new double[256], sb = new double[256];
        long total = 0;
        var d = px.Data;
        for (int y = y0; y < Math.Min(px.H, y1); y += 2)
            for (int x = x0; x < Math.Min(px.W, x1); x += 2)
            {
                int i = (y * px.W + x) * 4;
                if (d[i + 3] <= 220) continue;
                double cr = d[i], cg = d[i + 1], cb = d[i + 2];
                if (!(cr > cg && cg > cb * 0.92)) continue;      // 皮肤总是红 > 绿 > 蓝，排除镜片反光和白背景
                int l = Math.Min(255, (int)(0.299 * cr + 0.587 * cg + 0.114 * cb));
                count[l]++; sr[l] += cr; sg[l] += cg; sb[l] += cb; total++;
            }
        if (total <= 60) return null;
        long low = total * 60 / 100, high = total * 85 / 100, seen = 0;
        double picked = 0, ar = 0, ag = 0, ab = 0;
        for (int l = 0; l < 256; l++)
        {
            if (count[l] == 0) continue;
            double take = Math.Max(0, Math.Min(high, seen + count[l]) - Math.Max(low, seen));
            ar += sr[l] / count[l] * take; ag += sg[l] / count[l] * take; ab += sb[l] / count[l] * take;
            picked += take;
            seen += count[l];
        }
        return picked > 0 ? new Rgb(ar / picked / 255, ag / picked / 255, ab / picked / 255) : null;
    }

    /// 在一张 w × h 的透明画布上画（左上原点、y 向下），画完取像素
    public static Pixels Render(int w, int h, Action<SKCanvas> draw)
    {
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Transparent);
        draw(s.Canvas);
        var data = new byte[w * h * 4];
        unsafe { fixed (byte* p = data) s.ReadPixels(info, (nint)p, w * 4, 0, 0); }
        return new Pixels(w, h, data);
    }
}
