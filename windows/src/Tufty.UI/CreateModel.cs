using System.Windows;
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
    bool assetsStale = true;
    int renderGeneration;
    Task? renderTask;

    // 造型、名字、性格
    PetStyle style = PetStyle.Hoodie;
    public PetStyle Style { get => style; set { if (style != value) { style = value; Notify(); } } }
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

    void Notify() => Changed?.Invoke();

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
        if (IsFirst || Finishing) return;
        Go(Steps[Index - 1]);
    }

    /// 点步骤条直接跳：只能跳回走过的，或者下一步（要满足条件）
    public void Jump(CreateStep s)
    {
        int i = Steps.ToList().IndexOf(s);
        if (i < 0 || Finishing) return;
        if (i < Index) Go(s); else if (i == Index + 1) Next();
    }

    void Go(CreateStep s)
    {
        Step = s;
        if (s == CreateStep.Head) RefreshHead();
        if (s >= CreateStep.Head) RenderIfStale();
        Notify();
    }

    // MARK: 照片

    Task? loadTask, finishTask;
    /// 自测、测试用：等正在做的事做完
    public Task Pending => Task.WhenAll(new[] { loadTask, renderTask, finishTask }.OfType<Task>());

    /// 选好（或拖进来）一张照片：开始抠图，抠好自动进入「修图」
    public void Load(string path)
    {
        if (Analyzing || Finishing) return;
        loadTask = LoadAsync(path);
    }

    async Task LoadAsync(string path)
    {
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
            if (Photo != path) return;                    // 等的时候又换了一张
            Adopt(e);
            if (Step == CreateStep.Photo) Step = CreateStep.TouchUp;
        }
        catch (Exception ex)
        {
            if (Photo != path) return;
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
        assetsStale = true;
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

    void RefreshPreview() => PreviewImage = Editor?.Preview(ghost);

    // MARK: 修图

    /// 鼠标按下（照片上的归一化坐标，原点左上）
    public void StrokeBegan(Point p)
    {
        if (Editor is not { } e) return;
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

    public void Undo() { Editor?.Undo(); EditsChanged(); }
    public void Redo() { Editor?.Redo(); EditsChanged(); }
    public void ResetStrokes() { Editor?.ResetStrokes(); EditsChanged(); }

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
        assetsStale = true;
        HeadImage = null;
        Notify();
    }

    // MARK: 头部

    /// 现在生效的头部框（显示用）：手动框的，或者自动的；没脸又没框 = null（整个人当头）
    public Rect? HeadBox => Editor is { } e ? e.HeadBox ?? e.AutoHeadBox : null;
    /// 手动调过框
    public bool HeadBoxIsCustom => Editor?.HeadBox != null;

    DateTime lastHeadPreview = DateTime.MinValue;

    /// 拖框。final = 松手了：马上出新的全身照
    public void SetHeadBox(Rect r, bool final)
    {
        if (Editor is not { } e) return;
        e.HeadBox = Clamp(r);
        assetsStale = true;
        // 拖动中最多每 50 毫秒重新裁一次头，松手时一定裁
        if (final || (DateTime.UtcNow - lastHeadPreview).TotalSeconds > 0.05) RefreshHead();
        if (final) RenderIfStale();
        Notify();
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
        if (Editor is not { } e || e.HeadBox == null) return;
        e.HeadBox = null;
        assetsStale = true;
        RefreshHead();
        RenderIfStale();
        Notify();
    }

    void RefreshHead()
    {
        lastHeadPreview = DateTime.UtcNow;
        HeadImage = Editor?.HeadPreview();
    }

    /// 框限制在照片里，不能太小
    public static Rect Clamp(Rect r)
    {
        double w = Math.Clamp(Math.Abs(r.Width), MinHeadSide, 1), h = Math.Clamp(Math.Abs(r.Height), MinHeadSide, 1);
        double x = Math.Min(r.X, r.X + r.Width), y = Math.Min(r.Y, r.Y + r.Height);
        return new Rect(Math.Clamp(x, 0, 1 - w), Math.Clamp(y, 0, 1 - h), w, h);
    }

    // MARK: 出图

    void RenderIfStale()
    {
        if (!assetsStale || Editor is not { } e) return;
        assetsStale = false;
        int gen = ++renderGeneration;
        Rendering = true;
        renderTask = Render(e, gen);
    }

    async Task Render(ICutoutEditing e, int gen)
    {
        var a = await e.MakeAssets();
        if (gen != renderGeneration) return;              // 等的时候又改了，用后面那次的
        Dictionary<PetStyle, ImageSource?> ps = [];
        if (a != null && Portrait is { } draw)
        {
            // 六张全身照在后台画（每张几十毫秒，放在界面线程上会卡一下）
            try { ps = await Task.Run(() => BodyCatalog.All.ToDictionary(t => t.Id, t => draw(a, t.Id))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Console.Error.WriteLine($"Tufty: 新建向导的全身照没画出来：{ex.Message}"); }
            if (gen != renderGeneration) return;
        }
        Rendering = false;
        Assets = a;
        Portraits = ps;
        Notify();
    }

    /// 等最新的素材出来（完成时用）
    async Task<PetAssets?> FreshAssets()
    {
        if (!assetsStale && !Rendering && Assets != null) return Assets;
        assetsStale = true;
        RenderIfStale();
        while (Rendering && renderTask is { } t) await t;
        return Assets;
    }

    // MARK: 完成 / 取消

    async Task Finish()
    {
        if (Editor is not { } e) return;
        Finishing = true;
        Notify();
        if (await FreshAssets() is not { } a)
        {
            Finishing = false;
            Error = Text.One("create.error.renderFailed");
            Notify();
            return;
        }
        if (EditTarget is { } t) OnSave(t.Id, e.Edits, a);
        else if (Photo != null && PetsModel.CleanName(Name) is { } n) OnCreate(new NewPet(Photo, e.Edits, a, Style, n, Personality));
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
