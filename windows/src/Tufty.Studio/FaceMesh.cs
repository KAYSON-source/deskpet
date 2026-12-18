using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Tufty.Studio;

/// 照片上找到的一张脸（坐标都是照片像素，y 朝下）
public sealed record FaceFound(SKRect Box, float Score, SKPoint[] Keypoints, SKPoint[] Mesh)
{
    /// 478 个点里各部位的编号（MediaPipe 人脸网格的约定）
    public static readonly int[] RightEye = [33, 7, 163, 144, 145, 153, 154, 155, 133, 173, 157, 158, 159, 160, 161, 246];
    public static readonly int[] LeftEye = [263, 249, 390, 373, 374, 380, 381, 382, 362, 398, 384, 385, 386, 387, 388, 466];
    public static readonly int[] RightBrow = [46, 53, 52, 65, 55, 70, 63, 105, 66, 107];
    public static readonly int[] LeftBrow = [276, 283, 282, 295, 285, 300, 293, 334, 296, 336];
    public static readonly int[] OuterLips = [61, 146, 91, 181, 84, 17, 314, 405, 321, 375, 291, 409, 270, 269, 267, 0, 37, 39, 40, 185];
    public static readonly int[] InnerLips = [78, 95, 88, 178, 87, 14, 317, 402, 318, 324, 308, 415, 310, 311, 312, 13, 82, 81, 80, 191];
    public static readonly int[] Oval = [10, 338, 297, 332, 284, 251, 389, 356, 454, 323, 361, 288, 397, 365, 379, 378, 400, 377, 152,
                                         148, 176, 149, 150, 136, 172, 58, 132, 93, 234, 127, 162, 21, 54, 103, 67, 109];

    public SKPoint[] Pick(int[] idx) => [.. idx.Select(i => Mesh[i])];

    /// 五官位置（和 Mac 版 FaceRig.anchors 一样的算法）：两眼轮廓的中心（按 x 排左右）、脸轮廓最低点当下巴、
    /// 轮廓左右宽度当脸宽（至少眼距的 1.6 倍）
    public Tufty.Core.FaceAnchors Anchors()
    {
        static Tufty.Core.PointD Center(SKPoint[] e) => new(e.Average(p => (double)p.X), e.Average(p => (double)p.Y));
        var eyes = new[] { Center(Pick(RightEye)), Center(Pick(LeftEye)) }.OrderBy(p => p.X).ToArray();
        double d = Math.Sqrt((eyes[1].X - eyes[0].X) * (eyes[1].X - eyes[0].X) + (eyes[1].Y - eyes[0].Y) * (eyes[1].Y - eyes[0].Y));
        var oval = Pick(Oval);
        var low = oval.MaxBy(p => p.Y);
        double width = Math.Max(oval.Max(p => p.X) - oval.Min(p => p.X), d * 1.6);
        return new Tufty.Core.FaceAnchors(eyes[0], eyes[1], new Tufty.Core.PointD(low.X, low.Y), width);
    }
}

/// 找脸、找五官（Google MediaPipe 的两个小模型，Apache 2.0，转成了 ONNX）。全在本机跑
public sealed class FaceMesh : IDisposable
{
    readonly InferenceSession detector, mesher;

    public FaceMesh(string dir)
    {
        detector = new InferenceSession(Path.Combine(dir, "face_detector.onnx"));
        mesher = new InferenceSession(Path.Combine(dir, "face_landmarks_detector.onnx"));
    }

    public void Dispose() { detector.Dispose(); mesher.Dispose(); }

    /// 照片上最大的那张脸（没有 → null）
    public FaceFound? Find(Pixels src, List<(SKRect Box, float Score)>? neighbors = null)
    {
        using var img = src.ToImage();
        var det = Detect(img, src.W, src.H, neighbors);
        if (det == null) return null;
        var (box, score, kp) = det.Value;
        // 五官模型要一个「摆正的」方框：以脸框中心为中心、边长 1.5 倍、按两眼连线转正
        float cx = box.MidX, cy = box.MidY, side = Math.Max(box.Width, box.Height) * 1.5f;
        float angle = -MathF.Atan2(-(kp[1].Y - kp[0].Y), kp[1].X - kp[0].X);      // 弧度，照片 → 摆正
        const int N = 256;
        // 照片 → 输入图：平移到中心、转正、缩放到 256
        var toCrop = SKMatrix.CreateTranslation(N / 2f, N / 2f)
            .PreConcat(SKMatrix.CreateScale(N / side, N / side))
            .PreConcat(SKMatrix.CreateRotation(angle))
            .PreConcat(SKMatrix.CreateTranslation(-cx, -cy));
        var rgb = Draw(img, N, N, toCrop);
        var t = new DenseTensor<float>([1, N, N, 3]);
        for (int i = 0; i < N * N; i++) for (int c = 0; c < 3; c++) t.Buffer.Span[i * 3 + c] = rgb[i * 4 + c] / 255f;
        using var r = mesher.Run([NamedOnnxValue.CreateFromTensor(mesher.InputMetadata.Keys.First(), t)]);
        var pts = r.First(o => o.AsTensor<float>().Length == 478 * 3).AsTensor<float>().ToArray();
        toCrop.TryInvert(out var back);
        var mesh = new SKPoint[478];
        for (int i = 0; i < 478; i++) mesh[i] = back.MapPoint(pts[i * 3], pts[i * 3 + 1]);
        return new FaceFound(box, score, kp, mesh);
    }

    /// 找脸（BlazeFace 近距离版）：照片补成正方形缩到 128，896 个预设框各给一个分数和偏移
    (SKRect box, float score, SKPoint[] kp)? Detect(SKImage img, int W, int H, List<(SKRect Box, float Score)>? neighbors)
    {
        const int N = 128;
        float side = Math.Max(W, H), k = N / side;
        var toIn = SKMatrix.CreateScale(k, k).PostConcat(SKMatrix.CreateTranslation((N - W * k) / 2, (N - H * k) / 2));
        var rgb = Draw(img, N, N, toIn);
        var t = new DenseTensor<float>([1, N, N, 3]);
        for (int i = 0; i < N * N; i++) for (int c = 0; c < 3; c++) t.Buffer.Span[i * 3 + c] = rgb[i * 4 + c] / 127.5f - 1;
        using var r = detector.Run([NamedOnnxValue.CreateFromTensor(detector.InputMetadata.Keys.First(), t)]);
        var reg = r.First(o => o.Name == "regressors").AsTensor<float>().ToArray();
        var cls = r.First(o => o.Name == "classificators").AsTensor<float>().ToArray();
        var anchors = Anchors();
        int best = -1; float bestArea = 0, bestScore = 0;
        var boxes = new List<(SKRect b, float s, SKPoint[] kp)>();
        for (int a = 0; a < anchors.Length; a++)
        {
            float s = 1 / (1 + MathF.Exp(-Math.Clamp(cls[a], -100, 100)));
            if (s < 0.5f) continue;
            var (ax, ay) = anchors[a];
            float x = reg[a * 16] / N + ax, y = reg[a * 16 + 1] / N + ay, w = reg[a * 16 + 2] / N, h = reg[a * 16 + 3] / N;
            var kp = new SKPoint[6];
            for (int j = 0; j < 6; j++) kp[j] = new SKPoint((reg[a * 16 + 4 + j * 2] / N + ax) * N, (reg[a * 16 + 5 + j * 2] / N + ay) * N);
            boxes.Add((new SKRect((x - w / 2) * N, (y - h / 2) * N, (x + w / 2) * N, (y + h / 2) * N), s, kp));
        }
        if (boxes.Count == 0) return null;
        // 同一张脸会有好几个框：按分数挑最好的，重叠多的合并（加权平均，和 MediaPipe 一样）
        var faces = new List<(SKRect b, float s, SKPoint[] kp)>();
        foreach (var f in boxes.OrderByDescending(b => b.s))
        {
            if (faces.Any(g => IoU(g.b, f.b) > 0.3f)) continue;
            var group = boxes.Where(g => IoU(g.b, f.b) > 0.3f).ToList();
            float ws = group.Sum(g => g.s);
            var b = new SKRect(group.Sum(g => g.b.Left * g.s) / ws, group.Sum(g => g.b.Top * g.s) / ws,
                               group.Sum(g => g.b.Right * g.s) / ws, group.Sum(g => g.b.Bottom * g.s) / ws);
            var kp = Enumerable.Range(0, 6).Select(j => new SKPoint(group.Sum(g => g.kp[j].X * g.s) / ws, group.Sum(g => g.kp[j].Y * g.s) / ws)).ToArray();
            faces.Add((b, f.s, kp));
        }
        toIn.TryInvert(out var back);
        for (int i = 0; i < faces.Count; i++)
        {
            float area = faces[i].b.Width * faces[i].b.Height;
            if (area > bestArea) { bestArea = area; best = i; bestScore = faces[i].s; }
        }
        if (neighbors != null)
            for (int i = 0; i < faces.Count; i++)
                if (i != best) neighbors.Add((back.MapRect(faces[i].b), faces[i].s));
        var bf = faces[best];
        return (back.MapRect(bf.b), bestScore, [.. bf.kp.Select(p => back.MapPoint(p))]);
    }

    static float IoU(SKRect a, SKRect b)
    {
        var i = SKRect.Intersect(a, b);
        if (i.IsEmpty) return 0;
        float ia = i.Width * i.Height;
        return ia / (a.Width * a.Height + b.Width * b.Height - ia);
    }

    /// 896 个预设框的中心（0…1）：16×16 格每格 2 个，8×8 格每格 6 个
    static (float x, float y)[] Anchors()
    {
        var l = new List<(float, float)>();
        foreach (var (grid, n) in new[] { (16, 2), (8, 6) })
            for (int y = 0; y < grid; y++)
                for (int x = 0; x < grid; x++)
                    for (int k = 0; k < n; k++) l.Add(((x + 0.5f) / grid, (y + 0.5f) / grid));
        return [.. l];
    }

    static byte[] Draw(SKImage img, int w, int h, SKMatrix m)
    {
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Black);
        s.Canvas.SetMatrix(m);
        s.Canvas.DrawImage(img, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var data = new byte[w * h * 4];
        unsafe { fixed (byte* p = data) s.ReadPixels(info, (nint)p, w * 4, 0, 0); }
        return data;
    }

    /// 出一张检查图：照片上画出脸框、6 个关键点，和眼睛、眉毛、嘴唇、脸轮廓的点（不同颜色）
    public static void SaveCheck(Pixels src, FaceFound f, string path)
    {
        using var img = src.ToImage();
        float k = 900f / Math.Max(src.W, src.H);
        int W = (int)(src.W * k), H = (int)(src.H * k);
        using var s = SKSurface.Create(new SKImageInfo(W, H));
        var c = s.Canvas;
        c.DrawImage(img, SKRect.Create(0, 0, W, H), new SKSamplingOptions(SKCubicResampler.Mitchell));
        c.Scale(k);
        using var thin = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f / k, Color = SKColors.White.WithAlpha(160) };
        foreach (var p in f.Mesh) c.DrawCircle(p, 1f / k, thin);
        void Poly(int[] idx, SKColor col)
        {
            using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.5f / k, Color = col };
            var pts = f.Pick(idx);
            for (int i = 0; i < pts.Length; i++) c.DrawLine(pts[i], pts[(i + 1) % pts.Length], pen);
        }
        Poly(FaceFound.Oval, SKColors.Yellow);
        Poly(FaceFound.RightEye, SKColors.Lime); Poly(FaceFound.LeftEye, SKColors.Cyan);
        Poly(FaceFound.RightBrow, SKColors.Orange); Poly(FaceFound.LeftBrow, SKColors.Orange);
        Poly(FaceFound.OuterLips, SKColors.Red); Poly(FaceFound.InnerLips, SKColors.Magenta);
        using var box = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 / k, Color = SKColors.DeepSkyBlue };
        c.DrawRect(f.Box, box);
        using var dot = new SKPaint { IsAntialias = true, Color = SKColors.Blue };
        foreach (var p in f.Keypoints) c.DrawCircle(p, 5 / k, dot);
        // 五官位置：两眼中心（白圈）、下巴（白方块）、脸宽（白线，画在两眼高度）
        var an = f.Anchors();
        using var mark = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 / k, Color = SKColors.White };
        foreach (var e in new[] { an.LeftEye, an.RightEye }) c.DrawCircle((float)e.X, (float)e.Y, 7 / k, mark);
        c.DrawRect(SKRect.Create((float)an.Chin.X - 6 / k, (float)an.Chin.Y - 6 / k, 12 / k, 12 / k), mark);
        var ec = an.EyeCenter;
        c.DrawLine((float)(ec.X - an.FaceWidth / 2), (float)ec.Y, (float)(ec.X + an.FaceWidth / 2), (float)ec.Y, mark);
        using var snap = s.Snapshot();
        using var d = snap.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        d.SaveTo(file);
    }
}
