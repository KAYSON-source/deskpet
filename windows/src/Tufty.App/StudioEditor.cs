using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;
using Tufty.UI;

namespace Tufty.App;

/// 把 Studio 的修图编辑器（W4）交给创建向导用：坐标换成 WPF 的、图换成 WPF 的、出素材放到后台。
/// （TuftyProto 出图时也用这一个文件）
sealed class StudioEditor(CutoutEditor e, Func<PetAssets, PetAssets>? finish = null) : ICutoutEditing
{
    public CutoutEditor Inner => e;
    public Size ImageSize => new(e.Draft.W, e.Draft.H);
    public bool HasFace => e.HasFace;
    public Rect? AutoHeadBox => e.AutoHeadBox is { } r ? ToRect(r) : null;
    public Rect SuggestedHeadBox => ToRect(e.SuggestedHeadBox);
    public Rect? HeadBox
    {
        get => e.HeadBox is { } r ? ToRect(r) : null;
        set => e.HeadBox = value is { } r ? SKRect.Create((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height) : null;
    }
    public CutoutEdits Edits => e.Edits;
    public ImageSource? Preview(bool ghost) => ToBitmap(e.Preview(ghost));
    /// 头像预览。没脸又没框 = 整个人当头：给看全身那张贴纸（和出素材时一样）
    public ImageSource? HeadPreview() =>
        e.HeadPreview() is { } p ? ToBitmap(p)
        : ImageKit.Trim(e.Draft.MaskedWith(e.Mask)) is { } whole ? ToBitmap(ImageKit.Sticker(ImageKit.Scaled(whole, 520), 8)) : null;

    /// 出素材（抠图、描边、找脸的定位点）在后台做；用的是这一刻的修改，之后再画也不影响
    public Task<PetAssets?> MakeAssets() => MakeAssetsAsync(default);
    readonly SemaphoreSlim renderSlot = new(1);
    public async Task<PetAssets?> MakeAssetsAsync(CancellationToken token)
    {
        var draft = e.Draft;
        var edits = e.Edits;
        await renderSlot.WaitAsync(token);
        try
        {
            return await Task.Run(() =>
            {
                var a = PhotoCutter.Render(draft, edits);
                if (token.IsCancellationRequested)
                {
                    // 尚未交给绘制器或存档，没有其他使用者。无独立头图时两个字段共用一张图。
                    if (!ReferenceEquals(a.Head, a.Body)) a.Head.Dispose();
                    a.Body.Dispose();
                    token.ThrowIfCancellationRequested();
                }
                return finish != null ? finish(a) : a;
            }, token);
        }
        finally { renderSlot.Release(); }
    }

    // 每个编辑器只有一个预览循环。后台只读原图与笔刷快照。
    Pixels? small, sharp;
    public Task<ImageSource?> PreviewAsync(bool ghost, bool fast, CancellationToken token)
    {
        var draft = e.Draft;
        var mask = (byte[])e.Mask.Clone();
        return Task.Run<ImageSource?>(() =>
        {
            var src = fast ? (small ??= ImageKit.Scaled(draft.Source, 512))
                           : (sharp ??= ImageKit.Scaled(draft.Source, 1000));
            return ToBitmap(CutoutEditor.RenderPreview(src, mask, draft.W, draft.H, ghost, token));
        }, token);
    }

    public void BeginStroke(bool erase, double radius, Point p) => e.BeginStroke(erase, radius, p.X, p.Y);
    public void ContinueStroke(Point p) => e.ContinueStroke(p.X, p.Y);
    public void EndStroke() => e.EndStroke();
    public bool CanUndo => e.CanUndo;
    public bool CanRedo => e.CanRedo;
    public void Undo() => e.Undo();
    public void Redo() => e.Redo();
    public void ResetStrokes() => e.ResetStrokes();
    public double RemainingFraction => e.RemainingFraction;

    static Rect ToRect(SKRect r) => new(r.Left, r.Top, r.Width, r.Height);

    /// RGBA 预乘 → WPF 的 BGRA 预乘
    public static BitmapSource ToBitmap(Pixels p)
    {
        var d = new byte[p.Data.Length];
        for (int i = 0; i < d.Length; i += 4)
        {
            d[i] = p.Data[i + 2]; d[i + 1] = p.Data[i + 1]; d[i + 2] = p.Data[i]; d[i + 3] = p.Data[i + 3];
        }
        var b = BitmapSource.Create(p.W, p.H, 96, 96, PixelFormats.Pbgra32, null, d, p.W * 4);
        b.Freeze();
        return b;
    }
}
