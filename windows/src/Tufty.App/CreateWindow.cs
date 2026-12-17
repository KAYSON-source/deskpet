using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

/// 新建桌宠 / 重新修图的窗口（和 Mac 版 DPCreateWindow 一样）：920×680，最小 800×600，每次新开一个。
/// 点关闭 = 点「取消」（做过东西先问一句）；向导做完由 App 关
sealed class CreateWindow
{
    public readonly CreateModel Model;
    public readonly CreatePage Page;
    readonly Window win;
    bool closing;
    /// 窗口真的关掉了
    public Action? OnClosed;
    readonly Action<DPTheme> rebuild;

    public CreateWindow(CreateModel model)
    {
        Model = model;
        Page = new CreatePage(model);
        win = new Window
        {
            Title = Text.One(model.IsEditing ? "create.window.title.edit" : "create.window.title.new"),
            Width = 920, Height = 680, MinWidth = 800, MinHeight = 600,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = Page.View,
            UseLayoutRounding = true,
        };
        System.Windows.Media.TextOptions.SetTextFormattingMode(win, System.Windows.Media.TextFormattingMode.Display);
        model.OnClose = Close;
        model.PickPhoto = PickPhoto;
        win.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool typing = Keyboard.FocusedElement is TextBox;
            if (Page.HandleKey(key, Keyboard.Modifiers, typing)) e.Handled = true;
        };
        // 点关闭按钮 = 点「取消」
        win.Closing += (_, e) =>
        {
            if (closing) return;
            e.Cancel = true;
            Model.RequestCancel();
        };
        win.Closed += (_, _) =>
        {
            model.StopRendering();
            ThemeStore.Shared.Rebuild -= rebuild;
            OnClosed?.Invoke();
        };
        win.SourceInitialized += (_, _) => DarkTitleBar();
        rebuild = _ => { Page.Rebuild(); DarkTitleBar(); };
        ThemeStore.Shared.Rebuild += rebuild;
    }

    public bool IsShown => win.IsVisible;
    public nint Hwnd => new WindowInteropHelper(win).Handle;

    /// focus = false：只显示，不抢键盘（数据副本上的自测用）
    public void Show(bool focus = true)
    {
        win.ShowActivated = focus;
        if (!win.IsVisible) win.Show();
        DarkTitleBar();
        if (focus) { if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); }
    }

    public void Close()
    {
        if (closing) return;
        closing = true;
        win.Close();
    }

    /// 自测用：和点标题栏的 × 一样（走「取消」那条路）
    public void CloseButton() => win.Close();

    /// 选照片（系统的「打开」对话框）
    void PickPhoto()
    {
        var exts = string.Join(";", PhotoDrop.Exts.Select(e => "*" + e));
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Title = Text.One("create.photo.choose").TrimEnd('…', '.'),
            Filter = $"{Text.One("create.photo.drop.formats")}|{exts}",
            Multiselect = false,
        };
        if (d.ShowDialog(win) == true) Model.Load(d.FileName);
    }

    /// 自测用：窗口里的内容自己画一张（不截屏）
    public System.Windows.Media.Imaging.BitmapSource? Render()
    {
        var v = Page.View;
        if (v.ActualWidth < 1) return null;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(v.ActualWidth * 2), (int)Math.Ceiling(v.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return bmp;
    }

    /// 深色时标题栏也是深色
    void DarkTitleBar()
    {
        if (Hwnd == 0) return;
        int on = DP.Dark ? 1 : 0;
        DwmSetWindowAttribute(Hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
        win.Background = DP.B(DP.Canvas);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
}
