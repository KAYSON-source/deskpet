using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 新建向导的一步（和 Mac 版 DPCreateStep 一样）
public enum CreateStep { Photo, TouchUp, Head, Outfit, Identity }

public static class CreateSteps
{
    public static string Title(this CreateStep s) => Text.One($"create.step.{Key(s)}");
    /// 每一步页脚的一句提示
    public static string Hint(this CreateStep s) => Text.One($"create.step.{Key(s)}.hint");
    static string Key(CreateStep s) => s switch
    {
        CreateStep.Photo => "photo",
        CreateStep.TouchUp => "touchUp",
        CreateStep.Head => "head",
        CreateStep.Outfit => "outfit",
        _ => "identity",
    };
}

/// 修图编辑器（App 把 Studio 的 CutoutEditor 包一层给界面用；和 Mac 版 CutoutEditing 一样）。坐标都是照片上的归一化坐标，原点左上
public interface ICutoutEditing
{
    Size ImageSize { get; }
    bool HasFace { get; }
    /// 自动找到的头部框（没脸 = null）
    Rect? AutoHeadBox { get; }
    /// 没脸时打开「单独框出头」的初始框
    Rect SuggestedHeadBox { get; }
    /// 手动框的头（null = 用自动的）
    Rect? HeadBox { get; set; }
    CutoutEdits Edits { get; }
    /// 修图预览：抠出来的人；ghost = 被去掉的部分淡淡地显示出来
    ImageSource? Preview(bool ghost);
    /// 当前头部框裁出来的头（带贴纸白边），给第 3 步实时预览
    ImageSource? HeadPreview();
    /// 按当前修改出素材（耗时，在后台算）
    Task<PetAssets?> MakeAssets();
    Task<PetAssets?> MakeAssetsAsync(CancellationToken token) => MakeAssets();
    Task<ImageSource?> PreviewAsync(bool ghost, bool fast, CancellationToken token) => Task.FromResult(Preview(ghost));
    void BeginStroke(bool erase, double radius, Point p);
    void ContinueStroke(Point p);
    void EndStroke();
    bool CanUndo { get; }
    bool CanRedo { get; }
    void Undo();
    void Redo();
    /// 擦掉的、补回的全部还原成自动抠图的样子（头部框不动）
    void ResetStrokes();
    /// 抠出来的人还剩多少（0…1，相对自动结果）。全擦光了就不让下一步
    double RemainingFraction { get; }
}

/// 向导走完交给 App 的东西
public sealed record NewPet(string Photo, CutoutEdits Edits, PetAssets Assets, PetStyle Style, string Name, PetPersonality Personality);

/// 新建桌宠向导（也用来给已有的桌宠重新修图）的状态（和 Mac 版 DPCreateModel 一样）。
/// 抠图、出图都交给 App 传进来的东西，这里只管走到哪一步、能不能往下走、界面上显示什么。
/// 「造型」这一步（Mac OutfitStep）要看全身照：App 传进来 Portrait 才有这一步（withOutfit）
public sealed class CreateModel
{
    /// 给已有的这只重新修图（只有「修图」「头部」两步）；null = 新建
    public (Guid Id, string Name)? EditTarget { get; }
    public IReadOnlyList<CreateStep> Steps { get; }
    public CreateStep Step { get; private set; }

    // 照片
    public string? Photo { get; private set; }
    public bool Analyzing { get; private set; }
    public string? Error { get; private set; }
    public ICutoutEditing? Editor { get; private set; }

    // 修图
    /// true = 擦掉，false = 补回
    public bool Erase { get; set; } = true;
    /// 笔刷半径（相对照片长边）
    public double Brush { get; set; } = 0.025;
    bool ghost = true;
    /// 把被去掉的部分淡淡地显示出来
    public bool Ghost { get => ghost; set { ghost = value; RefreshPreview(); Notify(); } }
    public ImageSource? PreviewImage { get; private set; }
    public bool CanUndo { get; private set; }
    public bool CanRedo { get; private set; }
    public double Remaining { get; private set; } = 1;
    public bool Stroking { get; private set; }

    // 头部
    public ImageSource? HeadImage { get; private set; }

    // 出图
    public PetAssets? Assets { get; private set; }
    public bool Rendering { get; private set; }
    bool closed, previewDirty;
    int renderGeneration, previewGeneration;
    CancellationTokenSource work = new(), preview = new();
    CancellationTokenSource? pause;
    Task? previewTask, pauseTask;
    Task<PetAssets?>? assetTask;
    public PetStyle HeadStyle => Style == PetStyle.Paper ? PetStyle.Hoodie : Style;
    public ImageSource? HeadPortrait => Portraits.GetValueOrDefault(HeadStyle) ?? HeadImage;
    CreateStep? renderingStep;
    Task? renderTask;

    // 造型、名字、性格
    PetStyle style = PetStyle.Hoodie;
    public PetStyle Style { get => style; set { if (style != value) { style = value; if (Step == CreateStep.Outfit && !Rendering) RenderIfStale(); Notify(); } } }
    /// 这张照片穿每种造型的全身照（素材出来后在后台画好；Mac portraits）
    public IReadOnlyDictionary<PetStyle, ImageSource?> Portraits { get; private set; } = new Dictionary<PetStyle, ImageSource?>();
    /// 怎么画全身照（App 给；要能在后台线程调用，画好的图要 Freeze）。null = 没有「造型」这一步
    public Func<PetAssets, PetStyle, ImageSource?>? Portrait { get; init; }
    /// 出图工具用：直接给好全身照（不走后台出图）
    public void UsePortraits(IReadOnlyDictionary<PetStyle, ImageSource?> ps) { Portraits = ps; Notify(); }
    public string Name { get; set; }
    public PetPersonality Personality { get; set; } = PetPersonality.Easygoing;
    public bool Finishing { get; private set; }
    /// 正在问「要放弃吗？」
    public bool ConfirmingCancel { get; set; }

    // 交给 App 的
    readonly Func<string, Task<ICutoutEditing>> analyze;
    public Action<NewPet> OnCreate { get; set; } = _ => { };
    public Action<Guid, CutoutEdits, PetAssets> OnSave { get; set; } = (_, _, _) => { };
    public Action OnClose { get; set; } = () => { };
    /// 弹出「选择照片」（窗口负责）
    public Action PickPhoto { get; set; } = () => { };
    /// 内容变了（界面刷新）
    public event Action? Changed;

    public const double BrushMin = 0.006, BrushMax = 0.08;
    /// 头部框最小（相对照片）
    public const double MinHeadSide = 0.04;

    public CreateModel(Func<string, Task<ICutoutEditing>> analyze, (Guid Id, string Name)? edit = null, string? defaultName = null, bool withOutfit = false)
    {
        this.analyze = analyze;
        EditTarget = edit;
        Steps = edit != null ? [CreateStep.TouchUp, CreateStep.Head]
              : withOutfit ? [CreateStep.Photo, CreateStep.TouchUp, CreateStep.Head, CreateStep.Outfit, CreateStep.Identity]
              : [CreateStep.Photo, CreateStep.TouchUp, CreateStep.Head, CreateStep.Identity];
        Step = Steps[0];
        Name = edit?.Name ?? defaultName ?? Text.One("create.name.default");
    }

    public bool IsEditing => EditTarget != null;
    public int Index => Math.Max(0, Steps.ToList().IndexOf(Step));
    public bool IsLast => Index == Steps.Count - 1;
    public bool IsFirst => Index == 0;
    public bool HasFace => Editor?.HasFace ?? false;
    /// 有没有做过什么（取消时要不要问一句）
    public bool HasWork => Editor is { } e && (!IsEditing || !e.Edits.Equals(initialEdits));
    /// 打开时读回来的修改（重新修图时用来判断改没改过）
    CutoutEdits initialEdits = new();

    void Notify() { if (!closed) Changed?.Invoke(); }

    // MARK: 走到哪一步

    /// 这一步能不能往下走；不能的话界面上显示原因
    public string? Blocker => Step switch
    {
        CreateStep.Photo => Analyzing ? Text.One("create.blocker.analyzing") : Editor == null ? Text.One("create.blocker.noPhoto") : null,
        CreateStep.TouchUp => Editor == null ? Text.One(Analyzing ? "create.blocker.analyzing" : "create.blocker.photoNotReady")
                              : Remaining < 0.02 ? Text.One("create.blocker.erasedAll") : null,
        CreateStep.Identity => PetsModel.CleanName(Name) == null ? Text.One("create.blocker.noName") : null,
        _ => null,
    };

    public bool CanAdvance => Blocker == null && !Finishing && !Stroking;

    public void Next()
    {
        if (!CanAdvance) return;
        if (IsLast) { finishTask = Finish(); return; }
        Go(Steps[Index + 1]);
    }

    public void Back()
    {
        if (closed || IsFirst || Finishing || Stroking) return;
        Go(Steps[Index - 1]);
    }

    /// 点步骤条直接跳：只能跳回走过的，或者下一步（要满足条件）
    public void Jump(CreateStep s)
    {
        int i = Steps.ToList().IndexOf(s);
        if (closed || i < 0 || Finishing || Stroking) return;
        if (i < Index) Go(s); else if (i == Index + 1) Next();
    }

    void Go(CreateStep s)
    {
        pause?.Cancel();
        Step = s;
        if (s is CreateStep.TouchUp or CreateStep.Head) RefreshPreview();
        if (Rendering && renderingStep != s) { renderGeneration++; Rendering = false; }
        if (s == CreateStep.Head) RefreshHead();
        if (s >= CreateStep.Head) RenderIfStale();
        Notify();
    }

    // MARK: 照片

    Task? loadTask, finishTask;
    /// 自测、测试用：等正在做的事做完
    public Task Pending => Task.WhenAll(new[] { loadTask, renderTask, finishTask, previewTask, pauseTask }.OfType<Task>());

    /// 选好（或拖进来）一张照片：开始抠图，抠好自动进入「修图」
    public void Load(string path)
    {
        if (closed || Analyzing || Finishing) return;
        loadTask = LoadAsync(path);
    }

    async Task LoadAsync(string path)
    {
        Invalidate();
        previewGeneration++;
        preview.Cancel();
        Photo = path;
        Error = null;
        Analyzing = true;
        Editor = null;
        PreviewImage = null;
        Assets = null;
        Portraits = new Dictionary<PetStyle, ImageSource?>();
        Notify();
        try
        {
            var e = await analyze(path);
            if (closed || Photo != path) return;                    // 等的时候又换了一张
            Adopt(e);
            if (Step == CreateStep.Photo) Step = CreateStep.TouchUp;
        }
        catch (Exception ex)
        {
            if (closed || Photo != path) return;
            Error = ex is MessageException ? ex.Message : Text.One("create.error.analyzeFailed");
        }
        finally
        {
            if (Photo == path) Analyzing = false;
            Notify();
        }
    }

    void Adopt(ICutoutEditing e)
    {
        Editor = e;
        initialEdits = e.Edits;
        if (!IsEditing) Style = e.HasFace ? PetStyle.Hoodie : PetStyle.Paper;    // 没找到脸的，大头Q版会把整个人当头，纸片人更合适
        SyncEditor();
        RefreshPreview();
        RefreshHead();
    }

    void SyncEditor()
    {
        if (Editor is not { } e) return;
        CanUndo = e.CanUndo;
        CanRedo = e.CanRedo;
        Remaining = e.RemainingFraction;
    }

    // 移动时合并请求，允许当前小图先显示。松手或切换页面时丢弃途中旧图。
    void RefreshPreview()
    {
        if (closed || Editor == null) return;
        if (!Stroking) { previewGeneration++; preview.Cancel(); }
        previewDirty = true;
        if (previewTask?.IsCompleted != false) previewTask = PumpPreview();
    }

    async Task PumpPreview()
    {
        while (!closed && previewDirty && Editor is { } e)
        {
            previewDirty = false;
            int rev = previewGeneration;
            preview.Dispose();
            preview = new();
            try
            {
                var image = await e.PreviewAsync(Step != CreateStep.Head && ghost, Stroking, preview.Token);
                if (closed || rev != previewGeneration) continue;
                PreviewImage = image;
                if (Step >= CreateStep.Head) RefreshHead();
                Notify();
            }
            catch (OperationCanceledException) when (preview.IsCancellationRequested) { }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (rev == previewGeneration) { Error = Text.One("create.error.renderFailed"); Notify(); }
            }
        }
    }

    void Invalidate()
    {
        pause?.Cancel();
        work.Cancel();
        work.Dispose();
        work = new();
        renderGeneration++;
        assetTask = null;
        Assets = null;
        HeadImage = null;
        Portraits = new Dictionary<PetStyle, ImageSource?>();
        Rendering = false;
    }

    public void StopRendering()
    {
        closed = true;
        preview.Cancel();
        Invalidate();
    }

    // MARK: 修图

    /// 鼠标按下（照片上的归一化坐标，原点左上）
    public void StrokeBegan(Point p)
    {
        if (!MayEdit || Editor is not { } e) return;
        Invalidate();
        Stroking = true;
        e.BeginStroke(Erase, Brush, p);
        RefreshPreview();
        Notify();
    }

    public void StrokeMoved(Point p)
    {
        if (!Stroking || Editor is not { } e) return;
        e.ContinueStroke(p);
        RefreshPreview();
        Notify();
    }

    public void StrokeEnded()
    {
        if (!Stroking || Editor is not { } e) return;
        e.EndStroke();
        Stroking = false;
        EditsChanged();
    }

    bool MayEdit => !closed && !Finishing && !Stroking && Editor != null;
    public void Undo() { if (MayEdit) { Editor?.Undo(); EditsChanged(); } }
    public void Redo() { if (MayEdit) { Editor?.Redo(); EditsChanged(); } }
    public void ResetStrokes() { if (MayEdit) { Editor?.ResetStrokes(); EditsChanged(); } }

    /// 笔刷大小：[ 变小，] 变大
    public void NudgeBrush(bool bigger)
    {
        Brush = Math.Clamp(bigger ? Brush * 1.25 : Brush / 1.25, BrushMin, BrushMax);
        Notify();
    }

    void EditsChanged()
    {
        SyncEditor();
        RefreshPreview();
        Invalidate();
        Notify();
    }

    // MARK: 头部

    /// 现在生效的头部框（显示用）：手动框的，或者自动的；没脸又没框 = null（整个人当头）
    public Rect? HeadBox => Editor is { } e ? e.HeadBox ?? e.AutoHeadBox : null;
    /// 手动调过框
    public bool HeadBoxIsCustom => Editor?.HeadBox != null;

    public void SetHeadBox(Rect r, bool final)
    {
        if (closed || Finishing || Editor is not { } e) return;
        var previous = e.HeadBox;
        e.HeadBox = Clamp(r);
        if (previous != e.HeadBox) Invalidate();
        pause?.Cancel();
        RefreshHead();
        if (final) RenderIfStale();
        else
        {
            pause = new();
            pauseTask = RefineAfterPause(pause.Token);
        }
        Notify();
    }

    async Task RefineAfterPause(CancellationToken token)
    {
        try { await Task.Delay(150, token); }
        catch (OperationCanceledException) { return; }
        if (!token.IsCancellationRequested && Step == CreateStep.Head) RenderIfStale();
    }

    /// 没找到脸时：要不要单独框出头（不框 = 整个人当头）
    public void UseHeadBox(bool on)
    {
        if (Editor is not { } e) return;
        if (on) SetHeadBox(e.HeadBox ?? e.SuggestedHeadBox, final: true); else ResetHeadBox();
    }

    /// 回到自动框（没脸 = 不框）
    public void ResetHeadBox()
    {
        if (closed || Finishing || Editor is not { } e || e.HeadBox == null) return;
        e.HeadBox = null;
        Invalidate();
        RefreshHead();
        RenderIfStale();
        Notify();
    }

    void RefreshHead()
    {
        HeadImage = PreviewImage;
        if (PreviewImage is not BitmapSource b || HeadBox is not { } r) return;
        int w = b.PixelWidth, h = b.PixelHeight;
        int x = Math.Clamp((int)(r.X * w), 0, w - 1), y = Math.Clamp((int)(r.Y * h), 0, h - 1);
        var crop = new CroppedBitmap(b, new Int32Rect(x, y,
            Math.Clamp((int)(r.Width * w), 1, w - x), Math.Clamp((int)(r.Height * h), 1, h - y)));
        crop.Freeze();
        HeadImage = crop;
    }

    public static Rect Clamp(Rect r)
    {
        double w = Math.Clamp(Math.Abs(r.Width), MinHeadSide, 1), h = Math.Clamp(Math.Abs(r.Height), MinHeadSide, 1);
        double x = Math.Min(r.X, r.X + r.Width), y = Math.Min(r.Y, r.Y + r.Height);
        return new Rect(Math.Clamp(x, 0, 1 - w), Math.Clamp(y, 0, 1 - h), w, h);
    }

    // MARK: 出图

    Task<PetAssets?> AssetsFor(ICutoutEditing e) => assetTask ??= Build(e, work.Token);

    async Task<PetAssets?> Build(ICutoutEditing e, CancellationToken token)
    {
        try { return await e.MakeAssetsAsync(token); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    IEnumerable<PetStyle> Wanted()
    {
        var first = Step == CreateStep.Head ? HeadStyle : Style;
        yield return first;
        if (Step == CreateStep.Outfit)
            foreach (var (id, _) in BodyCatalog.All) if (id != first) yield return id;
    }

    void RenderIfStale()
    {
        if (closed || Finishing || Editor is not { } e) return;
        if (Assets != null && (Portrait == null || Wanted().All(Portraits.ContainsKey))) return;
        if (Rendering && renderingStep == Step) return;
        renderingStep = Step;
        Rendering = true;
        renderTask = Render(AssetsFor(e), ++renderGeneration, work.Token);
    }

    async Task Render(Task<PetAssets?> task, int gen, CancellationToken token)
    {
        var a = await task;
        if (gen != renderGeneration) return;
        Assets = a;
        if (a != null && Portrait is { } draw)
        {
            var ps = new Dictionary<PetStyle, ImageSource?>(Portraits);
            // 每画完一张重新读取当前选择，用户刚选中的造型排到下一张。
            while (Wanted().Where(id => !ps.ContainsKey(id)).Select(id => (PetStyle?)id).FirstOrDefault() is { } id)
            {
                ImageSource? image;
                try { image = await Task.Run(() => draw(a, id), token); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { image = null; }
                if (gen != renderGeneration) return;
                ps[id] = image;
                Portraits = ps;
                Notify();
                if (gen != renderGeneration) return;
            }
        }
        Rendering = false;
        Notify();
    }

    async Task Finish()
    {
        if (closed || Editor is not { } e) return;
        Finishing = true;
        pause?.Cancel();
        Rendering = false;
        int gen = ++renderGeneration;
        var edits = e.Edits;
        var chosen = Style;
        Error = null;
        Notify();
        var a = await AssetsFor(e);
        if (closed) return;
        if (a == null || gen != renderGeneration || !edits.Equals(e.Edits))
        {
            assetTask = null;
            Failed(Text.One("create.error.renderFailed"));
            return;
        }
        Assets = a;
        if (EditTarget is { } t) OnSave(t.Id, edits, a);
        else if (Photo != null && PetsModel.CleanName(Name) is { } n) OnCreate(new NewPet(Photo, edits, a, chosen, n, Personality));
        else { Finishing = false; Notify(); }
    }

    /// App 保存失败：停在这一步，告诉用户
    public void Failed(string message)
    {
        Finishing = false;
        Error = message;
        Notify();
    }

    /// 点「取消」或者关窗口：做过东西就先问一句
    public void RequestCancel()
    {
        if (Finishing) return;
        if (HasWork) { ConfirmingCancel = true; Notify(); } else OnClose();
    }

    // MARK: 工具

    /// 图片按比例放进一块区域后实际占的位置
    public static Rect FitRect(Size image, Size box)
    {
        if (image.Width <= 0 || image.Height <= 0 || box.Width <= 0 || box.Height <= 0) return Rect.Empty;
        double s = Math.Min(box.Width / image.Width, box.Height / image.Height), w = image.Width * s, h = image.Height * s;
        return new Rect((box.Width - w) / 2, (box.Height - h) / 2, w, h);
    }

    /// 视图里的点 → 照片上的归一化坐标（可以超出 0…1：笔刷压在边上也要能擦到边）
    public static Point Normalize(Point p, Rect fit) =>
        fit.IsEmpty || fit.Width <= 0 || fit.Height <= 0 ? new Point() : new Point((p.X - fit.X) / fit.Width, (p.Y - fit.Y) / fit.Height);
}

/// 能直接给用户看的错误（比如「照片里没找到人物」）；别的错误统一说「没能处理这张照片」
public class MessageException(string message) : Exception(message);
