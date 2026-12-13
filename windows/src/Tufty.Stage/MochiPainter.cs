using Tufty.Core;
using SkiaSharp;

namespace Tufty.Stage;

/// 画一帧需要知道的状态（Mac 版 RigState 里团子用得到的那些）
public struct RigState
{
    public double T;            // 一直在走的时钟（秒）
    public PetMode Mode;
    public double ModeTime;     // 进入这个状态多久了
    public double WalkPhase;
    public double Facing;
    public double Squash;
    public double Swing;
    public bool Perched;        // 坐在窗口顶边上

    public readonly double Ease(double seconds) => Math.Min(1, ModeTime / seconds) is var k ? k * k * (3 - 2 * k) : 0;
}

/// 团子身体的姿势（Mac 版 MochiPose）
public struct MochiPose
{
    public double Sx = 1, Sy = 1;            // 身子以底部为支点伸缩
    public double HandL, HandR;              // 小手绕身子侧边转（左手正数 = 往上抬）
    public double FootL, FootR;              // 小脚抬起
    public MochiPose() { }
}

/// 默认团子（还没上传照片时的样子）：画出来的蘑菇头 + 软乎乎的团子身体。
///
/// 照着 Mac 版 MochiBodyPainter + MochiRig + DefaultPet 翻的：坐标、颜色、线宽、高光、腮红都一样。
/// 坐标原点 = 脚底中心，y 朝上，单位是「点」；画的时候乘上缩放
public sealed class MochiPainter : IDisposable
{
    public const double NeckY = 34, RadiusX = 29, RadiusY = 25;
    static readonly (double X, double Y) Center = (0, 27), BodyPivot = (0, 3);
    const float Outline = 3.2f, Line = 1.3f;

    /// 画布大小（点）和脚底在画布里的位置：头顶、跳起来、坐着垂下的小脚都放得下
    public const double CanvasW = 200, CanvasH = 220, FeetFromLeft = 100, FeetFromTop = 196;

    // 颜色：默认的衬衫色是蓝的 → 团子用「天空蓝」（Mac 版 pastel()）
    static readonly SKColor Sky = Rgb(0.79, 0.89, 0.99);
    readonly SKColor top, bottom, line, blush;

    readonly SKPath body = BodyPath(), handL = HandPath(-1), handR = HandPath(1), footL = FootPath(-1), footR = FootPath(1);
    readonly SKPaint whitePaint, linePaint, fillPaint, shadowLayer;
    readonly SKImage head;
    readonly bool ownsHead;
    /// 头在 300×300 画稿里贴纸图的大小（Mac：裁掉透明边 256×272，再加 16 的贴纸边）
    const float DrawnHeadW = 288, DrawnHeadH = 304;
    /// 头图的大小（画出来的蘑菇头，或者照片抠出来的头）
    readonly float HeadImgW, HeadImgH;
    /// 头按最大 128×124 等比放（Mac HeadLayer.set）
    public readonly double HeadScale;

    /// headImage：照片抠出来的头（带贴纸边）；null = 画出来的蘑菇头（默认团子）。头图归调用的人管，这里不释放
    public MochiPainter(SKImage? headImage = null)
    {
        top = Mix(Sky, SKColors.White, 0.25);
        bottom = Scale(Sky, 0.94);
        line = LineFor(Sky);
        blush = new SKColor(255, 140, 140, (byte)(0.35 * 255));
        whitePaint = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = Outline * 2, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        linePaint = new SKPaint { Color = line, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Line, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        shadowLayer = new SKPaint();
        ownsHead = headImage == null;
        head = headImage ?? DrawHeadImage();
        HeadImgW = headImage?.Width ?? DrawnHeadW;
        HeadImgH = headImage?.Height ?? DrawnHeadH;
        HeadScale = Math.Min(128 / HeadImgW, 124 / HeadImgH);
    }

    /// 头占的地方（点，相对脚底，y 朝上；Mac HeadLayer.rect）：摸头、点头用
    public Box HeadRect => new(-HeadImgW / 2 * HeadScale, NeckY, HeadImgW / 2 * HeadScale, NeckY + HeadImgH * HeadScale);
    /// 身子能点到的地方（Mac MochiRig.hitRect）
    public static Box HitRect => new(-34, 0, 34, NeckY + 8);

    public void Dispose()
    {
        foreach (var p in new[] { body, handL, handR, footL, footR }) p.Dispose();
        FreeSprites();
        shadowLayer.ImageFilter?.Dispose();
        whitePaint.Dispose(); linePaint.Dispose(); fillPaint.Dispose(); shadowLayer.Dispose(); spritePaint.Dispose(); if (ownsHead) head.Dispose();
    }

    static SKColor Rgb(double r, double g, double b) => new((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    static SKColor Mix(SKColor a, SKColor b, double t) =>
        new((byte)Math.Round(a.Red + (b.Red - a.Red) * t), (byte)Math.Round(a.Green + (b.Green - a.Green) * t), (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * t));
    static SKColor Scale(SKColor c, double f) =>
        new((byte)Math.Min(255, Math.Round(c.Red * f)), (byte)Math.Min(255, Math.Round(c.Green * f)), (byte)Math.Min(255, Math.Round(c.Blue * f)));
    /// 线稿颜色：深色用偏亮的线，浅色用加深的线（Mac Tone.line）
    static SKColor LineFor(SKColor c)
    {
        double lum = (0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue) / 255;
        return lum < 0.22 ? Mix(c, SKColors.White, 0.38) : Mix(Scale(c, 0.62), SKColors.Black, 0.08);
    }

    // MARK: 形状（和 Mac 版一样的贝塞尔曲线）

    static SKPath BodyPath()
    {
        // 底部压平一点的圆：坐在地上的团子
        float cx = (float)Center.X, cy = (float)Center.Y, rx = (float)RadiusX, ry = (float)RadiusY, flat = 2.5f;
        using var p = new SKPathBuilder();
        p.MoveTo(cx, cy + ry);
        p.CubicTo(cx + rx * 0.56f, cy + ry, cx + rx, cy + ry * 0.56f, cx + rx, cy);
        p.CubicTo(cx + rx, cy - ry * 0.55f, cx + rx * 0.85f, cy - ry + flat, cx + rx * 0.55f, cy - ry + flat);
        p.LineTo(cx - rx * 0.55f, cy - ry + flat);
        p.CubicTo(cx - rx * 0.85f, cy - ry + flat, cx - rx, cy - ry * 0.55f, cx - rx, cy);
        p.CubicTo(cx - rx, cy + ry * 0.56f, cx - rx * 0.56f, cy + ry, cx, cy + ry);
        p.Close();
        return p.Detach();
    }

    static SKPath Oval(SKRect r) { using var p = new SKPathBuilder(); p.AddOval(r); return p.Detach(); }
    /// 小手：一颗小圆，原点 = 长在身子上的地方
    static SKPath HandPath(float side) => Oval(SKRect.Create(side * 9 - 6, -5.5f, 12, 11));
    static SKPath FootPath(float side) => Oval(SKRect.Create(-7.5f + side * 1.5f, -4, 15, 8.5f));

    static (float x, float y) HandPivot(double side, MochiPose p) =>
        ((float)(side * (RadiusX - 8) * p.Sx), (float)(BodyPivot.Y + (20 - BodyPivot.Y) * p.Sy));
    static (float x, float y) FootPivot(double side, double lift, double sx) => ((float)(side * 11 * sx), (float)(4 + lift));

    // MARK: 姿势（Mac 版 MochiRig.update 里团子用得到的几种状态）

    public static (MochiPose pose, double tilt, double hop, double headDY, double lean) Pose(in RigState s)
    {
        double t = s.T, br = Math.Sin(t * 2.4);
        var p = new MochiPose();
        double tilt = 0, hop = 0, headDY = 0, lean = 0;
        switch (s.Mode)
        {
            case PetMode.Idle:
                p.Sy = 1 + br * 0.035; p.Sx = 1 - br * 0.02;
                p.HandL = br * 0.12; p.HandR = br * 0.12;
                tilt = Math.Sin(t * 0.9) * 0.05;
                break;
            case PetMode.Walking:
            {
                // 一蹦一蹦：离地时拉长，落地时压扁
                double ph = s.WalkPhase * 0.5, up = Math.Abs(Math.Sin(ph));
                hop = up * 11;
                double contact = Math.Max(0, 1 - up * 2.2);
                p.Sy = 1 - contact * 0.12 + up * 0.05; p.Sx = 1 + contact * 0.1 - up * 0.03;
                p.HandL = 0.3 + up * 0.5; p.HandR = 0.3 + up * 0.5;
                p.FootL = up * 2; p.FootR = up * 2;
                tilt = -s.Facing * 0.06 + Math.Sin(ph * 2) * 0.04;
                break;
            }
            case PetMode.Dragging:
            {
                // 被拎起来：拉成长条，小手小脚晃
                double w = Math.Sin(t * 10);
                p.Sy = 1.12; p.Sx = 0.9;
                p.HandL = 0.9 + w * 0.3; p.HandR = 0.9 - w * 0.3;
                p.FootL = -2 + w; p.FootR = -2 - w;
                tilt = -s.Swing * 0.35;
                break;
            }
            case PetMode.Falling:
            {
                double w = Math.Sin(t * 14);
                p.Sy = 1.08; p.Sx = 0.94;
                p.HandL = 1.6 + w * 0.2; p.HandR = 1.6 - w * 0.2;
                break;
            }
            case PetMode.Sitting:
            {
                double e = s.Ease(0.3);
                p.Sy = 1 - 0.07 * e + br * 0.03; p.Sx = 1 + 0.05 * e - br * 0.02;
                p.HandL = -0.2 + br * 0.08; p.HandR = -0.2 + br * 0.08;
                tilt = Math.Sin(t * 0.8) * 0.06;
                if (s.Perched)
                {
                    // 坐在窗口顶边上：身子往下沉一点，两只小脚垂下来轮流晃
                    hop = -9 * e;
                    double k = Math.Sin(t * 3.2);
                    p.FootL = (-7 + k * 3) * e; p.FootR = (-7 - k * 3) * e;
                }
                break;
            }
        }
        return (p, tilt, hop, headDY, lean);
    }

    /// 在 canvas 上画一帧。feet = 脚底在画布上的像素位置，unit = 一个点几个像素
    public void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s)
    {
        var (p, tilt, hop, headDY, lean) = Pose(s);
        float u = (float)unit;

        c.Save();
        c.Translate(feet.X, feet.Y);
        c.Scale(u, -u);                                    // 从这里起是「点」、y 朝上（和 Mac 一样）
        c.Translate(0, (float)hop);
        c.RotateRadians((float)lean);
        c.Scale((float)(2 - s.Squash), (float)s.Squash);
        var root = c.TotalMatrix;

        // 每个部件的摆放：(路径, 变换)，从后往前
        var bt = SKMatrix.CreateTranslation((float)BodyPivot.X, (float)BodyPivot.Y)
            .PreConcat(SKMatrix.CreateScale((float)p.Sx, (float)p.Sy))
            .PreConcat(SKMatrix.CreateTranslation((float)-BodyPivot.X, (float)-BodyPivot.Y));
        var (hlx, hly) = HandPivot(-1, p); var (hrx, hry) = HandPivot(1, p);
        var (flx, fly) = FootPivot(-1, p.FootL, p.Sx); var (frx, fry) = FootPivot(1, p.FootR, p.Sx);
        matrices[0] = SKMatrix.CreateTranslation(flx, fly);
        matrices[1] = SKMatrix.CreateTranslation(frx, fry);
        matrices[2] = bt;
        matrices[3] = SKMatrix.CreateTranslation(hlx, hly).PreConcat(SKMatrix.CreateRotation((float)-p.HandL));
        matrices[4] = SKMatrix.CreateTranslation(hrx, hry).PreConcat(SKMatrix.CreateRotation((float)p.HandR));
        if (UseSprites) EnsureSprites(unit);

        // ① 白色贴纸底一组（带淡淡的投影），所以描边是一整圈连起来的
        c.Save();
        c.ResetMatrix();
        if (shadowUnit != unit)
        {
            shadowLayer.ImageFilter?.Dispose();
            shadowLayer.ImageFilter = SKImageFilter.CreateDropShadow(0, 0.8f * u, 0.7f * u, 0.7f * u, new SKColor(0, 0, 0, (byte)(0.22 * 255)));
            shadowUnit = unit;
        }
        // 投影只在身子这一小块（不是整张画布）上算：画布 200×220 点，身子连小手小脚不到 110×95 点
        var layerBounds = root.MapRect(new SKRect(-55, -22, 55, 75));
        layerBounds.Inflate(4 * u, 4 * u);
        if (Shadow) c.SaveLayer(layerBounds, shadowLayer);
        c.SetMatrix(root);
        for (int i = 0; i < 5; i++)
        {
            c.Save(); c.Concat(matrices[i]);
            if (UseSprites) DrawSprite(c, whites[i]!); else c.DrawPath(parts[i], whitePaint);
            c.Restore();
        }
        if (Shadow) c.Restore();
        c.Restore();

        // ② 上色的本体
        for (int i = 0; i < 5; i++)
        {
            c.Save(); c.Concat(matrices[i]);
            if (UseSprites) DrawSprite(c, colors[i]!); else DrawColored(c, parts[i], i == 2);
            c.Restore();
        }

        // ③ 头：脖子跟着身子顶部走（身子压扁时头往下沉），绕脖子转
        double neck = BodyPivot.Y + (NeckY - BodyPivot.Y) * p.Sy;
        c.Save();
        c.Translate(0, (float)(neck + headDY));
        c.RotateRadians((float)tilt);
        float hs = (float)HeadScale;
        var headRect = SKRect.Create(-HeadImgW / 2 * hs, -HeadImgH * hs, HeadImgW * hs, HeadImgH * hs);
        c.Scale(1, -1);                                    // 回到图片的 y 朝下
        if (UseSprites) c.DrawImage(headSprite!, headRect, Sampling, spritePaint);
        else c.DrawImage(head, headRect, new SKSamplingOptions(SKCubicResampler.Mitchell), spritePaint);
        c.Restore();

        c.Restore();
    }

    // MARK: 贴图（和 Mac 版一样：每个部件先画成一张小图，每帧只是把小图挪一挪、转一转，不用每帧重新画曲线和渐变）

    /// 一张部件图：image 是按「点 × 缩放 × 2」画的，rect 是它在部件坐标里（点、y 朝上）占的范围
    sealed record Sprite(SKImage Image, SKRect Rect);

    /// false = 每帧直接画曲线（慢，只用来和贴图对比，确认贴图没画走样）
    public bool UseSprites = true;
    /// false = 不画贴纸底下的投影（只用来量投影花多少时间）
    public bool Shadow = true;
    /// 部件图比屏幕上多画几倍（缩放、转动时边缘也清楚）
    const float Supersample = 2;
    static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    readonly SKMatrix[] matrices = new SKMatrix[5];
    SKPath[] parts => partsCache ??= [footL, footR, body, handL, handR];
    SKPath[]? partsCache;
    readonly Sprite?[] whites = new Sprite?[5], colors = new Sprite?[5];
    SKImage? headSprite;
    double spriteUnit = -1, shadowUnit = -1;
    readonly SKPaint spritePaint = new() { IsAntialias = true };

    void EnsureSprites(double unit)
    {
        if (unit == spriteUnit) return;
        FreeSprites();
        spriteUnit = unit;
        float k = (float)unit * Supersample;
        for (int i = 0; i < 5; i++)
        {
            var path = parts[i];
            bool isBody = i == 2;
            whites[i] = MakeSprite(path, Outline, k, c => c.DrawPath(path, whitePaint));
            colors[i] = MakeSprite(path, Line, k, c => DrawColored(c, path, isBody));
        }
        // 头：大图先高质量缩到「屏幕大小 × 2」，每帧再画就便宜了
        float hs = (float)HeadScale * k;
        var info = new SKImageInfo((int)Math.Ceiling(HeadImgW * hs), (int)Math.Ceiling(HeadImgH * hs), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Transparent);
        s.Canvas.DrawImage(head, SKRect.Create(0, 0, info.Width, info.Height), new SKSamplingOptions(SKCubicResampler.Mitchell), spritePaint);
        headSprite = s.Snapshot();
    }

    static Sprite MakeSprite(SKPath path, float pad, float k, Action<SKCanvas> draw)
    {
        var b = path.Bounds;
        b.Inflate(pad + 1, pad + 1);
        var info = new SKImageInfo((int)Math.Ceiling(b.Width * k), (int)Math.Ceiling(b.Height * k), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        var c = s.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(k, -k);                         // 点、y 朝上 → 图片像素
        c.Translate(-b.Left, -b.Bottom);
        draw(c);
        // 图片第一行对着 b.Bottom（y 朝上的最高处），往下 info.Height / k 个点
        return new Sprite(s.Snapshot(), new SKRect(b.Left, b.Bottom - info.Height / k, b.Left + info.Width / k, b.Bottom));
    }

    void DrawSprite(SKCanvas c, Sprite sp)
    {
        c.Scale(1, -1);
        var r = sp.Rect;
        c.DrawImage(sp.Image, new SKRect(r.Left, -r.Bottom, r.Right, -r.Top), Sampling, spritePaint);
    }

    void FreeSprites()
    {
        for (int i = 0; i < 5; i++) { whites[i]?.Image.Dispose(); colors[i]?.Image.Dispose(); whites[i] = colors[i] = null; }
        headSprite?.Dispose(); headSprite = null;
    }

    void DrawColored(SKCanvas c, SKPath path, bool isBody)
    {
        var box = path.Bounds;
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, box.Bottom), new SKPoint(0, box.Top), [top, bottom], null, SKShaderTileMode.Clamp))
        {
            fillPaint.Shader = shader;
            c.DrawPath(path, fillPaint);
            fillPaint.Shader = null;
        }
        if (isBody)
        {
            c.Save();
            c.ClipPath(path, antialias: true);
            // 左上一块软高光，两边淡淡的腮红
            fillPaint.Color = new SKColor(255, 255, 255, (byte)(0.45 * 255));
            c.DrawOval(SKRect.Create(-22, 30, 13, 8), fillPaint);
            fillPaint.Color = blush;
            foreach (var side in new[] { -1f, 1f }) c.DrawOval(SKRect.Create(side * 16 - 5, 16, 10, 5.5f), fillPaint);
            fillPaint.Color = SKColors.Black;
            // 头在身体上投下的软影子（扁椭圆）
            c.Save();
            c.Translate(0, (float)NeckY + 6);
            c.Scale(1, 0.42f);
            using (var g = SKShader.CreateRadialGradient(new SKPoint(0, 0), 26, [new SKColor(0, 0, 0, (byte)(0.24 * 255)), SKColors.Transparent], null, SKShaderTileMode.Clamp))
            {
                fillPaint.Shader = g;
                c.DrawCircle(0, 0, 26, fillPaint);
                fillPaint.Shader = null;
            }
            c.Restore();
            c.Restore();
        }
        c.DrawPath(path, linePaint);
    }

    // MARK: 默认的头（Mac 版 DefaultPet.drawHead，300×300 画稿，y 朝上）+ 贴纸白边和投影（ImageKit.sticker）

    static SKImage DrawHeadImage()
    {
        // 画稿里的内容范围（裁掉透明边后）是 x 22…278、y 18…290；贴纸边每边再加 16
        const float ox = 22 - 16, oy = 18 - 16;
        var info = new SKImageInfo((int)DrawnHeadW, (int)DrawnHeadH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        // 画稿坐标（y 朝上）→ 图片像素（y 朝下）
        c.Translate(-ox, DrawnHeadH + oy);
        c.Scale(1, -1);

        var face = SKRect.Create(30, 18, 240, 230);
        var hair = SKRect.Create(22, 150, 256, 140);

        // 白色贴纸边（往外 8）+ 淡淡的投影（往下 1.5，模糊 9.6，28% 黑）
        using (var sil = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = 16 })
        using (var sh = new SKPaint { ImageFilter = SKImageFilter.CreateDropShadow(0, 1.5f, 4.8f, 4.8f, new SKColor(0, 0, 0, (byte)(0.28 * 255))) })
        {
            c.Save(); c.ResetMatrix(); c.SaveLayer(sh);
            c.Translate(-ox, DrawnHeadH + oy); c.Scale(1, -1);
            c.DrawOval(face, sil);
            c.DrawOval(hair, sil);
            c.Restore(); c.Restore();
        }

        using var fill = new SKPaint { IsAntialias = true };
        // 脸
        fill.Color = Rgb(1.0, 0.86, 0.74);
        c.DrawOval(face, fill);
        // 头发（蘑菇头）
        fill.Color = Rgb(0.36, 0.25, 0.2);
        c.DrawOval(hair, fill);
        // 眼睛
        fill.Color = Rgb(0.1, 0.1, 0.1);
        c.DrawOval(SKRect.Create(98, 108, 24, 32), fill);
        c.DrawOval(SKRect.Create(178, 108, 24, 32), fill);
        fill.Color = SKColors.White;
        c.DrawOval(SKRect.Create(106, 125, 9, 9), fill);
        c.DrawOval(SKRect.Create(186, 125, 9, 9), fill);
        // 腮红
        fill.Color = new SKColor(250, 140, 153, 128);
        c.DrawOval(SKRect.Create(60, 84, 46, 24), fill);
        c.DrawOval(SKRect.Create(194, 84, 46, 24), fill);
        // ω 嘴
        using var mouth = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 5, StrokeCap = SKStrokeCap.Round, Color = Rgb(0.45, 0.25, 0.2) };
        using var mb = new SKPathBuilder();
        mb.MoveTo(134, 92); mb.QuadTo(142, 80, 150, 92); mb.QuadTo(158, 80, 166, 92);
        using var m = mb.Detach();
        c.DrawPath(m, mouth);
        return surface.Snapshot();
    }
}
