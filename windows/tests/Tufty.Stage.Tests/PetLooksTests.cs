using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 各种造型（Mac 的 ChibiRig、CatRig、MochiRig、PaperRig）：选对画法、能画出来、躺下打滚时点得到的地方跟着转
public class PetLooksTests
{
    static readonly PetStyle[] All = [PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper];

    static IPetLook Make(PetStyle s) => PetLooks.Make(s, null, PetDefaults.Shirt, PetDefaults.Skin);

    static void DrawOnce(IPetLook look, RigState st)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 400, SKColorType.Bgra8888, SKAlphaType.Premul));
        look.Draw(surface.Canvas, new SKPoint(200, 380), 1, st);
    }

    static RigState Pose(PetMode mode, double modeTime = 5, int variant = 0) =>
        new() { Mode = mode, ModeTime = modeTime, T = modeTime, WalkPhase = modeTime * 10, Facing = 1, Squash = 1, Reveal = 1, Variant = variant };

    // 与 Mac ActionTests 相同的窗口、透明阈值和脚底容差，额外覆盖透明圆头上的猫耳。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PhotoRollingAndLyingStayOnGround(bool round)
    {
        using var h = SKSurface.Create(new SKImageInfo(128, 124));
        using var b = SKSurface.Create(new SKImageInfo(150, 190));
        b.Canvas.Clear(SKColors.Teal);
        using var paint = new SKPaint { Color = SKColors.Teal };
        h.Canvas.Clear(SKColors.Transparent);
        if (round) h.Canvas.DrawOval(64, 62, 59, 57, paint);
        else h.Canvas.Clear(SKColors.Teal);
        using var head = h.Snapshot();
        using var body = b.Snapshot();
        const int w = (int)PetActor.WinW, height = (int)PetActor.WinH;
        using var bmp = new SKBitmap(w, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        foreach (var style in All)
        {
            using var look = PetLooks.Make(style, head, PetDefaults.Shirt, PetDefaults.Skin, body);
            for (int i = 0; i < 18; i++)
            {
                var pose = i < 16 ? Pose(PetMode.Rolling, 0) : Pose(PetMode.Lying, 2, i - 16);
                pose.T = 0;
                pose.WalkPhase = i < 16 ? i * 2.5 : 0;
                canvas.Clear(SKColors.Transparent);
                look.Draw(canvas, new SKPoint(w / 2, height - (float)PetActor.FeetY), 1, pose);
                var px = bmp.GetPixelSpan();
                int last = w * height - 1;
                while (last >= 0 && px[last * 4 + 3] <= 8) last--;
                int bottom = height - 1 - last / w;
                Assert.True(Math.Abs(bottom - (PetActor.FeetY - 4)) < 12, $"{style.RawValue} {i} bottom={bottom}");
            }
        }
    }

    [Fact]
    public void EachStyleGetsItsOwnBody()
    {
        using var hoodie = Make(PetStyle.Hoodie);
        using var suit = Make(PetStyle.Suit);
        using var cat = Make(PetStyle.Cat);
        using var mochi = Make(PetStyle.Mochi);
        using var paper = Make(PetStyle.Paper);
        Assert.IsType<ChibiLook>(hoodie);
        Assert.IsType<ChibiLook>(suit);
        Assert.IsType<CatLook>(cat);
        Assert.IsType<MochiPainter>(mochi);
        Assert.IsType<PaperLook>(paper);
    }

    /// 每种造型站着都画得出全身照，而且是竖着的（比宽高）
    [Fact]
    public void EveryStyleHasAPortrait()
    {
        foreach (var s in All)
        {
            using var look = Make(s);
            using var img = Portrait.Render(look, 2);
            Assert.NotNull(img);
            Assert.True(img!.Height > img.Width * 0.9, $"{s.RawValue}: {img.Width}×{img.Height}");
        }
    }

    /// 站着时点得到的地方和 Mac 的数一样
    [Fact]
    public void StandingHitRectsMatchMac()
    {
        using var hoodie = Make(PetStyle.Hoodie);
        using var cat = Make(PetStyle.Cat);
        using var mochi = Make(PetStyle.Mochi);
        DrawOnce(hoodie, Pose(PetMode.Idle));
        DrawOnce(cat, Pose(PetMode.Idle));
        DrawOnce(mochi, Pose(PetMode.Idle));
        Assert.Equal(new Box(-38, 0, 38, 60), hoodie.HitRect);
        Assert.Equal(new Box(-36, 0, 36, 54), cat.HitRect);
        Assert.Equal(MochiPainter.HitBox, mochi.HitRect);
    }

    /// Q版人侧躺：身子横过来，点得到的地方也转 90°；站起来又恢复
    [Fact]
    public void SideLyingTurnsTheHitRect()
    {
        using var look = Make(PetStyle.Hoodie);
        DrawOnce(look, Pose(PetMode.Lying, variant: 0));
        var lying = look.HitRect;
        // 站着 76 宽 60 高，横过来正好对调
        Assert.InRange(lying.Width, 59, 61);
        Assert.InRange(lying.Height, 75, 77);
        Assert.True(lying.MinY > -1, "转完以后还贴着地");
        DrawOnce(look, Pose(PetMode.Idle));
        Assert.Equal(new Box(-38, 0, 38, 60), look.HitRect);
    }

    /// 猫猫、团子打滚：转到一半时框跟着转（Mac 只在打滚时转，躺着不转）
    [Fact]
    public void RollingTurnsTheHitRect()
    {
        foreach (var s in new[] { PetStyle.Cat, PetStyle.Mochi })
        {
            using var look = Make(s);
            var upright = look.HitRect;
            bool turned = false;
            for (double t = 0.05; t < 1.5 && !turned; t += 0.05)
            {
                DrawOnce(look, Pose(PetMode.Rolling, t));
                turned = look.HitRect != upright;
            }
            Assert.True(turned, s.RawValue);
            DrawOnce(look, Pose(PetMode.Lying));
            Assert.Equal(upright, look.HitRect);
        }
    }

    /// 每种造型的每个状态、每种道具都画得出来，不出错
    [Fact]
    public void EveryModeDraws()
    {
        foreach (var s in All)
        {
            using var look = Make(s);
            foreach (var m in Enum.GetValues<PetMode>())
                for (int v = 0; v < 2; v++)
                {
                    DrawOnce(look, Pose(m, 0.6, v));
                    var st = Pose(m, 0.6, v);
                    st.Perched = true;
                    DrawOnce(look, st);
                }
            foreach (var p in Enum.GetValues<PropKind>())
            {
                var st = Pose(PetMode.Idle);
                st.Holding = p;
                DrawOnce(look, st);
            }
        }
    }
}
