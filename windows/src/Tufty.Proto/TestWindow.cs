using System.Runtime.InteropServices;
using Tufty.Stage;
using Tufty.Stage.Interop;

namespace Tufty.Proto;

/// 自测自己开的「别的 App 的窗口」（Mac 版自测里的假窗口）：一个普通的空白窗口。
/// 开、挪、最小化、藏起来都只动它自己，而且从不抢焦点（你正在用的窗口不会被换掉）
public sealed unsafe class TestWindow : IDisposable
{
    public nint Hwnd { get; }
    static readonly Native.WndProc Proc = (h, m, w, l) =>
        m == Native.WM_MOUSEACTIVATE ? Native.MA_NOACTIVATE : Native.DefWindowProcW(h, m, w, l);
    static bool registered;
    const string ClassName = "TuftySelfTestWindow";

    /// rect：Windows 屏幕坐标（看得见的外框）
    public TestWindow(RECT rect)
    {
        var inst = Native.GetModuleHandleW(null);
        if (!registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
                    hInstance = inst, hCursor = Native.LoadCursorW(0, Native.IDC_ARROW),
                    hbrBackground = 6,    // COLOR_WINDOW + 1：普通的白底
                    lpszClassName = name,
                };
                Native.RegisterClassExW(&wc);
            }
            registered = true;
        }
        // WS_EX_NOACTIVATE：它出现、被挪动时都不会变成前台窗口
        Hwnd = Native.CreateWindowExW(Native.WS_EX_NOACTIVATE | Native.WS_EX_APPWINDOW, ClassName, "Tufty 自测窗口（几秒后自己关掉）",
            Native.WS_OVERLAPPEDWINDOW, rect.Left, rect.Top, rect.Width, rect.Height, 0, 0, inst, 0);
        MoveTo(rect);
        Native.SetWindowPos(Hwnd, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }

    /// 窗口四周有一圈看不见的拖拽边：算出来，让「看得见的外框」正好是 rect
    public void MoveTo(RECT rect)
    {
        RECT outer, visible;
        Native.GetWindowRect(Hwnd, &outer);
        if (Native.DwmGetWindowAttribute(Hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, &visible, sizeof(RECT)) != 0) visible = outer;
        int l = visible.Left - outer.Left, t = visible.Top - outer.Top, r = outer.Right - visible.Right, b = outer.Bottom - visible.Bottom;
        Native.SetWindowPos(Hwnd, 0, rect.Left - l, rect.Top - t, rect.Width + l + r, rect.Height + t + b,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
    }

    public RECT Visible
    {
        get
        {
            RECT r;
            if (Native.DwmGetWindowAttribute(Hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof(RECT)) != 0) Native.GetWindowRect(Hwnd, &r);
            return r;
        }
    }

    public void BringToFront() =>
        Native.SetWindowPos(Hwnd, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    public void Minimize() => Native.ShowWindow(Hwnd, Native.SW_SHOWMINNOACTIVE);
    public void Restore() => Native.ShowWindow(Hwnd, Native.SW_SHOWNOACTIVATE);

    /// 「藏起来」：Windows 把别的虚拟桌面上的窗口就是这样藏起来的（cloak）
    public void Cloak(bool on)
    {
        int v = on ? 1 : 0;
        Native.DwmSetWindowAttribute(Hwnd, Native.DWMWA_CLOAK, &v, sizeof(int));
    }

    public void Dispose() => Native.DestroyWindow(Hwnd);
}
