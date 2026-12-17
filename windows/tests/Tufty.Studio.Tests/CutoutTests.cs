using System.Text.Json.Nodes;
using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;

namespace Tufty.Studio.Tests;

/// 和 Mac 版 Tests/PetStudioTests/CutoutTests.swift 一一对应
public class CutoutTests
{
    /// 一张 200×300 的「照片」：灰背景上一个蓝色的人（中间一块矩形），蒙版就是那块矩形
    static CutoutDraft MakeDraft(SKRect? faceBox = null)
    {
        int w = 200, h = 300;
        var src = ImageKit.Render(w, h, c =>
        {
            c.Clear(new SKColor(204, 204, 204));
            using var p = new SKPaint { Color = new SKColor(26, 77, 204) };
            c.DrawRect(SKRect.Create(50, 50, 100, 200), p);
        });
        var mask = new byte[w * h];
        for (int y = 50; y < 250; y++) for (int x = 50; x < 150; x++) mask[y * w + x] = 255;
        return new CutoutDraft(src, mask, faceBox);
    }

    [Fact]
    public void FastAndSharpUseTheSameMaskAndRespectCancellation()
    {
        const int w = 768, h = 1152;
        var src = ImageKit.Render(w, h, c => c.Clear(SKColors.White));
        var mask = new byte[w * h];
        Array.Fill(mask, (byte)255, w * h / 2, w * h / 2);
        foreach (int side in new[] { 512, 1000 })
        {
            var scaled = ImageKit.Scaled(src, side);
            var plain = CutoutEditor.RenderPreview(scaled, mask, w, h, false);
            Assert.Equal(side, plain.H);
            Assert.Equal(0, plain.Data[3]);
            Assert.Equal(255, plain.Data[^1]);
            Assert.Throws<OperationCanceledException>(() =>
                CutoutEditor.RenderPreview(scaled, mask, w, h, false, new CancellationToken(true)));
        }
    }

    [Fact]
    public void ReopenEditedPetPreservesSourceEditsAndAlpha()
    {
        var dir = Directory.CreateTempSubdirectory("TuftyCutout");
        try
        {
            var store = new PetStore(dir.FullName);
            var draft = MakeDraft();
            string path = Path.Combine(dir.FullName, "sample.png");
            draft.Source.SavePng(path);
            var e = new CutoutEditor(draft);
            var pet = store.CreatePet("test", PetStyle.Cat, e.MakeAssets(), PhotoCutter.Version, path);
            e.BeginStroke(true, 0.05, 0.5, 0.6);
            e.EndStroke();
            e.HeadBox = SKRect.Create(0.25f, 0.2f, 0.45f, 0.3f);
            var assets = e.MakeAssets();
            store.UpdateAssets(pet.Id, assets, PhotoCutter.Version, e.Edits);
            var reopened = new PetStore(dir.FullName);
            Assert.Equal(e.Edits, reopened.LoadEdits(pet.Id));
            Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(reopened.SourcePhotoPath(pet.Id)!));
            var actual = reopened.LoadAssets(reopened.Profile(pet.Id)!)!;
            foreach (var (before, after) in new[] { (assets.Head, actual.Head), (assets.Body, actual.Body) })
            {
                Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
                static byte[] Alpha(SKImage image) => Pixels.From(image).Data.Where((_, i) => i % 4 == 3).ToArray();
                Assert.Equal(Alpha(before), Alpha(after));
            }
        }
        finally { dir.Delete(true); }
    }

    static byte At(byte[] m, int x, int y, int w = 200) => m[y * w + x];

    static CutoutStroke Stroke(bool erase, double radius, params (double, double)[] pts) => new() { Erase = erase, Radius = radius, Points = [.. pts] };

    /// 修图预览：人在、背景没了；开着「淡淡显示」时背景是 28%；擦掉的地方跟着变
    [Fact]
    public void PreviewShowsCutoutAndFaintGhost()
    {
        var e = new CutoutEditor(MakeDraft());
        static int A(Pixels p, int x, int y) => p.Data[(y * p.W + x) * 4 + 3];
        static int B(Pixels p, int x, int y) => p.Data[(y * p.W + x) * 4 + 2];
        var plain = e.Preview(false);
        var ghost = e.Preview(true);
        Assert.Equal((200, 300), (plain.W, plain.H));       // 照片不到 1000，不缩
        Assert.Equal(255, A(plain, 100, 150));              // 人
        Assert.Equal(204, B(plain, 100, 150));
        Assert.Equal(0, A(plain, 10, 10));                   // 背景没了
        Assert.InRange(A(ghost, 10, 10), 70, 73);            // 淡淡的：0.28 × 255
        Assert.Equal(255, A(ghost, 100, 150));
        e.BeginStroke(true, 0.05, 0.5, 0.5);
        e.EndStroke();
        Assert.Equal(0, A(e.Preview(false), 100, 150));      // 擦掉了
        Assert.InRange(A(e.Preview(true), 100, 150), 70, 73);
    }

    [Fact]
    public void BrushErasesInsideAndLeavesOutside()
    {
        var e = new CutoutEditor(MakeDraft());
        // 半径 = 长边 300 × 0.05 = 15 像素，点在 (100, 150)
        e.BeginStroke(true, 0.05, 0.5, 0.5);
        e.EndStroke();
        Assert.Equal(0, At(e.Mask, 100, 150));              // 中心擦干净
        Assert.Equal(255, At(e.Mask, 100, 150 + 20));       // 半径外不动
        var edge = At(e.Mask, 100, 150 + 12);               // 软边：擦了一部分
        Assert.True(edge > 0 && edge < 255, $"软边 {edge}");
        Assert.True(e.RemainingFraction < 1 && e.RemainingFraction > 0.9);
    }

    [Fact]
    public void BrushRestoresOutsideTheAutoMask()
    {
        var e = new CutoutEditor(MakeDraft());
        Assert.Equal(0, At(e.Mask, 20, 20));
        e.BeginStroke(false, 0.05, 0.1, 20.0 / 300);
        e.EndStroke();
        Assert.Equal(255, At(e.Mask, 20, 20));              // 背景被补回来
        Assert.True(e.RemainingFraction > 1);
    }

    /// 同一笔来回涂：不会比涂一下更「重」（软边保持一样）
    [Fact]
    public void GoingBackAndForthInOneStrokeDoesNotHarden()
    {
        var once = new CutoutEditor(MakeDraft());
        once.BeginStroke(true, 0.05, 0.5, 0.5); once.EndStroke();
        var many = new CutoutEditor(MakeDraft());
        many.BeginStroke(true, 0.05, 0.5, 0.5);
        for (int i = 0; i < 5; i++) { many.ContinueStroke(0.5, 0.52); many.ContinueStroke(0.5, 0.5); }
        many.EndStroke();
        // 在笔画的「外侧」（x 方向）软边一样
        Assert.Equal(At(once.Mask, 100 + 12, 150), At(many.Mask, 100 + 12, 150));
    }

    /// 拖着画出来的结果 = 存档里的笔画重放出来的结果（重新打开修图、算法升级重抠时都靠这个）
    [Fact]
    public void LiveStrokesMatchReplay()
    {
        var d = MakeDraft();
        var e = new CutoutEditor(d);
        e.BeginStroke(true, 0.03, 0.3, 0.3);
        for (int i = 1; i <= 20; i++) e.ContinueStroke(0.3 + i * 0.02, 0.3 + i * 0.01);
        e.EndStroke();
        e.BeginStroke(false, 0.02, 0.1, 0.1);
        e.ContinueStroke(0.2, 0.12);
        e.EndStroke();
        Assert.Equal(MaskPainter.Replay(e.Edits.Strokes, d.AutoMask, d.W, d.H), e.Mask);
        var reopened = new CutoutEditor(d, e.Edits);
        Assert.Equal(e.Mask, reopened.Mask);
    }

    [Fact]
    public void UndoRedoAndReset()
    {
        var d = MakeDraft();
        var e = new CutoutEditor(d);
        Assert.False(e.CanUndo || e.CanRedo);
        e.BeginStroke(true, 0.05, 0.5, 0.5); e.EndStroke();
        var afterOne = (byte[])e.Mask.Clone();
        e.BeginStroke(true, 0.05, 0.5, 0.3); e.EndStroke();
        Assert.True(e.CanUndo);
        e.Undo();
        Assert.Equal(afterOne, e.Mask);
        Assert.True(e.CanRedo);
        e.Redo();
        Assert.Equal(2, e.Edits.Strokes.Count);
        Assert.False(e.CanRedo);
        e.ResetStrokes();
        Assert.Equal(d.AutoMask, e.Mask);
        Assert.Empty(e.Edits.Strokes);
        Assert.Equal(1, e.RemainingFraction);
        e.Undo();                                            // 「全部还原」也能撤销
        Assert.Equal(2, e.Edits.Strokes.Count);
        Assert.True(e.CanRedo);
        e.Redo();
        Assert.Empty(e.Edits.Strokes);
        e.Undo();
        // 新画一笔就清掉重做
        e.BeginStroke(false, 0.02, 0.1, 0.1); e.EndStroke();
        Assert.False(e.CanRedo);
    }

    /// 没修过：render 用的就是自动抠图本身；擦掉下半身：全身贴纸变矮
    [Fact]
    public void RenderFollowsEdits()
    {
        var d = MakeDraft();
        var plain = PhotoCutter.Render(d, new CutoutEdits());
        Assert.Same(plain.Head, plain.Body);                  // 没有脸、没框头 → 整个人当头
        Assert.False(plain.HasFace);
        Assert.True(plain.Shirt.B > plain.Shirt.R);

        var strokes = new List<CutoutStroke>();
        for (double y = 0.55; y <= 0.85 + 1e-9; y += 0.05) strokes.Add(Stroke(true, 0.1, (0.25, y), (0.75, y)));
        var cut = PhotoCutter.Render(d, new CutoutEdits { Strokes = strokes });
        Assert.True(cut.Body.Height < plain.Body.Height - 40, $"擦了下半身：{cut.Body.Height}，原来 {plain.Body.Height}");
        Assert.Equal(plain.Body.Width, cut.Body.Width);

        // 全擦光：没东西可抠
        var all = Stroke(true, 1.0, (0.5, 0.5));
        Assert.Throws<MattingException>(() => PhotoCutter.Render(d, new CutoutEdits { Strokes = [all] }));
    }

    /// 没有人脸时手动框头：头 = 框里那一块；有脸时默认用自动框，挪框会换内容
    [Fact]
    public void HeadBoxDecidesTheHead()
    {
        var d = MakeDraft();
        var box = (0.25, 50.0 / 300, 0.5, 0.25);                  // 人的上面一截
        var a = PhotoCutter.Render(d, new CutoutEdits { HeadBox = box });
        Assert.NotSame(a.Head, a.Body);
        Assert.True(a.Head.Height < a.Body.Height);
        var e = new CutoutEditor(d);
        Assert.Null(e.HeadPreview());                             // 没框、没脸：没有单独的头
        Assert.Null(e.AutoHeadBox);
        var s = e.SuggestedHeadBox;
        Assert.True(s.Top >= 50.0 / 300 - 0.01 && s.Bottom < 0.6 && s.Width > 0.2, $"建议的头部框 {s}");
        e.HeadBox = SKRect.Create(0.25f, 50f / 300, 0.5f, 0.25f);
        Assert.NotNull(e.HeadPreview());

        // 有脸（Mac 的测试用 Vision 坐标 x 0.35 y 0.6 宽 0.3 高 0.15，原点左下 → 这里换成像素、左上原点）：
        // 自动框在脸周围，不会超出照片
        var fd = MakeDraft(SKRect.Create(70, 75, 60, 45));
        var fe = new CutoutEditor(fd);
        var auto = fe.AutoHeadBox;
        Assert.NotNull(auto);
        var au = auto.Value;
        Assert.True(au.Left >= 0 && au.Right <= 1 && au.Top >= 0 && au.Bottom <= 1, $"自动框 {au}");
        Assert.True(au.Contains(0.5f, 1 - 0.675f));               // 脸中心在框里
        Assert.NotNull(fe.HeadPreview());
    }

    [Fact]
    public void EditsRoundTripThroughJSON()
    {
        var e = new CutoutEdits { Strokes = [Stroke(true, 0.02, (0.1, 0.2), (0.3, 0.4))], HeadBox = (0.1, 0.1, 0.5, 0.4) };
        var back = CutoutEdits.From(JsonNode.Parse(e.ToJson().ToJsonString())!);
        Assert.Equal(e.ToJson().ToJsonString(), back.ToJson().ToJsonString());
        Assert.Equal(e.HeadBox, back.HeadBox);
        Assert.Equal(e.Strokes[0].Points, back.Strokes[0].Points);
        Assert.True(new CutoutEdits().IsEmpty);
        Assert.False(e.IsEmpty);
    }
}
