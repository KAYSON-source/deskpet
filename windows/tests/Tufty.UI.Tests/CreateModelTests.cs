using System.Windows;
using System.Windows.Media;
using SkiaSharp;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// Mac Tests/PetUITests/CreateModelTests.swift 的移植（5 个同名）；「造型」一步是 App 给了全身照画法才有（withOutfit）
public class CreateModelTests
{
    public CreateModelTests() => Text.Use("zh-Hans");

    /// 假的修图编辑器：只记数，不真的抠图
    internal sealed class FakeEditor(bool hasFace = true, CutoutEdits? edits = null) : ICutoutEditing
    {
        public Size ImageSize => new(400, 600);
        public bool HasFace => hasFace;
        public Rect? AutoHeadBox => hasFace ? new Rect(0.3, 0.1, 0.4, 0.3) : null;
        public Rect SuggestedHeadBox => new(0.25, 0.05, 0.5, 0.3);
        public Rect? HeadBox { get; set; } = edits?.HeadBox is { } b ? new Rect(b.X, b.Y, b.W, b.H) : null;
        readonly List<CutoutStroke> strokes = [.. edits?.Strokes ?? []];
        readonly List<CutoutStroke> redo = [];
        CutoutStroke? active;
        public double RemainingFraction { get; private set; } = 1;
        public CutoutEdits Edits => new() { Strokes = [.. strokes], HeadBox = HeadBox is { } r ? (r.X, r.Y, r.Width, r.Height) : null };
        public ImageSource? Preview(bool ghost) => null;
        public ImageSource? HeadPreview() => null;
        public Func<Task<PetAssets?>>? Build;
        public Func<bool, Task<ImageSource?>>? PreviewJob;
        public Task<ImageSource?> PreviewAsync(bool ghost, bool fast, CancellationToken token) =>
            PreviewJob?.Invoke(fast) ?? Task.FromResult<ImageSource?>(null);
        public Task<PetAssets?> MakeAssetsAsync(CancellationToken token) => Build?.Invoke() ?? MakeAssets();
        public Task<PetAssets?> MakeAssets()
        {
            using var s = SKSurface.Create(new SKImageInfo(4, 4));
            var img = s.Snapshot();
            return Task.FromResult<PetAssets?>(new PetAssets(img, img, new Rgb(0.2, 0.2, 0.3), new Rgb(0.8, 0.6, 0.5), hasFace));
        }
        public void BeginStroke(bool erase, double radius, Point p) => active = new CutoutStroke { Erase = erase, Radius = radius, Points = [(p.X, p.Y)] };
        public void ContinueStroke(Point p) => active?.Points.Add((p.X, p.Y));
        public void EndStroke()
        {
            if (active is not { } a) return;
            strokes.Add(a); active = null; redo.Clear();
            RemainingFraction += a.Erase ? -0.1 : 0.1;
        }
        public bool CanUndo => strokes.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public void Undo() { if (strokes.Count > 0) { var s = strokes[^1]; strokes.RemoveAt(strokes.Count - 1); redo.Add(s); RemainingFraction += s.Erase ? 0.1 : -0.1; } }
        public void Redo() { if (redo.Count > 0) { var s = redo[^1]; redo.RemoveAt(redo.Count - 1); strokes.Add(s); RemainingFraction += s.Erase ? -0.1 : 0.1; } }
        public void ResetStrokes() { strokes.Clear(); RemainingFraction = 1; }
    }

    [Fact]
    public async Task WizardWalksThroughAllSteps()
    {
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor()), defaultName: "桌宠 3");
        NewPet? created = null;
        m.OnCreate = p => created = p;
        Assert.True(m.Step == CreateStep.Photo && !m.CanAdvance && m.Name == "桌宠 3");
        m.Load(@"C:\x.jpg");
        await m.Pending;
        Assert.True(m.Step == CreateStep.TouchUp && m.Style == PetStyle.Hoodie);
        m.StrokeBegan(new Point(0.5, 0.5)); m.StrokeMoved(new Point(0.6, 0.5));
        Assert.False(m.CanAdvance);                       // 正在画的时候不能翻页
        m.StrokeEnded();
        Assert.True(m.CanUndo && m.CanAdvance);
        m.Next(); Assert.True(m.Step == CreateStep.Head && m.HeadBox != null && !m.HeadBoxIsCustom);
        m.Next(); Assert.True(m.Step == CreateStep.Identity && m.IsLast);    // Windows 先不放「造型」
        m.Name = "  阿花 ";
        m.Personality = PetPersonality.Clingy;
        m.Next();
        await m.Pending;
        Assert.True(created?.Name == "阿花" && created.Personality == PetPersonality.Clingy && created.Edits.Strokes.Count == 1);
    }

    /// 有全身画法以后：五步都在
    [Fact]
    public void WithOutfitHasAllFiveSteps()
    {
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor()), withOutfit: true);
        Assert.Equal(Enum.GetValues<CreateStep>(), m.Steps);
    }

    /// 「造型」一步（Mac OutfitStep）：素材出来后六种造型的全身照都画好；选的造型交给 App 存
    [Fact]
    public async Task OutfitStepDrawsSixPortraitsAndKeepsChoice()
    {
        var drawn = new List<PetStyle>();
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor()), withOutfit: true)
        {
            Portrait = (a, st) =>
            {
                lock (drawn) drawn.Add(st);
                var b = System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
                b.Freeze();
                return b;
            },
        };
        NewPet? created = null;
        m.OnCreate = p => created = p;
        m.Load(@"C:\x.jpg");
        await m.Pending;
        m.Next();                                          // 头部：开始出素材和全身照
        await m.Pending;
        Assert.Equal(new[] { PetStyle.Hoodie }, drawn);
        m.Next();
        await m.Pending;
        Assert.Equal(BodyCatalog.All.Length, drawn.Distinct().Count());
        Assert.True(m.Step == CreateStep.Outfit && m.CanAdvance && m.Portraits.Count == 6 && m.Portraits.Values.All(i => i != null));
        int changed = 0;
        m.Changed += () => changed++;
        m.Style = PetStyle.Cat;
        Assert.True(changed == 1 && m.Style == PetStyle.Cat);
        m.Next();
        Assert.True(m.Step == CreateStep.Identity && m.IsLast);
        m.Next();
        await m.Pending;
        Assert.Equal(PetStyle.Cat, created?.Style);
    }

    /// 没给画法（出图工具、旧调用）：一样能走完，只是没有全身照
    [Fact]
    public async Task OutfitStepWithoutPainterStillWorks()
    {
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor()), withOutfit: true);
        m.Load(@"C:\x.jpg");
        await m.Pending;
        m.Next(); await m.Pending;
        m.Next();
        Assert.True(m.Step == CreateStep.Outfit && m.CanAdvance && m.Portraits.Count == 0);
    }

    [Fact]
    public async Task WizardWithoutFacePrefersPaperAndOptionalHeadBox()
    {
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor(hasFace: false)));
        m.Load(@"C:\x.jpg");
        await m.Pending;
        Assert.Equal(PetStyle.Paper, m.Style);
        m.Next();
        Assert.Null(m.HeadBox);                           // 没脸又没框：整个人当头
        m.UseHeadBox(true);
        Assert.True(m.HeadBoxIsCustom && m.HeadBox == new Rect(0.25, 0.05, 0.5, 0.3));
        m.UseHeadBox(false);
        Assert.Null(m.HeadBox);
    }

    [Fact]
    public async Task AnalyzeErrorStaysOnPhotoStep()
    {
        var m = new CreateModel(_ => throw new MessageException("照片里没找到人物"));
        m.Load(@"C:\x.jpg");
        await m.Pending;
        Assert.True(m.Step == CreateStep.Photo && m.Error == "照片里没找到人物" && !m.CanAdvance);
        // 别的错误：统一说没能处理
        var m2 = new CreateModel(_ => throw new System.IO.IOException("disk"));
        m2.Load(@"C:\x.jpg");
        await m2.Pending;
        Assert.Equal(Text.One("create.error.analyzeFailed"), m2.Error);
    }

    [Fact]
    public async Task EditModeOnlyAsksWhenSomethingChanged()
    {
        var saved = new CutoutEdits { Strokes = [new CutoutStroke { Erase = true, Radius = 0.02, Points = [(0, 0)] }] };
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new FakeEditor(edits: saved)), edit: (Guid.NewGuid(), "小胖"));
        Assert.True(m.Steps.SequenceEqual([CreateStep.TouchUp, CreateStep.Head]) && m.Name == "小胖");
        bool closed = false;
        m.OnClose = () => closed = true;
        m.Load(@"C:\x.jpg");
        await m.Pending;
        Assert.True(m.Step == CreateStep.TouchUp && m.CanUndo);
        m.RequestCancel();
        Assert.True(closed && !m.ConfirmingCancel);       // 读回来的修改不算「改过」
        closed = false;
        m.Undo();
        m.RequestCancel();
        Assert.True(!closed && m.ConfirmingCancel);
    }

    [Fact]
    public async Task SaveJoinsLatestHeadJobAndIgnoresOlderCompletion()
    {
        var e = new FakeEditor();
        var old = new TaskCompletionSource<PetAssets?>();
        var latest = new TaskCompletionSource<PetAssets?>();
        int jobs = 0;
        e.Build = () => ++jobs == 1 ? old.Task : latest.Task;
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(e), (Guid.NewGuid(), "test"));
        PetAssets? saved = null;
        CutoutEdits? edits = null;
        m.OnSave = (_, change, a) => { saved = a; edits = change; };
        m.Load("a");
        m.Next();
        var prior = m.Pending;
        Rect box = default;
        for (int i = 1; i <= 20; i++) m.SetHeadBox(box = new Rect(i / 100.0, 0.2, 0.4, 0.3), false);
        m.SetHeadBox(box, true);
        m.Next();
        Assert.Equal(2, jobs);
        var wanted = await e.MakeAssets();
        latest.SetResult(wanted);
        await m.Pending;
        old.SetResult(await e.MakeAssets());
        await prior;
        Assert.Same(wanted, saved);
        Assert.Same(wanted, m.Assets);
        Assert.Equal(e.Edits, edits);
    }

    [Fact]
    public async Task PauseAndReleaseReuseAssetsAndFailureAllowsRetry()
    {
        var e = new FakeEditor(false);
        int jobs = 0;
        e.Build = () => ++jobs == 2 ? Task.FromException<PetAssets?>(new System.IO.IOException()) : e.MakeAssets();
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(e), (Guid.NewGuid(), "test"));
        m.Load("a");
        m.Next();
        var box = e.SuggestedHeadBox;
        m.SetHeadBox(box, false);
        await m.Pending;
        Assert.Equal(2, jobs);
        m.SetHeadBox(box, true);
        m.Next();
        await m.Pending;
        Assert.NotNull(m.Error);
        Assert.False(m.Finishing);
        Assert.Equal(2, jobs);
        m.Next();
        await m.Pending;
        Assert.NotNull(m.Assets);
        Assert.Equal(3, jobs);
    }

    [Fact]
    public async Task SamePathAndCloseRejectLateResults()
    {
        var e = new FakeEditor();
        var pending = new TaskCompletionSource<PetAssets?>();
        e.Build = () => pending.Task;
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(e));
        m.Load("a");
        m.Next();
        var prior = m.Pending;
        m.Back(); m.Back(); m.Load("a");
        pending.SetResult(await e.MakeAssets());
        await prior;
        Assert.Null(m.Assets);
        pending = new();
        m.Next();
        m.StopRendering();
        pending.SetResult(await e.MakeAssets());
        await m.Pending;
        Assert.Null(m.Assets);
        Assert.False(m.Rendering);
    }

    [Fact]
    public async Task BusyBrushCoalescesAndEndsSharp()
    {
        var e = new FakeEditor();
        var first = new TaskCompletionSource<ImageSource?>();
        List<bool> fast = [];
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(e));
        m.Load("a");
        e.PreviewJob = quick => { fast.Add(quick); return first.Task; };
        m.StrokeBegan(new Point(0, 0));
        for (int i = 0; i < 100; i++) m.StrokeMoved(new Point(i / 100.0, 0.3));
        m.StrokeEnded();
        first.SetResult(null);
        await m.Pending;
        Assert.Equal(new[] { true, false }, fast);
    }

    [Fact]
    public void HeadBoxIsClampedAndPhotoMappingIsExact()
    {
        var c = CreateModel.Clamp(new Rect(0.9, -0.2, 0.5, 0.001));
        Assert.True(c.Left >= 0 && c.Right <= 1 + 1e-9 && c.Top == 0 && c.Height == CreateModel.MinHeadSide);
        var fit = CreateModel.FitRect(new Size(400, 600), new Size(600, 600));
        Assert.Equal(new Rect(100, 0, 400, 600), fit);
        Assert.Equal(new Point(0.5, 0.5), CreateModel.Normalize(new Point(300, 300), fit));
        Assert.Equal(new Point(0, 0), CreateModel.Normalize(new Point(100, 0), fit));
    }
}
