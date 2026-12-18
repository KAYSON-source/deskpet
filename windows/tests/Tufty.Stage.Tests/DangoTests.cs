using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

/// C 版内置团子（Mac Tests/PetRenderTests/DangoTests.swift + ActionTests.dangoMotionFitsWindow 照搬，时间点一样）
public class DangoTests
{
    static RigState Pose(PetMode mode, double age = 1, bool talking = false, bool hungry = false, bool food = false) =>
        new()
        {
            Mode = mode, T = 0.42, ModeTime = age, Facing = 1, WalkPhase = 1.32, Squash = 1, Swing = 0.6, Reveal = 1,
            Talking = talking, Hungry = hungry, AwaitingFood = food,
        };

    static readonly PetStyle[] Styles = [PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper];

    [Fact]
    public void ExpressionsFollowEvents()
    {
        var examples = new (RigState S, DangoFace F)[]
        {
            (Pose(PetMode.Idle), DangoFace.Smile), (Pose(PetMode.Happy, 0.9), DangoFace.Laugh), (Pose(PetMode.Sitting), DangoFace.Curious),
            (Pose(PetMode.Lying), DangoFace.Drowsy), (Pose(PetMode.Eating, 0.1), DangoFace.Chewing), (Pose(PetMode.Falling), DangoFace.Surprised),
            (Pose(PetMode.Sleeping, talking: true), DangoFace.Asleep), (Pose(PetMode.Happy, 0.2), DangoFace.Wink),
            (Pose(PetMode.Walking, hungry: true, food: true), DangoFace.Eager), (Pose(PetMode.Idle, hungry: true), DangoFace.Sad),
            (Pose(PetMode.Happy, 1.5), DangoFace.Proud), (Pose(PetMode.Idle, talking: true), DangoFace.Speaking),
        };
        Assert.Equal(Enum.GetValues<DangoFace>().ToHashSet(), examples.Select(e => e.F).ToHashSet());
        foreach (var (s, f) in examples) Assert.Equal(f, DangoExpression.Pick(s, PetStyle.Hoodie));
        Assert.Equal(DangoFace.Surprised, DangoExpression.Pick(Pose(PetMode.Dragging, 0.1), PetStyle.Cat));
        Assert.Equal(DangoFace.Sad, DangoExpression.Pick(Pose(PetMode.Dragging, 1.1), PetStyle.Cat));
    }

    [Fact]
    public void FacesAreDistinct()
    {
        var seen = new HashSet<string>();
        foreach (var face in Enum.GetValues<DangoFace>())
        {
            var (img, rect) = DangoHeads.Render(face, white: false);
            using (img)
            {
                Assert.Equal(DangoHeads.Smile.Rect, rect);       // 十二张一样大，共用一圈白边
                using var data = img.Encode(SKEncodedImageFormat.Png, 100);
                seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.ToArray())));
            }
        }
        Assert.Equal(12, seen.Count);
    }

    [Fact]
    public void DangoIsExplicitAndNeverInferredFromMissingFace()
    {
        using var pixel = SKImage.Create(new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
        foreach (var style in Styles)
        {
            // 照片桌宠（哪怕没找到脸、头图是空的）不会变成内置团子
            using (var photo = PetLooks.Make(style, pixel, PetDefaults.Shirt, PetDefaults.Skin, pixel)) Assert.IsNotType<DangoLook>(photo);
            using (var none = PetLooks.Make(style, null, PetDefaults.Shirt, PetDefaults.Skin)) Assert.IsNotType<DangoLook>(none);
        }
        var images = new HashSet<string>();
        foreach (var style in Styles)
        {
            using var look = PetLooks.Make(style, null, PetDefaults.Shirt, PetDefaults.Skin, dango: true);
            var dango = Assert.IsType<DangoLook>(look);
            var outfit = new Outfit(HatKind.Cap, GlassesKind.Round, NeckKind.Bell);
            look.Outfit = outfit;
            using (var s = SKSurface.Create(new SKImageInfo(400, 400))) look.Draw(s.Canvas, new SKPoint(200, 380), 1, Pose(PetMode.Happy));
            Assert.Equal(outfit.Hat, look.OutfitShown.Hat);
            Assert.Equal(outfit.Glasses, look.OutfitShown.Glasses);
            Assert.Equal(outfit.Neck, look.OutfitShown.Neck);
            Assert.Null(look.FaceShown);
            using var still = Portrait.Render(dango, 2)!;
            using var data = still.Encode(SKEncodedImageFormat.Png, 100);
            images.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.ToArray())));
        }
        Assert.Equal(6, images.Count);
    }

    [Fact]
    public void WakesAndStandsWithoutSnapping()
    {
        var motion = new DangoMotion();
        Assert.Equal(1, motion.Sample(Pose(PetMode.Sleeping)).Sleep);
        Assert.Equal(1, motion.Sample(Pose(PetMode.Idle, 0)).Sleep);
        var half = motion.Sample(Pose(PetMode.Idle, 0.11));
        Assert.True(Math.Abs(half.Sleep - 0.5) < 0.001);
        Assert.Equal(half.Sleep, motion.Sample(Pose(PetMode.Walking, 0)).Sleep);
        Assert.Equal(0, motion.Sample(Pose(PetMode.Walking, 0.22)).Sleep);
        Assert.Equal(1, motion.Sample(Pose(PetMode.Lying)).Rest);
        Assert.Equal(0.5, motion.Sample(Pose(PetMode.Idle, 0.11)).Rest, 9);
        Assert.Equal(0, motion.Sample(Pose(PetMode.Dragging, 0)).Rest);
    }

    [Fact]
    public void SittingAndLyingUseTheirOwnTiming()
    {
        // 坐下 0.3 秒、趴下 0.42 秒到位；一半时间时刚好走了一半（smoothstep 中点）
        var m = new DangoMotion();
        m.Sample(Pose(PetMode.Idle, 5));
        Assert.Equal(0.5, m.Sample(Pose(PetMode.Sitting, 0.15)).Sit, 9);
        Assert.Equal(1, m.Sample(Pose(PetMode.Sitting, 0.3)).Sit);
        var n = new DangoMotion();
        n.Sample(Pose(PetMode.Idle, 5));
        Assert.Equal(0.5, n.Sample(Pose(PetMode.Lying, 0.21)).Rest, 9);
        Assert.Equal(1, n.Sample(Pose(PetMode.Lying, 0.42)).Rest);
    }

    [Fact]
    public void AttentionYieldsToInteraction()
    {
        Assert.True(DangoMotion.Attention(Pose(PetMode.Idle, 2.4)) > 0.99);
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Idle, 1)));
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Idle, 2.4, talking: true)));
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Idle, 2.4, hungry: true)));
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Idle, 2.4, food: true)));
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Walking, 2.4)));
        var holding = Pose(PetMode.Idle, 2.4);
        holding.Holding = PropKind.Fan;
        Assert.Equal(0, DangoMotion.Attention(holding));
        // 沿用眨眼偏移错开，不能让动作变体重置个体相位。
        var other = Pose(PetMode.Idle, 1.2);
        other.BlinkSeed = 1.2;
        Assert.True(DangoMotion.Attention(other) > .99);
        Assert.Equal(0, DangoMotion.Attention(Pose(PetMode.Idle, 1.2)));
    }

    [Fact]
    public void AvatarsRespectStyleAndAreCached()
    {
        var seen = new HashSet<string>();
        foreach (var style in Styles)
        {
            var a = DangoHeads.Avatar(style);
            Assert.Same(a, DangoHeads.Avatar(style));
            Assert.Equal(a.Width, a.Height);
            using var data = a.Encode(SKEncodedImageFormat.Png, 100);
            seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.ToArray())));
        }
        Assert.Equal(6, seen.Count);
        // 认不出的造型按卫衣
        Assert.Same(DangoHeads.Avatar(PetStyle.Hoodie), DangoHeads.Avatar(new PetStyle("future")));
    }

    /// 六套造型 × 十四组动作（含说话、整圈打滚）：画出来的都在桌宠窗口里，点得到的地方和画的重叠
    [Theory]
    [InlineData("chibi")]
    [InlineData("suit")]
    [InlineData("uniform")]
    [InlineData("cat")]
    [InlineData("mochi")]
    [InlineData("paper")]
    public void MotionFitsWindow(string raw)
    {
        using var look = new DangoLook(new PetStyle(raw));
        var modes = new[] { PetMode.Idle, PetMode.Walking, PetMode.Happy, PetMode.Eating, PetMode.Sitting, PetMode.Sleeping, PetMode.Stretching,
                            PetMode.Happy, PetMode.Dragging, PetMode.Falling, PetMode.Lying, PetMode.Rolling, PetMode.Docked, PetMode.Idle };
        int w = (int)PetActor.WinW, h = (int)PetActor.WinH;
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        for (int index = 0; index < modes.Length; index++)
        {
            var mode = modes[index];
            for (int frame = 0; frame < (mode == PetMode.Rolling ? 36 : 3); frame++)
            {
                double age = frame * 0.1 + (index == 2 ? 0.2 : 0.77);
                var st = new RigState
                {
                    Mode = mode, T = age, ModeTime = age, Facing = frame == 0 ? -1 : 1, WalkPhase = mode == PetMode.Rolling ? frame : age * 4,
                    Squash = mode == PetMode.Falling ? 1.23 : 1, Swing = 0.9, Reveal = 1, Perched = mode == PetMode.Sitting && frame == 1, Talking = index == 13,
                };
                using (var c = new SKCanvas(bmp))
                {
                    c.Clear(SKColors.Transparent);
                    look.Draw(c, new SKPoint(w / 2f, h - (float)PetActor.FeetY), 1, st);
                }
                var px = bmp.GetPixelSpan();
                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 8) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
                Assert.True(maxX >= 0, $"{raw} {mode} {frame}：什么都没画");
                Assert.True(minX >= 1 && minY >= 1 && maxX < w - 1 && maxY < h - 1, $"{raw} {mode} {frame}：画出了窗口 ({minX},{minY})-({maxX},{maxY})");
                Box hr = look.HeadRect, hb = look.HitRect;
                double left = w / 2.0 + Math.Min(hr.MinX, hb.MinX), right = w / 2.0 + Math.Max(hr.MaxX, hb.MaxX);
                double top = h - PetActor.FeetY - Math.Max(hr.MaxY, hb.MaxY), bottom = h - PetActor.FeetY - Math.Min(hr.MinY, hb.MinY);
                Assert.True(left < maxX && right > minX && top < maxY && bottom > minY, $"{raw} {mode} {frame}：点得到的地方和画的不重叠");
            }
        }
    }

    [Fact]
    public void ParallelRenderMatchesSerialPixels()
    {
        static byte[] Render(PetStyle style)
        {
            using var look = new DangoLook(style);
            using var s = SKSurface.Create(new SKImageInfo(400, 400));
            s.Canvas.Clear(SKColors.Transparent);
            look.Draw(s.Canvas, new SKPoint(200, 350), 1, Pose(PetMode.Idle, 5));
            using var img = s.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return System.Security.Cryptography.SHA256.HashData(data.AsSpan());
        }
        var expected = Styles.Select(Render).ToArray();
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int index = i % Styles.Length;
            Assert.Equal(expected[index], Render(Styles[index]));
        });
    }

    /// 不同缩放（屏幕 DPI）重画时换一套贴图，旧的释放；换回来画得一样
    [Fact]
    public void RedrawsAtEveryScale()
    {
        using var look = new DangoLook(PetStyle.Hoodie);
        string Shot(double unit)
        {
            using var s = SKSurface.Create(new SKImageInfo(700, 700));
            s.Canvas.Clear(SKColors.Transparent);
            look.Draw(s.Canvas, new SKPoint(350, 650), unit, Pose(PetMode.Idle, 5));
            using var img = s.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.ToArray()));
        }
        string a = Shot(1);
        Assert.NotEqual(a, Shot(2));
        Shot(1.5);
        Assert.Equal(a, Shot(1));
    }
}
