using System.Windows;
using Tufty.App;
using Tufty.Core;
using Tufty.Studio;
using Tufty.UI;

namespace Tufty.Proto;

/// 创建向导出图：用一张真照片抠一次，再摆出每一步、每种情况（不开窗口）
static class CreateSheet
{
    public const double Width = 920, Height = 680;
    public static readonly string[] Cases = ["empty", "analyzing", "error", "touchUp", "touchUpPlain", "head", "headCustom", "noFace", "noFaceBox", "outfit", "outfitNoFace", "identity", "edit", "confirm"];

    /// MakeAssets 不真的出图：出图时页面不等它，免得后台线程回来改界面
    sealed class Still(StudioEditor e) : ICutoutEditing
    {
        public Size ImageSize => e.ImageSize;
        public bool HasFace => e.HasFace;
        public Rect? AutoHeadBox => e.AutoHeadBox;
        public Rect SuggestedHeadBox => e.SuggestedHeadBox;
        public Rect? HeadBox { get => e.HeadBox; set => e.HeadBox = value; }
        public CutoutEdits Edits => e.Edits;
        public System.Windows.Media.ImageSource? Preview(bool ghost) => e.Preview(ghost);
        public System.Windows.Media.ImageSource? HeadPreview() => e.HeadPreview();
        public Task<PetAssets?> MakeAssets() => Task.FromResult<PetAssets?>(null);
        public void BeginStroke(bool erase, double radius, Point p) => e.BeginStroke(erase, radius, p);
        public void ContinueStroke(Point p) => e.ContinueStroke(p);
        public void EndStroke() => e.EndStroke();
        public bool CanUndo => e.CanUndo;
        public bool CanRedo => e.CanRedo;
        public void Undo() => e.Undo();
        public void Redo() => e.Redo();
        public void ResetStrokes() => e.ResetStrokes();
        public double RemainingFraction => e.RemainingFraction;
    }

    public static List<string> Render(string outDir, string photo, string models, string[]? cases, string[]? languages, string[]? themes)
    {
        Console.WriteLine("抠图中…");
        var draft = new PhotoCutter(models).Analyze(photo);
        var noFace = new CutoutDraft(draft.Source, draft.Masked, null);
        // 「造型」一步的六张全身照：和 App 一样用抠好的素材画（这里同步画好再出图）
        Dictionary<PetStyle, System.Windows.Media.ImageSource?> Portraits(CutoutDraft d)
        {
            var a = PhotoCutter.Render(d, new CutoutEdits());
            return BodyCatalog.All.ToDictionary(t => t.Id, t =>
            {
                using var look = Tufty.Stage.PetLooks.Make(t.Id, a.Head, a.Shirt, a.Skin, a.Body, a.Face, a.BodyFace);
                using var still = Tufty.Stage.Portrait.Render(look, 3);
                if (still == null) return (System.Windows.Media.ImageSource?)null;
                using var bmp = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(still.Width, still.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul));
                still.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0);
                var src = System.Windows.Media.Imaging.BitmapSource.Create(bmp.Width, bmp.Height, 288, 288, System.Windows.Media.PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
                src.Freeze();
                return src;
            });
        }
        var want = cases ?? Cases;
        var withFace = want.Any(c => c is "outfit" or "identity") ? Portraits(draft) : null;
        var withoutFace = want.Contains("outfitNoFace") ? Portraits(noFace) : null;
        var files = new List<string>();
        foreach (var c in want)
            files.AddRange(Gallery.RenderAll(outDir, $"create-{c}", _ => Build(c, photo, draft, noFace, c == "outfitNoFace" ? withoutFace : withFace), Width, languages, themes));
        return files;
    }

    static FrameworkElement Build(string which, string photo, CutoutDraft draft, CutoutDraft noFace, Dictionary<PetStyle, System.Windows.Media.ImageSource?>? portraits)
    {
        var d = which.StartsWith("noFace") || which == "outfitNoFace" ? noFace : draft;
        ICutoutEditing Fresh() => new Still(new StudioEditor(new CutoutEditor(d)));
        CreateModel m;
        switch (which)
        {
            case "empty":
                m = new CreateModel(_ => Task.FromResult(Fresh()));
                break;
            case "analyzing":
                m = new CreateModel(_ => new TaskCompletionSource<ICutoutEditing>().Task);
                m.Load(photo);
                break;
            case "error":
                m = new CreateModel(_ => Task.FromException<ICutoutEditing>(new MessageException(Text.One("matting.error.noSubject"))));
                m.Load(photo);
                break;
            case "edit":
                m = new CreateModel(_ => Task.FromResult(Fresh()), edit: (Guid.NewGuid(), "小诗"));
                m.Load(photo);
                break;
            default:
                m = new CreateModel(_ => Task.FromResult(Fresh()), withOutfit: which is "outfit" or "outfitNoFace" or "identity");
                m.Load(photo);
                break;
        }
        if (which is "touchUp" or "touchUpPlain" or "confirm" or "edit")
        {
            // 擦掉右下角一块，补回左上一点，看得出淡淡的影子
            m.Erase = true; m.Brush = 0.05;
            m.StrokeBegan(new Point(0.62, 0.72)); m.StrokeMoved(new Point(0.75, 0.8)); m.StrokeMoved(new Point(0.85, 0.9)); m.StrokeEnded();
            if (which == "touchUpPlain") m.Ghost = false;
        }
        if (which is "head" or "headCustom" or "noFace" or "noFaceBox" or "identity" or "outfit" or "outfitNoFace") m.Next();
        if (portraits != null) m.UsePortraits(portraits);
        if (which is "outfit" or "outfitNoFace") { m.Next(); m.Style = PetStyle.Cat; }
        if (which == "headCustom" && m.HeadBox is { } b) m.SetHeadBox(new Rect(b.X - 0.03, b.Y - 0.02, b.Width * 1.25, b.Height * 1.2), final: true);
        if (which == "noFaceBox") m.UseHeadBox(true);
        if (which == "identity") { m.Next(); m.Style = PetStyle.Cat; m.Next(); m.Name = "小诗"; m.Personality = PetPersonality.Lively; }
        if (which == "confirm") m.RequestCancel();
        var page = new CreatePage(m);
        var v = page.View;
        v.Height = Height;
        return v;
    }
}
