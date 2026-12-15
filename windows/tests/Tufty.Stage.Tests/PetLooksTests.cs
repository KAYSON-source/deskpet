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
        Assert.Equal(new Box(-38, 0, 38, 58), hoodie.HitRect);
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
        // 站着 76 宽 58 高，横过来正好对调
        Assert.InRange(lying.Width, 57, 59);
        Assert.InRange(lying.Height, 75, 77);
        Assert.True(lying.MinY > -1, "转完以后还贴着地");
        DrawOnce(look, Pose(PetMode.Idle));
        Assert.Equal(new Box(-38, 0, 38, 58), look.HitRect);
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
