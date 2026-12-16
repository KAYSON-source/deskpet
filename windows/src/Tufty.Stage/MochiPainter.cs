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
    public double Reveal;       // 躲边时探出来的程度 0…1
    public PropKind? Holding;   // 手里拿着什么（扇扇子、举牌、捧着、敲键盘）；拿不住的姿势下是 null
    public int Variant;         // 同一个状态的第几种样子（躺下：侧躺 / 趴着）
    public bool Talking;        // 正在说话（照片头的嘴一张一合）
    public double BlinkSeed;    // 每只眨眼的时间错开

    public readonly double Ease(double seconds) => Math.Min(1, ModeTime / seconds) is var k ? k * k * (3 - 2 * k) : 0;

    /// 伸懒腰的进度包络：0 → 1（慢慢伸开）→ 保持 → 1 → 0（收回来）
    public readonly double StretchAmount
    {
        get
        {
            double up = Math.Min(1, ModeTime / 0.45), down = Math.Min(1, Math.Max(0, (PetBrain.StretchLength - ModeTime) / 0.4));
            double k = Math.Min(up, down);
            return k * k * (3 - 2 * k);
        }
    }

    /// 打滚转了多少（弧度，朝前滚是顺时针）。按走过的路程算：WalkPhase × 16 = 走了多少点
    public readonly double RollAngle(double radius) => -Facing * WalkPhase * 16 / radius;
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
public sealed class MochiPainter : IPetLook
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
    /// 头图的大小（画出来的蘑菇头，或者照片抠出来的头）
    readonly float HeadImgW, HeadImgH;
    /// 头按最大 128×124 等比放（Mac HeadLayer.set）
    public readonly double HeadScale;

    /// headImage：照片抠出来的头（带贴纸边）；null = 画出来的蘑菇头（默认团子）。头图归调用的人管，这里不释放
    /// 站着不动的一张全身照（引导页的插图用）：透明底，脚在下边正中，高 height 像素
    public static SKImage Still(SKImage? head, int height)
    {
        using var look = new MochiPainter(head);
        double top = look.HeadRect.MaxY + 8, unit = height / top;
        int width = (int)Math.Ceiling(170 * unit);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        look.Draw(surface.Canvas, new SKPoint(width / 2f, height - (float)(2 * unit)), unit,
            new RigState { Mode = PetMode.Idle, ModeTime = 1, Facing = 1, Squash = 1, Reveal = 1 });
        return surface.Snapshot();
    }

    public MochiPainter(SKImage? headImage = null, FaceFrames? face = null)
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
        headSprites = new FaceSprites(head, headImage == null ? null : face);
        faceAnchors = face?.Anchors;
        HeadImgW = head.Width;
        HeadImgH = head.Height;
        HeadScale = Math.Min(128 / HeadImgW, 124 / HeadImgH);
    }

    /// 头占的地方（点，相对脚底，y 朝上；Mac HeadLayer.rect）：摸头、点头用
    public Box HeadRect => UprightHead.Tilted(tilted);
    /// 没转过的头框（算轮廓用）
    Box UprightHead => new(-HeadImgW / 2 * HeadScale, NeckY, HeadImgW / 2 * HeadScale, NeckY + HeadImgH * HeadScale);
    /// 打滚时头和身子跟着转（Mac MochiRig.tilted）
    SKMatrix tilted = SKMatrix.Identity;
    /// 身子能点到的地方（Mac MochiRig.hitRect）
    public static Box HitBox => new(-34, 0, 34, NeckY + 8);
    public Box HitRect => HitBox.Tilted(tilted);

    /// 默认团子的蘑菇头（别的造型也用）
    internal static SKImage DefaultHead() => DrawHeadImage();

    public void Dispose()
    {
        foreach (var p in new[] { body, handL, handR, footL, footR }) p.Dispose();
        FreeSprites();
        shadowLayer.ImageFilter?.Dispose();
        whitePaint.Dispose(); linePaint.Dispose(); fillPaint.Dispose(); shadowLayer.Dispose(); shadeLayer.Dispose(); spritePaint.Dispose(); headSprites.Dispose(); dressing.Dispose(); if (ownsHead) head.Dispose();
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
            case PetMode.Sleeping:
            {
                double b2 = Math.Sin(t * 1.3);
                p.Sy = 0.9 + b2 * 0.03; p.Sx = 1.06 - b2 * 0.02;
                tilt = 0.34; headDY = -2 + b2 * 1;
                p.HandL = -0.25; p.HandR = -0.25;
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
            case PetMode.Eating:
            {
                double ch = Math.Abs(Math.Sin(s.ModeTime * 13));
                p.Sy = 1 - ch * 0.08; p.Sx = 1 + ch * 0.06;
                headDY = -ch * 2;
                p.HandL = 0.8 + ch * 0.2; p.HandR = 0.8 + ch * 0.2;
                tilt = Math.Sin(s.ModeTime * 6) * 0.05;
                break;
            }
            case PetMode.Happy:
            {
                double w = Math.Sin(t * 12), up = Math.Abs(Math.Sin(t * 9));
                hop = up * 12;
                p.Sy = 1 + up * 0.06 - (1 - up) * 0.06; p.Sx = 2 - p.Sy;
                p.HandL = 1.7 + w * 0.35; p.HandR = 1.7 - w * 0.35;
                tilt = Math.Sin(t * 9) * 0.12;
                break;
            }
            case PetMode.Excited:
            {
                double j = Math.Sin(t * 16);
                p.Sy = 1 + j * 0.04; p.Sx = 1 - j * 0.03;
                p.HandL = 0.6 + j * 0.25; p.HandR = 0.6 - j * 0.25;
                tilt = Math.Sin(t * 5) * 0.06;
                break;
            }
            case PetMode.Docked:
                lean = -s.Facing * 0.16;
                tilt = -s.Facing * 0.12 + Math.Sin(t * 0.9) * 0.03;
                p.Sy = 1 + br * 0.03;
                if (s.Reveal > 0.5)
                {
                    double wave = 1.9 + Math.Sin(t * 12) * 0.4;
                    if (s.Facing < 0) p.HandL = wave; else p.HandR = wave;
                }
                break;
            case PetMode.Lying:
            {
                // 摊成一滩
                double e = s.Ease(0.45), b2 = Math.Sin(t * 1.6);
                p.Sy = 1 - 0.28 * e + b2 * 0.02; p.Sx = 1 + 0.22 * e - b2 * 0.015;
                p.HandL = -0.55 * e; p.HandR = -0.55 * e;
                tilt = 0.12 * e * -s.Facing + Math.Sin(t * 0.7) * 0.04;
                break;
            }
            case PetMode.Rolling:
                // 整个转起来在 Draw 里按轮廓贴地做（Turn）
                p.HandL = 0.6; p.HandR = 0.6;
                p.Sy = 0.96; p.Sx = 1.03;
                break;
            case PetMode.Stretching:
            {
                double k = s.StretchAmount;
                p.Sy = 1 + 0.16 * k; p.Sx = 1 - 0.08 * k;
                p.HandL = 0.2 + 1.9 * k; p.HandR = 0.2 + 1.9 * k;
                hop = 2 * k;
                tilt = Math.Sin(s.ModeTime * 3) * 0.06 * k;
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
        // 拿着道具：左手扇扇子、右手举牌、两只手捧着、敲键盘
        switch (s.Holding)
        {
            case PropKind.Fan: p.HandL = 1.6 + Math.Sin(t * 11) * 0.25; break;
            case PropKind.Sign: p.HandR = 1.2; break;
            case PropKind.File or PropKind.Book: p.HandL = 0.8; p.HandR = 0.8; break;
            case PropKind.Keyboard: p.HandL = 0.25 + Math.Sin(t * 17) * 0.15; p.HandR = 0.25 + Math.Sin(t * 17 + 1.7) * 0.15; break;
        }
        return (p, tilt, hop, headDY, lean);
    }

    // MARK: 打滚：整个轮廓绕中心转，再上下挪一挪让最低点刚好贴地（Mac Figure）

    (SKPoint[] Points, float Center)? figure;

    /// 整个桌宠的大致轮廓：头图不透明部分的边缘 + 身子的范围（缩进 5 点），脚底在 y = 0
    (SKPoint[] Points, float Center) Figure()
    {
        if (figure is { } f) return f;
        var b = BodyInk(new MochiPose());
        b.Inflate(-5, -5);
        var pts = new List<SKPoint> { new(b.Left, 0), new(b.Right, 0), new(b.Left, b.Bottom), new(b.Right, b.Bottom) };
        var hr = UprightHead;
        const int n = 48;
        int w = Math.Max(1, Math.Min(n, head.Width)), h = Math.Max(1, Math.Min(n, head.Height));
        using (var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul))
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Transparent);
            c.DrawImage(head, SKRect.Create(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
            bool Solid(int x, int y) => bmp.GetPixel(x, y).Alpha > 64;          // y = 0 是最上面一行
            SKPoint Pt(int x, int y) => new((float)(hr.MinX + (x + 0.5) / w * hr.Width), (float)(hr.MaxY - (y + 0.5) / h * hr.Height));
            int before = pts.Count;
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
                int bo = Enumerable.Range(0, h).Last(y => Solid(x, y));
                pts.Add(Pt(x, t)); pts.Add(Pt(x, bo));
            }
            if (pts.Count == before) { pts.Add(new((float)hr.MinX, (float)hr.MinY)); pts.Add(new((float)hr.MaxX, (float)hr.MaxY)); }
        }
        float lo = pts.Min(q => q.Y), hi = pts.Max(q => q.Y);
        figure = ([.. pts], (lo + hi) / 2);
        return figure.Value;
    }

    /// 身子、小手、小脚连起来的范围（点，脚底为原点，y 朝上；Mac MochiBodyPainter.inkBounds）
    SKRect BodyInk(MochiPose p)
    {
        var bt = SKMatrix.CreateTranslation((float)BodyPivot.X, (float)BodyPivot.Y)
            .PreConcat(SKMatrix.CreateScale((float)p.Sx, (float)p.Sy))
            .PreConcat(SKMatrix.CreateTranslation((float)-BodyPivot.X, (float)-BodyPivot.Y));
        var r = bt.MapRect(body.Bounds);
        var (hlx, hly) = HandPivot(-1, p); var (hrx, hry) = HandPivot(1, p);
        r.Union(SKMatrix.CreateTranslation(hlx, hly).PreConcat(SKMatrix.CreateRotation((float)-p.HandL)).MapRect(handL.Bounds));
        r.Union(SKMatrix.CreateTranslation(hrx, hry).PreConcat(SKMatrix.CreateRotation((float)p.HandR)).MapRect(handR.Bounds));
        var (flx, fly) = FootPivot(-1, p.FootL, p.Sx); var (frx, fry) = FootPivot(1, p.FootR, p.Sx);
        r.Union(SKMatrix.CreateTranslation(flx, fly).MapRect(footL.Bounds));
        r.Union(SKMatrix.CreateTranslation(frx, fry).MapRect(footR.Bounds));
        return r;
    }

    /// 打滚时整个转多少、挪多少（angle = 0 时就是原样）
    public SKMatrix Turn(in RigState s)
    {
        if (s.Mode != PetMode.Rolling) return SKMatrix.Identity;
        var (pts, center) = Figure();
        float a = (float)s.RollAngle(center);
        if (a == 0) return SKMatrix.Identity;
        var turn = SKMatrix.CreateRotation(a).PreConcat(SKMatrix.CreateTranslation(0, -center));
        float low = pts.Min(q => turn.MapPoint(q).Y);
        return SKMatrix.CreateTranslation(0, -low).PreConcat(turn);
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
        tilted = Turn(s);
        c.Concat(tilted);
        c.RotateRadians((float)lean);
        c.Scale((float)(2 - s.Squash), (float)s.Squash);
        var root = c.TotalMatrix;
        Root = root;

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
        if (Shadow && UseSprites)
        {
            // 贴图画法：每个部件的投影事先模糊好（shades），这里只是摆上去。几块叠在一起的地方先合成一层再统一淡到 22%，
            // 和「整组白底一起投影」看起来一样，但不用每帧重新模糊（150% 缩放时一帧省 1 毫秒多）
            c.SaveLayer(layerBounds, shadeLayer);
            c.SetMatrix(SKMatrix.CreateTranslation(0, 0.8f * u).PreConcat(root));
            for (int i = 0; i < 5; i++)
            {
                c.Save(); c.Concat(matrices[i]);
                DrawSprite(c, shades[i]!);
                c.Restore();
            }
            c.Restore();
        }
        else if (Shadow) c.SaveLayer(layerBounds, shadowLayer);
        c.SetMatrix(root);
        for (int i = 0; i < 5; i++)
        {
            c.Save(); c.Concat(matrices[i]);
            if (UseSprites) DrawSprite(c, whites[i]!); else c.DrawPath(parts[i], whitePaint);
            c.Restore();
        }
        if (Shadow && !UseSprites) c.Restore();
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
        // 装扮挂在头上：照片左下角为原点、y 向上（画完头再画）
        var photo = c.TotalMatrix.PreConcat(SKMatrix.CreateTranslation((float)(-HeadImgW / 2 * hs), 0));
        c.Scale(1, -1);                                    // 回到图片的 y 朝下
        // 换表情（眨眼、闭眼睡觉、嚼、说话……）；没有表情图就一直是原图
        int face = headSprites.HasFace ? Expression.Index(s) : 0;
        FaceShown = headSprites.HasFace ? face : null;
        if (UseSprites) c.DrawImage(headSprites.Get(face, headPx.Width, headPx.Height), headRect, Sampling, spritePaint);
        else c.DrawImage(headSprites.Source(face), headRect, new SKSamplingOptions(SKCubicResampler.Mitchell), spritePaint);
        dressing.Draw(c, photo, head, HeadScale, headSprites.HasFace ? faceAnchors : null, Outfit, unit);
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
    readonly Sprite?[] whites = new Sprite?[5], colors = new Sprite?[5], shades = new Sprite?[5];
    /// 投影那一层：整层淡到 22%（Mac：黑色 22%）
    readonly SKPaint shadeLayer = new() { Color = SKColors.Black.WithAlpha((byte)(0.22 * 255)) };
    readonly FaceSprites headSprites;
    /// 头的贴图多少像素（缩放变了跟着变）
    SKSizeI headPx;
    /// 有表情图时上一帧画的是第几张（Mac faceShown）
    public int? FaceShown { get; private set; }
    public SKMatrix Root { get; private set; } = SKMatrix.Identity;
    readonly Dressing dressing = new(0.72);
    readonly FaceAnchors? faceAnchors;
    public Outfit Outfit { get; set; } = new();
    public Outfit OutfitShown => dressing.Shown;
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
            // 投影：白底的形状涂黑、按屏幕上 0.7 像素（= 0.7 点）模糊。四周多留 3 个模糊半径
            shades[i] = MakeSprite(path, Outline + 2.5f, k, c =>
            {
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.7f);
                using var black = new SKPaint { Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill,
                                                StrokeWidth = Outline * 2, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round, MaskFilter = blur };
                c.DrawPath(path, black);
            });
        }
        // 头：大图先高质量缩到「屏幕大小 × 2」，每帧再画就便宜了
        float hs = (float)HeadScale * k;
        headPx = new SKSizeI((int)Math.Ceiling(HeadImgW * hs), (int)Math.Ceiling(HeadImgH * hs));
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
        for (int i = 0; i < 5; i++)
        {
            whites[i]?.Image.Dispose(); colors[i]?.Image.Dispose(); shades[i]?.Image.Dispose();
            whites[i] = colors[i] = shades[i] = null;
        }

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

    // MARK: 默认的头（Mac 版 DefaultPet.drawHead：栗色卷发小团子，300×300 画稿，y 朝下）
    // 和 Mac DefaultPet.make 一样：画好 → 裁掉透明边 → 加 8 像素白色贴纸边和淡投影（ImageKit.sticker）

    static SKImage DrawHeadImage()
    {
        var info = new SKImageInfo(300, 300, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        DrawHead(c);
        using var raw = surface.Snapshot();
        return StickerOf(raw, 8);
    }

    /// 团子的头（矢量），300×300、y 朝下（和 Mac 翻转后的坐标一样）
    internal static void DrawHead(SKCanvas c)
    {
        static SKColor C(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        const int outline = 0x542718;
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        var pb = new SKPathBuilder();
        void Paint(int f, int? line = null, float width = 5)
        {
            using var path = pb.Detach();
            pb = new SKPathBuilder();
            fill.Color = C(f);
            c.DrawPath(path, fill);
            if (line is int l)
            {
                stroke.Color = C(l);
                stroke.StrokeWidth = width;
                c.DrawPath(path, stroke);
            }
        }
        void Oval(float x, float y, float w, float h, int f, int? line = null) { pb.AddOval(SKRect.Create(x, y, w, h)); Paint(f, line); }
        void Start(float x, float y) => pb.MoveTo(x, y);
        void Curve(float x1, float y1, float x2, float y2, float x, float y) => pb.CubicTo(x1, y1, x2, y2, x, y);
        void Strokes(int color, float width)
        {
            using var path = pb.Detach();
            pb = new SKPathBuilder();
            stroke.Color = C(color);
            stroke.StrokeWidth = width;
            c.DrawPath(path, stroke);
        }

        // 耳朵、奶油色脸颊
        Oval(14, 169, 47, 46, 0xF5BA95, outline);
        Oval(239, 169, 47, 46, 0xF5BA95, outline);
        Start(31, 179);
        Curve(31, 43, 269, 43, 269, 179);
        Curve(281, 255, 214, 273, 150, 273);
        Curve(86, 273, 19, 255, 31, 179);
        Paint(0xFFE0BE, outline);
        // 栗色卷发和偏向一侧的翘发
        Start(19, 181);
        Curve(-3, 133, 36, 101, 49, 99);
        Curve(48, 74, 83, 52, 117, 54);
        Curve(125, 51, 130, 50, 140, 50);
        Curve(124, 9, 180, -3, 191, 30);
        Curve(166, 22, 159, 39, 165, 49);
        Curve(210, 42, 249, 65, 253, 95);
        Curve(286, 108, 301, 151, 277, 184);
        Curve(272, 173, 259, 178, 253, 165);
        Curve(237, 173, 212, 158, 212, 139);
        Curve(180, 137, 177, 110, 170, 106);
        Curve(175, 125, 169, 142, 145, 143);
        Curve(154, 153, 150, 162, 136, 166);
        Curve(118, 169, 107, 152, 106, 142);
        Curve(93, 157, 77, 154, 66, 148);
        Curve(63, 166, 39, 171, 19, 181);
        pb.Close();
        Paint(0x8F472A, outline);
        Start(56, 101);
        Curve(60, 68, 94, 56, 118, 60);
        Curve(106, 62, 95, 74, 92, 82);
        Curve(80, 104, 65, 108, 56, 101);
        Paint(0xC37850);
        Oval(99, 76, 13, 11, 0xE6A077);
        Oval(139, 22, 12, 19, 0xC8784D);
        Start(216, 138);
        Curve(237, 140, 243, 133, 243, 121);
        Curve(248, 142, 232, 153, 216, 138);
        Paint(0x632F1E);
        // 腮红（带两道小斜线）
        foreach (float x in new[] { 69f, 231f })
        {
            Oval(x - 28, 192, 56, 36, 0xFFAF98);
            foreach (float d in new[] { -7f, 3f })
            {
                Start(x + d + 3, 205);
                pb.LineTo(x + d - 2, 215);
            }
            Strokes(0xE8796B, 3);
        }
        // 眼睛
        foreach (float x in new[] { 99f, 201f })
        {
            Oval(x - 12, 167, 24, 34, 0x452016);
            Oval(x - 7, 170, 9, 10, 0xFFF9EE);
            Oval(x + 2, 190, 5, 6, 0xAB6240);
        }
        // ω 嘴
        Start(135, 194);
        Curve(137, 205, 147, 202, 150, 196);
        Curve(153, 202, 163, 205, 165, 194);
        Strokes(outline, 5);
        pb.Dispose();
    }

    /// 裁掉透明边，加一圈白色贴纸边 + 淡投影（和 Tufty.Studio ImageKit.Sticker 同一个做法；画布四周各加 2r）
    static SKImage StickerOf(SKImage raw, float r)
    {
        using var bmp = SKBitmap.FromImage(raw);
        int x0 = bmp.Width, y0 = bmp.Height, x1 = -1, y1 = -1;
        var span = bmp.GetPixelSpan();
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                if (span[(y * bmp.Width + x) * 4 + 3] > 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 < 0) return SKImage.FromBitmap(bmp);
        using var img = raw.Subset(SKRectI.Create(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
        int w = img.Width, h = img.Height, pad = (int)(r * 2);
        using var white = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(SKColors.White, SKBlendMode.SrcIn) };
        var info = new SKImageInfo(w + pad * 2, h + pad * 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        var linear = new SKSamplingOptions(SKFilterMode.Linear);
        using (var shadow = SKImageFilter.CreateDropShadow(0, 1.5f, r * 0.6f, r * 0.6f, new SKColor(0, 0, 0, (byte)Math.Round(0.28 * 255))))
        using (var layer = new SKPaint { ImageFilter = shadow })
        {
            c.SaveLayer(layer);
            foreach (float radius in new[] { r, r * 0.5f })
                for (int i = 0; i < 28; i++)
                {
                    double a = i / 28.0 * 2 * Math.PI;
                    c.DrawImage(img, pad + (float)Math.Cos(a) * radius, pad + (float)Math.Sin(a) * radius, linear, white);
                }
            c.Restore();
        }
        c.DrawImage(img, pad, pad, SKSamplingOptions.Default);
        return surface.Snapshot();
    }
}
