using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Tufty.Studio;

/// 一个抠图模型：照片 → 和照片一样大的 0…1 蒙版（1 = 是要的东西）。全在本机跑，不联网
public interface ISegmenter : IDisposable
{
    string Name { get; }
    Plane Run(Pixels src);
    /// 上一次 Run 花了多少毫秒（只算模型本身）
    double LastMs { get; }
}

/// 两个模型共用的：缩放照片、把模型的输出放大回照片大小
public abstract class OnnxSegmenter : ISegmenter
{
    protected readonly InferenceSession session;
    public abstract string Name { get; }
    public double LastMs { get; private set; }

    protected OnnxSegmenter(string modelPath)
    {
        var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2);
        session = new InferenceSession(modelPath, o);
    }

    public void Dispose() => session.Dispose();

    protected abstract (int w, int h) InputSize(int w, int h);
    protected abstract (float mean, float std)[] Norm { get; }
    protected abstract float Post(float v);

    public Plane Run(Pixels src)
    {
        var (w, h) = InputSize(src.W, src.H);
        var rgb = Resized(src, w, h);
        var t = new DenseTensor<float>([1, 3, h, w]);
        var norm = Norm;
        for (int c = 0; c < 3; c++)
        {
            var (mean, std) = norm[c];
            for (int i = 0; i < w * h; i++) t.Buffer.Span[c * w * h + i] = (rgb[i * 4 + c] / 255f - mean) / std;
        }
        var input = session.InputMetadata.Keys.First();
        var sw = Stopwatch.StartNew();
        using var results = session.Run([NamedOnnxValue.CreateFromTensor(input, t)]);
        LastMs = sw.Elapsed.TotalMilliseconds;
        var o = results.First().AsTensor<float>();
        int oh = o.Dimensions[^2], ow = o.Dimensions[^1];
        var m = new Plane(ow, oh);
        int k = 0;
        foreach (var v in o) { if (k >= m.V.Length) break; m.V[k++] = Math.Clamp(Post(v), 0, 1); }
        return Resize(m, src.W, src.H);
    }

    /// 照片缩到 w × h（照片本身不透明，RGBA8）
    static byte[] Resized(Pixels src, int w, int h)
    {
        using var img = src.ToImage();
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        s.Canvas.Clear(SKColors.Black);
        s.Canvas.DrawImage(img, SKRect.Create(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        var data = new byte[w * h * 4];
        unsafe { fixed (byte* p = data) s.ReadPixels(info, (nint)p, w * 4, 0, 0); }
        return data;
    }

    /// 双线性放大 / 缩小一张蒙版（像素中心对齐）
    public static Plane Resize(Plane m, int W, int H)
    {
        if (m.W == W && m.H == H) return m;
        var o = new Plane(W, H);
        float kx = (float)m.W / W, ky = (float)m.H / H;
        for (int y = 0; y < H; y++)
        {
            float fy = Math.Clamp((y + 0.5f) * ky - 0.5f, 0, m.H - 1);
            int y0 = (int)fy, y1 = Math.Min(m.H - 1, y0 + 1);
            float ty = fy - y0;
            for (int x = 0; x < W; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * kx - 0.5f, 0, m.W - 1);
                int x0 = (int)fx, x1 = Math.Min(m.W - 1, x0 + 1);
                float tx = fx - x0;
                float a = m.V[y0 * m.W + x0] * (1 - tx) + m.V[y0 * m.W + x1] * tx;
                float b = m.V[y1 * m.W + x0] * (1 - tx) + m.V[y1 * m.W + x1] * tx;
                o.V[y * W + x] = a * (1 - ty) + b * ty;
            }
        }
        return o;
    }
}

/// MODNet（Apache 2.0）：专门抠人像。照片按原作者的做法缩到短边约 512、长宽都是 32 的倍数，归一到 [-1, 1]
public sealed class ModNet(string modelPath) : OnnxSegmenter(modelPath)
{
    public override string Name => "MODNet";
    const int Ref = 512;

    protected override (int w, int h) InputSize(int w, int h)
    {
        int rw = w, rh = h;
        if (Math.Max(w, h) < Ref || Math.Min(w, h) > Ref)
        {
            if (w >= h) { rh = Ref; rw = (int)((double)w / h * Ref); }
            else { rw = Ref; rh = (int)((double)h / w * Ref); }
        }
        return (Math.Max(32, rw - rw % 32), Math.Max(32, rh - rh % 32));
    }

    protected override (float, float)[] Norm => [(0.5f, 0.5f), (0.5f, 0.5f), (0.5f, 0.5f)];
    protected override float Post(float v) => v;
}

/// BiRefNet 轻量版（MIT）：找照片里的主体（人、猫、玩偶都认）。固定 1024 × 1024，ImageNet 的均值方差，输出要过 sigmoid
public sealed class BiRefNet(string modelPath) : OnnxSegmenter(modelPath)
{
    public override string Name => "BiRefNet";
    protected override (int w, int h) InputSize(int w, int h) => (1024, 1024);
    protected override (float, float)[] Norm => [(0.485f, 0.229f), (0.456f, 0.224f), (0.406f, 0.225f)];
    protected override float Post(float v) => 1 / (1 + MathF.Exp(-v));
}
