using SkiaSharp;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Tufty.App;

/// 桌宠头像（Skia 的图）→ 面板用的小图。先用 Skia 高质量缩小（WPF 直接把 300 多像素的图缩到 44 点会起锯齿）
static class PanelHeads
{
    public static BitmapSource Small(SKImage head, int longSide)
    {
        double k = Math.Min(1, (double)longSide / Math.Max(head.Width, head.Height));
        int w = Math.Max(1, (int)Math.Round(head.Width * k)), h = Math.Max(1, (int)Math.Round(head.Height * k));
        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bmp = new SKBitmap(info);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Transparent);
            c.DrawImage(head, SKRect.Create(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        src.Freeze();
        return src;
    }
}
