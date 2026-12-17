using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

/// 宠物屋、新建、设置、聊天共用的贴纸风小部件（Mac StickerWindows.swift）。纸面和预览用低饱和的颜色，
/// 玻璃只给浮动的小控件；高对比度时全部换成主题的纯色，图案不画
public static class Sticker
{
    /// 系统开着高对比度
    public static bool HighContrast => SystemParameters.HighContrast;

    /// 窗口的纸面（Mac StickerPaper）：雾蓝浅色是奶油纸，左上一点淡蓝、右下一点暖色
    public static Brush Paper()
    {
        var mist = DP.Theme.Id == DPTheme.Mist.Id;
        var paper = mist && !DP.Dark ? Color.FromRgb(0xFF, 0xFC, 0xF5) : DP.C(DP.Canvas);
        if (HighContrast) return DP.B(DP.Canvas);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Over(DP.C(StickerPanelView.Pal.Avatar.Opacity(DP.Dark ? 0.25 : 0.52)), paper), 0));
        g.GradientStops.Add(new GradientStop(paper, 0.5));
        g.GradientStops.Add(new GradientStop(Over(DP.C(DP.Amber.Opacity(0.10)), paper), 1));
        g.Freeze();
        return g;
    }

    /// 半透明的颜色叠在纸上以后是什么颜色（渐变里不留透明，窗口底下不会透出别的东西）
    static Color Over(Color top, Color under)
    {
        double a = top.A / 255.0;
        byte M(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(M(top.R, under.R), M(top.G, under.G), M(top.B, under.B));
    }

    /// 每套造型的底色（Mac StickerScenery.shade）
    public static DPColor Shade(PetStyle style)
    {
        style = BodyCatalog.Known(style);
        if (style == PetStyle.Cat) return new(0xFFE5C1, 0x513D2F);
        if (style == PetStyle.Suit) return new(0xDBE4FC, 0x303B56);
        if (style == PetStyle.Uniform) return new(0xE9DFFE, 0x48395B);
        if (style == PetStyle.Mochi) return new(0xFFDFE3, 0x523841);
        if (style == PetStyle.Paper) return new(0xD9F0E6, 0x28463E);
        return new(0xCCE7FC, 0x253F57);
    }

    /// 全身照后面的小景（Mac StickerScenery）：这套造型的颜色斜着淡到纸面，右上一个淡白圆，下面一道地面。
    /// 不接收鼠标、读屏跳过；高对比度时不画
    public static FrameworkElement Scenery(PetStyle style)
    {
        var host = new Grid { IsHitTestVisible = false, ClipToBounds = true };
        if (HighContrast) return host;
        var color = DP.C(Shade(style));
        var back = new LinearGradientBrush(color, DP.C(DP.Surface), new Point(0, 0), new Point(1, 1));
        back.Freeze();
        host.Background = back;
        var sun = new Ellipse { Fill = new SolidColorBrush(Color.FromArgb((byte)(DP.Dark ? 15 : 115), 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var ground = new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(166, color.R, color.G, color.B)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        host.Children.Add(sun);
        host.Children.Add(ground);
        host.SizeChanged += (_, e) =>
        {
            double w = e.NewSize.Width, h = e.NewSize.Height;
            sun.Width = sun.Height = h * 0.68;
            sun.Margin = new Thickness(w * 0.68, -h * 0.24, 0, 0);
            ground.Width = w * 1.4; ground.Height = h * 0.58;
            ground.Margin = new Thickness(-w * 0.31, h * 0.76, 0, 0);
        };
        return host;
    }

    /// 页面标题（Mac StickerTitle）：左边一块浅底圆角方块里的线性图标，右边大标题和一行说明
    public static FrameworkElement Title(string symbol, string title, string detail)
    {
        var dock = new DockPanel();
        var icon = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(16), Background = DP.B(StickerPanelView.Pal.Soft),
            Child = UI.Icon(symbol, 21, StickerPanelView.Pal.Key), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(icon, Dock.Left);
        dock.Children.Add(icon);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(UI.Label(title, DP.Display, StickerPanelView.Pal.Ink));
        var d = UI.Label(detail, DP.Callout, StickerPanelView.Pal.Muted, wrap: true);
        d.Margin = new Thickness(0, 3, 0, 0);
        lines.Children.Add(d);
        dock.Children.Add(lines);
        return dock;
    }

    static readonly ConditionalWeakTable<BitmapSource, BitmapSource> faded = [];

    /// 收起来的那只：颜色淡一些（饱和度剩 65%，Mac .saturation(0.65)）。同一张图只算一次
    public static ImageSource? Faded(ImageSource? s)
    {
        if (s is not BitmapSource b) return s;
        if (faded.TryGetValue(b, out var done)) return done;
        var src = b.Format == PixelFormats.Pbgra32 ? b : new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(px, stride, 0);
        for (int i = 0; i < px.Length; i += 4)
        {
            double y = 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2];
            for (int k = 0; k < 3; k++) px[i + k] = (byte)Math.Round(y + (px[i + k] - y) * 0.65);
        }
        var o = BitmapSource.Create(w, h, src.DpiX, src.DpiY, PixelFormats.Pbgra32, null, px, stride);
        o.Freeze();
        faded.AddOrUpdate(b, o);
        return o;
    }
}
