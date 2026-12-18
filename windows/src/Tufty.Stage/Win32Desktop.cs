using System.Diagnostics;
using SkiaSharp;
using Tufty.Stage.Interop;

namespace Tufty.Stage;

/// 真的 Windows 桌面：屏幕、鼠标、别的窗口（只读位置大小，不读内容）、桌宠的透明窗口
public sealed unsafe class Win32Desktop : IDesktop
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    List<ScreenInfo> screens = global::Tufty.Stage.Screens.Read();
    readonly uint me = (uint)Environment.ProcessId;

    public IReadOnlyList<ScreenInfo> Screens => screens;

    /// 重新读一遍屏幕（接上拔掉显示器、改缩放、任务栏挪了、自动隐藏）。变了返回 true
    public bool RefreshScreens() => RefreshScreens(out _);

    // 枚举失败时舞台仍保留上一帧，但不能再按旧屏幕列表发起召回。
    public bool RefreshScreens(out bool available)
    {
        var now = global::Tufty.Stage.Screens.Read();
        available = now.Count > 0;
        if (now.Count > 0 && now.SequenceEqual(screens)) return false;
        if (now.Count > 0) screens = now;
        return true;
    }

    public Vec? Cursor => ReadCursor();

    internal static Vec? DecodeCursor(int result, POINT point) =>
        result == 0 ? null : Box.FromScreen(point);

    public static Vec? ReadCursor()
    {
        POINT point = default;
        int result = Native.GetCursorPos(&point);
        return DecodeCursor(result, point);
    }

    public bool MouseButtonDown =>
        (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0 || (Native.GetAsyncKeyState(Native.VK_RBUTTON) & 0x8000) != 0;

    public IReadOnlyList<PlatformFinder.Win> Windows(IReadOnlySet<nint> alsoOwn) => DesktopWindows.Read(alsoOwn);

    public Box? FrameOf(nint window, IReadOnlySet<nint> alsoOwn) => DesktopWindows.FrameOf(window, alsoOwn);

    /// 系统自己说的「全屏」：有全屏的程序在跑、全屏游戏、演示模式（「请勿打扰」看的也是它）。
    /// 不自己拿窗口大小比：任务栏自动隐藏时，普通的最大化窗口也正好盖满屏幕，会被当成全屏
    public Box? FullscreenScreen()
    {
        int state = 0;
        if (Native.SHQueryUserNotificationState(&state) != 0) return null;
        if (!Native.IsFullscreenState(state)) return null;
        nint h = Native.GetForegroundWindow();
        nint mon = h != 0 ? Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST) : 0;
        return screens.FirstOrDefault(sc => sc.Handle == mon)?.Frame ?? screens.FirstOrDefault()?.Frame;
    }

    public TaskbarInfo? Taskbar => global::Tufty.Stage.Taskbar.Read() is var (edge, _, autoHide) ? new TaskbarInfo(edge, autoHide) : null;

    public double Now => clock.Elapsed.TotalSeconds;
    public DateTimeOffset Clock => DateTimeOffset.Now;

    public IPetWindow CreateWindow(IPetWindowEvents events) => new Win32PetWindow(events, this);
}

/// 桌宠住的透明窗口（分层窗口）：鼠标点在身子上才收到，点它不抢焦点。
/// 只收真的鼠标；自测不发假的鼠标事件，直接调桌宠的方法
public sealed unsafe class Win32PetWindow : IPetWindow
{
    readonly IPetWindowEvents events;
    readonly Win32Desktop desk;
    readonly LayeredWindow win;
    bool dragging, clickThrough, visible;
    int left, top;
    double lastDown = double.NegativeInfinity;
    Vec lastDownAt;

    internal Win32PetWindow(IPetWindowEvents events, Win32Desktop desk)
    {
        this.events = events;
        this.desk = desk;
        win = new LayeredWindow(OnMessage);
        if (events is IFileDrops drops) AcceptsFiles = FileDropTarget.Register(win.Hwnd, drops);
    }

    /// 能把文件拖给它（桌宠的窗口才有；食物的没有）
    public bool AcceptsFiles { get; }

    public nint Handle => win.Hwnd;
    public SKCanvas BeginFrame(int width, int height) => win.BeginFrame(width, height);

    public void Present(int l, int t)
    {
        left = l; top = t;
        win.Present(l, t);
    }

    public void Show() { visible = true; win.Show(); }
    public void Raise() => Native.SetWindowPos(win.Hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    public void Hide() { visible = false; win.Hide(); }
    public bool Visible => visible;
    public Box Frame => Box.FromScreen(left, top, left + win.Width, top + win.Height);

    /// 点得穿：加上 WS_EX_TRANSPARENT（鼠标完全不理这个窗口，气泡上也点得穿）
    public bool ClickThrough
    {
        get => clickThrough;
        set
        {
            if (value == clickThrough) return;
            clickThrough = value;
            long ex = Native.GetWindowLongPtrW(win.Hwnd, Native.GWL_EXSTYLE);
            ex = value ? ex | Native.WS_EX_TRANSPARENT : ex & ~(long)Native.WS_EX_TRANSPARENT;
            Native.SetWindowLongPtrW(win.Hwnd, Native.GWL_EXSTYLE, (nint)ex);
        }
    }

    /// 现在这一帧的像素（自测出图用：只截自己画的东西）
    public SKImage? Snapshot() => win.Width > 0 ? win.Snapshot() : null;

    Vec? CursorNow() => desk.Cursor is { } p && RecallTarget.PointerScreen(desk.Screens, p) != null ? p : null;

    nint? OnMessage(nint hwnd, uint msg, nint wp, nint lp)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;                        // 点它不抢焦点
            case Native.WM_LBUTTONDOWN:
            {
                if (CursorNow() is not { } p) { lastDown = double.NegativeInfinity; return 0; }
                double now = desk.Now;
                // 双击：两下离得近、间隔在系统设定的双击时间里（第二下不再算拖 / 戳）
                bool dbl = now - lastDown <= Native.GetDoubleClickTime() / 1000.0
                           && Math.Abs(p.X - lastDownAt.X) <= Native.GetSystemMetrics(Native.SM_CXDOUBLECLK) / 2
                           && Math.Abs(p.Y - lastDownAt.Y) <= Native.GetSystemMetrics(Native.SM_CYDOUBLECLK) / 2;
                lastDown = dbl ? double.NegativeInfinity : now;
                lastDownAt = p;
                if (dbl) { events.DoubleClick(p); return 0; }
                dragging = true;
                Native.SetCapture(hwnd);
                events.MouseDown(p);
                return 0;
            }
            case Native.WM_MOUSEMOVE when dragging:
                if (CursorNow() is { } moved) events.MouseMoved(moved);
                return 0;
            case Native.WM_LBUTTONUP when dragging:
                dragging = false;
                Native.ReleaseCapture();
                if (CursorNow() is { } up) events.MouseUp(up);
                else { lastDown = double.NegativeInfinity; events.MouseLost(); }
                return 0;
            case Native.WM_CAPTURECHANGED when dragging:
                dragging = false;
                events.MouseLost();
                return 0;
            case Native.WM_RBUTTONUP:
                if (CursorNow() is { } right) events.RightClick(right);
                return 0;
            case Native.WM_DPICHANGED:
                return 0;                                           // 大小我们自己管（跟着脚下那块屏幕平滑变），不用系统建议的
        }
        return null;
    }

    public void Dispose()
    {
        if (AcceptsFiles) FileDropTarget.Revoke(win.Hwnd);
        win.Dispose();
    }
}
