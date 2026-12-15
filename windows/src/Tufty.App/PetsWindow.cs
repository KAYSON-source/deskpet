using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

/// 「我的桌宠」窗口（和 Mac 版 DPPetsWindow 一样）：普通窗口（能切到别的程序再切回来），关掉不销毁，下次打开还是它。
/// Esc：在详情页就回卡片墙（正在改名时 Esc 只取消改名）
sealed class PetsWindow
{
    readonly PetsModel model;
    public readonly PetsPage Page;
    Window? win;

    public PetsWindow(PetsModel model)
    {
        this.model = model;
        Page = new PetsPage(model);
        ThemeStore.Shared.Rebuild += _ => { Page.Rebuild(); DarkTitleBar(); };
    }

    public bool IsShown => win?.IsVisible == true;
    /// 存盘、选文件对话框挂在它上面
    public Window? Window => win;
    public nint Hwnd => win == null ? 0 : new WindowInteropHelper(win).Handle;

    /// 打开（已经开着就拿到前面）。带 id 直接进那只的详情，null = 卡片墙。
    /// focus = false：只显示，不抢键盘（数据副本上的自测用）
    public void Show(Guid? open, bool focus = true)
    {
        win ??= Make();
        model.Open(open);
        win.ShowActivated = focus;
        if (!win.IsVisible) win.Show();
        DarkTitleBar();
        if (focus) { if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); }
    }

    public void Close() => win?.Close();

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

    Window Make()
    {
        var w = new Window
        {
            Title = Text.One("pets.window.title"),
            Width = 760, Height = 600, MinWidth = 600, MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,     // 第一次在屏幕正中；以后关了再开还在原处
            Content = Page.View,
            UseLayoutRounding = true,
            AllowDrop = true,
        };
        // 拖桌宠包进来：只认 .tufty（和以前的 .deskpet），别的不接
        static string? PackIn(DragEventArgs e) =>
            e.Data.GetData(DataFormats.FileDrop) is string[] files ? files.FirstOrDefault(ShareRules.IsPackFile) : null;
        w.DragEnter += (_, e) => { bool ok = PackIn(e) != null; e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None; model.SetDropping(ok); e.Handled = true; };
        w.DragOver += (_, e) => { e.Effects = PackIn(e) != null ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        w.DragLeave += (_, _) => model.SetDropping(false);
        w.Drop += (_, e) =>
        {
            model.SetDropping(false);
            if (PackIn(e) is { } path) model.Perform(new PetAction.ImportFile(path));
            e.Handled = true;
        };
        System.Windows.Media.TextOptions.SetTextFormattingMode(w, System.Windows.Media.TextFormattingMode.Display);
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Page.IsEditing) return;
            if (Page.CloseCard()) { e.Handled = true; return; }
            if (model.OpenId != null) { model.Open(null); e.Handled = true; }
        };
        // 关掉只是藏起来（下次打开位置、大小不变）
        w.Closing += (_, e) =>
        {
            e.Cancel = true;
            Page.CancelEditing();
            Page.CommitPersona();
            w.Hide();
        };
        w.SourceInitialized += (_, _) => DarkTitleBar();
        return w;
    }

    /// 深色时标题栏也是深色（Windows 10 2004 起支持）
    void DarkTitleBar()
    {
        if (Hwnd == 0) return;
        int on = DP.Dark ? 1 : 0;
        DwmSetWindowAttribute(Hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
        if (win != null) win.Background = DP.B(DP.Canvas);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
}
