using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 桌宠的样子（一副骨架一种画法，Mac 版 PetRig）：坐标原点 = 脚底中心，y 朝上，单位是点
public interface IPetLook : IDisposable
{
    /// 头部区域（相对脚底），用来判断「摸头」、气泡放在哪
    Box HeadRect { get; }
    /// 身子能点到的地方（相对脚底）
    Box HitRect { get; }
    /// 在 canvas 上画一帧。feet = 脚底在画布上的像素位置，unit = 一个点几个像素
    void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s);
    /// 有表情图时，上一帧画的是第几张（Mac faceShown）；没有表情图是 null
    int? FaceShown { get; }
    /// 上一帧身子那层的变换（点、y 向上 → 画布像素，含弹跳、转身、挤压）：拿在手上的道具跟着它（Mac rig.root）
    SKMatrix Root { get; }
    /// 道具拿在哪（Mac propSpot）
    PropSpot SpotFor(PropKind k) => PropSpots.Default(this, k);
    /// 戴的帽子、眼镜、脖子上的（Mac setOutfit）；下一帧开始画
    Outfit Outfit { get; set; }
    /// 上一帧真的戴上了的（没找到眼睛就戴不了眼镜）
    Outfit OutfitShown { get; }
}

/// 头图（或纸片人的全身照）缩到屏幕大小的贴图。有表情图时 9 张各缩一张，用到哪张才缩哪张；缩放变了全部重来
public sealed class FaceSprites : IDisposable
{
    readonly SKImage image;
    readonly FaceFrames? face;
    readonly SKImage?[] cache = new SKImage?[9];
    readonly SKPaint paint = new() { IsAntialias = true };
    int width = -1, height = -1;

    public FaceSprites(SKImage image, FaceFrames? face)
    {
        this.image = image;
        // 表情图要和头图一样大才对得上（换了头图、表情图还是旧的就不用）
        this.face = face != null && face.Images[0].Width == image.Width && face.Images[0].Height == image.Height ? face : null;
    }

    public bool HasFace => face != null;

    /// 原图（index = 0）或第 index 张表情图
    public SKImage Source(int index) => face == null || index == 0 ? image : face.Images[index];

    /// 第 index 张表情，缩成 width × height 像素
    public SKImage Get(int index, int width, int height)
    {
        width = Math.Max(1, width); height = Math.Max(1, height);
        if (width != this.width || height != this.height)
        {
            Clear();
            this.width = width; this.height = height;
        }
        if (face == null) index = 0;
        if (cache[index] is { } done) return done;
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Transparent);
        s.Canvas.DrawImage(Source(index), SKRect.Create(0, 0, width, height), new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        return cache[index] = s.Snapshot();
    }

    void Clear()
    {
        for (int i = 0; i < cache.Length; i++) { cache[i]?.Dispose(); cache[i] = null; }
    }

    public void Dispose()
    {
        Clear();
        paint.Dispose();
    }
}

/// 颜色小工具（Mac Tone）
public static class Tone
{
    public static readonly Rgb White = new(1, 1, 1), Black = new(0, 0, 0);

    public static double Luminance(Rgb c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
    public static double Distance(Rgb a, Rgb b) =>
        Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));
    public static Rgb Mix(Rgb a, Rgb b, double t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    /// 加（k > 1）减饱和度，明暗不变
    public static Rgb Vivid(Rgb c, double k)
    {
        double l = Luminance(c);
        double F(double v) => Math.Clamp(l + (v - l) * k, 0, 1);
        return new(F(c.R), F(c.G), F(c.B));
    }
    /// 线稿颜色：深色用偏亮的线，浅色用加深的线
    public static Rgb Line(Rgb c) => Luminance(c) < 0.22 ? Mix(c, White, 0.38) : Mix(c.Scaled(0.62), Black, 0.08);

    /// HSV 饱和度 0...1（黑白灰接近 0）
    public static double Saturation(Rgb c)
    {
        double mx = Math.Max(c.R, Math.Max(c.G, c.B)), mn = Math.Min(c.R, Math.Min(c.G, c.B));
        return mx <= 0 ? 0 : (mx - mn) / mx;
    }
    /// 黑白灰（看不出是什么颜色）：很灰，或者很暗（Mac RGB.isNeutral）
    public static bool IsNeutral(Rgb c) => Saturation(c) < 0.18 || Math.Max(c.R, Math.Max(c.G, c.B)) < 0.22;

    /// CGColor 一样：0…1 → 0…255 四舍五入
    public static SKColor Sk(this Rgb c, double alpha = 1) =>
        new(B(c.R), B(c.G), B(c.B), B(alpha));
    public static SKColor Gray(double g, double alpha = 1) => new(B(g), B(g), B(g), B(alpha));
    static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}

/// 画「贴纸风」身体部件的共用工具（Mac StickerArt）：彩色本体 + 往外加粗一圈的白色贴纸底，和照片头的白边一个风格。
/// 所有身体（Q版人、猫、团子）都用它，所以描边粗细、线稿粗细、投影处处一致
public static class StickerArt
{
    public const float Outline = 3.2f;       // 白色描边宽度
    public const float Line = 1.3f;          // 内部线稿宽度
    public const double ShadowOpacity = 0.22, ShadowDown = 0.8, ShadowRadius = 1.4;

    public static SKPath Path(Action<SKPathBuilder> build)
    {
        using var b = new SKPathBuilder();
        build(b);
        return b.Detach();
    }
    public static SKPath Oval(float x, float y, float w, float h) => Path(b => b.AddOval(SKRect.Create(x, y, w, h)));
    public static SKPath RoundRect(float x, float y, float w, float h, float r) =>
        Path(b => b.AddRoundRect(new SKRoundRect(SKRect.Create(x, y, w, h), r, r)));

    // 后台生成贴纸与舞台渲染可能同时修改颜色、笔宽和着色器，画笔只在本线程复用。
    [ThreadStatic] static SKPaint? localFill;
    static SKPaint fill => localFill ??= new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    [ThreadStatic] static SKPaint? localStroke;
    static SKPaint stroke => localStroke ??= new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };

    public static void Fill(SKCanvas c, SKPath p, SKColor color) { fill.Color = color; c.DrawPath(p, fill); }
    public static void FillRect(SKCanvas c, SKRect r, SKColor color) { fill.Color = color; c.DrawRect(r, fill); }
    public static void FillOval(SKCanvas c, SKRect r, SKColor color) { fill.Color = color; c.DrawOval(r, fill); }
    public static void Stroke(SKCanvas c, SKPath p, SKColor color, float width = Line)
    {
        stroke.Color = color; stroke.StrokeWidth = width;
        c.DrawPath(p, stroke);
    }
    /// 一段段线（move / line），线头是圆的
    public static void Lines(SKCanvas c, SKColor color, float width, params (float x1, float y1, float x2, float y2)[] segs)
    {
        stroke.Color = color; stroke.StrokeWidth = width;
        foreach (var (x1, y1, x2, y2) in segs) c.DrawLine(x1, y1, x2, y2, stroke);
    }
    public static void StrokePolyline(SKCanvas c, SKColor color, float width, params SKPoint[] pts)
    {
        using var p = Path(b => { b.MoveTo(pts[0]); foreach (var q in pts.Skip(1)) b.LineTo(q); });
        Stroke(c, p, color, width);
    }

    /// 在 path 里面从上到下铺渐变（y 朝上：上面是 top）
    public static void Gradient(SKCanvas c, SKPath p, SKColor top, SKColor bottom)
    {
        var box = p.Bounds;
        c.Save();
        c.ClipPath(p, antialias: true);
        LinearDown(c, box, top, bottom);
        c.Restore();
    }

    /// 在 box 里从上到下铺渐变（已经裁好时用）
    public static void LinearDown(SKCanvas c, SKRect box, SKColor top, SKColor bottom)
    {
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, box.Bottom), new SKPoint(0, box.Top), [top, bottom], null, SKShaderTileMode.Clamp);
        fill.Color = SKColors.Black;      // 不透明：渐变会乘上画笔自己的透明度
        fill.Shader = shader;
        c.DrawRect(box, fill);
        fill.Shader = null;
    }

    /// 头在身体上投下的软影子（以 center 为中心的扁椭圆）
    public static void NeckShadow(SKCanvas c, SKPoint center, float radius = 30, bool photo = false)
    {
        c.Save();
        c.Translate(center.X, center.Y);
        c.Scale(1, photo ? .5f : .42f);
        var shade = photo ? new SKColor(82, 36, 28, 89) : new SKColor(0, 0, 0, 61);
        using var g = SKShader.CreateRadialGradient(new SKPoint(0, 0), radius, [shade, photo ? shade.WithAlpha(0) : SKColors.Transparent], null, SKShaderTileMode.Clamp);
        fill.Color = SKColors.Black;
        fill.Shader = g;
        c.DrawCircle(0, 0, radius, fill);
        fill.Shader = null;
        c.Restore();
    }

    /// 一小块柔和的暖色影子（下巴落在脖子上、袖口落在手背上）
    public static void SoftShadow(SKCanvas c, SKPoint center, float width, float height, double alpha)
    {
        SKColor Shade(double k) => new Rgb(0.24, 0.09, 0.08).Sk(alpha * k);
        c.Save();
        c.Translate(center.X, center.Y);
        c.Scale(1, height / width);
        using var g = SKShader.CreateRadialGradient(new SKPoint(0, 0), width, [Shade(1), Shade(0.55), Shade(0)], [0, 0.55f, 1], SKShaderTileMode.Clamp);
        fill.Color = SKColors.Black;
        fill.Shader = g;
        c.DrawCircle(0, 0, width, fill);
        fill.Shader = null;
        c.Restore();
    }

    public static SKRect Bounds(IEnumerable<SKPath> paths)
    {
        SKRect r = SKRect.Empty; bool first = true;
        foreach (var p in paths) { if (first) { r = p.Bounds; first = false; } else r.Union(p.Bounds); }
        return r;
    }
}

/// 一组贴纸部件（Mac StickerPart + StickerBody）：每个部件先画成三张小图（白底、彩色本体、投影），
/// 每帧只是把小图挪一挪、转一转。白底一组叠在所有彩色部件下面，所以描边是一整圈连起来的
public sealed class StickerParts : IDisposable
{
    /// 一张部件图：image 按「点 × 缩放 × 2」画，rect 是它在部件坐标里（点、y 朝上）占的范围
    sealed record Sprite(SKImage Image, SKRect Rect);

    /// 一个部件：几条路径（白底按它们往外加粗）+ 上色的画法（部件自己的坐标，原点 = 支点）。
    /// Variants > 1：同一个轮廓有几种画法（内置团子的十二种表情），白底和投影共用，彩色图用到哪种才画哪种
    public sealed record Part(SKPath[] Paths, Action<SKCanvas, int> PaintVariant, int Variants = 1, float Pad = StickerArt.Line)
    {
        public Part(SKPath[] paths, Action<SKCanvas> paint) : this(paths, (c, _) => paint(c)) { }
    }

    readonly Part[] parts;
    readonly Sprite?[] whites, shades;
    readonly Sprite?[][] colors;
    readonly int[] drawOrder;
    double spriteUnit = -1;
    public bool Photo { get; init; }
    float TextureScale(double unit) => Math.Max(Photo ? 3 : 0, (float)unit * 2);
    static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);
    readonly SKPaint spritePaint = new() { IsAntialias = true };
    readonly SKPaint shadeLayer = new() { Color = SKColors.Black.WithAlpha((byte)Math.Round(StickerArt.ShadowOpacity * 255)) };
    readonly SKPaint whitePaint = new()
    {
        Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = StickerArt.Outline * 2,
        StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
    };

    /// parts 从后往前排
    public StickerParts(params Part[] parts)
    {
        this.parts = parts;
        whites = new Sprite?[parts.Length]; shades = new Sprite?[parts.Length];
        colors = [.. parts.Select(p => new Sprite?[Math.Max(1, p.Variants)])];
        drawOrder = new int[parts.Length];
    }

    public int Count => parts.Length;
    public SKRect Bounds(int i) => StickerArt.Bounds(parts[i].Paths);

    /// 画一帧：root = 脚底坐标（点、y 朝上）→ 画布的变换；place[i] = 部件 i 摆在哪（部件坐标 → 脚底坐标）。
    /// variant[i] = 部件 i 用第几种画法；z[i] 小的彩色图先画（Mac zPosition，相同时按原顺序）；
    /// after(i, 部件 i 的变换)：画完部件 i 的彩色图以后接着画（戴在头上的装扮）
    public void Draw(SKCanvas c, SKMatrix root, SKMatrix[] place, bool[] shown, double unit,
                     int[]? variant = null, int[]? z = null, Action<int, SKMatrix>? after = null, int[]? sources = null)
    {
        Ensure(unit);
        // 左右臂各占一个关节，共享同一组三种手型的白底、投影和彩色图。
        int count = sources?.Length ?? parts.Length;
        float u = (float)unit;
        // 投影只在身子这一块上算
        SKRect layer = SKRect.Empty; bool any = false;
        for (int i = 0; i < count; i++)
        {
            if (!shown[i]) continue;
            var r = root.PreConcat(place[i]).MapRect(whites[sources?[i] ?? i]!.Rect);
            if (!any) { layer = r; any = true; } else layer.Union(r);
        }
        if (!any) return;
        layer.Inflate(4 * u, 4 * u);

        c.Save();
        c.ResetMatrix();
        // ① 投影：每个部件的投影事先模糊好，叠在一层里统一淡到 22%（和「整组白底一起投影」一样）
        c.SaveLayer(layer, shadeLayer);
        var down = SKMatrix.CreateTranslation(0, (float)(StickerArt.ShadowDown * u)).PreConcat(root);
        for (int i = 0; i < count; i++)
            if (shown[i]) Blit(c, down.PreConcat(place[i]), shades[sources?[i] ?? i]!);
        c.Restore();
        // ② 白色贴纸底一组
        for (int i = 0; i < count; i++)
            if (shown[i]) Blit(c, root.PreConcat(place[i]), whites[sources?[i] ?? i]!);
        // ③ 上色的本体
        for (int i = 0; i < count; i++) drawOrder[i] = i;
        if (z != null)
        {
            // 插入排序：稳定，部件只有十来个
            for (int i = 1; i < count; i++)
                for (int j = i; j > 0 && z[drawOrder[j]] < z[drawOrder[j - 1]]; j--)
                    (drawOrder[j], drawOrder[j - 1]) = (drawOrder[j - 1], drawOrder[j]);
        }
        foreach (int i in drawOrder.AsSpan(0, count))
        {
            if (!shown[i]) continue;
            var m = root.PreConcat(place[i]);
            Blit(c, m, Color(sources?[i] ?? i, variant == null ? 0 : variant[i]));
            if (after != null)
            {
                c.ResetMatrix();
                after(i, m);
            }
        }
        c.Restore();
    }

    Sprite Color(int i, int v)
    {
        var set = colors[i];
        v = Math.Clamp(v, 0, set.Length - 1);
        if (set[v] is { } done) return done;
        var p = parts[i];
        float k = TextureScale(spriteUnit);
        return set[v] = Make(p.Paths, p.Pad, k, c =>
        {
            c.Save();
            p.PaintVariant(c, v);
            c.Restore();
        });
    }

    void Blit(SKCanvas c, SKMatrix m, Sprite sp)
    {
        c.SetMatrix(m.PreConcat(SKMatrix.CreateScale(1, -1)));
        var r = sp.Rect;
        c.DrawImage(sp.Image, new SKRect(r.Left, -r.Bottom, r.Right, -r.Top), Sampling, spritePaint);
    }

    internal void PreparePhoto() => Ensure(1);

    void Ensure(double unit)
    {
        if (spriteUnit >= 0 && TextureScale(unit) == TextureScale(spriteUnit)) return;
        Free();
        spriteUnit = unit;
        float k = TextureScale(unit);
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (Photo) Color(i, 0);
            whites[i] = Make(p.Paths, StickerArt.Outline, k, c => { foreach (var path in p.Paths) c.DrawPath(path, whitePaint); });
            // 投影：白底的形状涂黑、模糊 0.7 点（Mac 投影半径 1.4 ≈ 高斯 σ 0.7）
            shades[i] = Make(p.Paths, StickerArt.Outline + 2.5f, k, c =>
            {
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.7f);
                using var black = new SKPaint
                {
                    Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = StickerArt.Outline * 2,
                    StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round, MaskFilter = blur,
                };
                foreach (var path in p.Paths) c.DrawPath(path, black);
            });
        }
    }

    static Sprite Make(SKPath[] paths, float pad, float k, Action<SKCanvas> draw)
    {
        var b = StickerArt.Bounds(paths);
        b.Inflate(pad + 1, pad + 1);
        var info = new SKImageInfo(Math.Max(1, (int)Math.Ceiling(b.Width * k)), Math.Max(1, (int)Math.Ceiling(b.Height * k)), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        var c = s.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(k, -k);                         // 点、y 朝上 → 图片像素
        c.Translate(-b.Left, -b.Bottom);
        draw(c);
        return new Sprite(s.Snapshot(), new SKRect(b.Left, b.Bottom - info.Height / k, b.Left + info.Width / k, b.Bottom));
    }

    void Free()
    {
        for (int i = 0; i < parts.Length; i++)
        {
            whites[i]?.Image.Dispose(); shades[i]?.Image.Dispose();
            whites[i] = shades[i] = null;
            for (int v = 0; v < colors[i].Length; v++) { colors[i][v]?.Image.Dispose(); colors[i][v] = null; }
        }
    }

    public void Dispose()
    {
        Free();
        foreach (var p in parts) foreach (var path in p.Paths) path.Dispose();
        spritePaint.Dispose(); shadeLayer.Dispose(); whitePaint.Dispose();
    }
}

/// 照片里抠出的头（Mac HeadLayer）：按最大 128×124 等比放，绕脖子（头的底边中点）转
public sealed class HeadArt : IDisposable
{
    readonly SKImage image;
    readonly bool owns;
    readonly FaceSprites sprites;
    public readonly double Scale;
    public double Width => image.Width * Scale;
    public double Height => image.Height * Scale;
    readonly SKPaint paint = new() { IsAntialias = true };
    readonly Dressing dressing = new(0.72);
    readonly FaceAnchors? anchors;
    /// 戴的东西（挂在头上，跟着头转）
    public Outfit Outfit = new();
    public Outfit OutfitShown => dressing.Shown;

    /// image = null：画出来的蘑菇头（默认团子）；face = 照片头的 9 张表情图
    public HeadArt(SKImage? image, FaceFrames? face = null, double maxW = 128, double maxH = 124, bool cat = false)
    {
        owns = image == null;
        if (cat && !owns) ear = PhotoDetails.Ears();
        this.image = image ?? MochiPainter.DefaultHead();
        Scale = Math.Min(maxW / this.image.Width, maxH / this.image.Height);
        sprites = new FaceSprites(this.image, image == null ? null : face);
        anchors = sprites.HasFace ? face!.Anchors : null;
    }

    readonly SKImage? ear;
    public SKImage Image => image;
    /// 上一帧画的是第几张表情（Mac HeadLayer.faceShown）
    public int? FaceShown { get; private set; }

    /// 头部区域（脖子在 neckY）
    public Box Rect(double neckY) => new(-Width / 2, neckY, Width / 2, neckY + Height);

    /// root：脚底坐标 → 画布；脖子在 (0, neckY)，绕它转 tilt；s 决定换哪张表情（眨眼、闭眼睡觉、嚼、说话……）
    public void Draw(SKCanvas c, SKMatrix root, double neckY, double tilt, double unit, in RigState s)
    {
        int k = sprites.HasFace ? Expression.Index(s) : 0;
        FaceShown = sprites.HasFace ? k : null;
        // 照片至少三倍逻辑尺寸，高 DPI 保留原有超采样。
        double px = Scale * Math.Max(owns ? 0 : 3, unit * 2);
        var sprite = sprites.Get(k, (int)Math.Ceiling(image.Width * px), (int)Math.Ceiling(image.Height * px));
        c.Save();
        c.SetMatrix(root.PreConcat(SKMatrix.CreateTranslation(0, (float)neckY)).PreConcat(SKMatrix.CreateRotation((float)tilt)).PreConcat(SKMatrix.CreateScale(1, -1)));
        float w = (float)Width, h = (float)Height;
        if (ear != null && Outfit.Hat == null)
            c.DrawImage(ear, SKRect.Create(-w / 2, -1.04f * h, w, .48f * h),
                new SKSamplingOptions(SKFilterMode.Linear), paint);
        c.DrawImage(sprite, SKRect.Create(-w / 2, -h, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
        c.Restore();
        // 装扮：照片左下角为原点，y 向上
        var photo = root.PreConcat(SKMatrix.CreateTranslation(0, (float)neckY)).PreConcat(SKMatrix.CreateRotation((float)tilt)).PreConcat(SKMatrix.CreateTranslation(-w / 2, 0));
        dressing.Draw(c, photo, image, Scale, anchors, Outfit, unit);
    }

    public void Dispose()
    {
        sprites.Dispose();
        dressing.Dispose();
        paint.Dispose();
        ear?.Dispose();
        if (owns) image.Dispose();
    }
}

/// 整个桌宠的大致轮廓（Mac Figure）：侧躺、打滚时绕中心转，再上下挪一挪让最低点刚好贴地
public sealed class Figure
{
    readonly SKPoint[] points;
    /// 绕着转的中心高度（整个轮廓上下的中间）
    public readonly float Center;

    /// head：头图和它摆在哪（用图里不透明的部分当轮廓）；body：身子的范围（脚底在 y = 0）
    public Figure(SKImage? head, Box headRect, SKRect body, float? feetHalfWidth = null)
    {
        var pts = new List<SKPoint> { new(-feetHalfWidth ?? body.Left, 0), new(feetHalfWidth ?? body.Right, 0),
            new(body.Left, body.Bottom), new(body.Right, body.Bottom) };
        if (feetHalfWidth.HasValue)
        {
            pts.Add(new(body.Left, body.MidY));
            pts.Add(new(body.Right, body.MidY));
        }
        if (head != null) pts.AddRange(Outline(head, headRect));
        points = [.. pts];
        Center = (points.Min(q => q.Y) + points.Max(q => q.Y)) / 2;
    }

    /// 图里不透明部分的边缘点（缩到 48 格以内扫一遍，每行最左最右、每列最上最下），放到 rect 里
    static List<SKPoint> Outline(SKImage img, Box rect)
    {
        const int n = 48;
        int w = Math.Max(1, Math.Min(n, img.Width)), h = Math.Max(1, Math.Min(n, img.Height));
        var pts = new List<SKPoint>();
        using var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Transparent);
            c.DrawImage(img, SKRect.Create(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        }
        bool Solid(int x, int y) => bmp.GetPixel(x, y).Alpha > 64;          // y = 0 是最上面一行
        SKPoint Pt(int x, int y) => new((float)(rect.MinX + (x + 0.5) / w * rect.Width), (float)(rect.MaxY - (y + 0.5) / h * rect.Height));
        for (int y = 0; y < h; y++)
        {
            int l = Enumerable.Range(0, w).FirstOrDefault(x => Solid(x, y), -1);
            if (l < 0) continue;
            int r = Enumerable.Range(0, w).Last(x => Solid(x, y));
            pts.Add(Pt(l, y)); pts.Add(Pt(r, y));
        }
        for (int x = 0; x < w; x++)
        {
            int t = Enumerable.Range(0, h).FirstOrDefault(y => Solid(x, y), -1);
            if (t < 0) continue;
            int b = Enumerable.Range(0, h).Last(y => Solid(x, y));
            pts.Add(Pt(x, t)); pts.Add(Pt(x, b));
        }
        if (pts.Count == 0) { pts.Add(new((float)rect.MinX, (float)rect.MinY)); pts.Add(new((float)rect.MaxX, (float)rect.MaxY)); }
        return pts;
    }

    /// 绕中心转 angle，再上下挪一挪让最低点刚好贴地。angle = 0 时就是原样
    public SKMatrix Grounded(double angle, ReadOnlySpan<SKPoint> extra = default)
    {
        if (angle == 0) return SKMatrix.Identity;
        var turn = SKMatrix.CreateRotation((float)angle).PreConcat(SKMatrix.CreateTranslation(0, -Center));
        float low = points.Min(q => turn.MapPoint(q).Y);
        foreach (var q in extra) low = Math.Min(low, turn.MapPoint(q).Y);
        return SKMatrix.CreateTranslation(0, -low).PreConcat(turn);
    }
}

/// 换造型、换照片时重新做一个样子（Mac RigFactory）
public static class PetLooks
{
    /// 默认团子（没有照片）用的颜色
    public static readonly Rgb DefaultShirt = PetDefaults.Shirt, DefaultSkin = PetDefaults.Skin;

    /// 默认团子画出来的头（C 版笑脸，带白色贴纸边）：App 图标、找不到造型时用
    public static SKImage DefaultHead() => MochiPainter.DefaultHead();

    /// 内置团子穿某套造型时的头像（托盘、聊天、详情、新建、引导统一用这一张；六套各缓存一张）
    public static SKImage DefaultAvatar(PetStyle style) => DangoHeads.Avatar(style);

    /// 做一个样子（Mac RigFactory.make）。dango = 内置团子（Mac PetAssets.isDango）：由调用的人明确告诉，
    /// 不按「有没有照片」「找没找到脸」去猜。照片桌宠：body = 抠好的全身（纸片人用），没有就用头；
    /// face = 头的表情图，bodyFace = 全身照的表情图（纸片人用）
    public static IPetLook Make(PetStyle style, SKImage? head, Rgb shirt, Rgb skin, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null, bool dango = false)
    {
        var s = BodyCatalog.Known(style);
        if (dango) return new DangoLook(s);
        if (s == PetStyle.Hoodie || s == PetStyle.Suit || s == PetStyle.Uniform) return ChibiLook.Make(head, s, shirt, skin, face);
        if (s == PetStyle.Cat) return CatLook.Make(head, face);
        if (s == PetStyle.Paper) return body != null ? new PaperLook(body, bodyFace) : new PaperLook(head, face);
        return new MochiPainter(head, face, shirt);
    }
}

/// 界面里用的「全身照」（Mac Portrait）：某种造型站着不动的一帧，透明底，裁到刚好包住桌宠
public static class Portrait
{
    /// scale = 像素倍数（界面上按 1/scale 显示就是桌面上的实际大小）
    public static SKImage? Render(IPetLook look, int scale = 3)
    {
        const int cw = 260, ch = 260;
        const float feetX = 130, feetY = 236;       // 脚底离画布上边
        var info = new SKImageInfo(cw * scale, ch * scale, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Transparent);
        // 和样张一样的时刻：站着、朝右、轻轻呼吸
        look.Draw(surface.Canvas, new SKPoint(feetX * scale, feetY * scale), scale,
            new RigState { Mode = PetMode.Idle, T = 0.45, ModeTime = 0.1, Facing = 1, Squash = 1, Reveal = 1 });
        using var full = surface.Snapshot();
        return Trimmed(full, 2 * scale);
    }

    /// 裁掉四周全透明的部分（留一点边，阴影不会被切掉）
    public static SKImage? Trimmed(SKImage img, int margin = 0)
    {
        // 直接读像素内存（逐个 GetPixel 太慢：详情页一次要画 7 张 780×780 的）
        int w = img.Width, h = img.Height, minX = w, minY = h, maxX = -1, maxY = -1;
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (!img.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0)) return img.Subset(SKRectI.Create(0, 0, w, h));
        var px = bmp.GetPixelSpan();
        int stride = bmp.RowBytes;
        for (int y = 0; y < h; y++)
        {
            var row = px.Slice(y * stride, w * 4);
            for (int x = 3; x < row.Length; x += 4)
                if (row[x] > 8)
                {
                    int cx = x >> 2;
                    if (cx < minX) minX = cx;
                    if (cx > maxX) maxX = cx;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        }
        if (maxX < minX || maxY < minY) return null;     // 什么都没画出来
        var r = SKRectI.Create(minX - margin, minY - margin, maxX - minX + 1 + 2 * margin, maxY - minY + 1 + 2 * margin);
        r.Intersect(SKRectI.Create(0, 0, w, h));
        return img.Subset(r);
    }
}

public static class BoxTilt
{
    /// 躺下、打滚时整个身子转了：框也跟着转，取转完以后包住它的框（Mac CGRect.applying）
    public static Box Tilted(this Box b, SKMatrix m)
    {
        if (m.IsIdentity) return b;
        var r = m.MapRect(new SKRect((float)b.MinX, (float)b.MinY, (float)b.MaxX, (float)b.MaxY));
        return new Box(r.Left, r.Top, r.Right, r.Bottom);
    }
}
