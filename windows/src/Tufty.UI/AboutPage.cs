using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 「关于 Tufty」（Mac 用系统自带的关于窗口：图标、名字、版本，下面几行隐私说明；Windows 没有，自己画一个一样的）
public static class AboutPage
{
    public const double Width = 400;

    public static FrameworkElement Build(string version)
    {
        var sp = new StackPanel { Margin = new Thickness(32, 28, 32, 28) };
        // 图标：强调色的圆角方块 + 白色爪印
        var tile = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(18), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new LinearGradientBrush(DP.C(DP.Accent), DP.C(DP.AccentPressed), 90),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, Opacity = 0.18, BlurRadius = 10, ShadowDepth = 3, Direction = 270 },
        };
        var paw = UI.Icon("pawprint.fill", 34, DP.OnAccent);
        paw.HorizontalAlignment = HorizontalAlignment.Center; paw.VerticalAlignment = VerticalAlignment.Center;
        tile.Child = paw;
        sp.Children.Add(tile);
        var name = UI.Label("Tufty", DP.Title, DP.Ink);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, DP.Space.L, 0, 0);
        sp.Children.Add(name);
        var ver = UI.Label(version, DP.Callout, DP.Ink3);
        ver.HorizontalAlignment = HorizontalAlignment.Center;
        ver.Margin = new Thickness(0, 2, 0, 0);
        sp.Children.Add(ver);
        var lines = new StackPanel { Margin = new Thickness(0, DP.Space.L, 0, 0) };
        foreach (var l in Text.Lines("about.lines"))
        {
            var t = UI.Label(l, DP.Caption, DP.Ink2, wrap: true, maxLines: 5);
            t.TextAlignment = TextAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 0, 0, 4);
            lines.Children.Add(t);
        }
        sp.Children.Add(lines);
        var root = new Border { Child = sp, Background = DP.B(DP.Canvas), Width = Width };
        return root;
    }
}
