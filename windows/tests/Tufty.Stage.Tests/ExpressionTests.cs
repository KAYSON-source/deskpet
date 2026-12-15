using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 照片头的表情（Mac Tests/PetRenderTests/ExpressionTests.swift 照搬）
public class ExpressionTests
{
    static RigState State(PetMode m, double t = 10, double modeTime = 1, bool talking = false, double seed = 0) =>
        new() { Mode = m, T = t, ModeTime = modeTime, Facing = 1, Squash = 1, Reveal = 1, Talking = talking, BlinkSeed = seed };

    /// 9 张纯色小图当表情（只看换的是哪张）
    static FaceFrames Faces()
    {
        var imgs = new List<SKImage>();
        for (int i = 0; i < 9; i++)
        {
            using var s = SKSurface.Create(new SKImageInfo(60, 60, SKColorType.Bgra8888, SKAlphaType.Premul));
            byte g = (byte)(255 * i / 9);
            s.Canvas.Clear(new SKColor(g, g, g));
            imgs.Add(s.Snapshot());
        }
        return new FaceFrames(imgs);
    }

    static void Draw(IPetLook look, RigState st)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 400, SKColorType.Bgra8888, SKAlphaType.Premul));
        look.Draw(surface.Canvas, new SKPoint(200, 380), 1, st);
    }

    /// 眨眼：常常睁着（大约 95% 的时间），但每 4 秒里至少眨一次；一次很短
    [Fact]
    public void BlinkIsRegularAndShort()
    {
        int closedOrHalf = 0, total = 0;
        double lastBlink = -1, longestGap = 0, run = 0, longestRun = 0;
        for (double t = 0; t < 120; t += 0.01)
        {
            var e = Expression.Blink(t);
            total++;
            if (e != FaceEyes.Open)
            {
                closedOrHalf++;
                if (lastBlink >= 0) longestGap = Math.Max(longestGap, t - lastBlink);
                lastBlink = t; run += 0.01; longestRun = Math.Max(longestRun, run);
            }
            else run = 0;
        }
        double frac = (double)closedOrHalf / total;
        Assert.True(frac > 0.02 && frac < 0.1, $"眨眼时间占 {frac}");
        Assert.True(longestGap < 7.3, $"最长 {longestGap} 秒没眨眼");
        Assert.True(longestRun <= 0.22, $"一次眨眼 {longestRun} 秒");
    }

    /// 几只桌宠错开眨眼：种子不同，同一时刻不一定一样
    [Fact]
    public void BlinkSeedShiftsTiming()
    {
        int differ = 0;
        for (int i = 0; i < 2000; i++)
        {
            double t = i * 0.01;
            if (Expression.Blink(t) != Expression.Blink(t + 37.3)) differ++;
        }
        Assert.True(differ > 10);
    }

    /// 每种状态的表情
    [Fact]
    public void ExpressionPerMode()
    {
        Assert.Equal((FaceEyes.Closed, FaceMouth.Closed), Expression.Pick(State(PetMode.Sleeping)));
        Assert.Equal(FaceMouth.Big, Expression.Pick(State(PetMode.Happy)).Item2);
        Assert.Equal((FaceEyes.Open, FaceMouth.Big), Expression.Pick(State(PetMode.Dragging, modeTime: 0.2)));
        Assert.Equal(FaceMouth.Small, Expression.Pick(State(PetMode.Dragging, modeTime: 2)).Item2);
        Assert.Equal(FaceMouth.Big, Expression.Pick(State(PetMode.Falling)).Item2);
        Assert.Equal((FaceEyes.Closed, FaceMouth.Small), Expression.Pick(State(PetMode.Rolling)));
        // 伸懒腰伸到最开：打哈欠
        Assert.Equal((FaceEyes.Closed, FaceMouth.Big), Expression.Pick(State(PetMode.Stretching, modeTime: 0.95)));
        Assert.Equal(FaceMouth.Closed, Expression.Pick(State(PetMode.Idle)).Item2);
    }

    /// 吃东西：嘴一张一合
    [Fact]
    public void EatingChews()
    {
        var mouths = new HashSet<FaceMouth>();
        for (double m = 0; m < 1; m += 0.02) mouths.Add(Expression.Pick(State(PetMode.Eating, modeTime: m)).Item2);
        Assert.Equal(new HashSet<FaceMouth> { FaceMouth.Closed, FaceMouth.Small }, mouths);
    }

    /// 说话：嘴动；不说话就闭着
    [Fact]
    public void TalkingMovesMouth()
    {
        var talk = new HashSet<FaceMouth>();
        var quiet = new HashSet<FaceMouth>();
        for (double t = 10; t < 11; t += 0.02)
        {
            talk.Add(Expression.Pick(State(PetMode.Idle, t: t, talking: true)).Item2);
            quiet.Add(Expression.Pick(State(PetMode.Idle, t: t)).Item2);
        }
        Assert.Equal(new HashSet<FaceMouth> { FaceMouth.Closed, FaceMouth.Small }, talk);
        Assert.Equal(new HashSet<FaceMouth> { FaceMouth.Closed }, quiet);
    }

    /// 带照片头的造型都跟着换表情；没有表情图时不换（FaceShown 是 null）
    [Fact]
    public void LooksShowExpressions()
    {
        var face = Faces();
        var head = face.Images[0];
        foreach (var style in new[] { PetStyle.Hoodie, PetStyle.Cat, PetStyle.Mochi })
        {
            using var look = PetLooks.Make(style, head, PetDefaults.Shirt, PetDefaults.Skin, head, face);
            Draw(look, State(PetMode.Sleeping));
            Assert.True(look.FaceShown == 6, $"{style.RawValue} 睡觉应该闭眼闭嘴");
            Draw(look, State(PetMode.Happy, t: 1.8));
            Assert.True(look.FaceShown % 3 == 2, $"{style.RawValue} 开心应该张大嘴");
        }
        using (var plain = PetLooks.Make(PetStyle.Hoodie, head, PetDefaults.Shirt, PetDefaults.Skin, head))
        {
            Draw(plain, State(PetMode.Sleeping));
            Assert.Null(plain.FaceShown);
        }
        // 纸片人用的是全身照的表情
        using (var paper = PetLooks.Make(PetStyle.Paper, head, PetDefaults.Shirt, PetDefaults.Skin, head, face))
        {
            Draw(paper, State(PetMode.Sleeping));
            Assert.Null(paper.FaceShown);
        }
        using (var paper = PetLooks.Make(PetStyle.Paper, head, PetDefaults.Shirt, PetDefaults.Skin, head, face, face))
        {
            Draw(paper, State(PetMode.Sleeping));
            Assert.Equal(6, paper.FaceShown);
            Draw(paper, State(PetMode.Happy, t: 1.8));
            Assert.True(paper.FaceShown % 3 == 2);
        }
    }

    /// 默认团子（画出来的蘑菇头）没有表情图，给了也不用
    [Fact]
    public void DrawnHeadIgnoresFaces()
    {
        using var look = PetLooks.Make(PetStyle.Hoodie, null, PetDefaults.Shirt, PetDefaults.Skin, null, Faces());
        Draw(look, State(PetMode.Sleeping));
        Assert.Null(look.FaceShown);
    }
}
