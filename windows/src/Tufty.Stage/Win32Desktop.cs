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
    public bool RefreshScreens()
    {
        var now = global::Tufty.Stage.Screens.Read();
        if (now.Count > 0 && now.SequenceEqual(screens)) return false;
        if (now.Count > 0) screens = now;
        return true;
    }

    public Vec Cursor { get { POINT p; Native.GetCursorPos(&p); return Box.FromScreen(p); } }

    public bool MouseButtonDown =>
        (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0 || (Native.GetAsyncKeyState(Native.VK_RBUTTON) & 0x8000) != 0;

    public IReadOnlyList<PlatformFinder.Win> Windows(IReadOnlySet<nint> alsoOwn) => DesktopWindows.Read(alsoOwn);

    public Box? FrameOf(nint window, IReadOnlySet<nint> alsoOwn) => DesktopWindows.FrameOf(window, alsoOwn);

    static readonly HashSet<string> NotApps = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    public Box? ForegroundFrame()
    {
        nint h = Native.GetForegroundWindow();
        if (h == 0 || Native.IsWindowVisible(h) == 0 || Native.IsIconic(h) != 0) return null;
        uint pid = 0;
        Native.GetWindowThreadProcessId(h, &pid);
        if (pid == me) return null;
        char* cls = stackalloc char[64];
        int n = Native.GetClassNameW(h, cls, 64);
        if (n > 0 && NotApps.Contains(new string(cls, 0, n))) return null;
        RECT r;
        if (Native.GetWindowRect(h, &r) == 0) return null;
        return Box.FromScreen(r);
    }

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
    POINT lastDownAt;

    internal Win32PetWindow(IPetWindowEvents events, Win32Desktop desk)
    {
        this.events = events;
        this.desk = desk;
        win = new LayeredWindow(OnMessage);
    }

    public nint Handle => win.Hwnd;
    public SKCanvas BeginFrame(int width, int height) => win.BeginFrame(width, height);

    public void Present(int l, int t)
    {
        left = l; top = t;
        win.Present(l, t);
    }

    public void Show() { visible = true; win.Show(); }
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

    static Vec CursorNow() { POINT p; Native.GetCursorPos(&p); return Box.FromScreen(p); }

    nint? OnMessage(nint hwnd, uint msg, nint wp, nint lp)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;                        // 点它不抢焦点
            case Native.WM_LBUTTONDOWN:
            {
                POINT p; Native.GetCursorPos(&p);
                double now = desk.Now;
                // 双击：两下离得近、间隔在系统设定的双击时间里（第二下不再算拖 / 戳）
                bool dbl = now - lastDown <= Native.GetDoubleClickTime() / 1000.0
                           && Math.Abs(p.X - lastDownAt.X) <= Native.GetSystemMetrics(Native.SM_CXDOUBLECLK) / 2
                           && Math.Abs(p.Y - lastDownAt.Y) <= Native.GetSystemMetrics(Native.SM_CYDOUBLECLK) / 2;
                lastDown = dbl ? double.NegativeInfinity : now;
                lastDownAt = p;
                if (dbl) { events.DoubleClick(Box.FromScreen(p)); return 0; }
                dragging = true;
                Native.SetCapture(hwnd);
                events.MouseDown(Box.FromScreen(p));
                return 0;
            }
            case Native.WM_MOUSEMOVE when dragging:
                events.MouseMoved(CursorNow());
                return 0;
            case Native.WM_LBUTTONUP when dragging:
                dragging = false;
                Native.ReleaseCapture();
                events.MouseUp(CursorNow());
                return 0;
            case Native.WM_CAPTURECHANGED when dragging:
                dragging = false;
                events.MouseLost();
                return 0;
            case Native.WM_RBUTTONUP:
                events.RightClick(CursorNow());
                return 0;
            case Native.WM_DPICHANGED:
                return 0;                                           // 大小我们自己管（跟着脚下那块屏幕平滑变），不用系统建议的
        }
        return null;
    }

    public void Dispose() => win.Dispose();
}
