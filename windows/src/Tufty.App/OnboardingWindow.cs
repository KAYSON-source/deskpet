using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

/// 新手介绍的窗口（和 Mac DPOnboardingWindow 一样）：大小固定；点 ×、按 Esc = 跳过（由 App 关窗口）
sealed class OnboardingWindow
{
    public readonly OnboardingModel Model;
    public readonly OnboardingPage Page;
    readonly Window win;
    bool closing;
    /// 窗口关了（不管是选好照片、跳过还是关窗口）
    public Action? OnClosed;

    public OnboardingWindow(OnboardingModel model)
    {
        Model = model;
        Page = new OnboardingPage(model);
        win = new Window
        {
            Title = Text.One("onboarding.window.title"),
            Content = Page.View,
            SizeToContent = SizeToContent.WidthAndHeight,   // 窗口里面正好是页面的大小（标题栏另算）
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            UseLayoutRounding = true,
        };
        System.Windows.Media.TextOptions.SetTextFormattingMode(win, System.Windows.Media.TextFormattingMode.Display);
        Page.View.Width = OnboardingPage.WindowSize.Width;
        Page.View.Height = OnboardingPage.WindowSize.Height;
        win.SourceInitialized += (_, _) => DarkTitleBar();
        win.PreviewKeyDown += (_, e) =>
        {
            if (e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space) return;   // 按钮自己处理
            if (Page.HandleKey(e.Key)) e.Handled = true;
        };
        win.Closing += (_, e) =>
        {
            if (closing) return;
            closing = true;                       // 点 × = 跳过：窗口照常关，App 记下「看过了」（这时再调 Close 什么都不做）
            ThemeStore.Shared.Rebuild -= Rethemed;
            Model.Skip();
        };
        win.Closed += (_, _) => OnClosed?.Invoke();
        model.PickPhoto = PickPhoto;
        ThemeStore.Shared.Rebuild += Rethemed;
    }

    void Rethemed(DPTheme _) { Page.Rebuild(); DarkTitleBar(); }

    public bool IsShown => win.IsVisible;
    public nint Hwnd => new WindowInteropHelper(win).Handle;

    /// focus = false：只显示，不抢键盘（数据副本上的自测用）
    public void Show(bool focus = true)
    {
        win.ShowActivated = focus;
        if (!win.IsVisible) win.Show();
        if (focus) { if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); }
    }

    /// App 处理完（选好照片 / 跳过）后关掉
    public void Close()
    {
        if (closing) return;
        closing = true;
        ThemeStore.Shared.Rebuild -= Rethemed;
        win.Close();
    }

    /// 自测用：和点标题栏的 × 一样
    public void CloseButton() => win.Close();

    void PickPhoto()
    {
        var exts = string.Join(";", PhotoDrop.Exts.Select(e => "*" + e));
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Title = Text.One("onboarding.photo.panel.message"),
            Filter = $"{Text.One("create.photo.drop.formats")}|{exts}",
            Multiselect = false,
        };
        if (d.ShowDialog(win) == true) Model.Choose(d.FileName);
    }

    /// 自测用：窗口里的内容自己画一张（不截屏）
    public System.Windows.Media.Imaging.BitmapSource? Render() => SettingsWindow.RenderView(Page.View);

    void DarkTitleBar()
    {
        if (Hwnd == 0) return;
        int on = DP.Dark ? 1 : 0;
        DwmSetWindowAttribute(Hwnd, 20, ref on, sizeof(int));
        win.Background = DP.B(DP.Canvas);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
}

/// 「关于 Tufty」：一个小窗口，只有一个（再点拿到前面）；Esc 关
sealed class AboutWindow
{
    Window? win;
    public bool IsShown => win?.IsVisible == true;
    public nint Hwnd => win == null ? 0 : new WindowInteropHelper(win).Handle;

    public void Show(string version, bool focus = true)
    {
        if (win == null)
        {
            win = new Window
            {
                Title = Text.One("menu.status.about"),
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = true,
                UseLayoutRounding = true,
            };
            System.Windows.Media.TextOptions.SetTextFormattingMode(win, System.Windows.Media.TextFormattingMode.Display);
            win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
            win.Closed += (_, _) => win = null;
            win.SourceInitialized += (_, _) =>
            {
                int on = DP.Dark ? 1 : 0;
                DwmSetWindowAttribute(Hwnd, 20, ref on, sizeof(int));
            };
        }
        win.Content = AboutPage.Build(version);
        win.Background = DP.B(DP.Canvas);
        win.ShowActivated = focus;
        if (!win.IsVisible) win.Show();
        if (focus) win.Activate();
    }

    public void Close() => win?.Close();

    public System.Windows.Media.Imaging.BitmapSource? Render() => win?.Content is FrameworkElement v ? SettingsWindow.RenderView(v) : null;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
}
