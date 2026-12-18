using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 纸片人（Mac PaperRig）：整张抠图，靠挤压拉伸、弹跳、摇摆动起来。最大 150×190 点等比放，脚底在图的底边正中
public sealed class PaperLook : IPetLook
{
    PoseBlend<(double hop, double rot, double sx, double sy, double sideAngle)> transition;
    readonly SKImage image;
    readonly bool owns;
    readonly double w, h;
    readonly Figure figure;
    readonly FaceSprites sprites;
    readonly SKPaint paint = new() { IsAntialias = true };

    /// body = 抠好的全身（带白边）；null = 默认团子的蘑菇头。face = 这张图的表情图（整张照片换表情）
    public PaperLook(SKImage? body, FaceFrames? face = null)
    {
        owns = body == null;
        image = body ?? MochiPainter.DefaultHead();
        sprites = new FaceSprites(image, body == null ? null : face);
        anchors = sprites.HasFace ? face!.Anchors : null;
        double s = Math.Min(150.0 / image.Width, 190.0 / image.Height);
        w = image.Width * s; h = image.Height * s;
        // 整张纸的轮廓就是照片里不透明的部分（身子当成很窄的一条，只为了让脚底在 y = 0）
        figure = new Figure(image, new Box(-w / 2, 0, w / 2, h), new SKRect(-1, 0, 1, 1));
    }

    /// 躺下、打滚时整张纸跟着转（Mac PaperRig.tilted）
    SKMatrix tilted = SKMatrix.Identity;
    public Box HeadRect => new Box(-w * 0.4, h * 0.6, w * 0.4, h).Tilted(tilted);
    public Box HitRect => new Box(-w / 2, 0, w / 2, h).Tilted(tilted);
    public int? FaceShown { get; private set; }
    readonly Dressing dressing = new(0.95);
    readonly FaceAnchors? anchors;
    public Outfit Outfit { get; set; } = new();
    public Outfit OutfitShown => dressing.Shown;
    public SKMatrix Root { get; private set; } = SKMatrix.Identity;
    /// 纸片人没有手：扇子贴在脸旁边（左肩上面）（Mac PaperRig.propSpot）
    public PropSpot SpotFor(PropKind k) => k == PropKind.Fan ? new(-w * 0.4, h * 0.52, 0.3) : PropSpots.Default(this, k);

    // 落下时纸片人会纵向拉伸并左右转 0.1 弧度。派对帽的锥顶和绒球
    // 离帽檐约一个帽宽，另留描边和投影。按当前照片的帽檐计算，不改变取景。
    public double FallingHeight()
    {
        double top = h;
        if (Outfit.Hat is { } kind)
        {
            var brim = AccessoryFit.Fit(image, anchors, kind, .95).Hat;
            double scale = w / image.Width;
            top = Math.Max(top, (image.Height - brim.Y + brim.Width) * scale + 8);
        }
        return top * 1.05 + w * .5 * Math.Sin(.1) + 2;
    }

    public void Draw(SKCanvas c, SKPoint feet, double unit, in RigState s)
    {
        double t = s.T;
        double br = Math.Sin(s.BreathTime * 2.4);
        double hop = 0, rot = 0, sx = 1, sy = 1;
        double sideAngle = 0;
        var turn = SKMatrix.Identity;

        switch (s.Mode)
        {
            case PetMode.Idle:
                sy = 1 + br * 0.025; sx = 1 - br * 0.015; rot = Math.Sin(t * 0.8) * 0.03;
                break;
            case PetMode.Walking:
            {
                // 一蹦一蹦地走：落地瞬间压扁
                double p = s.WalkPhase * 0.5;
                double up = Math.Pow(Math.Sin(p), 2);
                hop = up * 14;
                double contact = 1 - up;
                sy = 1 - contact * 0.08; sx = 1 + contact * 0.06;
                rot = -s.Facing * 0.06 + Math.Sin(p * 2) * 0.03;
                break;
            }
            case PetMode.Sleeping:
                rot = 0.18; sy = 0.94 + Math.Sin(t * 1.3) * 0.02;
                break;
            case PetMode.Dragging:
                rot = -s.Swing * 0.5 + Math.Sin(t * 8) * 0.08;
                sy = 1.06; sx = 0.95;
                break;
            case PetMode.Falling:
                sy = 1.05; rot = Math.Sin(t * 12) * 0.1;
                break;
            case PetMode.Eating:
            {
                double k = Math.Abs(Math.Sin(s.ModeTime * 13));
                sy = 1 - k * 0.07; sx = 1 + k * 0.05;
                break;
            }
            case PetMode.Happy:
                hop = Math.Abs(Math.Sin(t * 9)) * 16; rot = Math.Sin(t * 9) * 0.1;
                break;
            case PetMode.Excited:
                sy = 1 + Math.Abs(Math.Sin(t * 8)) * 0.06; rot = Math.Sin(t * 5) * 0.05;
                break;
            case PetMode.Docked:
                rot = -s.Facing * 0.2 + Math.Sin(t * 0.9) * 0.02;
                sy = 1 + br * 0.02;
                if (s.Reveal > 0.5) hop = Math.Abs(Math.Sin(t * 7)) * 5;
                break;
            case PetMode.Sitting:
            {
                // 纸片人没有腿，坐下就是往下一蹲、轻轻晃
                double e = s.Ease(0.3);
                sy = 1 - 0.1 * e + br * 0.02; sx = 1 + 0.04 * e;
                rot = Math.Sin(t * (s.Perched ? 3.2 : 0.8)) * (s.Perched ? 0.05 : 0.03);
                if (s.Perched) hop = -8 * e;
                break;
            }
            case PetMode.Lying:
            {
                // 整张纸往脸朝的那边倒下，平躺着一起一伏
                double e = s.Ease(0.45);
                sideAngle = s.Facing * (Math.PI / 2) * e;
                sy = 1 + Math.Sin(t * 1.4) * 0.015;
                break;
            }
            case PetMode.Rolling:
                turn = figure.Grounded(s.RollAngle((w + h) / 4));
                break;
            case PetMode.Stretching:
            {
                double k = s.StretchAmount;
                sy = 1 + 0.12 * k; sx = 1 - 0.05 * k;
                rot = Math.Sin(s.ModeTime * 3) * 0.05 * k;
                break;
            }
        }
        rot -= .07 * s.Look.X;
        sy += .022 * s.Look.Y;
        var gesture = s.QuietGesture;
        rot += .052 * gesture.Turn;
        sy += .032 * gesture.Lift;
        (hop, rot, sx, sy, sideAngle) = transition.Sample(s, (hop, rot, sx, sy, sideAngle), static (a, b, k) =>
        {
            double Mix(double x, double y) => x + (y - x) * k;
            return (Mix(a.hop, b.hop),
                    Mix(a.rot, b.rot),
                    Mix(a.sx, b.sx),
                    Mix(a.sy, b.sy),
                    Mix(a.sideAngle, b.sideAngle));
        });
        if (sideAngle != 0) turn = figure.Grounded(sideAngle);
        sy *= s.Squash;
        sx *= 2 - s.Squash;

        // 整张照片换表情；照片至少三倍逻辑尺寸，每帧再画就便宜了
        int face = sprites.HasFace ? Expression.Index(s) : 0;
        FaceShown = sprites.HasFace ? face : null;
        var sprite = sprites.Get(face, (int)Math.Ceiling(w * Math.Max(3, unit * 2)), (int)Math.Ceiling(h * Math.Max(3, unit * 2)));
        float u = (float)unit;
        c.Save();
        Root = c.TotalMatrix
            .PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y))
            .PreConcat(SKMatrix.CreateScale(u, -u))
            .PreConcat(SKMatrix.CreateTranslation(0, (float)hop))
            .PreConcat(turn)
            .PreConcat(SKMatrix.CreateRotation((float)rot))
            .PreConcat(SKMatrix.CreateScale((float)sx, (float)sy))
            ;
        c.SetMatrix(Root.PreConcat(SKMatrix.CreateScale(1, -1)));
        c.DrawImage(sprite, SKRect.Create((float)(-w / 2), (float)-h, (float)w, (float)h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
        // 装扮：整张照片左下角为原点
        dressing.Draw(c, Root.PreConcat(SKMatrix.CreateTranslation((float)(-w / 2), 0)), image, w / image.Width, anchors, Outfit, unit);
        c.Restore();
        tilted = sideAngle != 0 || s.Mode is PetMode.Lying or PetMode.Rolling ? turn : SKMatrix.Identity;
    }

    public void Dispose()
    {
        sprites.Dispose();
        dressing.Dispose();
        paint.Dispose();
        if (owns) image.Dispose();
    }
}
