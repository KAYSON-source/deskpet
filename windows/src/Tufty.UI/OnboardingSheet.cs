using System.Windows;
using System.Windows.Media;

namespace Tufty.UI;

/// 介绍出图用：三页各一张（按钮点了什么都不做）
public static class OnboardingSheet
{
    public static readonly string[] Cases = ["welcome", "play", "first"];

    public static FrameworkElement Build(string which, ImageSource? mascot)
    {
        OnboardingPage.Animated = false;
        var m = new OnboardingModel(mascot, ["Win", "Alt", "H"]);
        m.Go(Array.IndexOf(Cases, which));
        var v = new OnboardingPage(m).View;
        v.Width = OnboardingPage.WindowSize.Width;
        v.Height = OnboardingPage.WindowSize.Height;
        return v;
    }
}
