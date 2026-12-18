using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 猫猫身体的姿势（Mac CatPose；弧度；前爪：左爪正数 = 往里收，和 Q版人的手臂一样）
public struct CatPose
{
    public double PawL, PawR;
    public double LiftL, LiftR;      // 前爪抬起
    public double HindL, HindR;      // 后脚抬起
    public double Tail;              // 尾巴绕根部转
    public double BodySY = 1;
    public double PawSY = 1;         // 前爪缩进去（揣手趴着）
    public CatPose() { }
}

/// 猫猫造型（Mac CatRig + CatBodyPainter）：照片里的头 + 正面坐着的小猫——梨形的身子、奶白肚皮、两侧的虎斑纹、
/// 两只前爪、坐着鼓起来的后腿、一条会摇的尾巴。贴纸风（白色描边 + 投影），坐标原点 = 脚底中心，y 向上
public sealed class CatLook : IPetLook
{
    PoseBlend<(CatPose body, double tilt, double bob, double headDY, double lean)> transition;
    public const double NeckY = 46;
    static readonly SKPoint BodyPivot = new(0, 3), TailPivot = new(17, 12);
    static SKPoint PawPivot(double side, double lift, double bodySY) =>
        new((float)(side * 8.5), (float)(BodyPivot.Y + (25 - BodyPivot.Y) * bodySY + lift));
    static SKPoint HindPivot(double side, double lift) => new((float)(side * 18), (float)(9 + lift));

    readonly SKColor furTop, furBottom, line, stripe, belly, sock, sockLine;
    readonly HeadArt head;
    readonly StickerParts parts;            // 从后往前：尾巴、身子、左后腿、右后腿、左前爪、右前爪
    readonly Figure figure;
    readonly SKPoint[] earTips;
    readonly SKMatrix[] place = new SKMatrix[6];
    readonly bool[] shown = [true, true, true, true, true, true];

    /// 猫猫的颜色：橘猫（Mac BodyCatalog 里固定的主色、花纹色）
    public static CatLook Make(SKImage? headImage, FaceFrames? face = null) => new(headImage, new Rgb(0.96, 0.68, 0.36), new Rgb(0.86, 0.50, 0.22), face);

    public CatLook(SKImage? headImage, Rgb main, Rgb accent, FaceFrames? face = null)
    {
        furTop = Tone.Mix(main, Tone.White, 0.12).Sk();
        furBottom = main.Scaled(0.93).Sk();
        line = Tone.Line(main).Sk();
        stripe = accent.Sk();
        belly = Tone.Mix(main, new Rgb(1, 0.97, 0.92), 0.82).Sk();
        sock = new Rgb(1, 0.97, 0.93).Sk();
        sockLine = Tone.Mix(Tone.Line(main), Tone.White, 0.25).Sk();

        head = new HeadArt(headImage, face, 99, 96, cat: true);
        var body = BodyPath();
        var bodyAtPivot = Shift(body, -BodyPivot.X, -BodyPivot.Y);
        var (legL, footL) = PawPaths(-1); var (legR, footR) = PawPaths(1);
        var (thighL, hfL) = HindPaths(-1); var (thighR, hfR) = HindPaths(1);
        var tail = TailPath();
        parts = new StickerParts(
            new StickerParts.Part([tail], c => DrawTail(tail, c)),
            new StickerParts.Part([bodyAtPivot], c => { c.Translate(-BodyPivot.X, -BodyPivot.Y); DrawBody(body, c); }),
            new StickerParts.Part([thighL, hfL], c => DrawHind(thighL, hfL, -1, c)),
            new StickerParts.Part([thighR, hfR], c => DrawHind(thighR, hfR, 1, c)),
            new StickerParts.Part([legL, footL], c => DrawPaw(legL, footL, c)),
            new StickerParts.Part([legR, footR], c => DrawPaw(legR, footR, c))) { Photo = true };
        parts.PreparePhoto();
        figure = new Figure(head.Image, head.Rect(NeckY), body.Bounds);     // 不算尾巴
        // 透明头像的轮廓不含猫耳。耳尖与 PhotoDetails.Ear 使用同一局部位置。
        float x = (float)(head.Width * .39), y = (float)(NeckY + head.Height * .96);
        earTips = headImage == null ? [] : [new(-x, y), new(x, y)];
    }

    /// 打滚时头和身子跟着转（Mac CatRig.tilted）
    SKMatrix tilted = SKMatrix.Identity;
    public Box HeadRect => head.Rect(NeckY).Tilted(tilted);
    public Box HitRect => new Box(-36, 0, 36, NeckY + 8).Tilted(tilted);
    public int? FaceShown => head.FaceShown;
    public Outfit Outfit { get => head.Outfit; set => head.Outfit = value; }
    public Outfit OutfitShown => head.OutfitShown;
    public SKMatrix Root { get; private set; } = SKMatrix.Identity;

    public void Dispose()
    {
        parts.Dispose();
        head.Dispose();
    }

    static SKPath Shift(SKPath p, float dx, float dy)
    {
        using var b = new SKPathBuilder();
        b.AddPath(p, SKMatrix.CreateTranslation(dx, dy));
        return b.Detach();
    }

    static SKMatrix Rot(SKPoint at, double angle) => SKMatrix.CreateTranslation(at.X, at.Y).PreConcat(SKMatrix.CreateRotation((float)angle));

    void Pose(in CatPose p)
    {
        place[1] = SKMatrix.CreateTranslation(BodyPivot.X, BodyPivot.Y).PreConcat(SKMatrix.CreateScale(1, (float)p.BodySY));
        place[4] = Rot(PawPivot(-1, p.LiftL, p.BodySY), p.PawL).PreConcat(SKMatrix.CreateScale(1, (float)p.PawSY));
        place[5] = Rot(PawPivot(1, p.LiftR, p.BodySY), p.PawR).PreConcat(SKMatrix.CreateScale(1, (float)p.PawSY));
        var hl = HindPivot(-1, p.HindL); var hr = HindPivot(1, p.HindR);
        place[2] = SKMatrix.CreateTranslation(hl.X, hl.Y);
        place[3] = SKMatrix.CreateTranslation(hr.X, hr.Y);
        place[0] = Rot(TailPivot, p.Tail);
    }

    // MARK: 形状（各自以支点为原点，身体除外：身体按脚底坐标画）

    /// 梨形身子：上窄下宽，底边圆
    public static SKPath BodyPath() => StickerArt.Path(b =>
    {
        b.MoveTo(0, 54);
        b.CubicTo(16, 54, 25, 38, 26, 20);
        b.CubicTo(27, 9, 22, 2, 14, 2);
        b.LineTo(-14, 2);
        b.CubicTo(-22, 2, -27, 9, -26, 20);
        b.CubicTo(-25, 38, -16, 54, 0, 54);
        b.Close();
    });

    /// 前爪：短短的一截腿 + 圆圆的爪子，原点 = 肩膀
    static (SKPath Leg, SKPath Foot) PawPaths(double side) =>
        (StickerArt.RoundRect(-5.4f, -19, 10.8f, 22, 5.4f), StickerArt.Oval(-7 + (float)side * 0.8f, -24.5f, 14, 10));

    /// 坐着的后腿：鼓起来的大腿 + 往外伸的脚掌，原点 = 大腿中心
    static (SKPath Thigh, SKPath Foot) HindPaths(double side) =>
        (StickerArt.Oval(-10, -8.5f, 20, 17), StickerArt.Oval(-6 + (float)side * 5.5f, -9.5f, 13.5f, 7.5f));

    /// 尾巴：从根部往外、往上弯，末端微微勾回来，原点 = 尾巴根。描成 8.5 宽的圆头粗线再当形状用
    static SKPath TailPath()
    {
        using var curve = StickerArt.Path(b =>
        {
            b.MoveTo(0, 0);
            b.CubicTo(15, -2, 22, 12, 18, 26);
            b.QuadTo(15, 36, 12, 38);
        });
        using var pen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 8.5f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, StrokeMiter = 4 };
        return pen.GetFillPath(curve)!;
    }

    // MARK: 画

    void DrawBody(SKPath body, SKCanvas c)
    {
        var box = body.Bounds;
        c.Save();
        c.ClipPath(body, antialias: true);
        StickerArt.LinearDown(c, box, furTop, furBottom);
        // 奶白肚皮
        StickerArt.FillOval(c, SKRect.Create(-12.5f, 4, 25, 40), belly);
        // 两侧虎斑纹：从边上往里的几道弧
        using (var stripes = StickerArt.Path(b =>
        {
            foreach (float side in new[] { -1f, 1f })
                foreach (var (y, len) in new[] { (37f, 7f), (28f, 9f), (19f, 8f) })
                {
                    float x0 = side * 28;
                    b.MoveTo(x0, y + 1.5f);
                    b.QuadTo(x0 - side * 6, y + 2.5f, x0 - side * (len + 6), y - 1);
                }
        }))
            StickerArt.Stroke(c, stripes, stripe, 2.6f);
        StickerArt.NeckShadow(c, new SKPoint(0, (float)NeckY + 2), 28, photo: true);
        PhotoDetails.Bell(c);
        c.Restore();
        StickerArt.Stroke(c, body, line);
    }

    void DrawPaw(SKPath leg, SKPath foot, SKCanvas c)
    {
        StickerArt.Gradient(c, leg, furTop, furBottom);
        c.Save();
        c.ClipPath(leg, antialias: true);
        using (var band = StickerArt.Path(b => { b.MoveTo(-6, -4); b.QuadTo(0, -2.5f, 6, -5); }))
            StickerArt.Stroke(c, band, stripe, 2.2f);
        c.Restore();
        StickerArt.Stroke(c, leg, line);
        // 白爪子 + 两道脚趾缝
        StickerArt.Gradient(c, foot, SKColors.White, sock);
        var fb = foot.Bounds;
        using var toes = StickerArt.Path(p =>
        {
            foreach (float dx in new[] { -2.3f, 2.3f })
            {
                p.MoveTo(fb.MidX + dx, fb.Top + .8f);
                p.QuadTo(fb.MidX + dx * .45f, fb.Top + 3, fb.MidX + dx, fb.Top + 4.5f);
            }
        });
        StickerArt.Stroke(c, toes, sockLine, .9f);
        StickerArt.Stroke(c, foot, line);
    }

    void DrawHind(SKPath thigh, SKPath foot, float side, SKCanvas c)
    {
        StickerArt.Gradient(c, foot, SKColors.White, sock);
        StickerArt.Stroke(c, foot, sockLine);
        StickerArt.Gradient(c, thigh, furTop, furBottom);
        c.Save();
        c.ClipPath(thigh, antialias: true);
        using (var band = StickerArt.Path(b => { b.MoveTo(side * 10, 3); b.QuadTo(side * 6, 6, side * 2, 5.5f); }))
            StickerArt.Stroke(c, band, stripe, 2.3f);
        c.Restore();
        StickerArt.Stroke(c, thigh, line);
    }

    void DrawTail(SKPath tail, SKCanvas c)
    {
        StickerArt.Gradient(c, tail, furTop, furBottom);
        c.Save();
        c.ClipPath(tail, antialias: true);
        // 尾巴上一圈圈的环纹（沿着尾巴等距取点，垂直于尾巴画短线）
        StickerArt.Lines(c, stripe, 3, (11.5f, 3, 8.5f, -4), (21.5f, 14, 13.5f, 15.5f), (21, 27.5f, 13, 24.5f));
        c.Restore();
        StickerArt.Stroke(c, tail, line);
    }

    // MARK: 一帧（Mac CatRig.update）

    public void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s)
    {
        double t = s.T;
        double br = Math.Sin(s.BreathTime * 2.4);
        var p = new CatPose();
        double tilt = 0, bob = 0, headDY = 0, lean = 0;
        var turn = SKMatrix.Identity;
        p.Tail = Math.Sin(t * 1.7) * 0.22;

        switch (s.Mode)
        {
            case PetMode.Idle:
                p.BodySY = 1 + br * 0.022; headDY = br * 0.9;
                tilt = Math.Sin(t * 0.9) * 0.05;
                break;
            case PetMode.Walking:
            {
                // 小碎步：前爪和对角的后脚一起抬
                double w = Math.Sin(s.WalkPhase);
                p.LiftL = Math.Max(0, w) * 5; p.LiftR = Math.Max(0, -w) * 5;
                p.HindR = Math.Max(0, w) * 3; p.HindL = Math.Max(0, -w) * 3;
                bob = w * w * .6;
                headDY = w * w * 2.1;
                p.BodySY = 1 + w * w * .035;
                tilt = -s.Facing * 0.07 + w * 0.03;
                lean = -s.Facing * .025 - w * .04;
                p.Tail = Math.Sin(s.WalkPhase * 0.5) * 0.3 + 0.1;
                break;
            }
            case PetMode.Sleeping:
            {
                double b2 = Math.Sin(t * 1.3);
                p.BodySY = 0.93 + b2 * 0.025;
                tilt = 0.36; headDY = -5 + b2 * 1.1;
                p.Tail = -0.3 + b2 * 0.04;        // 尾巴放下来
                break;
            }
            case PetMode.Dragging:
            {
                double w = Math.Sin(t * 10);
                p.PawL = -0.5 + w * 0.3 + s.Swing * 0.4; p.PawR = 0.5 + w * 0.3 + s.Swing * 0.4;
                p.HindL = -3; p.HindR = -3;
                p.Tail = -0.6 + w * 0.15 - s.Swing * 0.15;     // 尾巴垂下来晃（再往下会被窗口底边切掉）
                lean = -s.Swing * .14; tilt = s.Swing * .08;
                break;
            }
            case PetMode.Falling:
            {
                double w = Math.Sin(t * 14);
                p.PawL = -2.3 + w * 0.2; p.PawR = 2.3 - w * 0.2;
                p.Tail = 0.5 + w * 0.15;
                lean = -s.Swing * .14; tilt = s.Swing * .08;
                break;
            }
            case PetMode.Eating:
            {
                double ch = Math.Abs(Math.Sin(s.ModeTime * 13));
                headDY = -ch * 4.5;
                p.PawL = 0.42 + ch * 0.1; p.PawR = -0.42 - ch * 0.1;     // 两只前爪捧着
                p.LiftL = 7; p.LiftR = 7;
                p.Tail = Math.Sin(s.ModeTime * 4) * 0.35;
                break;
            }
            case PetMode.Happy:
            {
                double w = Math.Sin(t * 12);
                p.PawL = -2.4 + w * 0.35; p.PawR = 2.4 + w * 0.35;
                tilt = Math.Sin(t * 9) * 0.12;
                bob = Math.Abs(Math.Sin(t * 9)) * 6;
                p.Tail = 0.25 + Math.Sin(t * 16) * 0.18;       // 尾巴竖起来抖
                break;
            }
            case PetMode.Excited:
                bob = Math.Abs(Math.Sin(t * 8)) * 2.5;
                tilt = Math.Sin(t * 5) * 0.06;
                p.Tail = Math.Sin(t * 11) * 0.35;
                break;
            case PetMode.Docked:
                lean = -s.Facing * 0.16;
                tilt = -s.Facing * 0.12 + Math.Sin(t * 0.9) * 0.03;
                p.BodySY = 1 + br * 0.022;
                if (s.Reveal > 0.5)
                {   // 探出头时，靠里的那只爪子招一招
                    double wave = -1.9 + Math.Sin(t * 12) * 0.35;
                    if (s.Facing < 0) p.PawL = wave; else p.PawR = -wave;
                }
                break;
            case PetMode.Sitting:
            {
                double e = s.Ease(0.3);
                p.BodySY = 1 + br * 0.02; headDY = br * 0.8;
                tilt = Math.Sin(t * 0.7) * 0.07;
                if (s.Perched)
                {
                    // 坐在窗口顶边上：两只前爪垂下来轮流晃，尾巴也垂下去慢慢摆
                    double k = Math.Sin(t * 3);
                    p.LiftL = (-15 + k * 3) * e; p.LiftR = (-15 - k * 3) * e;
                    p.Tail = -2.3 * e + Math.Sin(t * 1.4) * 0.15;
                }
                else
                {
                    // 坐得端端正正，尾巴放低慢慢摆
                    p.PawL = 0.08 * e; p.PawR = -0.08 * e;
                    p.Tail = -0.3 * e + Math.Sin(t * 1.2) * 0.08;
                }
                break;
            }
            case PetMode.Lying:
            {
                // 揣手趴着（母鸡蹲）：身子变矮，前爪缩进去，头低下来
                double e = s.Ease(0.45);
                double b2 = Math.Sin(t * 1.5);
                p.BodySY = 1 - 0.16 * e + b2 * 0.02;
                p.PawSY = 1 - 0.5 * e; p.LiftL = -2 * e; p.LiftR = -2 * e;
                p.HindL = -2 * e; p.HindR = -2 * e;
                headDY = -8 * e + b2 * 0.8;
                tilt = Math.Sin(t * 0.6) * 0.05;
                p.Tail = -0.45 * e + Math.Sin(t * 1.1) * 0.1;
                break;
            }
            case PetMode.Rolling:
                turn = figure.Grounded(s.RollAngle(figure.Center), Outfit.Hat == null ? earTips : []);
                p.PawL = 0.5; p.PawR = -0.5; p.LiftL = 4; p.LiftR = 4;
                p.Tail = 0.3;
                break;
            case PetMode.Stretching:
            {
                // 伸懒腰：两只前爪往上举，身子拉长，尾巴竖起来
                double k = s.StretchAmount;
                p.PawL = -2.5 * k; p.PawR = 2.5 * k;
                p.BodySY = 1 + 0.08 * k;
                headDY = 3 * k;
                p.Tail = 0.55 * k + Math.Sin(s.ModeTime * 5) * 0.1 * k;
                tilt = Math.Sin(s.ModeTime * 3) * 0.06 * k;
                break;
            }
        }

        // 拿着道具：左爪扇扇子、右爪举牌、两只前爪捧着、敲键盘
        switch (s.Holding)
        {
            case PropKind.Fan: p.PawL = -1.6 + Math.Sin(t * 11) * 0.25; p.LiftL = 4; break;
            case PropKind.Sign: p.PawR = 1.35; p.LiftR = 4; break;
            case PropKind.File or PropKind.Book: p.PawL = 0.42; p.PawR = -0.42; p.LiftL = 7; p.LiftR = 7; break;
            case PropKind.Keyboard: p.PawL = 0.3 + Math.Sin(t * 17) * 0.12; p.PawR = -0.3 + Math.Sin(t * 17 + 1.7) * 0.12; break;
        }
        tilt -= .13 * s.Look.X;
        headDY += 3.2 * s.Look.Y;
        var gesture = s.QuietGesture;
        tilt += .115 * gesture.Turn;
        headDY += 3.5 * gesture.Lift;
        p.Tail += .24 * gesture.Turn;
        p.BodySY += .045 * gesture.Lift;
        (p, tilt, bob, headDY, lean) = transition.Sample(s, (p, tilt, bob, headDY, lean), static (a, b, k) =>
        {
            double Mix(double x, double y) => x + (y - x) * k;
            var body = b.body;
            body.PawL = Mix(a.body.PawL, b.body.PawL);
            body.PawR = Mix(a.body.PawR, b.body.PawR);
            body.LiftL = Mix(a.body.LiftL, b.body.LiftL);
            body.LiftR = Mix(a.body.LiftR, b.body.LiftR);
            body.HindL = Mix(a.body.HindL, b.body.HindL);
            body.HindR = Mix(a.body.HindR, b.body.HindR);
            body.Tail = Mix(a.body.Tail, b.body.Tail);
            body.BodySY = Mix(a.body.BodySY, b.body.BodySY);
            body.PawSY = Mix(a.body.PawSY, b.body.PawSY);
            return (body, Mix(a.tilt, b.tilt),
                    Mix(a.bob, b.bob),
                    Mix(a.headDY, b.headDY),
                    Mix(a.lean, b.lean));
        });
        Pose(p);

        float u = (float)unit;
        var root = c.TotalMatrix
            .PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y))
            .PreConcat(SKMatrix.CreateScale(u, -u))
            .PreConcat(SKMatrix.CreateTranslation(0, (float)bob))
            .PreConcat(turn)
            .PreConcat(SKMatrix.CreateRotation((float)lean))
            .PreConcat(SKMatrix.CreateScale((float)(2 - s.Squash), (float)s.Squash));
        Root = root;
        parts.Draw(c, root, place, shown, unit);
        head.Draw(c, root, NeckY + headDY, tilt, unit, s);
        tilted = s.Mode == PetMode.Rolling ? turn : SKMatrix.Identity;
    }
}
