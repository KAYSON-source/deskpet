using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 修图界面背后的编辑器（和 Mac 版 CutoutEditor 一样）：记住每一笔（可以撤销、重做、全部还原）和头部框，随时出预览。
/// 界面（W5）只管把鼠标位置换成归一化坐标传进来
public sealed class CutoutEditor
{
    public CutoutDraft Draft { get; }
    readonly List<CutoutStroke> strokes;
    /// 能撤销的操作：画一笔，或者「全部还原」（记住还原前的所有笔画）
    abstract record Op;
    sealed record StrokeOp(CutoutStroke S) : Op;
    sealed record ResetOp(List<CutoutStroke> Old) : Op;
    readonly List<Op> undoStack;
    readonly List<Op> redoStack = [];
    public byte[] Mask { get; private set; }
    MaskPainter? painter;
    CutoutStroke? active;
    SKRect? headBox;
    readonly double autoSum;
    Pixels? maskedCache, headCache;
    public double RemainingFraction { get; private set; } = 1;

    public CutoutEditor(CutoutDraft draft, CutoutEdits? edits = null)
    {
        edits ??= new CutoutEdits();
        Draft = draft;
        strokes = [.. edits.Strokes];
        undoStack = [.. strokes.Select(s => (Op)new StrokeOp(s))];
        headBox = edits.HeadBox is { } b ? SKRect.Create((float)b.X, (float)b.Y, (float)b.W, (float)b.H) : null;
        Mask = strokes.Count == 0 ? (byte[])draft.AutoMask.Clone() : MaskPainter.Replay(strokes, draft.AutoMask, draft.W, draft.H);
        autoSum = draft.AutoMask.Sum(v => (double)v);
        UpdateRemaining();
    }

    public bool HasFace => Draft.HasFace;
    /// 自动找到的头部框（归一化）；没有人脸时是 null
    public SKRect? AutoHeadBox => Draft.AutoHeadRect is { } r ? Draft.Normalized(r) : null;

    /// 当前头部框（归一化，左上原点）；null = 自动
    public SKRect? HeadBox { get => headBox; set { headBox = value; headCache = null; } }

    /// 当前修改（存档用，和 Mac 的 edits.json 一样）
    public CutoutEdits Edits => new()
    {
        Strokes = [.. strokes],
        HeadBox = headBox is { } b ? (b.Left, b.Top, b.Width, b.Height) : null,
    };

    /// 第一次打开头部框时放在哪：有脸 = 自动框，没脸 = 人的上面一截（接近正方形）
    public SKRect SuggestedHeadBox
    {
        get
        {
            if (AutoHeadBox is { } a) return a;
            if (ImageKit.AlphaBounds(CurrentMasked) is not { } b) return SKRect.Create(0.3f, 0.1f, 0.4f, 0.3f);
            float side = Math.Min(b.Width, b.Height * 0.45f);
            return Draft.Normalized(SKRect.Create(b.MidX - side / 2, b.Top, side, side));
        }
    }

    // MARK: 笔刷

    public void BeginStroke(bool erase, double radius, double x, double y)
    {
        EndStroke();
        painter = new MaskPainter(erase, radius, Draft.W, Draft.H, Mask);
        painter.Add(x, y, Mask);
        active = new CutoutStroke { Erase = erase, Radius = radius, Points = [(x, y)] };
        MaskChanged();
    }

    public void ContinueStroke(double x, double y)
    {
        if (painter == null || active == null || active.Points.Count == 0) return;
        var last = active.Points[^1];
        // 太近的点不记（鼠标抖一下就是好几个事件），存档也小一点
        double dx = (x - last.X) * Draft.W, dy = (y - last.Y) * Draft.H;
        if (Math.Sqrt(dx * dx + dy * dy) < 1.5) return;
        painter.Add(x, y, Mask);
        active.Points.Add((x, y));
        MaskChanged();
    }

    public void EndStroke()
    {
        if (active is not { } s) return;
        strokes.Add(s);
        undoStack.Add(new StrokeOp(s));
        redoStack.Clear();
        active = null;
        painter = null;
        UpdateRemaining();
    }

    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;

    public void Undo()
    {
        EndStroke();
        if (undoStack.Count == 0) return;
        var op = undoStack[^1]; undoStack.RemoveAt(undoStack.Count - 1);
        switch (op)
        {
            case StrokeOp: strokes.RemoveAt(strokes.Count - 1); break;
            case ResetOp r: strokes.Clear(); strokes.AddRange(r.Old); break;
        }
        redoStack.Add(op);
        Rebuild();
    }

    public void Redo()
    {
        if (redoStack.Count == 0) return;
        var op = redoStack[^1]; redoStack.RemoveAt(redoStack.Count - 1);
        switch (op)
        {
            case StrokeOp s: strokes.Add(s.S); break;
            case ResetOp: strokes.Clear(); break;
        }
        undoStack.Add(op);
        Rebuild();
    }

    /// 全部还原也能撤销
    public void ResetStrokes()
    {
        EndStroke();
        if (strokes.Count == 0) return;
        undoStack.Add(new ResetOp([.. strokes]));
        redoStack.Clear();
        strokes.Clear();
        Rebuild();
    }

    void Rebuild()
    {
        Mask = MaskPainter.Replay(strokes, Draft.AutoMask, Draft.W, Draft.H);
        MaskChanged();
        UpdateRemaining();
    }

    // 每个编辑器只对应一张原图和本进程的算法。每次改蒙版都换代，
    // 已在后台的旧快照即使晚完成，也只会写入它自己持有的旧缓存。
    PhotoCutter.BodyCache? bodyCache;
    void MaskChanged() { maskedCache = null; headCache = null; bodyCache = null; }

    public Func<PetAssets> SnapshotRenderer()
    {
        var draft = Draft;
        var edits = Edits;
        var cache = active == null ? bodyCache ??= new PhotoCutter.BodyCache() : null;
        return () => PhotoCutter.Render(draft, edits, cache);
    }

    void UpdateRemaining() => RemainingFraction = autoSum > 0 ? Mask.Sum(v => (double)v) / autoSum : 0;

    // MARK: 预览

    /// 按当前蒙版抠出来的人（全尺寸），修改之后第一次用时才算
    Pixels CurrentMasked => maskedCache ??= Draft.MaskedWith(strokes.Count == 0 && active == null ? null : Mask);

    Pixels? previewSource;
    /// 修图预览用的照片（长边最多 1000，和 Mac 一样）
    Pixels PreviewSource => previewSource ??= ImageKit.Scaled(Draft.Source, 1000);

    /// 修图预览（和 Mac 的 preview(ghost:) 一样）：抠出来的人；ghost = 被去掉的部分淡淡地（28%）显示出来，方便找回
    public Pixels Preview(bool ghost) => RenderPreview(PreviewSource, Mask, Draft.W, Draft.H, ghost);

    public static Pixels RenderPreview(Pixels src, byte[] mask, int mw, int mh, bool ghost, CancellationToken token = default)
    {
        int w = src.W, h = src.H;
        var o = new byte[src.Data.Length];
        const double faint = 0.28;
        for (int y = 0; y < h; y++)
        {
            token.ThrowIfCancellationRequested();
            int my = Math.Min(mh - 1, (int)((y + 0.5) * mh / h));
            for (int x = 0; x < w; x++)
            {
                int mx = Math.Min(mw - 1, (int)((x + 0.5) * mw / w));
                double m = mask[my * mw + mx] / 255.0;
                double k = ghost ? m + faint * (1 - m) : m;
                int i = (y * w + x) * 4;
                o[i] = (byte)(src.Data[i] * k + 0.5);
                o[i + 1] = (byte)(src.Data[i + 1] * k + 0.5);
                o[i + 2] = (byte)(src.Data[i + 2] * k + 0.5);
                o[i + 3] = (byte)(src.Data[i + 3] * k + 0.5);
            }
        }
        return new Pixels(w, h, o);
    }

    /// 头像预览（没框、也没脸 → null）
    public Pixels? HeadPreview()
    {
        if (headCache != null) return headCache;
        if (headBox == null && !HasFace) return null;
        return headCache = PhotoCutter.HeadSticker(Draft, CurrentMasked, headBox);
    }

    /// 没有独立头像时，向导和保存共用全身贴纸尺寸与描边。
    public Pixels? StickerPreview() => HeadPreview()
        ?? (ImageKit.Trim(CurrentMasked) is { } body ? PhotoCutter.BodySticker(body) : null);

    /// 按当前修改出素材
    public PetAssets MakeAssets() => PhotoCutter.Render(Draft, Edits);
}
