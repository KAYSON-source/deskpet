using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Tufty.Stage;
using Tufty.UI;

namespace Tufty.App;

/// 聊天输入框的窗口（和 Mac 版 DPChatWindow 一样）：贴在桌宠身边、跟着它走；不在任务栏；
/// Esc、点别处都收起。打开时拿到键盘（中文输入法照常用）。测试副本只显示、不抢焦点
sealed class ChatWindow
{
    /// 四周留给阴影的透明边
    public const double Pad = 16;
    readonly Window win;
    readonly Border holder;
    public readonly ChatModel Model;
    public readonly ChatBox Box;
    /// 上次摆的位置对着的桌宠身体（桌面坐标，y 朝上）
    Stage.Box anchor;
    internal Stage.Box Anchor => anchor;
    bool closed;

    public ChatWindow(ChatModel model)
    {
        Model = model;
        Box = new ChatBox(model);
        Box.View.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.2, BlurRadius = 20, ShadowDepth = 5, Direction = 270 };
        holder = new Border { Padding = new Thickness(Pad), Child = Box.View };
        win = new Window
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
        TextOptions.SetTextFormattingMode(win, TextFormattingMode.Display);
        win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Model.OnClose(); e.Handled = true; } };
        // 点了别处（别的程序、桌面、桌宠）：收起
        win.Deactivated += (_, _) => { if (win.IsVisible && !closed) Model.OnClose(); };
        // 多了一行小字：高度跟着变
        win.SizeChanged += (_, _) => { if (win.IsVisible) Place(); };
    }

    public bool IsShown => win.IsVisible;
    public bool IsActive => win.IsActive;
    public nint Hwnd => new WindowInteropHelper(win).Handle;

    /// 窗口在屏幕上的位置（物理像素，y 朝下）
    public Rect Pixels { get; private set; }

    /// 在桌宠身边弹出来。focus = false：只显示，不接收键盘（数据副本自测用）
    public void Show(Stage.Box body, bool focus)
    {
        anchor = body;
        win.ShowActivated = focus;
        win.Opacity = 0;
        win.Show();
        Place();
        win.Opacity = 1;
        if (focus)
        {
            win.Activate();
            // 光标直接放进输入框（不用先点一下）
            win.Dispatcher.BeginInvoke(() => Box.FocusInput(), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    /// 桌宠动了（被拖走、掉下来）：跟过去
    public void Follow(Stage.Box body)
    {
        if (!win.IsVisible || body == anchor) return;
        anchor = body;
        Place();
    }

    /// 收起（这个窗口不再用：下次打开另做一个）
    public void Close()
    {
        if (closed) return;
        closed = true;
        win.Close();
    }

    /// 自测用：输入框自己画一张（不截屏）
    public System.Windows.Media.Imaging.BitmapSource? Render()
    {
        holder.UpdateLayout();
        if (holder.ActualWidth < 1) return null;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(holder.ActualWidth * 2), (int)Math.Ceiling(holder.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(holder);
        bmp.Freeze();
        return bmp;
    }

    /// 摆在桌宠右边（放不下就左边），竖着对准它身子中间，不出屏幕
    void Place()
    {
        var h = Hwnd;
        if (h == 0) return;
        // 桌面坐标（y 朝上）→ 屏幕像素（y 朝下）
        var body = new Rect(anchor.MinX, -anchor.MaxY, anchor.Width, anchor.Height);
        var pt = new POINT { X = (int)body.X + (int)(body.Width / 2), Y = (int)body.Y + (int)(body.Height / 2) };
        var mon = MonitorFromPoint(pt, 2);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(mon, ref mi);
        GetDpiForMonitor(mon, 0, out uint dpi, out _);
        double k = dpi / 96.0;
        var work = new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top);
        var f = ChatBox.Frame(new Size(win.ActualWidth * k, win.ActualHeight * k), body, work, Pad * k, k);
        if (Pixels == f) return;
        Pixels = f;
        SetWindowPos(h, -1 /* HWND_TOPMOST */, (int)f.X, (int)f.Y, 0, 0, 0x0001 /* NOSIZE */ | 0x0010 /* NOACTIVATE */);
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint mon, ref MONITORINFO mi);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint mon, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
}
