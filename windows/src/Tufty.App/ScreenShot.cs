using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Tufty.App;

/// 自测用：抓屏幕上一小块（物理像素）。只在那块被 App 自己的窗口完全盖住时用（测试壁纸 + 面板），不碰别的程序的画面
static class ScreenShot
{
    public static BitmapSource Capture(Rect px)
    {
        int x = (int)Math.Round(px.X), y = (int)Math.Round(px.Y), w = Math.Max(1, (int)Math.Round(px.Width)), h = Math.Max(1, (int)Math.Round(px.Height));
        nint screen = GetDC(0), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
        try
        {
            nint old = SelectObject(mem, bmp);
            BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020 /* SRCCOPY */ | 0x40000000 /* CAPTUREBLT */);
            SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(mem);
            ReleaseDC(0, screen);
        }
    }

    /// 同一测试壁纸上，面板外的四个圆角只能留下阴影，不能带上底窗的颜色。
    public static int CornerDifference(BitmapSource a, BitmapSource b, double scale)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return 255;
        int n = Math.Max(2, (int)Math.Round(4 * scale));
        int w = a.PixelWidth, h = a.PixelHeight;
        var left = new byte[n * n * 4];
        var right = new byte[left.Length];
        int worst = 0;
        foreach (var (x, y) in new[] { (0, 0), (w - n, 0), (0, h - n), (w - n, h - n) })
        {
            var rect = new Int32Rect(x, y, n, n);
            a.CopyPixels(rect, left, n * 4, 0);
            b.CopyPixels(rect, right, n * 4, 0);
            for (int i = 0; i < left.Length; i++)
                if (i % 4 != 3) worst = Math.Max(worst, Math.Abs(left[i] - right[i]));
        }
        return worst;
    }

    /// 一横条像素的颜色起伏（各通道标准差的平均）和平均颜色：纯色纸面起伏很小，透出壁纸的玻璃起伏大
    public static (double Spread, (double R, double G, double B) Mean) Row(BitmapSource b, int y, int x0, int x1)
    {
        var s = new FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int w = Math.Max(1, x1 - x0);
        var px = new byte[w * 4];
        s.CopyPixels(new Int32Rect(x0, y, w, 1), px, w * 4, 0);
        double[] sum = new double[3], sq = new double[3];
        for (int i = 0; i < w; i++)
            for (int c = 0; c < 3; c++) { double v = px[i * 4 + c]; sum[c] += v; sq[c] += v * v; }
        double spread = 0;
        for (int c = 0; c < 3; c++) spread += Math.Sqrt(Math.Max(0, sq[c] / w - Math.Pow(sum[c] / w, 2))) / 3;
        return (spread, (sum[2] / w, sum[1] / w, sum[0] / w));
    }

    [DllImport("user32.dll")] static extern nint GetDC(nint h);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint dc, int x, int y, int w, int h, nint src, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
