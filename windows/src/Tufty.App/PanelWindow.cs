using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Tufty.UI;

namespace Tufty.App;

/// 点托盘爪印弹出来的面板窗口（和 Mac 版 DPMenuPanelWindow 一样）：贴着任务栏、在爪印旁边；
/// 点别的地方、按 Esc、再点一次爪印都会收起
sealed class PanelWindow
{
    /// 面板四周留给阴影的透明边（和 Mac 一样）
    public const double Pad = 22;
    /// 离任务栏多远（和 Mac 离菜单栏一样 6 点）
    const double Gap = 6;
    readonly PanelModel model;
    Window? win;
    Border? holder;
    DateTime autoClosedAt = DateTime.MinValue;
    /// 收起来了（App 用来停掉刷新）
    public Action? OnClose;

    public PanelWindow(PanelModel model)
    {
        this.model = model;
        model.Changed += Rebuild;
        ThemeStore.Shared.Rebuild += _ => Rebuild();
    }

    public bool IsShown => win?.IsVisible == true;
    /// 刚因为「点了别处」收起来（不到 0.4 秒）。点托盘爪印时会先触发这个，
    /// 爪印自己的点击紧跟着到：这时应该保持收起，而不是又打开
    public bool JustAutoClosed => (DateTime.UtcNow - autoClosedAt).TotalSeconds < 0.4;
    public nint Hwnd => win == null ? 0 : new WindowInteropHelper(win).Handle;
    /// 面板本身（不算阴影边）在屏幕上的位置，物理像素
    public Rect PanelPixels { get; private set; }

    /// 在托盘爪印（屏幕上 x, y，物理像素）旁边弹出来。
    /// focus = false：只显示、不抢焦点（数据副本上的自测用；也就不会因为「点了别处」自己收起）
    public void Show(int x, int y, bool focus = true)
    {
        win ??= Make();
        Rebuild();
        win.ShowActivated = focus;
        win.Opacity = 0;
        win.Show();
        Place(x, y);
        win.Opacity = 1;
        if (focus) win.Activate();
    }

    public void Close()
    {
        if (win is not { IsVisible: true }) return;
        win.Hide();
        OnClose?.Invoke();
    }

    /// 自测用：面板自己画一张（不截屏）
    public System.Windows.Media.Imaging.BitmapSource? Render()
    {
        if (holder == null || holder.ActualWidth < 1) return null;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(holder.ActualWidth * 2), (int)Math.Ceiling(holder.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(holder);
        bmp.Freeze();
        return bmp;
    }

    Window Make()
    {
        holder = new Border { Padding = new Thickness(Pad) };
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            SizeToContent = SizeToContent.WidthAndHeight,
            Content = holder,
            Title = "Tufty",
            UseLayoutRounding = true,
        };
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        // 点了别的地方（别的程序、桌面、任务栏、桌宠）：收起
        w.Deactivated += (_, _) =>
        {
            if (!w.IsVisible) return;
            autoClosedAt = DateTime.UtcNow;
            Close();
        };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        // 内容变了，高度跟着变：底边（贴任务栏那边）不动
        w.SizeChanged += (_, e) => { if (w.IsVisible && e.HeightChanged && lastAnchor is { } a) Place(a.X, a.Y); };
        return w;
    }

    void Rebuild()
    {
        if (holder == null) return;
        var panel = PanelView.Build(model, translucent: false);
        panel.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.22, BlurRadius = 32, ShadowDepth = 8, Direction = 270 };
        holder.Child = panel;
    }

    (int X, int Y)? lastAnchor;

    /// 放到爪印旁边：任务栏在下面就放在它上面，在上面就放下面，在左右就放旁边；不出这块屏幕的可用范围
    void Place(int x, int y)
    {
        if (win == null) return;
        lastAnchor = (x, y);
        var h = new WindowInteropHelper(win).Handle;
        var mon = MonitorFromPoint(new POINT { X = x, Y = y }, 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(mon, ref mi);
        GetDpiForMonitor(mon, 0, out uint dpi, out _);
        double k = dpi / 96.0;
        var work = mi.rcWork;
        double w = win.ActualWidth * k, ht = win.ActualHeight * k, pad = Pad * k, gap = Gap * k;
        // 面板本身（不算阴影边）的左上角
        double pw = w - 2 * pad, ph = ht - 2 * pad;
        double px = x - pw / 2, py;
        if (y >= work.Bottom) py = work.Bottom - gap - ph;                 // 任务栏在下面（最常见）
        else if (y < work.Top) py = work.Top + gap;                         // 在上面
        else
        {
            py = y - ph / 2;                                                // 在左右：竖着居中在爪印旁边
            px = x < work.Left ? work.Left + gap : x >= work.Right ? work.Right - gap - pw : px;
        }
        px = Math.Clamp(px, work.Left + 8 * k, work.Right - pw - 8 * k);
        py = Math.Clamp(py, work.Top + 8 * k, Math.Max(work.Top + 8 * k, work.Bottom - ph - 8 * k));
        PanelPixels = new Rect(px, py, pw, ph);
        SetWindowPos(h, -1 /* HWND_TOPMOST */, (int)Math.Round(px - pad), (int)Math.Round(py - pad), 0, 0, 0x0001 /* NOSIZE */ | 0x0010 /* NOACTIVATE */);
    }

    /// 主屏幕的可用范围（不含任务栏），物理像素：左、上、右、下
    public static (int Left, int Top, int Right, int Bottom) PrimaryWork()
    {
        var mon = MonitorFromPoint(new POINT(), 1 /* PRIMARY */);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(mon, ref mi);
        return (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
    }

    // MARK: 系统接口

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint mon, ref MONITORINFO mi);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint mon, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
}
