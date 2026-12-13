using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

/// 设置窗口（和 Mac 版 DPSettingsWindow 一样）：只有一个，关了只是收起来，再开还是它、还在原处。
/// 录快捷键时按键都归设置页（Alt+F4、Esc 也不会关窗口）；关窗口时放回原来的快捷键
sealed class SettingsWindow
{
    readonly SettingsModel model;
    public readonly SettingsPage Page;
    Window? win;

    public SettingsWindow(SettingsModel model)
    {
        this.model = model;
        Page = new SettingsPage(model);
        ThemeStore.Shared.Rebuild += _ => { Page.Rebuild(); DarkTitleBar(); };
    }

    public bool IsShown => win?.IsVisible == true;
    public nint Hwnd => win == null ? 0 : new WindowInteropHelper(win).Handle;

    /// 打开（开着就拿到前面）。focus = false：只显示，不抢键盘（数据副本上的自测用）
    public void Show(bool focus = true)
    {
        win ??= Make();
        win.ShowActivated = focus;
        if (!win.IsVisible) win.Show();
        DarkTitleBar();
        if (focus) { if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); }
    }

    public void Close() => win?.Close();

    /// 自测用：窗口里的内容自己画一张（不截屏）
    public System.Windows.Media.Imaging.BitmapSource? Render() => RenderView(Page.View);

    /// 把一块界面画成图（2 倍）
    public static System.Windows.Media.Imaging.BitmapSource? RenderView(FrameworkElement v)
    {
        v.UpdateLayout();
        if (v.ActualWidth < 1) return null;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(v.ActualWidth * 2), (int)Math.Ceiling(v.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return bmp;
    }

    Window Make()
    {
        var w = new Window
        {
            Title = Text.One("settings.title"),
            Width = 640, Height = 760, MinWidth = 560, MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = Page.View,
            UseLayoutRounding = true,
        };
        System.Windows.Media.TextOptions.SetTextFormattingMode(w, System.Windows.Media.TextFormattingMode.Display);
        // 录快捷键：按下、松开都先给设置页
        w.PreviewKeyDown += (_, e) => { if (Page.HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, down: true)) e.Handled = true; };
        w.PreviewKeyUp += (_, e) => { if (Page.HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, down: false)) e.Handled = true; };
        // 关掉只是藏起来（下次打开位置、大小不变）；录到一半就放回原来的快捷键
        w.Closing += (_, e) =>
        {
            e.Cancel = true;
            model.CancelRecording();
            w.Hide();
        };
        w.Deactivated += (_, _) => model.CancelRecording();
        w.SourceInitialized += (_, _) => DarkTitleBar();
        return w;
    }

    void DarkTitleBar()
    {
        if (Hwnd == 0) return;
        int on = DP.Dark ? 1 : 0;
        DwmSetWindowAttribute(Hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
        if (win != null) win.Background = DP.B(DP.Canvas);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
}
