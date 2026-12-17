using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Studio;

namespace Tufty.App;

/// 全身照（详情页大图、6 格造型）：某一只穿某种造型、戴着现在的装扮站着的样子。和 Mac AppDelegate.portrait 一样：
/// 渲染一次就记住；素材、装扮、表情图换了就是新的一张
sealed partial class TuftyApp
{
    readonly Dictionary<string, ImageSource?> portraits = [];
    /// 最近看的那只收起来的素材（6 格造型不用读 6 遍；只留一只，免得几十只的大图都占着内存）
    (Guid Id, PetAssets? Assets)? lastStored;
    /// 每只的素材换了几次（后台算眼睛时素材换了，算出来的就不要）
    readonly Dictionary<Guid, int> imageGen = [];
    /// 收起来的那只戴眼镜要知道眼睛在哪：后台现算一次（Mac faceCache）
    readonly Dictionary<Guid, (FaceFrames? Face, FaceFrames? Body)> storedFaces = [];
    readonly HashSet<Guid> storedFacesMaking = [];

    public ImageSource? PortraitOf(Guid id, PetStyle style)
    {
        style = BodyCatalog.Known(style);
        SKImage? head = null, body = null;
        FaceFrames? face = null, bodyFace = null;
        Rgb shirt = PetDefaults.Shirt, skin = PetDefaults.Skin;
        var outfit = new Outfit();
        string source;
        if (id == DefaultPetID)
            source = "default";
        else
        {
            if (Store.Profile(id) is not { } p) return null;
            outfit = p.Wearing;
            if (Stage.Actor(id) is { Head: { } h } a)
            {
                // 桌面上那只：用它正在用的图（表情图算好了就有眼睛位置）
                (head, body, face, bodyFace, shirt, skin) = (h, a.BodyImage, a.Face, a.BodyFace, a.Shirt, a.Skin);
            }
            else
            {
                if (lastStored is not { } last || last.Id != id) lastStored = last = (id, Store.LoadAssets(p));
                if (last.Assets is not { } assets) return null;
                (head, body, shirt, skin) = (assets.Head, assets.Body, assets.Shirt, assets.Skin);
                (face, bodyFace) = (assets.Face, assets.BodyFace);
                // 戴着眼镜才需要眼睛位置；没算过就后台算，算好再刷新
                if (assets.HasFace && outfit.Glasses != null && face == null && bodyFace == null)
                {
                    if (storedFaces.TryGetValue(id, out var f)) (face, bodyFace) = f;
                    else
                    {
                        // 先不画（没有下巴位置，纸片人的领结会挂到照片最底下）：界面先用头像，找到眼睛再换上
                        MakeStoredFaces(id, assets);
                        return null;
                    }
                }
            }
            source = $"{RuntimeHelpers.GetHashCode(head)}-{RuntimeHelpers.GetHashCode(body)}-{face != null}-{bodyFace != null}";
        }
        string key = $"{id}|{style.RawValue}|{outfit.Hat}|{outfit.Glasses}|{outfit.Neck}|{source}";
        if (portraits.TryGetValue(key, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            using var look = PetLooks.Make(style, head, shirt, skin, body, face, bodyFace, dango: id == DefaultPetID);
            look.Outfit = outfit;
            using var still = Portrait.Render(look, 3);
            if (still != null) img = ToBitmap(still);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"Tufty: 全身照没画出来（{id}，{style.RawValue}）：{e.Message}");
        }
        // 同一只换了素材 / 装扮，旧的几张就用不上了
        foreach (var old in portraits.Keys.Where(k => k.StartsWith($"{id}|") && !k.EndsWith($"|{source}")).ToList()) portraits.Remove(old);
        portraits[key] = img;
        return img;
    }

    /// 素材换了 / 删掉了：缓存的头像、全身照、眼睛位置都作废（Mac forgetImages）
    void ForgetImages(Guid id)
    {
        heads.Remove(id);
        imageGen[id] = imageGen.GetValueOrDefault(id) + 1;
        if (lastStored?.Id == id) lastStored = null;
        storedFaces.Remove(id);
        foreach (var k in portraits.Keys.Where(k => k.StartsWith($"{id}|")).ToList()) portraits.Remove(k);
    }

    /// 后台给收起来的那只找眼睛（和桌面上的共用一个抠图器，一次只做一只）
    async void MakeStoredFaces(Guid id, PetAssets assets)
    {
        if (!storedFacesMaking.Add(id)) return;
        int gen = imageGen.GetValueOrDefault(id);
        FacesPending++;
        try
        {
            await faceGate.WaitAsync();
            (FaceFrames? Face, FaceFrames? Body) made;
            try
            {
                made = await Task.Run(() =>
                {
                    faceCutter ??= new PhotoCutter(ModelsDir);
                    return (faceCutter.Faces(assets.Head), faceCutter.Faces(assets.Body));
                });
            }
            finally { faceGate.Release(); }
            // 这期间素材换了（重新修图、删掉）就不要了
            if (imageGen.GetValueOrDefault(id) != gen) return;
            storedFaces[id] = made;
            PetsModel.Redraw();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (imageGen.GetValueOrDefault(id) == gen) { storedFaces[id] = (null, null); PetsModel.Redraw(); }     // 找不到就不再试（不戴眼镜，别的照常）
            Console.Error.WriteLine($"Tufty: 收起来的那只没找到眼睛（{id}）：{e.Message}");
        }
        finally { storedFacesMaking.Remove(id); FacesPending--; }
    }

    /// 新建向导「造型」一步：刚抠好的这张照片穿某种造型的全身照（Mac CreateModel portrait）。在后台线程调用：
    /// 每次新建一个画法，画完就释放；图 Freeze 了才交回界面
    internal static ImageSource? WizardPortrait(PetAssets a, PetStyle style)
    {
        using var look = PetLooks.Make(BodyCatalog.Known(style), a.Head, a.Shirt, a.Skin, a.Body, a.Face, a.BodyFace);
        using var still = Portrait.Render(look, 3);
        return still == null ? null : ToBitmap(still);
    }

    static BitmapSource ToBitmap(SKImage img)
    {
        using var bmp = new SKBitmap(new SKImageInfo(img.Width, img.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        img.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0);
        // 按 3 倍像素画的：告诉界面这是 288 dpi，摆出来就是桌面上的实际大小
        var src = BitmapSource.Create(bmp.Width, bmp.Height, 96 * 3, 96 * 3, PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        src.Freeze();
        return src;
    }

    /// 戴不戴得上眼镜（Mac canWearGlasses）：桌面上的看算没算出眼睛位置；收起来的看照片上有没有找到脸
    bool CanWearGlasses(Guid id)
    {
        if (Stage.Actor(id) is { } a && (a.Face != null || a.BodyFace != null))
            return a.Face?.Anchors != null || a.BodyFace?.Anchors != null;
        return Store.Profile(id)?.HasFace ?? false;
    }
}
