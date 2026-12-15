using System.Diagnostics;
using SkiaSharp;

namespace Tufty.Studio;

/// 抠图对比（和 Mac 版 `--matting-lab` 一样的看法）：同一张照片用几种做法抠，每种一行 5 格——
/// 透明度本身、贴在深色 / 洋红 / 青色底上、淡的透明度放大 6 倍（看有没有鬼影）。所有做法叠成一张大图，一眼比
public static class MattingLab
{
    public sealed record Variant(string Name, Plane Alpha, Pixels Cut);

    /// models：放模型的文件夹（里面 modnet\model.onnx、birefnet-lite\model.onnx）
    public static List<string> Compare(string photo, string outDir, string models, TextWriter log)
    {
        Directory.CreateDirectory(outDir);
        var src = Pixels.Load(photo);
        var (R, G, B, _) = MatteRefine.Planes(src.W, src.H, src.Data);
        log.WriteLine($"{Path.GetFileName(photo)}：{src.W}×{src.H}");

        using var modnet = new ModNet(Path.Combine(models, "modnet", "model.onnx"));
        using var biref = new BiRefNet(Path.Combine(models, "birefnet-lite", "model.onnx"));
        var person = Timed(modnet, src, log);
        var subject = Timed(biref, src, log);

        var variants = new List<Variant>();
        void Add(string name, Plane a, bool decontaminate)
        {
            var (fr, fg, fb) = decontaminate ? MatteRefine.EstimateForeground(R, G, B, a) : (R, G, B);
            variants.Add(new Variant(name, a, new Pixels(src.W, src.H, MatteRefine.Compose(fr, fg, fb, a))));
        }
        Pixels RefineTimed(string what, Plane coarse)
        {
            var sw = Stopwatch.StartNew();
            var r = Matting.Refine(src, coarse);
            log.WriteLine($"  发丝精修（{what}）：{sw.Elapsed.TotalMilliseconds:0} ms");
            return r;
        }
        void AddRefined(string name, Plane coarse)
        {
            var r = RefineTimed(name, coarse);
            var (_, _, _, a) = MatteRefine.Planes(r.W, r.H, r.Data);
            variants.Add(new Variant(name, a, r));
        }
        Add("A MODNet 直接用", person, false);
        Add("B BiRefNet 直接用", subject, false);
        AddRefined("C MODNet + 发丝精修", person);
        AddRefined("D BiRefNet + 发丝精修", subject);
        // 和 Mac 一样的合法：BiRefNet 当「前景主体」（认猫和玩偶），MODNet 当「人像分割」（头发细）
        AddRefined("E 两个合起来 + 发丝精修（像 Mac）", Matting.CoarseMask(subject, person));

        // 头部一带：透明度的外框，从顶上往下取宽度的 1.1 倍（大概是头和肩）
        var crop = HeadCrop(variants[^1].Alpha);
        var files = new List<string>();
        foreach (var (n, m) in new[] { ("mask-modnet", person), ("mask-birefnet", subject) })
        {
            var one = new Plane(src.W, src.H, 1);
            var f = Path.Combine(outDir, $"{n}.png");
            new Pixels(src.W, src.H, MatteRefine.Compose(m, m, m, one)).SavePng(f);
        }
        var faceDir = Path.Combine(models, "mediapipe-face");
        FaceFound? face = null;
        if (File.Exists(Path.Combine(faceDir, "face_landmarks_detector.onnx")))
        {
            using var fm = new FaceMesh(faceDir);
            fm.Find(src);
            var sw = Stopwatch.StartNew();
            face = fm.Find(src);
            log.WriteLine($"  找脸 + 五官：{sw.Elapsed.TotalMilliseconds:0} ms，{(face == null ? "没找到脸" : $"脸框 {face.Box.Width:0}×{face.Box.Height:0}，把握 {face.Score:0.00}")}");
            if (face != null)
            {
                var an = face.Anchors();
                log.WriteLine($"  五官位置：左眼 ({an.LeftEye.X:0},{an.LeftEye.Y:0})、右眼 ({an.RightEye.X:0},{an.RightEye.Y:0})、下巴 ({an.Chin.X:0},{an.Chin.Y:0})、脸宽 {an.FaceWidth:0}、眼距 {an.EyeDistance:0}、歪头 {an.Roll * 180 / Math.PI:0.0}°");
                var fc = Path.Combine(outDir, "face-check.png");
                FaceMesh.SaveCheck(src, face, fc);
                files.Add(fc);
            }
        }
        var sheet = Path.Combine(outDir, "compare.png");
        Sheet(variants, crop, sheet);
        files.Add(sheet);
        if (face != null)
        {
            // 放大看头顶的头发：脸框往两边各放 0.35 倍、往上放 0.7 倍
            var b = face.Box;
            var hair = new SKRectI((int)Math.Max(0, b.Left - 0.35f * b.Width), (int)Math.Max(0, b.Top - 0.7f * b.Height),
                                   (int)Math.Min(src.W, b.Right + 0.35f * b.Width), (int)Math.Min(src.H, b.Top + 0.35f * b.Height));
            var hs = Path.Combine(outDir, "compare-hair.png");
            Sheet(variants, hair, hs, 460);
            files.Add(hs);
        }
        return files;
    }

    /// 稀疏头发的几种处理并排比（头顶放大）：模型拿不准的地方要不要也按颜色重算、范围多大
    public static string Crown(string photo, string outDir, string models, TextWriter log, IReadOnlyList<(string Name, Matting.HairOptions Options)> options)
    {
        Directory.CreateDirectory(outDir);
        var src = Pixels.Load(photo);
        using var modnet = new ModNet(Path.Combine(models, "modnet", "model.onnx"));
        using var fm = new FaceMesh(Path.Combine(models, "mediapipe-face"));
        var person = modnet.Run(src);
        var face = fm.Find(src) ?? throw new InvalidOperationException("没找到脸");
        var coarse = Matting.CoarseMask(PhotoCutter.PersonAt(person, face), person);
        var variants = new List<Variant>();
        foreach (var (name, o) in options)
        {
            var sw = Stopwatch.StartNew();
            var r = Matting.Refine(src, coarse, o);
            log.WriteLine($"  {name}：{sw.Elapsed.TotalMilliseconds:0} ms");
            var (_, _, _, a) = MatteRefine.Planes(r.W, r.H, r.Data);
            variants.Add(new Variant(name, a, r));
        }
        var b = face.Box;
        var hair = new SKRectI((int)Math.Max(0, b.Left - 0.35f * b.Width), (int)Math.Max(0, b.Top - 0.7f * b.Height),
                               (int)Math.Min(src.W, b.Right + 0.35f * b.Width), (int)Math.Min(src.H, b.Top + 0.35f * b.Height));
        var f = Path.Combine(outDir, "crown.png");
        Sheet(variants, hair, f, 380);
        // 只看浅色底、放大：头顶那一条
        var top = new SKRectI(hair.Left + hair.Width / 8, hair.Top, hair.Right - hair.Width / 8, hair.Top + hair.Height * 5 / 12);
        CreamZoom(variants, top, Path.Combine(outDir, "crown-zoom.png"));
        // 整个轮廓（肩膀、耳朵、下巴有没有变差）
        Sheet(variants, HeadCrop(variants[0].Alpha), Path.Combine(outDir, "crown-whole.png"), 420);
        return f;
    }

    static void CreamZoom(List<Variant> vs, SKRectI crop, string path, int width = 900)
    {
        const int label = 30, gap = 6;
        float k = (float)width / crop.Width;
        int ch = (int)(crop.Height * k);
        using var s = SKSurface.Create(new SKImageInfo(width + gap * 2, vs.Count * (ch + label + gap) + gap, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = s.Canvas;
        c.Clear(new SKColor(250, 246, 238));
        using var face = SKTypeface.FromFamilyName("Microsoft YaHei UI") ?? SKTypeface.Default;
        using var font = new SKFont(face, 20);
        using var ink = new SKPaint { Color = new SKColor(40, 40, 40), IsAntialias = true };
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
        for (int r = 0; r < vs.Count; r++)
        {
            float top = gap + r * (ch + label + gap);
            c.DrawText(vs[r].Name, gap, top + 22, SKTextAlign.Left, font, ink);
            using var cut = vs[r].Cut.ToImage();
            c.DrawImage(cut, crop, SKRect.Create(gap, top + label, width, ch), sampling, null);
        }
        using var img = s.Snapshot();
        using var d = img.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        d.SaveTo(f);
    }

    /// 整条流程（和 App 里一样）出来的素材：头贴纸、全身贴纸、肤色、衣服颜色，放在浅色和深色底上各一份
    public static string Assets(string photo, string outDir, string models, TextWriter log)
    {
        Directory.CreateDirectory(outDir);
        using var cutter = new PhotoCutter(models);
        var sw = Stopwatch.StartNew();
        var a = cutter.Process(photo);
        log.WriteLine($"  整条流程（读图、找人、找脸、精修、切头、贴纸）：{sw.Elapsed.TotalMilliseconds:0} ms（含第一次加载模型）");
        log.WriteLine($"  头 {a.Head.Width}×{a.Head.Height}、全身 {a.Body.Width}×{a.Body.Height}、有脸 {a.HasFace}");
        log.WriteLine($"  肤色 {Hex(a.Skin)}、衣服 {Hex(a.Shirt)}");
        int gap = 20, sw2 = 90;
        int W = gap + a.Head.Width + gap + a.Body.Width + gap + sw2 + gap;
        int H = Math.Max(a.Head.Height, a.Body.Height) + gap * 2;
        var sheet = ImageKit.Render(W, H * 2, c =>
        {
            foreach (var (row, bg) in new[] { (0, new SKColor(236, 236, 240)), (1, new SKColor(40, 40, 48)) })
            {
                float y = row * H;
                using var b = new SKPaint { Color = bg };
                c.DrawRect(SKRect.Create(0, y, W, H), b);
                c.DrawImage(a.Head, gap, y + gap, SKSamplingOptions.Default);
                c.DrawImage(a.Body, gap * 2 + a.Head.Width, y + gap, SKSamplingOptions.Default);
                float x = gap * 3 + a.Head.Width + a.Body.Width;
                using var skin = new SKPaint { Color = Col(a.Skin) };
                using var shirt = new SKPaint { Color = Col(a.Shirt) };
                c.DrawRoundRect(SKRect.Create(x, y + gap, sw2, sw2), 12, 12, skin);
                c.DrawRoundRect(SKRect.Create(x, y + gap * 2 + sw2, sw2, sw2), 12, 12, shirt);
            }
        });
        var path = Path.Combine(outDir, "assets.png");
        sheet.SavePng(path);
        // 头、全身单独存一份（出图工具 --render-looks 拿去画各种造型）
        foreach (var (img, name) in new[] { (a.Head, "head.png"), (a.Body, "body.png") })
        {
            using var png = img.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(outDir, name), png.ToArray());
        }
        log.WriteLine($"  表情：头 {(a.Face == null ? "没有" : "有")}，全身照 {(a.BodyFace == null ? "没有" : "有")}");
        foreach (var (name, ff) in new[] { ("faces-head.png", a.Face), ("faces-body.png", a.BodyFace) })
        {
            if (ff == null) continue;
            // 3 × 3：行 = 睁眼 / 半闭 / 闭眼，列 = 闭嘴 / 微张 / 张大；只放脸那一块（五官位置往外扩），放大 2 倍看细节
            var an = ff.Anchors;
            var img0 = ff.Images[0];
            SKRect crop = an is { } q
                ? SKRect.Create((float)(q.EyeCenter.X - q.FaceWidth * 0.6), (float)(q.EyeCenter.Y - q.EyeDistance * 0.9),
                                (float)(q.FaceWidth * 1.2), (float)(q.Chin.Y - q.EyeCenter.Y + q.EyeDistance * 1.3))
                : SKRect.Create(0, 0, img0.Width, img0.Height);
            crop = SKRect.Intersect(crop, SKRect.Create(0, 0, img0.Width, img0.Height));
            const float z = 2;
            int cw = (int)(crop.Width * z), ch = (int)(crop.Height * z), g = 8;
            var grid = ImageKit.Render(g + 3 * (cw + g), g + 3 * (ch + g), c =>
            {
                c.Clear(new SKColor(236, 236, 240));
                for (int e = 0; e < 3; e++)
                    for (int m = 0; m < 3; m++)
                        c.DrawImage(ff.Images[e * 3 + m], crop, SKRect.Create(g + m * (cw + g), g + e * (ch + g), cw, ch),
                                    new SKSamplingOptions(SKCubicResampler.Mitchell), null);
            });
            var fp = Path.Combine(outDir, name);
            grid.SavePng(fp);
            log.WriteLine($"  → {fp}");
        }
        return path;
    }

    /// 修图画笔在真照片上试一遍（直接调编辑器，不动鼠标）：自动结果 / 擦掉衣服下面的印花 / 再补回头旁边一块背景 / 撤销补回
    public static string Brush(string photo, string outDir, string models, TextWriter log)
    {
        Directory.CreateDirectory(outDir);
        using var cutter = new PhotoCutter(models);
        var d = cutter.Analyze(photo);
        var e = new CutoutEditor(d);
        var shots = new List<(string, Pixels)> { ("自动", d.Masked) };
        e.BeginStroke(true, 0.035, 0.22, 0.97);
        for (int i = 1; i <= 12; i++) e.ContinueStroke(0.22 + i * 0.05, 0.97);
        e.EndStroke();
        shots.Add(($"擦掉印花（剩 {e.RemainingFraction:P0}）", d.MaskedWith(e.Mask)));
        e.BeginStroke(false, 0.04, 0.12, 0.25);
        e.ContinueStroke(0.12, 0.35);
        e.EndStroke();
        shots.Add(($"补回一块背景（{e.RemainingFraction:P0}）", d.MaskedWith(e.Mask)));
        e.Undo();
        shots.Add(($"撤销补回（{e.RemainingFraction:P0}）", d.MaskedWith(e.Mask)));
        var replay = MaskPainter.Replay(e.Edits.Strokes, d.AutoMask, d.W, d.H);
        log.WriteLine($"  修图：{e.Edits.Strokes.Count} 笔；重放结果和拖着画的{(replay.AsSpan().SequenceEqual(e.Mask) ? "一样" : "不一样！")}");
        float k = 300f / d.H;
        int cw = (int)(d.W * k), ch = 300, g = 8, lab = 30;
        var sheet = ImageKit.Render(g + shots.Count * (cw + g), lab + ch + g, c =>
        {
            c.Clear(new SKColor(245, 245, 245));
            using var face = SKTypeface.FromFamilyName("Microsoft YaHei UI") ?? SKTypeface.Default;
            using var font = new SKFont(face, 16);
            using var ink = new SKPaint { Color = new SKColor(40, 40, 40), IsAntialias = true };
            using var bg = new SKPaint { Color = new SKColor(230, 26, 179) };
            for (int i = 0; i < shots.Count; i++)
            {
                var (name, px) = shots[i];
                var r = SKRect.Create(g + i * (cw + g), lab, cw, ch);
                c.DrawText(name, r.Left, 22, SKTextAlign.Left, font, ink);
                c.DrawRect(r, bg);
                using var img = px.ToImage();
                c.DrawImage(img, r, new SKSamplingOptions(SKCubicResampler.Mitchell));
            }
        });
        var path = Path.Combine(outDir, "brush.png");
        sheet.SavePng(path);
        return path;
    }

    static string Hex(Tufty.Core.Rgb c) => $"#{(int)Math.Round(c.R * 255):X2}{(int)Math.Round(c.G * 255):X2}{(int)Math.Round(c.B * 255):X2}";
    static SKColor Col(Tufty.Core.Rgb c) => new((byte)Math.Round(c.R * 255), (byte)Math.Round(c.G * 255), (byte)Math.Round(c.B * 255));

    static Plane Timed(ISegmenter s, Pixels src, TextWriter log)
    {
        s.Run(src);                                   // 第一次带着加载、预热，不算
        var m = s.Run(src);
        log.WriteLine($"  {s.Name}：{s.LastMs:0} ms");
        return m;
    }

    static SKRectI HeadCrop(Plane a)
    {
        int minX = a.W, minY = a.H, maxX = -1, maxY = -1;
        for (int y = 0; y < a.H; y++)
            for (int x = 0; x < a.W; x++)
                if (a.V[y * a.W + x] > 0.5f) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        if (maxX < 0) return new SKRectI(0, 0, a.W, a.H);
        int w = maxX - minX + 1;
        int pad = w / 12;
        return new SKRectI(Math.Max(0, minX - pad), Math.Max(0, minY - pad), Math.Min(a.W, maxX + pad + 1), Math.Min(a.H, minY + (int)(w * 1.1) + pad));
    }

    static readonly SKColor[] Backs = [new(31, 31, 36), new(250, 246, 238), new(230, 26, 179), new(89, 191, 242)];

    static void Sheet(List<Variant> vs, SKRectI crop, string path, int cell = 300)
    {
        const int label = 34, gap = 6;
        float k = (float)cell / Math.Max(crop.Width, crop.Height);
        int cw = (int)(crop.Width * k), ch = (int)(crop.Height * k);
        int cols = Backs.Length + 2, W = cols * (cw + gap) + gap, H = vs.Count * (ch + label + gap) + gap;
        using var s = SKSurface.Create(new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = s.Canvas;
        c.Clear(new SKColor(245, 245, 245));
        using var face = SKTypeface.FromFamilyName("Microsoft YaHei UI") ?? SKTypeface.Default;
        using var font = new SKFont(face, 20);
        using var ink = new SKPaint { Color = new SKColor(40, 40, 40), IsAntialias = true };
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
        for (int r = 0; r < vs.Count; r++)
        {
            var v = vs[r];
            float top = gap + r * (ch + label + gap);
            c.DrawText(v.Name, gap, top + 24, SKTextAlign.Left, font, ink);
            float y = top + label;
            var dst = (int i) => SKRect.Create(gap + i * (cw + gap), y, cw, ch);
            var one = new Plane(v.Alpha.W, v.Alpha.H, 1);
            using (var am = new Pixels(v.Alpha.W, v.Alpha.H, MatteRefine.Compose(v.Alpha, v.Alpha, v.Alpha, one)).ToImage())
                c.DrawImage(am, crop, dst(0), sampling, null);
            using var cut = v.Cut.ToImage();
            for (int i = 0; i < Backs.Length; i++)
            {
                using var bg = new SKPaint { Color = Backs[i] };
                c.DrawRect(dst(i + 1), bg);
                c.DrawImage(cut, crop, dst(i + 1), sampling, null);
            }
            var boost = v.Alpha.Map(a => Math.Min(1, a * 6));
            using (var bm = new Pixels(v.Alpha.W, v.Alpha.H, MatteRefine.Compose(boost, boost, boost, one)).ToImage())
                c.DrawImage(bm, crop, dst(Backs.Length + 1), sampling, null);
        }
        using var img = s.Snapshot();
        using var d = img.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        d.SaveTo(f);
    }
}
