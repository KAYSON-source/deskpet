using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 照片 → 桌宠素材（和 Mac 版 Matting.analyze / render 对应）。照片只在本机处理，不联网。
/// 模型：MODNet 找人（Apache 2.0），MediaPipe 找脸和五官（Apache 2.0）。模型到第一次真的要用时才加载
public sealed class PhotoCutter(string modelsDir) : IDisposable
{
    /// 改了抠图算法就 +1（Windows 独立计数，不套用其他平台版本号）
    public const int Version = 2;

    ModNet? modnet;
    FaceMesh? faces;

    public void Dispose() { modnet?.Dispose(); faces?.Dispose(); }

    /// 自动抠图，不做任何手动修改（= Analyze + Render）
    public PetAssets Process(string path) => WithFaces(Render(Analyze(path)));

    /// 加上表情（眨眼、张嘴）：在头图和全身图上各找一次五官（和 Mac 一样只用贴纸本身，老桌宠没有原照片也行）
    public PetAssets WithFaces(PetAssets a)
    {
        a.Face ??= Faces(a.Head);
        a.BodyFace ??= Faces(a.Body);
        return a;
    }

    public FaceFrames? Faces(SKImage sticker)
    {
        faces ??= new FaceMesh(Path.Combine(modelsDir, "mediapipe-face"));
        var px = Pixels.From(sticker);
        if (FaceRig.For(px, faces) is not { } f) return null;
        return new FaceFrames([.. f.Images.Select((p, i) => i == 0 ? sticker : p.ToImage())], f.Anchors);
    }

    /// 第一步：读图、找人和脸。结果交给修图界面或直接 Render
    public CutoutDraft Analyze(string path)
    {
        // 1. 读图（自动转正方向），太大的先缩小
        Pixels src;
        try { src = Pixels.Load(path); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw MattingException.CannotLoad; }

        // 2. 找人（MODNet）和脸（MediaPipe）
        modnet ??= new ModNet(Path.Combine(modelsDir, "modnet", "model.onnx"));
        faces ??= new FaceMesh(Path.Combine(modelsDir, "mediapipe-face"));
        var person = modnet.Run(src);
        var face = faces.Find(src);

        // 3. 合照里只要「最大那张脸」所在的那个人：先找出和脸连着的那一块，再按 Mac 的规则合成粗蒙版
        var coarse = Matting.CoarseMask(PersonAt(person, face), person);
        var area = coarse.V.Count(v => v >= 0.5f);
        if (area < src.W * src.H * 0.005) throw MattingException.NoSubject;

        // 4. 精修边缘（头发）、去掉发丝缝里的背景色
        var masked = Matting.Refine(src, coarse);
        var info = face == null ? null : new CutoutDraft.FaceInfo(face.Box, Jaw(face));
        var draft = new CutoutDraft(src, masked, info);
        if (ImageKit.AlphaBounds(draft.Masked) == null) throw MattingException.NoSubject;
        return draft;
    }

    /// 人像分割里和脸连着的那一块（当「选中的那个人」）。没有脸、或者脸不在人身上：整张人像分割
    internal static Plane PersonAt(Plane person, FaceFound? face)
    {
        var hard = person.Map(v => v >= 0.5f ? 1 : 0);
        if (face == null) return hard;
        int cx = (int)Math.Clamp(face.Box.MidX, 0, person.W - 1), cy = (int)Math.Clamp(face.Box.MidY, 0, person.H - 1);
        if (hard[cx, cy] == 0) return hard;
        var seed = new Plane(person.W, person.H);
        seed.V[cy * person.W + cx] = 1;
        MatteRefine.KeepConnected(hard, seed);
        return hard;
    }

    /// 下巴那一圈：脸轮廓（36 个点）里从一边耳朵往下绕过下巴到另一边耳朵的那段，和 Mac 用的 Vision 下巴轮廓一样
    internal static SKPoint[] Jaw(FaceFound f)
    {
        var oval = FaceFound.Oval;
        int a = Array.IndexOf(oval, 454), b = Array.IndexOf(oval, 234);
        return [.. oval[a..(b + 1)].Select(i => f.Mesh[i])];
    }

    /// 第二步：按手动修改（擦掉 / 补回、头部框）生成素材。没有修改时和自动抠图结果完全一样
    public static PetAssets Render(CutoutDraft d, CutoutEdits edits)
    {
        var mask = edits.Strokes.Count == 0 ? null : MaskPainter.Replay(edits.Strokes, d.AutoMask, d.W, d.H);
        SKRect? box = edits.HeadBox is { } b ? SKRect.Create((float)b.X, (float)b.Y, (float)b.W, (float)b.H) : null;
        return Render(d, box, mask);
    }

    /// 第二步：按头部框生成素材。headBox：手动框的头（归一化）；null = 自动
    public static PetAssets Render(CutoutDraft d, SKRect? headBox = null, byte[]? mask = null)
    {
        var masked = d.MaskedWith(mask);
        if (ImageKit.AlphaBounds(masked) is not { } bodyBox) throw MattingException.NoSubject;
        var bodyCrop = ImageKit.Crop(masked, bodyBox);

        // 全身（给纸片人用）
        var body = BodySticker(bodyCrop);
        // 头（给大头 Q 版用）
        var head = HeadSticker(d, masked, headBox) ?? body;
        var skin = PetDefaults.Skin;
        var shirt = PetDefaults.Shirt;
        if (d.Face is { } f)
        {
            var b = f.Box;
            float fw = b.Width, fh = b.Height;
            var skinC = ImageKit.AverageColor(masked, SKRect.Create(b.Left + 0.3f * fw, b.Top + 0.45f * fh, 0.4f * fw, 0.25f * fh));
            skin = skinC ?? skin;
            // 衣服颜色：取肩膀一带，跳过和肤色接近的像素（脖子、手臂）
            shirt = ImageKit.AverageColor(masked, SKRect.Create(b.Left - 0.8f * fw, b.Bottom + 0.6f * fh, 2.6f * fw, 1.2f * fh), skinC, 0.16) ?? shirt;
        }
        else
        {
            shirt = ImageKit.AverageColor(masked, SKRect.Create(bodyBox.Left, bodyBox.MidY, bodyBox.Width, bodyBox.Height / 2f)) ?? shirt;
        }
        var bodyImg = body.ToImage();
        // 没有单独的头（没脸也没框）：头就是全身那一张（和 Mac 一样是同一张图）
        return new PetAssets(ReferenceEquals(head, body) ? bodyImg : head.ToImage(), bodyImg, shirt, skin, d.HasFace);
    }

    internal static Pixels BodySticker(Pixels whole) => ImageKit.Sticker(ImageKit.Scaled(whole, 640), 10);

    /// 头部贴纸。有人脸：只要脸 + 头发，下巴以下（脖子、衣服）全部切掉；
    /// 没人脸：手动框了就按框裁，没框就返回 null（= 整个人当头）
    internal static Pixels? HeadSticker(CutoutDraft d, Pixels masked, SKRect? box)
    {
        SKRectI? rect = box is { } b ? d.PixelRect(b) : d.AutoHeadRect;
        if (rect is not { } r || r.Width < 2 || r.Height < 2) return null;
        var hc = ImageKit.Crop(masked, r);
        Pixels cut = hc;
        if (d.Face is { } f)
        {
            using var clip = HeadClipPath(f, r);
            cut = ImageKit.Render(hc.W, hc.H, c =>
            {
                c.ClipPath(clip, antialias: true);
                using var img = hc.ToImage();
                c.DrawImage(img, 0, 0, SKSamplingOptions.Default);
            });
        }
        return ImageKit.Trim(cut) is { } ht ? ImageKit.Sticker(ImageKit.Scaled(ht, 440), 9, neck: d.HasFace) : null;
    }

    /// 头部保留区域（裁剪框里的局部坐标，y 向下）：
    /// 下巴轮廓线以上全部保留（脸、耳朵、头发），轮廓线以下切掉。
    /// 从下颌中央平滑延伸到两侧，保留耳下短发
    internal static SKPath HeadClipPath(CutoutDraft.FaceInfo f, SKRectI crop)
    {
        float w = crop.Width, h = crop.Height;
        float fh = f.Box.Height;
        SKPoint Local(SKPoint p) => new(p.X - crop.Left, p.Y - crop.Top);
        var path = new SKPathBuilder();
        if (f.Contour is { Length: >= 5 } contour)
        {
            var pts = contour.Select(Local).ToArray();
            if (pts[0].X > pts[^1].X) Array.Reverse(pts);
            // 以脸中心为基准把轮廓往外放一点点，避免把下巴边缘切掉
            var c = Local(new SKPoint(f.Box.MidX, f.Box.MidY));
            pts = [.. pts.Select(p => new SKPoint(c.X + (p.X - c.X) * 1.05f, c.Y + (p.Y - c.Y) * 1.05f))];
            // Skia 的 Y 向下。仅沿最低点附近的连续下颌线裁颈，避开耳下发梢。
            int low = 0;
            for (int i = 1; i < pts.Length; i++) if (pts[i].Y > pts[low].Y) low = i;
            float level = pts[low].Y - .08f * fh;
            int left = low, right = low;
            while (left > 0 && pts[left - 1].Y >= level) left--;
            while (right + 1 < pts.Length && pts[right + 1].Y >= level) right++;
            float edge = level - .10f * fh;
            path.MoveTo(0, edge);
            path.QuadTo(pts[left].X * .6f, level, pts[left].X, pts[left].Y);
            for (int i = left + 1; i <= right; i++) path.LineTo(pts[i]);
            path.QuadTo(pts[right].X * .6f + w * .4f, level, w, edge);
        }
        else
        {
            // 没拿到轮廓：退回到「下巴处画一条弧线」
            var chin = Local(new SKPoint(f.Box.MidX, f.Box.Bottom + 0.03f * fh));
            path.MoveTo(0, chin.Y - 0.45f * fh);
            path.QuadTo(new SKPoint(chin.X, chin.Y + 0.45f * fh), new SKPoint(w, chin.Y - 0.45f * fh));
        }
        path.LineTo(w, 0);
        path.LineTo(0, 0);
        path.Close();
        return path.Detach();
    }
}
