using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 内置团子现在该是哪种表情（Mac DangoExpression）。只看 RigState，不存状态：同一时刻同一状态永远是同一张脸
public static class DangoExpression
{
    public static DangoFace Pick(in RigState s, PetStyle style)
    {
        switch (s.Mode)
        {
            case PetMode.Sleeping or PetMode.Rolling: return DangoFace.Asleep;
            case PetMode.Falling: return DangoFace.Surprised;
            case PetMode.Dragging: return s.ModeTime < 0.85 ? DangoFace.Surprised : DangoFace.Sad;
            case PetMode.Stretching: return s.StretchAmount > 0.5 ? DangoFace.Laugh : DangoFace.Drowsy;
            case PetMode.Eating: return Math.Abs(Math.Sin(s.ModeTime * 13)) < 0.5 ? DangoFace.Speaking : DangoFace.Chewing;
        }
        if (s.Talking && Expression.Talk(s.T) == FaceMouth.Small) return DangoFace.Speaking;
        switch (Expression.Blink(s.T + s.BlinkSeed))
        {
            case FaceEyes.Closed: return DangoFace.Asleep;
            case FaceEyes.Half: return DangoFace.Drowsy;
        }
        switch (s.Mode)
        {
            case PetMode.Happy:
                if (s.ModeTime < 0.44) return DangoFace.Wink;
                return s.ModeTime > 1.32 ? DangoFace.Proud : DangoFace.Laugh;
            case PetMode.Excited: return DangoFace.Eager;
            case PetMode.Docked: return s.Reveal > 0.5 ? DangoFace.Wink : DangoFace.Curious;
            case PetMode.Lying: return DangoFace.Drowsy;
            case PetMode.Sitting: return DangoFace.Curious;
        }
        if (s.AwaitingFood) return DangoFace.Eager;
        if (s.Hungry) return DangoFace.Sad;
        if (s.Mode == PetMode.Idle && s.ModeTime < 0.55)
        {
            if (style == PetStyle.Paper) return DangoFace.Wink;
            if (style == PetStyle.Mochi) return DangoFace.Asleep;
        }
        return DangoFace.Smile;
    }
}

/// 姿势之间的衔接（Mac DangoMotion）：进入坐姿 0.3 秒、趴下 0.42 秒、起身 / 迈步 / 入睡 / 醒来 0.22 秒。
/// 换状态时从已经显示出来的姿势接着过渡；进度按状态时钟算，低帧率和截图也在同一时刻到终点
public struct DangoMotion
{
    public readonly record struct Pose(double Sit, double Rest, double Sleep, double Stride, double Perch,
                                       double Glance = 0, double Lift = 0, double Stretch = 0, double Lag = 0)
    {
        public static readonly Pose Neutral = new(0, 0, 0, 0, 0);
    }

    PetMode? previous;
    Pose start, current;

    public Pose Sample(in RigState s)
    {
        if (previous != s.Mode)
        {
            start = current;
            previous = s.Mode;
        }
        switch (s.Mode)
        {
            case PetMode.Idle or PetMode.Walking or PetMode.Sitting or PetMode.Sleeping or PetMode.Lying or PetMode.Stretching:
            {
                double blend = s.Ease(s.Mode == PetMode.Lying ? 0.42 : s.Mode == PetMode.Sitting ? 0.30 : 0.22);
                double Mix(double from, double to) => from + (to - from) * blend;
                var gesture = s.QuietGesture;
                current = new Pose(
                    Mix(start.Sit, s.Mode == PetMode.Sitting ? 1 : 0),
                    Mix(start.Rest, s.Mode == PetMode.Lying ? 1 : 0),
                    Mix(start.Sleep, s.Mode == PetMode.Sleeping ? 1 : 0),
                    Mix(start.Stride, s.Mode == PetMode.Walking ? Math.Sin(s.WalkPhase) : 0),
                    Mix(start.Perch, s.Mode == PetMode.Sitting && s.Perched ? 1 : 0),
                    Mix(start.Glance, gesture.Turn), Mix(start.Lift, gesture.Lift),
                    Mix(start.Stretch, s.Mode == PetMode.Stretching ? s.StretchAmount : 0),
                    Mix(start.Lag, s.Mode == PetMode.Walking ? Math.Sin(s.WalkPhase - .24) : 0));
                break;
            }
            default:
                // 拖拽、下落、碰撞这些要马上反应的，直接交给物理
                current = Pose.Neutral;
                break;
        }
        return current;
    }

    public static double Attention(in RigState s) => Math.Abs(s.QuietGesture.Turn);
}

/// C 版内置团子（Mac DangoRig）：贴纸风的头（十二种表情）+ 六套造型各自的身体。
/// 图层沿用 StickerParts 的双层白边，关节坐标以脚底为原点，头以下巴为原点，y 朝上
public sealed class DangoLook : IPetLook
{
    readonly PetStyle style;
    readonly bool cat, blob, paper;
    readonly StickerParts parts;
    readonly int tail = -1, earL = -1, earR = -1, legL = -1, legR = -1, torso, head, armL, armR, fold = -1, cookie;
    readonly SKMatrix[] place;
    readonly bool[] shown;
    readonly int[] variant, z;
    readonly Figure figure;
    readonly Dressing dressing = new(0.72);
    DangoMotion motion;
    Box headBox = new(-68, 56, 68, 173), bodyBox = new(-38, 0, 38, 64);
    SKMatrix transform = SKMatrix.Identity;

    /// 上一帧的表情（自测、对照用）
    public DangoFace Face { get; private set; } = DangoFace.Smile;
    public PetStyle Style => style;

    public DangoLook(PetStyle style)
    {
        this.style = BodyCatalog.Known(style);
        cat = this.style == PetStyle.Cat;
        blob = this.style == PetStyle.Mochi;
        paper = this.style == PetStyle.Paper;
        if (blob) bodyBox = new Box(-59, 0, 59, 64);
        var list = new List<StickerParts.Part>();
        int Add(StickerParts.Part p) { list.Add(p); return list.Count - 1; }
        if (cat)
        {
            tail = Add(DangoParts.Tail());
            earL = Add(DangoParts.Ear());
            earR = Add(DangoParts.Ear());
        }
        if (!blob)
        {
            legL = Add(DangoParts.Leg(this.style));
            legR = Add(DangoParts.Leg(this.style));
        }
        torso = Add(DangoParts.Torso(this.style));
        head = Add(DangoParts.Head());
        armL = Add(DangoParts.Arm(this.style));
        armR = Add(DangoParts.Arm(this.style));
        if (paper) fold = Add(DangoParts.Fold());
        cookie = Add(DangoParts.Cookie());
        parts = new StickerParts([.. list]);
        place = new SKMatrix[list.Count];
        shown = [.. list.Select(_ => true)];
        variant = new int[list.Count];
        z = new int[list.Count];
        var smile = DangoHeads.Smile;
        double neck0 = cat || blob ? 56 : 61;
        figure = new Figure(smile.Image, new Box(smile.Rect.Left, smile.Rect.Top + neck0, smile.Rect.Right, smile.Rect.Bottom + neck0),
            SKRect.Create(-25, 0, 50, 58));
        Pose(new RigState { Mode = PetMode.Idle, Facing = 1, Squash = 1 });
    }

    public Box HeadRect => headBox.Tilted(transform);
    public Box HitRect => bodyBox.Tilted(transform);
    /// 内置团子没有照片表情图
    public int? FaceShown => null;
    public Outfit Outfit { get; set; } = new();
    public Outfit OutfitShown => dressing.Shown;
    public SKMatrix Root { get; private set; } = SKMatrix.Identity;

    public void Dispose()
    {
        parts.Dispose();
        dressing.Dispose();
    }

    static SKMatrix At(double x, double y, SKMatrix t) => SKMatrix.CreateTranslation((float)x, (float)y).PreConcat(t);
    static SKMatrix Rot(double a) => SKMatrix.CreateRotation((float)a);
    static SKMatrix Scale(double x, double y) => SKMatrix.CreateScale((float)x, (float)y);

    /// 摆好这一帧的每个部件（Mac DangoRig.update），算出整个身子的变换
    void Pose(in RigState s)
    {
        Face = DangoExpression.Pick(s, style);
        variant[head] = (int)Face;
        double t = s.T, age = s.ModeTime;
        var pose = motion.Sample(s);
        double attention = Math.Abs(pose.Glance);
        double breath = Math.Sin(s.BreathTime * 1.61), step = pose.Stride;
        double sit = pose.Sit, rest = pose.Rest;
        double stretch = pose.Stretch;
        double chew = s.Mode == PetMode.Eating ? Math.Abs(Math.Sin(age * 13)) : 0;
        bool happy = s.Mode == PetMode.Happy;
        double wave = happy ? Math.Min(1, age * 6) * Math.Min(1, Math.Max(0, (0.9 - age) * 5)) : 0;
        double jumpPhase = Math.Min(1, Math.Max(0, (age - 0.61) / 0.63));
        double jump = happy ? 4 * jumpPhase * (1 - jumpPhase) : 0;
        double brace = happy ? Math.Max(0, Math.Max(1 - Math.Abs(age - 0.6) * 7, 1 - Math.Abs(age - 1.25) * 7)) : 0;
        double bounce = step * step, transfer = step * (1.5 - .5 * bounce);
        double bob = jump * 21 + bounce * (blob ? 10 : .65);
        double tilt = (cat ? 0.08 : 0) + breath * 0.035 + sit * 0.15 + wave * 0.12;
        double lean = transfer * .052, neck = (cat || blob ? 56 : 61) + breath - 2 * chew + 4 * stretch;
        var turn = SKMatrix.Identity;
        double squash = s.Squash - 0.075 * brace;
        if (blob) squash += 0.035 * breath + .045 * bounce - 0.09 * sit;
        tilt += (0.24 + 0.03 * breath - tilt) * pose.Sleep;
        neck -= 4 * pose.Sleep;
        squash -= 0.035 * pose.Sleep;
        if (!blob && !cat) bob -= 11 * sit + 12 * pose.Perch;
        neck -= (cat || blob ? 43 : 48) * rest;
        tilt += (0.045 * breath - tilt) * rest;
        if (!paper)
        {
            neck += 2.6 * bounce + 3.8 * s.Look.Y;
            double lag = pose.Lag;
            tilt -= .038 * lag + .135 * s.Look.X;
            squash += .012 * bounce;
        }
        tilt += pose.Glance * .125;
        neck += 3.2 * pose.Lift;
        squash += .026 * pose.Lift;
        if (blob) squash -= 0.047 * attention;
        switch (s.Mode)
        {
            case PetMode.Dragging:
            case PetMode.Falling:
                lean = -.18 * s.Swing;
                tilt += .11 * s.Swing;
                break;
            case PetMode.Excited:
                bob += 4 * Math.Abs(Math.Sin(t * 7));
                tilt += 0.1 * Math.Sin(t * 5);
                break;
            case PetMode.Docked:
                lean = -s.Facing * 0.14;
                tilt -= s.Facing * 0.13;
                break;
            case PetMode.Rolling:
                turn = figure.Grounded(s.RollAngle(figure.Center));
                tilt = 0;
                neck = cat || blob ? 56 : 61;
                break;
        }
        if (s.Talking) tilt += 0.035 * Math.Sin(t * 6);
        if (paper)
        {
            lean += tilt * 0.65 - .07 * s.Look.X + step * .025 + rest * 0.9 - stretch * 0.15;
            neck = 61;
            tilt = 0;
            if (rest > 0)
            {
                turn = figure.Grounded(lean);
                lean = 0;
            }
            else bob += 22 * Math.Abs(lean);
            place[fold] = SKMatrix.Identity;
        }

        var headT = Rot(tilt).PreConcat(Scale(1, 1 + (paper ? 0 : .022 * s.Look.Y)));
        place[head] = At(0, neck, headT);
        var hb = headT.MapRect(SKRect.Create(-68, 0, 136, 117));
        headBox = new Box(hb.Left, hb.Top + neck, hb.Right, hb.Bottom + neck);
        double bodyScale = paper ? 1.07 : (cat || blob ? 1 : 1.07) + breath * 0.015 + stretch * 0.055 - rest * 0.78;
        place[torso] = Scale(cat || blob ? 1 : 1.12, bodyScale);
        if (cat) place[tail] = At(21, 13, Rot(0.23 * Math.Sin(t * 2.6 - 0.6) - step * 0.14));
        for (int j = 0; j < 2; j++)
        {
            double side = j == 0 ? -1 : 1;
            if (cat)
            {
                var ear = headT.MapPoint(new SKPoint((float)(47 * side), 88));
                place[j == 0 ? earL : earR] = At(ear.X, ear.Y + neck,
                    headT.PreConcat(Rot(side * (0.045 * Math.Sin(t * 3) + 0.16 * attention * Math.Sin(age * 8)))).PreConcat(Scale(side, 1)));
            }
            double stride = Math.Max(0, step * side) * Math.Abs(step);
            double lift = paper ? 0 : stride * (cat ? 4 : 8);
            double kick = stride * (style == PetStyle.Uniform ? 0.76 : 0.4) + jump * 0.43;
            if (s.Mode == PetMode.Dragging) kick += 0.35 * Math.Sin(t * 10) * side + s.Swing * 0.4;
            if (s.Mode == PetMode.Falling) kick += 0.25;
            double length = 1;
            if (!cat && !paper)
            {
                kick += 0.48 * sit - 0.40 * pose.Perch;
                length -= 0.38 * sit + pose.Perch * (side * 0.14 * Math.Sin(t * 3.2) - 0.23);
            }
            if (cat) kick += 0.45 * sit;
            if (!blob)
            {
                int leg = j == 0 ? legL : legR;
                shown[leg] = !(rest > 0.55 && !paper);
                place[leg] = At(side * (cat ? 25 : 11), 24 + lift, Scale(side, length).PreConcat(Rot(paper ? 0 : kick)));
            }
            double angle = 0.17 + pose.Lift * .35 - transfer * side * (style == PetStyle.Uniform ? 0.72 : 0.43) + stretch * 2.22 + jump * 1.12;
            double waving = s.Mode == PetMode.Docked && s.Reveal > 0.5 && side == s.Facing ? 1 : wave;
            if (side > 0 || s.Mode == PetMode.Docked) angle += waving * (2.22 + 0.36 * Math.Sin(age * 15));
            switch (s.Mode)
            {
                case PetMode.Dragging: angle = 0.42 + side * (.26 * Math.Sin(t * 9) - s.Swing * .35); break;
                case PetMode.Falling: angle = 1.7 + 0.15 * Math.Sin(t * 11); break;
                case PetMode.Eating: angle = -1.08 - chew * 0.16; break;
                case PetMode.Excited: angle = 1.02 + 0.17 * breath; break;
                case PetMode.Rolling: angle = -0.7; break;
            }
            switch (s.Holding)
            {
                case PropKind.Fan when side < 0: angle = 1.6 + 0.25 * Math.Sin(t * 11); break;
                case PropKind.Sign when side > 0: angle = 1.24; break;
                case PropKind.Book or PropKind.File: angle = -1.05; break;
                case PropKind.Keyboard: angle = -0.58 + side * 0.15 * Math.Sin(t * 17); break;
            }
            if (paper) angle = 0.44;
            double hx = side * (cat ? 13 : 28), hy = (cat ? 32 : 51) + stretch * 3;
            if (s.Mode == PetMode.Eating) { hx = side * 27; hy = 52; }
            if (cat && (waving > 0 || stretch > 0)) hy += 14 * Math.Max(waving, stretch);
            if (blob)
            {
                hx = side * 23 + side * angle * 5; hy = 41 + angle * 6 + breath;
                if (s.Mode == PetMode.Eating) { hx = side * 10; hy = 45 + chew; }
                angle *= 0.25;
            }
            int arm = j == 0 ? armL : armR;
            // 趴下时袖口藏在脸后，只露出手掌
            z[arm] = !paper && rest > 0 ? -1 : 0;
            if (!paper && rest > 0)
            {
                hy += ((blob ? 8 : 31) - hy) * rest;
                hx += (side * 28 - hx) * rest;
                angle *= 1 - rest;
            }
            place[arm] = At(hx, hy, Scale(side, 1).PreConcat(Rot(angle)));
        }
        shown[cookie] = s.Mode == PetMode.Eating;
        if (shown[cookie]) place[cookie] = At(0, (cat || blob ? 48 : 52) + 7 * (1 - chew), Rot(chew * 0.2));
        // 与原有 128 点头宽一致；落地压缩固定脚底，点击区域跟着姿态走
        transform = SKMatrix.CreateTranslation(0, (float)bob).PreConcat(turn).PreConcat(Rot(lean))
            .PreConcat(Scale(0.94 * (2 - squash), 0.94 * squash));
    }

    public void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s)
    {
        Pose(s);
        float u = (float)unit;
        var root = c.TotalMatrix
            .PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y))
            .PreConcat(SKMatrix.CreateScale(u, -u))                      // 从这里起是「点」、y 朝上（和 Mac 一样）
            .PreConcat(transform);
        Root = root;
        parts.Draw(c, root, place, shown, unit, variant, z, (i, m) =>
        {
            // 装扮挂在头上，跟着头转，压在头的彩色图上面、手臂下面（Mac AccessoryLayers(host: head.color)）
            if (i != head) return;
            var smile = DangoHeads.Smile;
            var photo = m.PreConcat(SKMatrix.CreateTranslation(smile.Rect.Left, smile.Rect.Top));
            dressing.Draw(c, photo, smile.Image, 1.0 / DangoHeads.Pixels, DangoHeads.Anchors, Outfit, unit);
        });
    }
}

/// 内置团子的头像和对照图（Mac DangoSprites.head + DefaultPet + Portrait.avatar）。
/// 只缓存六套内置造型的头像，不碰用户照片
public static class DangoHeads
{
    /// 笑脸头图每点几个像素（和 Mac StickerArt.scale 一样）
    public const float Pixels = 2;
    static (SKImage Image, SKRect Rect)? smile;

    /// 笑脸的彩色头图（不带白边），rect = 在头的坐标里（点、y 朝上、下巴为原点）占的范围。轮廓、装扮定位用
    public static (SKImage Image, SKRect Rect) Smile => smile ??= Render(DangoFace.Smile, white: false);

    /// 装扮定位用的五官位置（图片像素、y 朝下；Mac setOutfit）
    public static FaceAnchors Anchors
    {
        get
        {
            var r = Smile.Rect;
            PointD P(double x, double y) => new((x - r.Left) * Pixels, (r.Bottom - y) * Pixels);
            return new FaceAnchors(P(-23, 35), P(23, 35), P(0, 0), 118 * Pixels);
        }
    }

    /// 一张脸画成图（white = 连白色贴纸底一起），rect 同上
    public static (SKImage Image, SKRect Rect) Render(DangoFace face, bool white = true, float pixels = Pixels)
    {
        var paths = DangoArt.Outline();
        try
        {
            var b = StickerArt.Bounds(paths);
            float pad = (white ? StickerArt.Outline : 2) + 1;
            b.Inflate(pad, pad);
            b = new SKRect(MathF.Floor(b.Left), MathF.Floor(b.Top), MathF.Ceiling(b.Right), MathF.Ceiling(b.Bottom));
            var info = new SKImageInfo((int)(b.Width * pixels), (int)(b.Height * pixels), SKColorType.Bgra8888, SKAlphaType.Premul);
            using var s = SKSurface.Create(info);
            var c = s.Canvas;
            c.Clear(SKColors.Transparent);
            c.Scale(pixels, -pixels);
            c.Translate(-b.Left, -b.Bottom);
            if (white)
            {
                using var paint = new SKPaint
                {
                    Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = StickerArt.Outline * 2,
                    StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
                };
                foreach (var p in paths) c.DrawPath(p, paint);
            }
            new DangoArt(c).Draw(face);
            return (s.Snapshot(), b);
        }
        finally { foreach (var p in paths) p.Dispose(); }
    }

    /// 十二种表情排成 4 × 3（和 Mac SheetRenderer.dangoFaces 一样的顺序和间距），跨平台对照用
    public static SKImage FaceSheet()
    {
        var info = new SKImageInfo(1360, 900, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        var c = s.Canvas;
        c.Clear(SKColors.Transparent);
        var faces = Enum.GetValues<DangoFace>();
        using var paint = new SKPaint { IsAntialias = true };
        for (int i = 0; i < faces.Length; i++)
        {
            var (img, r) = Render(faces[i], white: true, pixels: 2);
            using (img)
            {
                // Mac：y 朝上，第 i 张的下巴在 (i%4*170+85, (2-i/4)*150+16)，整张放大 2 倍
                float cx = (i % 4 * 170 + 85) * 2, chinUp = ((2 - i / 4) * 150 + 16) * 2;
                float chinY = 900 - chinUp;
                c.DrawImage(img, SKRect.Create(cx + r.Left * 2, chinY - r.Bottom * 2, r.Width * 2, r.Height * 2),
                    new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
            }
        }
        return s.Snapshot();
    }

    static readonly Dictionary<string, SKImage> avatars = [];

    /// 某套造型的内置团子头像：站着那一帧的上半身，裁成正方形（Mac Portrait.avatar）。
    /// 每套只画一次，存在这里一直用（一共六张）；用户照片不走这里
    public static SKImage Avatar(PetStyle style)
    {
        style = BodyCatalog.Known(style);
        if (avatars.TryGetValue(style.RawValue, out var done)) return done;
        using var look = new DangoLook(style);
        using var full = Portrait.Render(look, 2);
        SKImage img;
        if (full == null) img = Render(DangoFace.Smile).Image;
        else
        {
            int side = Math.Min(full.Width, full.Height);
            img = full.Subset(SKRectI.Create((full.Width - side) / 2, 0, side, side));
        }
        avatars[style.RawValue] = img;
        return img;
    }
}
