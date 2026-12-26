using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 大头Q版身体某一帧的姿势（Mac ChibiPose）。角度单位是弧度，正数 = 逆时针（y 轴向上）。
/// 手臂：左臂负数 = 往外张开，右臂正数 = 往外张开。腿绕胯部转
public struct ChibiPose
{
    public double LegL, LegR, LiftL, LiftR;
    public double ArmL = -0.14, ArmR = 0.14;
    public double TorsoSY = 1;                 // 呼吸：身体以下摆为支点微微伸缩
    public double LegSYL = 1, LegSYR = 1;      // 腿朝前伸 / 晃的时候正面看变短
    public bool BodyHidden;                    // 趴着时身子藏在头后面
    public ChibiPose() { }
}

/// 衣服的画法（Mac BodyOutfit 里 Q版人用的三种）
public enum ChibiOutfit { Hoodie, Suit, Tracksuit }

/// Q版人身体用的一套颜色（Mac ChibiPalette）。卫衣：从照片里取的衣服色和肤色推出来；西装、校服：按模板的主色 / 点缀色
public sealed class ChibiPalette
{
    public readonly ChibiOutfit Outfit;
    public readonly SKColor ShirtTop, ShirtBottom, ShirtRib, ShirtLine;
    public readonly SKColor PantsTop, PantsBottom, PantsLine;
    public readonly SKColor Skin, SkinTop, SkinBottom, SkinLine, Shoe, ShoeLine;
    public readonly SKColor Hood, HoodLine, HoodInside;         // 领口：帽圈、线、开口里面的暗面
    public readonly SKColor Cord;                               // 帽绳：衣服很浅时用深色，否则用白色
    public readonly SKColor Accent, AccentDark, AccentLine;     // 领带 / 校服色块
    public readonly SKColor Inner, InnerLine;                   // 西装里面的白衬衫
    public readonly Rgb ShirtLineRgb;

    public ChibiPalette(ChibiOutfit outfit, Rgb shirt, Rgb a, Rgb s)
    {
        Outfit = outfit;
        double lum = Tone.Luminance(shirt);
        ShirtTop = Tone.Mix(shirt, Tone.White, 0.14).Sk();
        ShirtBottom = shirt.Scaled(0.9).Sk();
        ShirtRib = shirt.Scaled(0.8).Sk();
        // 深色衣服用偏亮的线，浅色衣服用加深的线，保证手臂压在身体前面时分得清
        ShirtLineRgb = Tone.Line(shirt);
        ShirtLine = ShirtLineRgb.Sk();

        Rgb pants;
        switch (outfit)
        {
            case ChibiOutfit.Suit: pants = shirt.Scaled(0.82); break;       // 西裤和外套一个颜色，稍深
            case ChibiOutfit.Tracksuit: pants = a; break;                   // 校服裤子是色块的颜色
            default:
                // 卫衣：默认牛仔蓝；衣服本身是蓝色系就换成卡其色，免得上下糊成一片
                Rgb denim = new(0.30, 0.37, 0.54), khaki = new(0.80, 0.70, 0.55);
                pants = Tone.Distance(shirt, denim) < 0.32 ? khaki : denim;
                break;
        }
        PantsTop = Tone.Mix(pants, Tone.White, 0.06).Sk();
        PantsBottom = pants.Scaled(0.88).Sk();
        PantsLine = (outfit == ChibiOutfit.Hoodie ? pants.Scaled(0.62) : Tone.Line(pants)).Sk();

        // 照片平均出来的肤色偏灰，提一点饱和度再上色
        Rgb warm = new(0.62, 0.24, 0.16);
        Rgb tone = Tone.Vivid(s, 1.12);
        Skin = tone.Sk();
        SkinTop = Tone.Mix(tone, Tone.White, 0.07).Sk();
        SkinBottom = Tone.Mix(tone, warm, 0.06).Sk();
        SkinLine = Tone.Mix(tone.Scaled(0.66), warm, 0.22).Sk();
        Rgb collar = outfit == ChibiOutfit.Tracksuit ? a : shirt;
        Hood = Tone.Mix(collar, Tone.White, 0.09).Sk();
        HoodLine = Tone.Line(collar).Sk();
        HoodInside = Tone.Mix(collar.Scaled(0.5), warm.Scaled(0.5), 0.25).Sk();
        switch (outfit)
        {
            case ChibiOutfit.Suit:        // 深棕皮鞋
                Shoe = new Rgb(0.26, 0.17, 0.14).Sk(); ShoeLine = new Rgb(0.13, 0.08, 0.07).Sk(); break;
            case ChibiOutfit.Tracksuit:   // 小白鞋
                Shoe = new Rgb(0.97, 0.97, 0.96).Sk(); ShoeLine = new Rgb(0.58, 0.60, 0.64).Sk(); break;
            default:
                Shoe = new Rgb(1, .96, .89).Sk(); ShoeLine = new Rgb(.53, .38, .29).Sk(); break;
        }
        Cord = lum > 0.78 ? shirt.Scaled(0.55).Sk() : Tone.Gray(0.97);
        // 领带和外套颜色太接近（藏青衬衫配藏青西装）就把领带调亮，免得看不见
        if (outfit == ChibiOutfit.Suit && Tone.Distance(a, shirt) < 0.3) a = Tone.Mix(a, Tone.White, 0.5);
        Accent = a.Sk();
        AccentDark = a.Scaled(0.82).Sk();
        AccentLine = Tone.Line(a).Sk();
        Inner = new Rgb(0.98, 0.98, 0.97).Sk();
        InnerLine = new Rgb(0.66, 0.68, 0.73).Sk();
    }
}

/// 大头Q版小人（卫衣 / 西装 / 校服，Mac ChibiRig + ChibiBodyPainter）：照片里抠出的头 + 程序画的小身体。
/// 圆滚滚的上衣、短手短脚、圆头鞋，外面一圈和照片头一样的白色贴纸描边。身材、关节位置都一样，所以动作通用
public sealed class ChibiLook : IPetLook
{
    PoseBlend<(ChibiPose body, double tilt, double bob, double headDY, double lean, double sideAngle, double hitOffset)> transition;
    // 尺寸
    public const float HemY = 20;            // 衣服下摆（下面露出一截裤腿）
    public const float TopY = 57;            // 领口（会被头挡住）
    public const float HemHalf = 27;         // 下摆半宽
    public const float ShoulderHalf = 20;    // 肩膀半宽
    public const float HipX = 8, HipY = 24;
    public const float ShoulderX = 18, ShoulderY = 46;
    public const double NeckY = 52;          // 头图的下沿（下巴在它上面约 5 点，中间露出脖子）

    readonly ChibiPalette pal;
    readonly SKPath torso = TorsoPath(), neck = NeckPath();
    readonly HeadArt head;
    readonly int[] sources = [0, 1, 2, 3, 3];
    readonly StickerParts parts;          // 从后往前：左腿、右腿、身体、左手、右手
    readonly Figure figure;
    readonly SKMatrix[] place = new SKMatrix[5];
    readonly bool[] shown = [true, true, true, true, true];

    public ChibiLook(SKImage? headImage, ChibiPalette palette, FaceFrames? face = null)
    {
        pal = palette;
        head = new HeadArt(headImage, face, 98, 96);
        var legL = new Leg(-1); var legR = new Leg(1);
        // 身体是按脚底坐标画的，换成以支点（下摆中心）为原点
        var torsoAtPivot = Shift(torso, 0, -HemY); var neckAtPivot = Shift(neck, 0, -HemY);
        parts = new StickerParts(
            new StickerParts.Part(legL.Parts, c => DrawLeg(legL, c)),
            new StickerParts.Part(legR.Parts, c => DrawLeg(legR, c)),
            new StickerParts.Part([torsoAtPivot, neckAtPivot], c => { c.Translate(0, -HemY); DrawTorso(torso, c); }),
            ArmPart(Hand.Rest), ArmPart(Hand.Grip), ArmPart(Hand.Open)) { Photo = true };
        parts.PreparePhoto();
        var ink = InkBounds(new ChibiPose());
        ink.Inflate(-5, -5);
        figure = new Figure(head.Image, head.Rect(NeckY), ink, 17);
    }

    /// 某种 Q版造型、某张照片的颜色
    public static ChibiLook Make(SKImage? headImage, PetStyle style, Rgb shirt, Rgb skin, FaceFrames? face = null)
    {
        if (style == PetStyle.Suit)
            return new(headImage, new ChibiPalette(ChibiOutfit.Suit, new Rgb(0.20, 0.23, 0.31), Tone.IsNeutral(shirt) ? new Rgb(0.80, 0.25, 0.27) : shirt, skin), face);
        if (style == PetStyle.Uniform)
            return new(headImage, new ChibiPalette(ChibiOutfit.Tracksuit, new Rgb(0.97, 0.97, 0.96), new Rgb(0.20, 0.36, 0.72), skin), face);
        double spread = Math.Max(shirt.R, Math.Max(shirt.G, shirt.B)) - Math.Min(shirt.R, Math.Min(shirt.G, shirt.B));
        if (spread < .13) shirt = Tone.Mix(shirt, new Rgb(.57, .71, .87), .84);
        return new(headImage, new ChibiPalette(ChibiOutfit.Hoodie, shirt, shirt, skin), face);
    }

    /// 侧躺、打滚时头和身子跟着转（Mac ChibiRig.tilted）
    SKMatrix tilted = SKMatrix.Identity;
    public Box HeadRect => head.Rect(NeckY).Tilted(tilted);
    public Box HitRect => new Box(-38, 0, 38, NeckY + 8).Tilted(tilted);
    public int? FaceShown => head.FaceShown;
    public Outfit Outfit { get => head.Outfit; set => head.Outfit = value; }
    public Outfit OutfitShown => head.OutfitShown;
    public SKMatrix Root { get; private set; } = SKMatrix.Identity;

    public void Dispose()
    {
        parts.Dispose();
        torso.Dispose();
        neck.Dispose();
        head.Dispose();
    }

    // MARK: 支点（部件图贴在身体上的位置）

    static SKPoint HipPivot(double side, double lift) => new((float)(side * HipX), (float)(HipY + lift));
    /// 身体伸缩时肩膀跟着上下
    static SKPoint ShoulderPivot(double side, double torsoSY) => new((float)(side * ShoulderX), (float)(HemY + (ShoulderY - HemY) * torsoSY));

    void Pose(in ChibiPose p)
    {
        place[2] = SKMatrix.CreateTranslation(0, HemY).PreConcat(SKMatrix.CreateScale(1, (float)p.TorsoSY));
        place[0] = Rot(HipPivot(-1, p.LiftL), p.LegL).PreConcat(SKMatrix.CreateScale(1, (float)p.LegSYL));
        place[1] = Rot(HipPivot(1, p.LiftR), p.LegR).PreConcat(SKMatrix.CreateScale(1, (float)p.LegSYR));
        place[3] = Rot(ShoulderPivot(-1, p.TorsoSY), p.ArmL);
        place[4] = Rot(ShoulderPivot(1, p.TorsoSY), p.ArmR).PreConcat(SKMatrix.CreateScale(-1, 1));
        shown[0] = shown[1] = shown[2] = !p.BodyHidden;
        shown[3] = shown[4] = true;
    }

    static SKMatrix Rot(SKPoint at, double angle) => SKMatrix.CreateTranslation(at.X, at.Y).PreConcat(SKMatrix.CreateRotation((float)angle));

    /// 某个姿势下整个身体（连描边和投影）占多大地方（Mac ChibiBodyPainter.inkBounds）
    public static SKRect InkBounds(ChibiPose p)
    {
        var torsoT = SKMatrix.CreateTranslation(0, HemY).PreConcat(SKMatrix.CreateScale(1, (float)p.TorsoSY)).PreConcat(SKMatrix.CreateTranslation(0, -HemY));
        using var torso = TorsoPath();
        using var neck = NeckPath();
        var r = torsoT.MapRect(torso.Bounds);
        r.Union(torsoT.MapRect(neck.Bounds));
        foreach (var (side, angle, lift) in new[] { (-1.0, p.LegL, p.LiftL), (1.0, p.LegR, p.LiftR) })
        {
            var leg = new Leg(side);
            var t = Rot(HipPivot(side, lift), angle);
            foreach (var q in leg.Parts) { r.Union(t.MapRect(q.Bounds)); q.Dispose(); }
        }
        foreach (var (side, angle) in new[] { (-1.0, p.ArmL), (1.0, p.ArmR) })
        foreach (var shape in Enum.GetValues<Hand>())
        {
            var arm = new Arm(shape);
            var t = Rot(ShoulderPivot(side, p.TorsoSY), angle).PreConcat(SKMatrix.CreateScale((float)-side, 1));
            foreach (var q in arm.Parts) { r.Union(t.MapRect(q.Bounds)); q.Dispose(); }
        }
        float grow = (float)(StickerArt.Outline + StickerArt.ShadowRadius * 2);
        r.Inflate(grow, grow);
        r.Offset(0, -(float)StickerArt.ShadowDown);
        return r;
    }

    static SKPath Shift(SKPath p, float dx, float dy)
    {
        using var b = new SKPathBuilder();
        b.AddPath(p, SKMatrix.CreateTranslation(dx, dy));
        return b.Detach();
    }

    // MARK: 一帧（Mac ChibiRig.update）

    public void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s)
    {
        double t = s.T;
        double br = Math.Sin(s.BreathTime * 2.4);   // 呼吸
        var p = new ChibiPose();
        double legA = 0, tilt = 0, bob = 0, headDY = 0, walkLean = 0, lean = 0;
        double sideAngle = 0;
        var turn = SKMatrix.Identity;      // 侧躺 / 打滚：整个身体绕中心转
        bool legsShown = false;            // 身子藏起来时腿还要露出来（趴着翘脚）

        switch (s.Mode)
        {
            case PetMode.Idle:
                p.ArmL = -0.14 - br * 0.05; p.ArmR = 0.14 + br * 0.05;
                tilt = Math.Sin(t * 0.9) * 0.05; p.TorsoSY = 1 + br * 0.025; headDY = br * 1.0;
                break;
            case PetMode.Walking:
            {
                double w = Math.Sin(s.WalkPhase) * s.Ease(.14);
                // 两条腿轮流抬起（正面视角下比剪刀式摆腿自然，不会交叉）
                p.LiftL = Math.Max(0, w) * Math.Abs(w) * 8; p.LiftR = Math.Max(0, -w) * Math.Abs(w) * 8;
                walkLean = -s.Facing * 0.12;
                double arm = Math.Sin(s.WalkPhase - .20) * s.Ease(.14);
                p.ArmL = -.15 + arm * .46; p.ArmR = .15 + arm * .46;
                lean = -w * .055;
                p.TorsoSY = 1 + .045 * w * w;
                headDY = 2.6 * w * w;
                bob = .6 * w * w;
                tilt = -s.Facing * 0.07 + w * 0.03;
                break;
            }
            case PetMode.Sleeping:
            {
                double b2 = Math.Sin(t * 1.3);
                tilt = 0.38; headDY = -4 + b2 * 1.2; p.TorsoSY = 1 + b2 * 0.03;
                p.ArmL = -0.06; p.ArmR = 0.06;
                break;
            }
            case PetMode.Dragging:
            {
                double w = Math.Sin(t * 10);
                legA = w * 0.35 + s.Swing * 0.5;
                p.ArmL = -2.3 + w * 0.35; p.ArmR = 2.3 + w * 0.35;
                lean = -s.Swing * .15; tilt = s.Swing * .09;
                break;
            }
            case PetMode.Falling:
            {
                double w = Math.Sin(t * 14);
                p.ArmL = -2.1 + w * 0.2; p.ArmR = 2.1 - w * 0.2; legA = -0.25;
                lean = -s.Swing * .15; tilt = s.Swing * .09;
                break;
            }
            case PetMode.Eating:
            {
                double k = Math.Abs(Math.Sin(s.ModeTime * 13));
                headDY = -k * 5;
                p.ArmL = EatingAngle(k); p.ArmR = -p.ArmL;     // 两只手捧在胸前
                tilt = Math.Sin(s.ModeTime * 6) * 0.05;
                break;
            }
            case PetMode.Happy:
            {
                double w = Math.Sin(t * 12);
                p.ArmL = -1.8 + w * .18; p.ArmR = 1.8 + w * .18;
                tilt = Math.Sin(t * 9) * 0.13;
                bob = Math.Abs(Math.Sin(t * 9)) * 7;
                break;
            }
            case PetMode.Excited:
            {
                double w = Math.Sin(t * 9);
                p.ArmL = -1.1 + w * 0.15; p.ArmR = 1.1 - w * 0.15;
                bob = Math.Abs(Math.Sin(t * 8)) * 3;
                tilt = Math.Sin(t * 5) * 0.06;
                break;
            }
            case PetMode.Docked:
                // 身子往屏幕里歪，像从墙后面探头
                lean = -s.Facing * 0.16;
                tilt = -s.Facing * 0.12 + Math.Sin(t * 0.9) * 0.03;
                p.TorsoSY = 1 + br * 0.025;
                if (s.Reveal > 0.5)
                {   // 探出头时，靠里的那只手挥一挥
                    double wave = -1.8 + Math.Sin(t * 12) * 0.35;
                    if (s.Facing < 0) p.ArmL = wave; else p.ArmR = -wave;
                }
                break;
            case PetMode.Sitting:
            {
                // 一屁股坐下：整个人往下沉，下摆贴地
                double e = s.Ease(0.3);
                bob = (s.Perched ? -24 : -16) * e;
                tilt = Math.Sin(t * 0.8) * 0.06;
                p.TorsoSY = 1 + br * 0.02; headDY = br * 0.8;
                if (s.Perched)
                {
                    // 坐在窗口顶边上：两条腿垂下来，一前一后地晃（正面看就是脚一伸一缩）
                    double k = Math.Sin(t * 3.2);
                    p.LegSYL = 1 - e * (0.12 + 0.14 * k); p.LegSYR = 1 - e * (0.12 - 0.14 * k);
                    p.LegL = -0.08 * e; p.LegR = 0.08 * e;
                    p.ArmL = -0.5; p.ArmR = 0.5;       // 手撑在两边
                }
                else
                {
                    // 坐在地上：腿朝前伸（正面看缩短了），手放在腿边
                    p.LegSYL = 1 - 0.5 * e; p.LegSYR = 1 - 0.5 * e;
                    p.LegL = -0.35 * e; p.LegR = 0.35 * e;
                    p.ArmL = -0.32; p.ArmR = 0.32;
                }
                break;
            }
            case PetMode.Lying:
            {
                double e = s.Ease(0.45);
                if (s.Variant % 2 == 1)
                {
                    // 趴着：下巴搁在两只手上，身子藏在大头后面，两只小脚从头后面翘起来轮流晃
                    bob = -38 * e;
                    p.BodyHidden = e > 0.6;
                    p.ArmL = 1.25 * e; p.ArmR = -1.25 * e;
                    tilt = Math.Sin(t * 0.7) * 0.08;
                    headDY = -9 * e + br * 0.8;      // 下巴压在手上
                    double k = Math.Sin(t * 2.4);
                    // 胯挪到头顶附近（藏在头后面），脚尖从头顶冒出来
                    double lift = NeckY + head.Height - 20 - HipY;
                    p.LiftL = lift * e; p.LiftR = lift * e;
                    p.LegL = (-Math.PI + 0.75 + k * 0.25) * e;
                    p.LegR = (Math.PI - 0.75 + k * 0.25) * e;
                    legsShown = true;
                }
                else
                {
                    // 侧躺：整个人往脸朝的那边倒下，两条腿轮流蹬一蹬
                    sideAngle = s.Facing * (Math.PI / 2) * e;
                    double k = Math.Sin(t * 2.6);
                    legA = k * 0.25 * e;
                    p.ArmL = -0.5 - br * 0.05; p.ArmR = 0.9;
                    tilt = -s.Facing * 0.1 * e;
                    p.TorsoSY = 1 + br * 0.02;
                }
                break;
            }
            case PetMode.Rolling:
                // 抱成一团往前滚
                turn = figure.Grounded(s.RollAngle(figure.Center));
                p.ArmL = 0.9; p.ArmR = -0.9;
                legA = 0.2;
                break;
            case PetMode.Stretching:
            {
                // 伸懒腰：两只手举过头顶，身子拉长，踮一踮脚
                double k = s.StretchAmount;
                p.ArmL = -0.14 - k * 2.8; p.ArmR = 0.14 + k * 2.8;
                p.TorsoSY = 1 + 0.07 * k;
                headDY = 4 * k;
                bob = 2.5 * k;
                tilt = Math.Sin(s.ModeTime * 3) * 0.06 * k;
                p.LegL = -0.05 * k; p.LegR = 0.05 * k;
                break;
            }
        }

        tilt -= .14 * s.Look.X;
        headDY += 3.6 * s.Look.Y;
        p.LegL += legA + walkLean; p.LegR += -legA + walkLean;
        // 拿着道具：左手扇扇子、右手举牌、两只手捧着文件 / 书、敲键盘
        switch (s.Holding)
        {
            case PropKind.Fan: p.ArmL = -1.75 + Math.Sin(t * 11) * 0.25; break;
            case PropKind.Sign: p.ArmR = 1.45; break;
            case PropKind.File or PropKind.Book: p.ArmL = 1.1; p.ArmR = -1.1; break;
            case PropKind.Keyboard: p.ArmL = 0.6 + Math.Sin(t * 17) * 0.14; p.ArmR = -0.6 + Math.Sin(t * 17 + 1.7) * 0.14; break;
        }
        var gesture = s.QuietGesture;
        tilt += .115 * gesture.Turn;
        headDY += 3.5 * gesture.Lift;
        p.ArmL -= .26 * gesture.Lift;
        p.ArmR += .26 * gesture.Lift;
        // 命中区只跟随趴下时的下移，不能在换状态时突然套用坐姿或步态的位移。
        double hitOffset = s.Mode is PetMode.Lying or PetMode.Rolling ? bob : 0;
        (p, tilt, bob, headDY, lean, sideAngle, hitOffset) = transition.Sample(s,
            (p, tilt, bob, headDY, lean, sideAngle, hitOffset), static (a, b, k) =>
        {
            double Mix(double x, double y) => x + (y - x) * k;
            var body = b.body;
            body.LegL = Mix(a.body.LegL, b.body.LegL);
            body.LegR = Mix(a.body.LegR, b.body.LegR);
            body.LiftL = Mix(a.body.LiftL, b.body.LiftL);
            body.LiftR = Mix(a.body.LiftR, b.body.LiftR);
            body.ArmL = Mix(a.body.ArmL, b.body.ArmL);
            body.ArmR = Mix(a.body.ArmR, b.body.ArmR);
            body.TorsoSY = Mix(a.body.TorsoSY, b.body.TorsoSY);
            body.LegSYL = Mix(a.body.LegSYL, b.body.LegSYL);
            body.LegSYR = Mix(a.body.LegSYR, b.body.LegSYR);
            if (k < .4) body.BodyHidden = a.body.BodyHidden;
            return (body, Mix(a.tilt, b.tilt),
                    Mix(a.bob, b.bob),
                    Mix(a.headDY, b.headDY),
                    Mix(a.lean, b.lean),
                    Mix(a.sideAngle, b.sideAngle), Mix(a.hitOffset, b.hitOffset));
        });
        if (sideAngle != 0) turn = figure.Grounded(sideAngle);
        if (p.BodyHidden) legsShown = true;
        Pose(p);
        if (legsShown) shown[0] = shown[1] = true;

        // 落地挤压：变矮的同时变宽，以脚底为支点
        float u = (float)unit;
        var root = c.TotalMatrix
            .PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y))
            .PreConcat(SKMatrix.CreateScale(u, -u))                      // 从这里起是「点」、y 朝上（和 Mac 一样）
            .PreConcat(SKMatrix.CreateTranslation(0, (float)bob))
            .PreConcat(turn)
            .PreConcat(SKMatrix.CreateRotation((float)lean))
            .PreConcat(SKMatrix.CreateScale((float)(2 - s.Squash), (float)s.Squash));
        Root = root;
        var (left, right) = Hands(s);
        sources[3] = 3 + (int)left;
        sources[4] = 3 + (int)right;
        parts.Draw(c, root, place, shown, unit, sources: sources);
        head.Draw(c, root, NeckY + headDY, tilt, unit, s);
        tilted = SKMatrix.CreateTranslation(0, (float)hitOffset).PreConcat(turn);
    }

    // MARK: 上衣

    /// A 字小上衣：肩膀圆、下摆微微张开
    public static SKPath TorsoPath()
    {
        float hw = HemHalf, sw = ShoulderHalf, top = TopY, hem = HemY, r = 8;
        // 从领口顺时针画一圈：右肩 → 右侧 → 下摆 → 左侧 → 左肩
        return StickerArt.Path(b =>
        {
            b.MoveTo(0, top);
            b.CubicTo(sw * 0.62f, top, sw + 1, top - 2, sw + 2, top - 9);
            b.CubicTo(sw + 5, top - 17, hw + 1, hem + 13, hw, hem + r);
            b.QuadTo(hw, hem - 0.5f, hw - r, hem - 0.5f);
            b.QuadTo(0, hem - 2.6f, -(hw - r), hem - 0.5f);
            b.QuadTo(-hw, hem - 0.5f, -hw, hem + r);
            b.CubicTo(-(hw + 1), hem + 13, -(sw + 5), top - 17, -(sw + 2), top - 9);
            b.CubicTo(-(sw + 1), top - 2, -sw * 0.62f, top, 0, top);
            b.Close();
        });
    }

    /// 脖子：上端伸进头后面（抬头、点头时不断开），下端收在领口里
    static SKPath NeckPath() => StickerArt.Path(b =>
    {
        b.MoveTo(-7.4f, 66);
        b.QuadTo(-7, 54, -9, 50);
        b.QuadTo(0, 44.5f, 9, 50);
        b.QuadTo(7, 54, 7.4f, 66);
        b.Close();
    });

    void DrawNeck(SKCanvas c)
    {
        StickerArt.Gradient(c, neck, pal.SkinBottom, pal.Skin);
        c.Save();
        c.ClipPath(neck, antialias: true);
        StickerArt.SoftShadow(c, new SKPoint(0, 59), 17, 8.5f, 0.5);     // 下巴的影子
        c.Restore();
        StickerArt.Stroke(c, neck, pal.SkinLine, 0.9f);
    }

    /// 领口开口：里面是衣服内侧的暗面，脖子从里面伸出来
    void DrawOpening(SKPath hole, SKCanvas c)
    {
        StickerArt.Fill(c, hole, pal.HoodInside);
        c.Save();
        c.ClipPath(hole, antialias: true);
        DrawNeck(c);
        c.Restore();
    }

    void DrawTorso(SKPath torso, SKCanvas c)
    {
        var box = torso.Bounds;          // y 朝上：Top 是最低处，Bottom 是最高处
        c.Save();
        c.ClipPath(torso, antialias: true);
        StickerArt.LinearDown(c, box, pal.ShirtTop, pal.ShirtBottom);
        switch (pal.Outfit)
        {
            case ChibiOutfit.Suit: DrawSuitFront(box, c); break;
            case ChibiOutfit.Tracksuit: DrawTracksuitFront(box, c); break;
            default: DrawHoodieFront(box, c); break;
        }
        c.Restore();
        StickerArt.Stroke(c, torso, pal.ShirtLine);
        // 衣服轮廓线压过了脖子，把领口以上那一截补回来
        c.Save();
        c.ClipRect(SKRect.Create(-20, TopY - 1.4f, 40, 20), antialias: true);
        DrawNeck(c);
        c.Restore();
    }

    static SKPath Polygon(params (float x, float y)[] points) => StickerArt.Path(b =>
    {
        b.MoveTo(points[0].x, points[0].y);
        foreach (var (x, y) in points.Skip(1)) b.LineTo(x, y);
        b.Close();
    });

    static void Shape(SKCanvas c, SKPath path, SKColor color, SKColor line, float width)
    {
        StickerArt.Fill(c, path, color);
        StickerArt.Stroke(c, path, line, width);
    }

    static void Shape(SKCanvas c, SKPath path, SKColor top, SKColor bottom, SKColor line, float width)
    {
        StickerArt.Gradient(c, path, top, bottom);
        StickerArt.Stroke(c, path, line, width);
    }

    /// 卫衣：罗纹下摆 + 袋鼠口袋 + 一圈软帽领，正面兜住脖子
    void DrawHoodieFront(SKRect box, SKCanvas c)
    {
        float minY = box.Top;
        StickerArt.FillRect(c, SKRect.Create(box.Left, minY - 1, box.Width, HemY + 4.5f - minY + 1), pal.ShirtRib.WithAlpha(A(0.8)));
        using var pocket = StickerArt.Path(b =>
        {
            b.MoveTo(-15.5f, 25.5f);
            b.LineTo(15.5f, 25.5f);
            b.QuadTo(14.5f, 33.5f, 11, 37);
            b.LineTo(-11, 37);
            b.QuadTo(-14.5f, 33.5f, -15.5f, 25.5f);
            b.Close();
        });
        Shape(c, pocket, pal.ShirtTop, pal.ShirtBottom, pal.ShirtLine, 0.9f);

        using var hood = StickerArt.Path(b =>
        {
            b.MoveTo(-23, 60);
            b.CubicTo(-25, 48, -13, 41.5f, 0, 41.5f);
            b.CubicTo(13, 41.5f, 25, 48, 23, 60);
            b.Close();
        });
        Shape(c, hood, pal.Hood, pal.ShirtBottom, pal.HoodLine, 1.1f);
        using var hole = StickerArt.Oval(-13, 47.2f, 26, 17.6f);
        DrawOpening(hole, c);
        StickerArt.Stroke(c, hole, pal.HoodLine, 1);

        // 两根帽绳，从帽圈里垂到口袋上沿
        foreach (float x in new[] { -6.5f, 6.5f })
        {
            StickerArt.Lines(c, pal.Cord, 2, (x, 44, x * 1.04f, 38.5f));
            StickerArt.FillOval(c, SKRect.Create(x * 1.04f - 1.9f, 35.5f, 3.8f, 4.2f), pal.Cord);
        }
        PhotoDetails.Star(c);
    }

    /// 西装：V 领里露出脖子、白衬衫和领带，翻领，一颗扣子，两个口袋盖
    void DrawSuitFront(SKRect box, SKCanvas c)
    {
        using (var shirt = Polygon((-13, 60), (0, 30), (13, 60))) StickerArt.Fill(c, shirt, pal.Inner);
        DrawNeck(c);
        // 领带：往下变宽、尖头，上面压一个领结
        using (var blade = Polygon((-1.8f, 45), (1.8f, 45), (3.8f, 33), (0, 29), (-3.8f, 33)))
            Shape(c, blade, pal.Accent, pal.AccentLine, 0.8f);
        using (var knot = Polygon((-3, 48.6f), (3, 48.6f), (2, 44.6f), (-2, 44.6f)))
            Shape(c, knot, pal.AccentDark, pal.AccentLine, 0.8f);
        // 衬衫领尖压在脖子两侧
        foreach (float side in new[] { -1f, 1f })
        {
            using var collar = Polygon((side * 1.2f, 48.8f), (side * 8.4f, 56), (side * 12.5f, 54), (side * 7, 43.6f));
            Shape(c, collar, pal.Inner, pal.InnerLine, 0.7f);
        }
        // 翻领：V 领两边各一片，颜色比外套亮一点
        foreach (float side in new[] { -1f, 1f })
        {
            using var lapel = Polygon((side * 12, 60), (side * 0.4f, 29.5f), (side * 9, 38), (side * 14, 42),
                                      (side * 11.6f, 44.6f), (side * 18, 50), (side * 19, 60));
            Shape(c, lapel, pal.Hood, pal.ShirtTop, pal.ShirtLine, 0.9f);
        }
        // 门襟：V 领底部到下摆，下摆处微微分开
        StickerArt.StrokePolyline(c, pal.ShirtLine.WithAlpha(A(0.85)), 1, new(0.4f, 29.5f), new(0.8f, 22), new(3.5f, box.Top - 1));
        // 扣子
        using (var button = StickerArt.Oval(2, 23.6f, 3.6f, 3.6f))
            Shape(c, button, new Rgb(0.95, 0.75, 0.42).Sk(), new Rgb(0.54, 0.42, 0.24).Sk(), 0.7f);
        // 口袋盖
        StickerArt.Lines(c, pal.ShirtLine.WithAlpha(A(0.7)), 1.1f, (-9.5f, 26, -19, 26.5f), (9.5f, 26, 19, 26.5f));
    }

    /// 运动校服：白色衣身，肩膀是色块，翻开的立领，中间一条拉链，下摆一圈色块罗纹
    void DrawTracksuitFront(SKRect box, SKCanvas c)
    {
        float minY = box.Top;
        using (var yoke = StickerArt.Path(b =>
        {
            b.MoveTo(-32, 39);
            b.CubicTo(-18, 41, -10, 45, 0, 41);
            b.CubicTo(10, 45, 18, 41, 32, 39);
            b.LineTo(32, 64);
            b.LineTo(-32, 64);
            b.Close();
        }))
            Shape(c, yoke, pal.Hood, pal.Accent, pal.AccentLine, 0.9f);
        // 下摆罗纹
        StickerArt.FillRect(c, SKRect.Create(box.Left, minY - 1, box.Width, HemY + 4 - minY + 1), pal.Accent);
        // 拉链
        StickerArt.Lines(c, pal.InnerLine, 1.1f, (0, 46, 0, minY - 1));
        using (var hole = StickerArt.Oval(-11.5f, 47.5f, 23, 17)) DrawOpening(hole, c);
        foreach (float side in new[] { -1f, 1f })
        {
            using var collar = StickerArt.Path(b =>
            {
                b.MoveTo(side * 0.4f, 45.5f);
                b.QuadTo(side * 9, 48, side * 13.5f, 58);
                b.LineTo(side * 18.5f, 54);
                b.QuadTo(side * 13, 42, side * 0.4f, 40.5f);
                b.Close();
            });
            Shape(c, collar, pal.Hood, pal.Accent, pal.AccentLine, 0.9f);
        }
        // 拉链头
        using var pull = StickerArt.RoundRect(-1.6f, 35.5f, 3.2f, 5.4f, 1.4f);
        Shape(c, pull, new Rgb(0.86, 0.88, 0.92).Sk(), pal.AccentLine, 0.8f);
    }

    static byte A(double a) => (byte)Math.Round(a * 255);

    // MARK: 腿

    /// 一条腿，原点 = 胯部
    sealed class Leg
    {
        public readonly float Side;
        public readonly SKPath Pants, Shoe;
        public SKPath[] Parts => [Pants, Shoe];
        public Leg(double side)
        {
            Side = (float)side;
            // 裤腿：顶端藏进衣服里
            Pants = StickerArt.RoundRect(-6.75f, -18, 13.5f, 24, 6.75f);
            // 圆头鞋，稍微朝外
            Shoe = StickerArt.Oval(-10 + Side * 1.5f, -24, 20, 11.5f);
        }
    }

    void DrawLeg(Leg l, SKCanvas c)
    {
        StickerArt.Gradient(c, l.Pants, pal.PantsTop, pal.PantsBottom);
        if (pal.Outfit == ChibiOutfit.Tracksuit)
        {
            // 裤子外侧一道白条
            c.Save();
            c.ClipPath(l.Pants, antialias: true);
            StickerArt.Lines(c, pal.Inner, 1.8f, (l.Side * 4.2f, 8, l.Side * 4.2f, -20));
            c.Restore();
        }
        StickerArt.Stroke(c, l.Pants, pal.PantsLine);

        StickerArt.Fill(c, l.Shoe, pal.Shoe);
        var sb = l.Shoe.Bounds;
        if (pal.Outfit == ChibiOutfit.Hoodie)
        {
            c.Save();
            c.ClipPath(l.Shoe, antialias: true);
            StickerArt.FillRect(c, SKRect.Create(sb.Left, sb.Top, sb.Width, 2.8f), pal.ShoeLine.WithAlpha(A(0.18)));
            c.Restore();
            StickerArt.FillOval(c, SKRect.Create(sb.MidX - 0.3f, sb.Bottom - 3.6f, 5.6f, 2), Tone.Gray(1, 0.9));
        }
        else if (pal.Outfit == ChibiOutfit.Tracksuit)
        {
            // 小白鞋：鞋底一道色边
            c.Save();
            c.ClipPath(l.Shoe, antialias: true);
            StickerArt.FillRect(c, SKRect.Create(sb.Left, sb.Top, sb.Width, 2.6f), pal.Accent);
            c.Restore();
        }
        else
        {
            StickerArt.FillOval(c, SKRect.Create(sb.MidX - 5 + l.Side * 1.5f, sb.Bottom - 4.5f, 7, 2.6f),
                Tone.Gray(1, pal.Outfit == ChibiOutfit.Suit ? 0.38 : 0.28));
        }
        StickerArt.Stroke(c, l.Shoe, pal.ShoeLine);
    }

    // MARK: 手臂

    /// 一只手臂，原点 = 肩膀
    internal enum Hand { Rest, Grip, Open }

    internal static (Hand Left, Hand Right) Hands(in RigState s) => s.Holding switch
    {
        PropKind.Fan => (Hand.Grip, Hand.Rest),
        PropKind.Sign => (Hand.Rest, Hand.Grip),
        PropKind.Book or PropKind.File => (Hand.Grip, Hand.Grip),
        PropKind.Keyboard => (Hand.Open, Hand.Open),
        _ => s.Mode switch
        {
            PetMode.Eating or PetMode.Rolling => (Hand.Grip, Hand.Grip),
            PetMode.Happy or PetMode.Excited or PetMode.Stretching or PetMode.Dragging or PetMode.Falling
                => (Hand.Open, Hand.Open),
            PetMode.Docked when s.Reveal > .5 => s.Facing < 0 ? (Hand.Open, Hand.Rest) : (Hand.Rest, Hand.Open),
            _ => (Hand.Rest, Hand.Rest)
        }
    };

    // 保留咀嚼摆幅，在最高点也给镜像双拳和轮廓线留出间距。
    internal static double EatingAngle(double chew) => .49 + chew * .09;
    internal const float HandLineWidth = 1.1f;

    /// 圆手：一颗圆拳头加一个小拇指包，和默认团子、猫爪是一个画法。手腕藏在袖口里
    internal static SKPath HandPath(Hand shape)
    {
        static SKPath Oval(float x, float y, float rx, float ry, float angle = 0)
        {
            using var b = new SKPathBuilder();
            using var o = StickerArt.Oval(-rx, -ry, rx * 2, ry * 2);
            b.AddPath(o, SKMatrix.CreateTranslation(x, y).PreConcat(SKMatrix.CreateRotation(angle)));
            return b.Detach();
        }
        var (palm, thumb) = shape switch
        {
            Hand.Grip => (Oval(-0.4f, -20.2f, 5.4f, 5.4f), Oval(3.4f, -18, 2, 2.8f, 0.9f)),
            // 张手时手臂往外抬，拇指长在外侧才会朝上（长在内侧就成了「点踩」）
            Hand.Open => (Oval(0.6f, -21.2f, 5.7f, 6.3f), Oval(-5.2f, -18.8f, 2.1f, 3.9f, -0.95f)),
            _ => (Oval(-0.6f, -20.6f, 5.5f, 5.8f), Oval(4.3f, -19.4f, 2, 3.5f, 0.45f)),
        };
        using (palm)
        using (thumb)
            return palm.Op(thumb, SKPathOp.Union) ?? throw new InvalidOperationException("手的轮廓合不起来");
    }

    StickerParts.Part ArmPart(Hand shape)
    {
        var arm = new Arm(shape);
        return new(arm.Parts, c => DrawArm(arm, c));
    }

    void DrawHand(SKCanvas c, SKPath hand)
    {
        StickerArt.Gradient(c, hand, pal.SkinTop, pal.SkinBottom);
        // 袖口落在手背上的影子
        c.Save();
        c.ClipPath(hand, antialias: true);
        StickerArt.SoftShadow(c, new SKPoint(0, -15.2f), 8, 3.4f, 0.3);
        c.Restore();
        StickerArt.Stroke(c, hand, pal.SkinLine, HandLineWidth);
    }

    sealed class Arm
    {
        public readonly SKPath Sleeve, Hand;
        public SKPath[] Parts => [Sleeve, Hand];
        public Arm(Hand shape)
        {
            // 袖子：从肩膀往下，粗细差不多，袖口圆
            Sleeve = StickerArt.Path(b =>
            {
                b.MoveTo(-6, 1);
                b.QuadTo(0, 7.5f, 6, 1);
                b.CubicTo(6.6f, -5, 6.6f, -10, 6.2f, -15);
                b.QuadTo(0, -18.5f, -6.2f, -15);
                b.CubicTo(-6.6f, -10, -6.6f, -5, -6, 1);
                b.Close();
            });
            Hand = HandPath(shape);
        }
    }

    void DrawArm(Arm a, SKCanvas c)
    {
        DrawHand(c, a.Hand);
        StickerArt.Gradient(c, a.Sleeve, pal.ShirtTop, pal.ShirtBottom);
        c.Save();
        c.ClipPath(a.Sleeve, antialias: true);
        switch (pal.Outfit)
        {
            case ChibiOutfit.Tracksuit:
                // 双白条随袖子整体摆动
                StickerArt.FillRect(c, SKRect.Create(-9, -12.5f, 18, 22), pal.Accent);
                foreach (float x in new[] { -3f, 1.2f })
                    StickerArt.FillRect(c, SKRect.Create(x, -12.5f, 1.8f, 22), pal.Inner);
                break;
            case ChibiOutfit.Suit:
                // 袖口露一点白衬衫
                StickerArt.FillRect(c, SKRect.Create(-9, -20, 18, 6.2f), pal.Inner);
                break;
            default:
                StickerArt.FillRect(c, SKRect.Create(-9, -20, 18, 7.6f), pal.ShirtRib.WithAlpha(A(0.6)));
                break;
        }
        c.Restore();
        StickerArt.Stroke(c, a.Sleeve, pal.ShirtLine);
    }
}
