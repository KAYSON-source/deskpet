using SkiaSharp;
using Tufty.Studio;

namespace Tufty.Studio.Tests;

/// 和 Mac 版 Tests/PetStudioTests/MatteRefineTests.swift 一一对应（同名、同样的合成照片、同样的门槛）
public class MatteRefineTests
{
    /// 合成一张「带发丝的头」：浅色渐变背景上一个深色圆（头），圆边上往外伸出 16 根半透明的细发丝。
    /// 返回照片 (r, g, b)、真实透明度、和一个像人像分割那样糊成一坨的粗蒙版
    sealed class HairScene
    {
        public const int W = 200, H = 200;
        const float Cx = 100, Cy = 100, HeadR = 50, HairEnd = 70;
        const int Strands = 16;
        public readonly Plane R = new(W, H), G = new(W, H), B = new(W, H), Truth = new(W, H), Coarse = new(W, H);

        public HairScene()
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float dx = x + 0.5f - Cx, dy = y + 0.5f - Cy;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    // 头：边缘 1 像素抗锯齿
                    float a = Math.Clamp(HeadR - d + 0.5f, 0, 1);
                    // 发丝：沿 16 个方向的射线，宽约 1.5 像素，最多 0.7 不透明
                    if (d > HeadR - 2 && d < HairEnd)
                    {
                        float ang = MathF.Atan2(dy, dx);
                        float step = 2 * MathF.PI / Strands;
                        float k = MathF.Round(ang / step, MidpointRounding.AwayFromZero) * step;
                        float off = MathF.Abs(-MathF.Sin(k) * dx + MathF.Cos(k) * dy);      // 到最近那根射线的距离
                        a = Math.Max(a, 0.7f * Math.Clamp(1.2f - off, 0, 1));
                    }
                    Truth.V[i] = a;
                    // 背景：从左上的米白渐变到右下略暗；头发是深棕
                    float t = (float)(x + y) / (W + H);
                    (float r, float g, float b) bg = (0.92f - 0.12f * t, 0.88f - 0.12f * t, 0.82f - 0.1f * t);
                    (float r, float g, float b) fg = (0.12f, 0.08f, 0.06f);
                    R.V[i] = a * fg.r + (1 - a) * bg.r;
                    G.V[i] = a * fg.g + (1 - a) * bg.g;
                    B.V[i] = a * fg.b + (1 - a) * bg.b;
                    // 粗蒙版：头外 3 像素到 16 像素之间慢慢淡出（发丝整个糊在一圈软边里）
                    Coarse.V[i] = Math.Clamp((HeadR + 16 - d) / 13, 0, 1);
                }
        }

        public static float Dist(int i)
        {
            float x = i % W + 0.5f - Cx, y = i / W + 0.5f - Cy;
            return MathF.Sqrt(x * x + y * y);
        }

        public Plane Refined() => MatteRefine.ColorMatte(R, G, B, Coarse, 12, spread: 2, lo: 0.1f, hi: 0.92f, hardFallback: true, connected: true);
    }

    /// 盒式平均：常数图不变；一个点被平均到 3×3 里
    [Fact]
    public void BoxMeanAveragesNeighbourhood()
    {
        var flat = MatteRefine.BoxMean(new Plane(7, 5, 0.4f), 2);
        Assert.All(flat.V, v => Assert.True(MathF.Abs(v - 0.4f) < 1e-5f));
        var dot = new Plane(5, 5);
        dot.V[12] = 9;
        var m = MatteRefine.BoxMean(dot, 1);
        Assert.True(MathF.Abs(m[2, 2] - 1) < 1e-5f);
        Assert.True(MathF.Abs(m[1, 1] - 1) < 1e-5f);
        Assert.Equal(0, m[0, 0]);
    }

    /// 发丝场景：按颜色算出来的透明度比粗蒙版准得多，发丝之间的背景透出来、发丝本身留下
    [Fact]
    public void ColorMatteRecoversHairStrands()
    {
        var s = new HairScene();
        var a = s.Refined();
        float errCoarse = 0, errRefined = 0, count = 0;
        for (int i = 0; i < a.V.Length; i++)
        {
            float d = HairScene.Dist(i);
            if (d <= 44 || d >= 76) continue;
            errCoarse += MathF.Abs(s.Coarse.V[i] - s.Truth.V[i]);
            errRefined += MathF.Abs(a.V[i] - s.Truth.V[i]);
            count++;
        }
        errCoarse /= count; errRefined /= count;
        Assert.True(errRefined < errCoarse * 0.4f, $"边缘带平均误差：精修 {errRefined}，粗蒙版 {errCoarse}");

        // 正右方（角度 0）有一根发丝；往上偏半根发丝的间距处是背景
        int onStrand = 100 * HairScene.W + 162;                          // 距中心 62
        int gapY = 100 - (int)MathF.Round(62 * MathF.Sin(MathF.PI / 16), MidpointRounding.AwayFromZero);
        int between = gapY * HairScene.W + 100 + (int)MathF.Round(62 * MathF.Cos(MathF.PI / 16), MidpointRounding.AwayFromZero);
        Assert.True(a.V[onStrand] > 0.35f, $"发丝上 α = {a.V[onStrand]}");
        Assert.True(a.V[between] < 0.1f, $"发丝之间 α = {a.V[between]}");
    }

    /// 离边远的地方不动：头里面全实，背景全透明
    [Fact]
    public void ColorMatteKeepsInteriorAndBackground()
    {
        var s = new HairScene();
        var a = s.Refined();
        for (int i = 0; i < a.V.Length; i++)
        {
            if (HairScene.Dist(i) < 35) Assert.Equal(1, a.V[i]);
            if (HairScene.Dist(i) > 90) Assert.Equal(0, a.V[i]);
        }
    }

    /// 和人隔着一道全透明缝的半透明东西去掉，连着的留下
    [Fact]
    public void KeepConnectedDropsDetachedSpecks()
    {
        var a = new Plane(30, 10);
        var seeds = new Plane(30, 10);
        for (int y = 2; y < 8; y++) for (int x = 2; x < 8; x++) { a.V[y * 30 + x] = 1; seeds.V[y * 30 + x] = 1; }
        for (int x = 8; x < 12; x++) a.V[5 * 30 + x] = 0.3f;                      // 连着人的一根发丝
        for (int y = 3; y < 6; y++) for (int x = 20; x < 24; x++) a.V[y * 30 + x] = 0.4f;   // 隔开的一块
        MatteRefine.KeepConnected(a, seeds);
        Assert.Equal(0.3f, a.V[5 * 30 + 11]);
        Assert.Equal(0, a.V[4 * 30 + 21]);
        Assert.Equal(1, a.V[4 * 30 + 4]);
    }

    /// 去背景色：半透明处的照片颜色混着背景，估计出来的前景色要回到真正的发色附近
    [Fact]
    public void EstimateForegroundRemovesBackgroundTint()
    {
        var s = new HairScene();
        var (fr, fg, fb) = MatteRefine.EstimateForeground(s.R, s.G, s.B, s.Truth);
        int i = 100 * HairScene.W + 162;                                   // 发丝上（α ≈ 0.7 × 覆盖率）
        static float D(float r, float g, float b) => MathF.Sqrt((r - 0.12f) * (r - 0.12f) + (g - 0.08f) * (g - 0.08f) + (b - 0.06f) * (b - 0.06f));
        float est = D(fr.V[i], fg.V[i], fb.V[i]), photo = D(s.R.V[i], s.G.V[i], s.B.V[i]);
        Assert.True(est < photo * 0.5f, $"估计色离发色 {est}，照片色离发色 {photo}");
    }

    /// 去背景色要做两遍（Windows 加的，Mac 的测试只用了一种发色，少做哪一遍都抓不到）：
    /// - 大半径那遍：离实心头发很远的一大片半透明，也能找回发色
    /// - 小半径那遍：两种发色挨着时，各自的发梢不混成对方的颜色
    [Fact]
    public void EstimateForegroundNeedsBothPasses()
    {
        float[] dark = [0.12f, 0.08f, 0.06f], blond = [0.85f, 0.70f, 0.40f], blue = [0.19f, 0.45f, 0.70f];
        static float Err(float[] f, (Plane R, Plane G, Plane B) e, int i) =>
            MathF.Sqrt(MathF.Pow(e.R.V[i] - f[0], 2) + MathF.Pow(e.G.V[i] - f[1], 2) + MathF.Pow(e.B.V[i] - f[2], 2));
        (Plane, Plane, Plane, Plane) Scene(int w, int h, Func<int, int, (float[] Fg, float A)> at)
        {
            var R = new Plane(w, h); var G = new Plane(w, h); var B = new Plane(w, h); var A = new Plane(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var (f, a) = at(x, y);
                    int i = y * w + x;
                    R.V[i] = a * f[0] + (1 - a) * blue[0]; G.V[i] = a * f[1] + (1 - a) * blue[1]; B.V[i] = a * f[2] + (1 - a) * blue[2];
                    A.V[i] = a;
                }
            return (R, G, B, A);
        }

        // 1. 一大片稀疏发梢（40 像素宽、α 0.4），离实心头发 30 像素的地方
        {
            const int w = 200, h = 60;
            var (R, G, B, A) = Scene(w, h, (x, _) => (dark, x < 60 ? 1 : x < 100 ? 0.4f : 0));
            var e = MatteRefine.EstimateForeground(R, G, B, A);
            int i = 30 * w + 90;
            float est = Err(dark, e, i), photo = Err(dark, (R, G, B), i);
            Assert.True(est < photo * 0.7f, $"远处的发梢：估计色离发色 {est:0.000}，照片色 {photo:0.000}");
        }
        // 2. 左边黑发、右边金发，下沿一条 4 像素的发梢（α 0.5）；看分界线两边 5 像素的发梢
        {
            const int w = 200, h = 60;
            var (R, G, B, A) = Scene(w, h, (x, y) => (x < 100 ? dark : blond, y < 30 ? 1 : y < 34 ? 0.5f : 0));
            var e = MatteRefine.EstimateForeground(R, G, B, A);
            foreach (var (x, f) in new[] { (95, dark), (105, blond) })
            {
                int i = 32 * w + x;
                float est = Err(f, e, i);
                Assert.True(est < 0.26f, $"x={x} 的发梢：估计色离自己的发色 {est:0.000}（混进了另一种发色）");
            }
        }
    }

    /// 粗蒙版：只要选中的那个人附近的人像分割（合照里别人不算）；拍的不是人时退回前景实例
    [Fact]
    public void CoarseMaskFollowsChosenInstance()
    {
        int w = 120, h = 60;
        var inst = new Plane(w, h); var person = new Plane(w, h);
        for (int y = 10; y < 50; y++)
        {
            for (int x = 10; x < 40; x++) { inst.V[y * w + x] = 1; person.V[y * w + x] = 0.9f; }   // 选中的人
            for (int x = 80; x < 110; x++) person.V[y * w + x] = 1;                              // 旁边另一个人
        }
        var m = Matting.CoarseMask(inst, person);
        Assert.Equal(0.9f, m.V[30 * w + 25]);
        Assert.Equal(0, m.V[30 * w + 95]);
        // 人像分割几乎是空的（猫、玩偶）：直接用前景实例
        Assert.Equal(inst.V, Matting.CoarseMask(inst, new Plane(w, h)).V);
        Assert.Equal(inst.V, Matting.CoarseMask(inst, null).V);
    }

    // —— 下面是 Windows 这边自己加的 ——

    /// 照片方向：手机横着、倒着拍的照片，EXIF 里记着方向，读进来要转正。
    /// 做一张 3×2 的图（左上红、右上绿、左下蓝，其余白），按 8 种方向存成「需要转回来」的样子，读回来都应该是原样
    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft)]
    [InlineData(SKEncodedOrigin.TopRight)]
    [InlineData(SKEncodedOrigin.BottomRight)]
    [InlineData(SKEncodedOrigin.BottomLeft)]
    [InlineData(SKEncodedOrigin.LeftTop)]
    [InlineData(SKEncodedOrigin.RightTop)]
    [InlineData(SKEncodedOrigin.RightBottom)]
    [InlineData(SKEncodedOrigin.LeftBottom)]
    public void PhotoOrientationIsUpright(SKEncodedOrigin origin)
    {
        // 转正后应该是的样子
        var want = new SKColor[3, 2];
        for (int x = 0; x < 3; x++) for (int y = 0; y < 2; y++) want[x, y] = SKColors.White;
        want[0, 0] = SKColors.Red; want[2, 0] = SKColors.Lime; want[0, 1] = SKColors.Blue;
        // 文件里存的样子：转正时 (u, v) → (x, y)，所以存的是它的逆
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int sw = swap ? 2 : 3, sh = swap ? 3 : 2;
        using var stored = new SKBitmap(sw, sh, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (int u = 0; u < sw; u++)
            for (int v = 0; v < sh; v++)
            {
                (int x, int y) = origin switch
                {
                    SKEncodedOrigin.TopRight => (sw - 1 - u, v),
                    SKEncodedOrigin.BottomRight => (sw - 1 - u, sh - 1 - v),
                    SKEncodedOrigin.BottomLeft => (u, sh - 1 - v),
                    SKEncodedOrigin.LeftTop => (v, u),
                    SKEncodedOrigin.RightTop => (sh - 1 - v, u),
                    SKEncodedOrigin.RightBottom => (sh - 1 - v, sw - 1 - u),
                    SKEncodedOrigin.LeftBottom => (v, sw - 1 - u),
                    _ => (u, v),
                };
                stored.SetPixel(u, v, want[x, y]);
            }
        string dir = Path.Combine(Path.GetTempPath(), "tufty-studio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "o.jpg");
        File.WriteAllBytes(path, JpegWithOrientation(stored, origin));

        var px = Pixels.Load(path);
        Assert.Equal((48, 32), (px.W, px.H));                     // 存的时候放大了 16 倍
        for (int x = 0; x < 3; x++)
            for (int y = 0; y < 2; y++)
            {
                int i = ((y * 16 + 8) * 48 + x * 16 + 8) * 4;
                var c = want[x, y];
                Assert.True(Math.Abs(px.Data[i] - c.Red) < 60 && Math.Abs(px.Data[i + 1] - c.Green) < 60 && Math.Abs(px.Data[i + 2] - c.Blue) < 60,
                    $"{origin} ({x},{y})：读到 {px.Data[i]},{px.Data[i + 1]},{px.Data[i + 2]}，应该是 {c}");
            }
    }

    /// 存成 JPEG（质量 100），再在文件头后面塞一段只写了「方向」的 EXIF
    static byte[] JpegWithOrientation(SKBitmap b, SKEncodedOrigin origin)
    {
        // 放大 16 倍再存，免得 JPEG 把 1 像素的颜色糊掉
        using var big = new SKBitmap(b.Width * 16, b.Height * 16, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (int x = 0; x < big.Width; x++) for (int y = 0; y < big.Height; y++) big.SetPixel(x, y, b.GetPixel(x / 16, y / 16));
        using var img = SKImage.FromBitmap(big);
        var jpg = img.Encode(SKEncodedImageFormat.Jpeg, 100).ToArray();
        // APP1 Exif：大端 TIFF，一个 IFD，一项 Orientation(0x0112, SHORT, 1)
        byte[] tiff = [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8,
                       0, 1,
                       0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)origin, 0, 0,
                       0, 0, 0, 0];
        byte[] exif = [.. "Exif"u8, 0, 0, .. tiff];
        int len = exif.Length + 2;
        byte[] app1 = [0xFF, 0xE1, (byte)(len >> 8), (byte)len, .. exif];
        return [jpg[0], jpg[1], .. app1, .. jpg[2..]];
    }
}
