using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Tufty.UI;

/// 不开窗口把一块界面画成图片（测试、出图检查用）：不出现在屏幕上、不抢焦点。要在 STA 线程上调
public static class Snapshot
{
    /// 按 width 排版（高度自己定），scale 倍放大画出来。background = 整张图的底色（null = 透明）
    public static BitmapSource Render(FrameworkElement element, double width, double scale = 2, Brush? background = null)
    {
        var host = new Border { Child = element, Background = background, Width = width };
        // 不在窗口里的界面也要给它字体渲染的设置，和窗口里一样
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(host, TextRenderingMode.Grayscale);
        host.Measure(new Size(width, double.PositiveInfinity));
        host.Arrange(new Rect(0, 0, width, host.DesiredSize.Height));
        host.UpdateLayout();
        // SizeChanged 里改了宽度的东西（进度条）要再排一次
        host.Measure(new Size(width, double.PositiveInfinity));
        host.Arrange(new Rect(0, 0, width, host.DesiredSize.Height));
        host.UpdateLayout();
        double h = Math.Ceiling(host.ActualHeight);
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(host);
        bmp.Freeze();
        host.Child = null;
        return bmp;
    }

    public static void Save(BitmapSource image, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var f = File.Create(path);
        enc.Save(f);
    }

    /// 几张图并排（中间留缝）拼成一张，方便一起看
    public static BitmapSource SideBySide(IReadOnlyList<BitmapSource> images, int gap = 24, Color? background = null)
    {
        int w = images.Sum(i => i.PixelWidth) + gap * (images.Count - 1);
        int h = images.Max(i => i.PixelHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(background ?? Colors.White), null, new Rect(0, 0, w, h));
            double x = 0;
            foreach (var i in images)
            {
                dc.DrawImage(i, new Rect(x, 0, i.PixelWidth, i.PixelHeight));
                x += i.PixelWidth + gap;
            }
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    /// 给一块界面套上纸面底色和外边距（截图时用）
    public static Border OnCanvas(UIElement content, double padding = DP.Space.XL) => new()
    {
        Child = content,
        Padding = new Thickness(padding),
        Background = DP.B(DP.Canvas),
    };
}
