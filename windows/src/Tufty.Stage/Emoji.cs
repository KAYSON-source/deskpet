using SkiaSharp;

namespace Tufty.Stage;

/// 把一个 emoji 画成一张小图（彩色，Windows 自带的 Segoe UI Emoji）。画过的记住，下次直接用
public static class Emoji
{
    static readonly Dictionary<(string, int), SKImage> cache = [];
    static SKTypeface? face;

    static SKTypeface Face => face ??= SKTypeface.FromFamilyName("Segoe UI Emoji") ?? SKTypeface.Default;

    /// px × px 的图，emoji 居中
    public static SKImage Image(string emoji, int px)
    {
        lock (cache)
        {
            if (cache.TryGetValue((emoji, px), out var img)) return img;
            using var s = SKSurface.Create(new SKImageInfo(px, px, SKColorType.Bgra8888, SKAlphaType.Premul));
            var c = s.Canvas;
            c.Clear(SKColors.Transparent);
            using var font = new SKFont(Face, px * 0.8f) { Subpixel = true, Edging = SKFontEdging.Antialias };
            using var paint = new SKPaint { IsAntialias = true };
            font.MeasureText(emoji, out var b, paint);
            c.DrawText(emoji, px / 2f - b.MidX, px / 2f - b.MidY, SKTextAlign.Left, font, paint);
            img = s.Snapshot();
            cache[(emoji, px)] = img;
            return img;
        }
    }
}
