using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 照片 → 桌宠素材（和 Mac 版 Matting.analyze / render 对应）。照片只在本机处理，不联网。
/// 模型：MODNet 找人（Apache 2.0），MediaPipe 找脸和五官（Apache 2.0）。模型到第一次真的要用时才加载
public sealed class PhotoCutter(string modelsDir) : IDisposable
{
    /// 改了抠图算法就 +1（Windows 独立计数，不套用其他平台版本号）
    public const int Version = 4;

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
        var neighbors = new List<(SKRect Box, float Score)>();
        var face = faces.Find(src, neighbors);

        // 3. 合照里只要「最大那张脸」所在的那个人：先找出和脸连着的那一块，再按 Mac 的规则合成粗蒙版
        var coarse = Matting.CoarseMask(PersonAt(person, face), person);
        if (face != null && neighbors.Count == 1)
            PortraitSeam.Separate(src, coarse, face, neighbors[0].Box, neighbors[0].Score);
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
    public static PetAssets Render(CutoutDraft d, CutoutEdits edits) => Render(d, edits, null);

    internal sealed class BodyCache
    {
        public Pixels? Sticker;
    }

    internal static PetAssets Render(CutoutDraft d, CutoutEdits edits, BodyCache? cache)
    {
        var mask = edits.Strokes.Count == 0 ? null : MaskPainter.Replay(edits.Strokes, d.AutoMask, d.W, d.H);
        SKRect? box = edits.HeadBox is { } b ? SKRect.Create((float)b.X, (float)b.Y, (float)b.W, (float)b.H) : null;
        return RenderCore(d, box, mask, cache, edits.Strokes);
    }

    /// 第二步：按头部框生成素材。headBox：手动框的头（归一化）；null = 自动
    public static PetAssets Render(CutoutDraft d, SKRect? headBox = null, byte[]? mask = null) =>
        RenderCore(d, headBox, mask, null, mask == null ? [] : null);

    static PetAssets RenderCore(CutoutDraft d, SKRect? headBox, byte[]? mask, BodyCache? cache, IReadOnlyList<CutoutStroke>? strokes)
    {
        var masked = d.MaskedWith(mask);
        if (ImageKit.AlphaBounds(masked) is not { } bodyBox) throw MattingException.NoSubject;
        // 只复用托管像素。每次独立生成 SKImage，取消和保存不共享原生所有权。
        var body = cache?.Sticker;
        if (body == null)
        {
            var scaled = ImageKit.Scaled(ImageKit.Crop(masked, bodyBox), 640);
            // 裸蒙版缺少笔刷范围，保留原衣。
            var paper = strokes == null ? scaled : PaperBase(scaled, masked, bodyBox, d.Face?.Box, strokes);
            body = ImageKit.Sticker(paper, 10);
        }
        if (cache != null) cache.Sticker = body;
        // 头（给大头 Q 版用）
        var head = HeadSticker(d, masked, headBox) ?? body;
        var skin = PetDefaults.Skin;
        var shirt = PetDefaults.Shirt;
        if (d.Face is { } f)
        {
            var b = f.Box;
            float fw = b.Width, fh = b.Height;
            var skinC = ImageKit.AverageColor(masked, SKRect.Create(b.Left + 0.3f * fw, b.Top + 0.45f * fh, 0.4f * fw, 0.25f * fh));
            // 手和脖子的颜色：取整张脸的受光面。skinC 那一小块盖着鼻影和嘴唇，偏红偏暗，只留给下面排除皮肤用
            skin = ImageKit.SkinColor(masked, SKRect.Create(b.Left + 0.12f * fw, b.Top + 0.28f * fh, 0.76f * fw, 0.55f * fh)) ?? skinC ?? skin;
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

    // 在未描边的主体上只裁一次。Face.Box 已是原图像素，Skia 的 Y 轴向下。
    internal static Pixels PaperBase(Pixels image, Pixels px, SKRectI box, SKRect? face,
                                     IReadOnlyList<CutoutStroke> strokes)
    {
        if (face is not { } f || box.Bottom < px.H - 2 || box.Width < 32 ||
            f.Height < box.Height * .2) return image;
        double room = box.Bottom - f.Bottom;
        double limit = Math.Min(box.Width * .44, box.Height * .29);
        // V7 近景收浅，保留原始笔刷保护区，擦除和补回同样处理。
        double close = Math.Clamp((.65 - room / box.Width) / .29, 0, 1);
        double depth = Math.Min(limit, room * (.65 - .29 * close));
        if (depth < 8) return image;
        double protectedY = box.Bottom - Math.Min(limit, room * .65);
        foreach (var stroke in strokes)
        {
            double radius = stroke.Radius * Math.Max(px.W, px.H);
            if (stroke.Points.Any(p => p.Y * px.H + radius >= protectedY)) return image;
        }

        byte Alpha(int x, int y) => px.Data[(y * px.W + x) * 4 + 3];
        int longest = 0, run = 0;
        for (int x = box.Left; x < box.Right; x++)
        {
            run = Alpha(x, box.Bottom - 1) >= 100 ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        if (longest < box.Width * .45) return image;

        // 衣缘比发梢窄时，三行的中位偏移决定各自的弧线起点。
        float Inset(bool left)
        {
            int Offset(double fraction)
            {
                int y = (int)(box.Bottom - depth * fraction) - 1;
                for (int i = 0; i < box.Width; i++)
                    if (Alpha(left ? box.Left + i : box.Right - 1 - i, y) >= 160) return i;
                return 0;
            }
            Span<int> offsets = [Offset(.55), Offset(.72), Offset(.89)];
            offsets.Sort();
            double ratio = (double)offsets[1] / box.Width;
            return ratio is > .12 and < .36 ? (float)((ratio - .012) * image.W) : 0;
        }

        float w = image.W, h = image.H, d = (float)(depth * h / box.Height);
        float l = Inset(true), r = w - Inset(false), span = r - l;
        float bend = (float)(span * .018 * close), rise = (float)(d * (.18 + .06 * close));
        using var path = new SKPathBuilder();
        path.MoveTo(0, 0);
        path.LineTo(0, h - d);
        path.LineTo(l, h - d);
        path.CubicTo(l + bend, h - rise, l + span * .28f, h, (l + r) / 2, h);
        path.CubicTo(r - span * .28f, h, r - bend, h - rise, r, h - d);
        path.LineTo(w, h - d);
        path.LineTo(w, 0);
        path.Close();
        using var clip = path.Detach();
        using var source = image.ToImage();
        return ImageKit.Render(image.W, image.H, canvas =>
        {
            canvas.ClipPath(clip, antialias: true);
            canvas.DrawImage(source, 0, 0, SKSamplingOptions.Default);
        });
    }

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
            using var clip = HeadClipPath(f, r, box == null ? d.Masked : null);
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
    internal static SKPath HeadClipPath(CutoutDraft.FaceInfo f, SKRectI crop, Pixels? silhouette = null)
    {
        float w = crop.Width, h = crop.Height;
        float fh = f.Box.Height;
        SKPoint Local(SKPoint p) => new(p.X - crop.Left, p.Y - crop.Top);
        using var path = new SKPathBuilder();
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
            // 只参考原始分割。手选框沿用原曲线，笔刷不改变自动裁颈的形状。
            (int Index, SKPoint End, SKPoint Control) Side(int step)
            {
                int i = low;
                void Follow(float limit)
                {
                    while (i + step >= 0 && i + step < pts.Length && pts[i + step].Y >= limit) i += step;
                }
                Follow(level);
                float outer = step < 0 ? 0 : w;
                var fallback = (i, new SKPoint(outer, level - .10f * fh),
                    new SKPoint(pts[i].X * .6f + outer * .4f, level));
                if (silhouette is not { } px) return fallback;

                // 以脸颊高度的连续前景区分侧发和下方突然伸出的衣领。
                bool Solid(int x, int y) => x >= 0 && x < px.W && y >= 0 && y < px.H
                    && px.Data[(y * px.W + x) * 4 + 3] > 64;
                float chin = crop.Top + pts[low].Y;
                int row = (int)(chin - .38f * fh), col = (int)f.Box.MidX;
                if (!Solid(col, row)) return fallback;
                while (Solid(col, row)) col += step;
                float temple = (step < 0 ? pts[0] : pts[^1]).X;
                float breadth = Math.Max(0, (col - crop.Left - temple) * step);
                float edge = temple + step * breadth;
                if (breadth < .10f * fh) Follow(level - .17f * fh);
                if (breadth < .04f * fh && i != low)
                {
                    float stop = Math.Clamp(temple + step * .03f * fh, 0, w);
                    return (i, new(stop, level - .41f * fh),
                        new(pts[i].X * .55f + stop * .45f, Math.Min(level, pts[i].Y)));
                }
                if (breadth >= .10f * fh && !Solid((int)(crop.Left + edge - step * .14f * fh), (int)chin))
                {
                    if (breadth > .40f * fh && Math.Abs(outer - pts[i].X) > .4f * fh)
                        return (i, new(outer, level - .32f * fh), new(outer, level + .04f * fh));
                    return fallback;
                }
                float cap = Math.Clamp(edge + step * .025f * fh, 0, w);
                return (i, new(cap, level - .30f * fh), new(cap, Math.Min(level, pts[i].Y)));
            }

            var left = Side(-1);
            var right = Side(1);
            path.MoveTo(0, left.End.Y);
            path.LineTo(left.End);
            path.QuadTo(left.Control, pts[left.Index]);
            for (int i = left.Index + 1; i <= right.Index; i++) path.LineTo(pts[i]);
            path.QuadTo(right.Control, right.End);
            path.LineTo(w, right.End.Y);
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
