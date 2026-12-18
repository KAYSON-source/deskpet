using SkiaSharp;

namespace Tufty.Studio;

/// 抠图出错（读不了图、没找到人）：Message 是给用户看的话（文字表里的，跟界面语言走）
public sealed class MattingException(string key) : Exception(Tufty.Core.Text.One(key))
{
    public string Key { get; } = key;
    public static MattingException CannotLoad => new("matting.error.cannotLoad");
    public static MattingException NoSubject => new("matting.error.noSubject");
}

/// 一张照片自动分析完的结果：原图、自动抠出来的人、脸在哪（和 Mac 版 CutoutDraft 一样）。
/// 手动修图都在它上面叠加，随时可以「全部还原」回到这里。坐标都是像素、左上原点、y 向下
public sealed class CutoutDraft
{
    /// 原图（转正、缩到长边 ≤1600），和 Masked 一样大
    public Pixels Source { get; }
    /// 自动抠图结果（RGBA 预乘，背景透明）
    public Pixels Masked { get; }
    /// 自动抠图的透明度
    public byte[] AutoMask { get; }
    public FaceInfo? Face { get; }

    /// 脸：方框；下巴那一圈轮廓（从一边耳朵往下绕过下巴到另一边，还没往外放大）。没拿到轮廓时 null
    public sealed record FaceInfo(SKRect Box, SKPoint[]? Contour);

    public int W => Masked.W;
    public int H => Masked.H;
    public bool HasFace => Face != null;

    public CutoutDraft(Pixels source, Pixels masked, FaceInfo? face)
    {
        if (source.W != masked.W || source.H != masked.H) throw new ArgumentException("原图和抠图要一样大");
        Source = source; Masked = masked; Face = face;
        AutoMask = new byte[masked.W * masked.H];
        for (int i = 0; i < AutoMask.Length; i++) AutoMask[i] = masked.Data[i * 4 + 3];
    }

    /// 测试用：直接给一张原图和一张蒙版（不跑模型）
    public CutoutDraft(Pixels source, byte[] mask, SKRect? faceBox = null)
        : this(source, Compose(source, null, null, mask), faceBox is { } b ? new FaceInfo(b, null) : null) { }

    // MARK: 头部框

    /// 自动头部框：脸往上留出头发，左右留出耳朵和头发，下面到下巴
    public SKRectI? AutoHeadRect
    {
        get
        {
            if (Face is not { } f) return null;
            var b = f.Box;
            float fw = b.Width, fh = b.Height;
            float y0 = b.Top - 0.9f * fh;
            // 侧脸检测框偏向鼻尖时，按超出框的轮廓单侧给后脑留空间。
            float Extra(float overhang) => Math.Clamp(2.4f * overhang, 0, .55f * fw);
            float left = b.Left - .55f * fw, right = b.Right + .55f * fw;
            if (f.Contour is { Length: >= 5 } jaw)
            {
                left -= Extra(b.Left - jaw.Min(p => p.X));
                right += Extra(jaw.Max(p => p.X) - b.Right);
            }
            var r = new SKRect(left, y0, right, b.Bottom + .1f * fh);
            return Integral(SKRect.Intersect(r, SKRect.Create(0, 0, W, H)));
        }
    }

    /// 归一化（0…1，左上原点）↔ 像素
    public SKRect Normalized(SKRect r) => new(r.Left / W, r.Top / H, r.Right / W, r.Bottom / H);

    public SKRectI PixelRect(SKRect n) =>
        Integral(SKRect.Intersect(new SKRect(n.Left * W, n.Top * H, n.Right * W, n.Bottom * H), SKRect.Create(0, 0, W, H)));

    /// 和 CGRect.integral 一样：往外取整
    internal static SKRectI Integral(SKRect r) =>
        r.IsEmpty ? SKRectI.Empty : new SKRectI((int)Math.Floor(r.Left), (int)Math.Floor(r.Top), (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));

    // MARK: 合成

    /// 按一张蒙版把人抠出来。和自动结果一样的像素直接用自动结果的（保证没修过的地方一模一样），
    /// 改过的像素用原图颜色 × 新透明度
    public static Pixels Compose(Pixels src, Pixels? masked, byte[]? autoMask, byte[] mask)
    {
        var o = new byte[src.W * src.H * 4];
        var s = src.Data;
        for (int i = 0; i < mask.Length; i++)
        {
            byte m = mask[i];
            int j = i * 4;
            if (masked != null && autoMask != null && autoMask[i] == m)
            {
                o[j] = masked.Data[j]; o[j + 1] = masked.Data[j + 1]; o[j + 2] = masked.Data[j + 2]; o[j + 3] = masked.Data[j + 3];
                continue;
            }
            if (m == 0) continue;
            uint mm = m;
            o[j] = (byte)((s[j] * mm + 127) / 255);
            o[j + 1] = (byte)((s[j + 1] * mm + 127) / 255);
            o[j + 2] = (byte)((s[j + 2] * mm + 127) / 255);
            o[j + 3] = (byte)((s[j + 3] * mm + 127) / 255);
        }
        return new Pixels(src.W, src.H, o);
    }

    /// 按修改后的蒙版抠出来的人（没修过就是自动结果本身）
    public Pixels MaskedWith(byte[]? mask) =>
        mask == null || mask.AsSpan().SequenceEqual(AutoMask) ? Masked : Compose(Source, Masked, AutoMask, mask);
}
