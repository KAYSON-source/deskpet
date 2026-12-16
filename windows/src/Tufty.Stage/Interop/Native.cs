using System.Runtime.InteropServices;

namespace Tufty.Stage.Interop;

// Windows 系统调用。只放用得到的，名字照官方文档写，方便查。

[StructLayout(LayoutKind.Sequential)]
public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

[StructLayout(LayoutKind.Sequential)]
public struct SIZE { public int cx, cy; public SIZE(int w, int h) { cx = w; cy = h; } }

[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int Left, Top, Right, Bottom;
    public RECT(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public override readonly string ToString() => $"({Left},{Top})-({Right},{Bottom})";
}

[StructLayout(LayoutKind.Sequential)]
public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

[StructLayout(LayoutKind.Sequential)]
public struct MSG
{
    public nint hwnd;
    public uint message;
    public nint wParam, lParam;
    public uint time;
    public POINT pt;
    public uint lPrivate;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct WNDCLASSEXW
{
    public uint cbSize, style;
    public nint lpfnWndProc;
    public int cbClsExtra, cbWndExtra;
    public nint hInstance, hIcon, hCursor, hbrBackground;
    public char* lpszMenuName, lpszClassName;
    public nint hIconSm;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MONITORINFOEXW
{
    public uint cbSize;
    public RECT rcMonitor, rcWork;
    public uint dwFlags;
    public fixed char szDevice[32];
}

[StructLayout(LayoutKind.Sequential)]
public struct BITMAPINFOHEADER
{
    public uint biSize;
    public int biWidth, biHeight;
    public ushort biPlanes, biBitCount;
    public uint biCompression, biSizeImage;
    public int biXPelsPerMeter, biYPelsPerMeter;
    public uint biClrUsed, biClrImportant;
}

/// 只用到 dmDisplayFrequency（刷新率）。总长 220 字节
[StructLayout(LayoutKind.Explicit, Size = 220, CharSet = CharSet.Unicode)]
public struct DEVMODEW
{
    [FieldOffset(68)] public ushort dmSize;
    [FieldOffset(184)] public uint dmDisplayFrequency;
}

[StructLayout(LayoutKind.Sequential)]
public struct APPBARDATA
{
    public uint cbSize;
    public nint hWnd;
    public uint uCallbackMessage, uEdge;
    public RECT rc;
    public nint lParam;
}

public static unsafe partial class Native
{
    // 窗口样式
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const uint WS_POPUP = 0x80000000, WS_VISIBLE = 0x10000000, WS_OVERLAPPEDWINDOW = 0x00CF0000;
    public const uint WS_EX_LAYERED = 0x00080000, WS_EX_TOOLWINDOW = 0x00000080, WS_EX_TOPMOST = 0x00000008,
        WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x00000020, WS_EX_APPWINDOW = 0x00040000;

    // 消息
    public const uint WM_DESTROY = 0x0002, WM_CLOSE = 0x0010, WM_QUIT = 0x0012, WM_SETCURSOR = 0x0020,
        WM_MOUSEACTIVATE = 0x0021, WM_DISPLAYCHANGE = 0x007E, WM_NCHITTEST = 0x0084, WM_SETTINGCHANGE = 0x001A,
        WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205,
        WM_CAPTURECHANGED = 0x0215, WM_DPICHANGED = 0x02E0, WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014,
        WM_COMMAND = 0x0111, WM_RBUTTONDOWN = 0x0204, WM_POWERBROADCAST = 0x0218, WM_TIMER = 0x0113, WM_USER = 0x0400;
    public const int PBT_APMSUSPEND = 0x4, PBT_APMRESUMEAUTOMATIC = 0x12, PBT_APMRESUMESUSPEND = 0x7;
    public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02;
    public const int SM_CXDOUBLECLK = 36, SM_CYDOUBLECLK = 37, SM_SWAPBUTTON = 23;
    public const int MA_NOACTIVATE = 3;

    // ShowWindow
    public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7, SW_SHOWNA = 8;

    // SetWindowPos
    public static readonly nint HWND_TOP = 0, HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10,
        SWP_SHOWWINDOW = 0x40, SWP_NOOWNERZORDER = 0x200;

    // UpdateLayeredWindow
    public const uint ULW_ALPHA = 0x2;
    public const byte AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;

    // 等待
    public const uint QS_ALLINPUT = 0x04FF, MWMO_INPUTAVAILABLE = 0x4, WAIT_OBJECT_0 = 0, INFINITE = 0xFFFFFFFF;
    public const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x2, TIMER_ALL_ACCESS = 0x1F0003;
    public const uint PM_REMOVE = 0x1;

    // DWM
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14;

    // 屏幕
    public const uint MONITOR_DEFAULTTONEAREST = 2, MONITORINFOF_PRIMARY = 1;
    public const int MDT_EFFECTIVE_DPI = 0;
    public const int ENUM_CURRENT_SETTINGS = -1;

    // 任务栏
    public const uint ABM_GETSTATE = 0x4, ABM_GETTASKBARPOS = 0x5, ABS_AUTOHIDE = 0x1;

    // 菜单
    public const uint MF_STRING = 0, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2, TPM_NONOTIFY = 0x80;

    public const int IDC_ARROW = 32512, IDC_HAND = 32649;

    // DPI
    public static readonly nint DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4;

    public delegate nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam);
    public delegate int MonitorEnumProc(nint hMonitor, nint hdc, RECT* rect, nint data);
    public delegate int EnumWindowsProc(nint hwnd, nint data);

    [DllImport("user32.dll", SetLastError = true)] public static extern ushort RegisterClassExW(WNDCLASSEXW* wc);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern nint CreateWindowExW(uint exStyle, string className, string? windowName, uint style,
        int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)] public static extern int DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern int ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint hwnd, uint cmd);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int UpdateLayeredWindow(nint hwnd, nint hdcDst, POINT* pptDst, SIZE* psize, nint hdcSrc,
        POINT* pptSrc, uint crKey, BLENDFUNCTION* blend, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetLayeredWindowAttributes(nint hwnd, uint* key, byte* alpha, uint* flags);
    [DllImport("user32.dll")] public static extern int PeekMessageW(MSG* msg, nint hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] public static extern int TranslateMessage(MSG* msg);
    [DllImport("user32.dll")] public static extern nint DispatchMessageW(MSG* msg);
    [DllImport("user32.dll")] public static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] public static extern int PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint ms, uint wakeMask, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc proc, nint data);
    [DllImport("user32.dll", SetLastError = true)] public static extern int GetMonitorInfoW(nint monitor, MONITORINFOEXW* info);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern int EnumDisplaySettingsW(string device, int mode, DEVMODEW* dm);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, uint* dpiX, uint* dpiY);
    [DllImport("user32.dll")] public static extern int EnumWindows(EnumWindowsProc proc, nint data);
    [DllImport("user32.dll")] public static extern int IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] public static extern int IsWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern int IsIconic(nint hwnd);
    [DllImport("user32.dll")] public static extern int IsZoomed(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern int PrintWindow(nint hwnd, nint hdc, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(int* state);
    /// SHQueryUserNotificationState 的回答（shellapi.h 的 QUERY_USER_NOTIFICATION_STATE）：
    /// 1 没人在、2 有全屏的程序在跑、3 全屏的 D3D 游戏、4 演示模式、5 平常（能收通知）、6 刚装好的安静期、7 系统的应用在全屏
    public const int QUNS_NOT_PRESENT = 1, QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5, QUNS_QUIET_TIME = 6, QUNS_APP = 7;
    /// 这个回答是不是「全屏 / 演示」
    public static bool IsFullscreenState(int state) => state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;
    [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] static extern int SystemParametersInfoW(uint action, uint param, int* value, uint winIni);
    /// 设置 → 辅助功能 → 视觉效果 → 动画效果（关掉 = Mac 的「减弱动态效果」）
    public static bool ClientAreaAnimation()
    {
        int on = 1;
        return SystemParametersInfoW(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, &on, 0) == 0 || on != 0;
    }
    /// 鼠标指针多大（设置 → 辅助功能 → 鼠标指针和触控 → 大小）：32 = 标准，最大 256
    public static int CursorBaseSize()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors");
            return k?.GetValue("CursorBaseSize") is int v && v >= 32 ? v : 32;
        }
        catch (Exception) { return 32; }
    }
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, uint* pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint hwnd, char* name, int max);
    [DllImport("user32.dll")] public static extern int GetWindowRect(nint hwnd, RECT* r);
    [DllImport("user32.dll")] public static extern int GetCursorPos(POINT* p);
    [DllImport("user32.dll")] public static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseCapture();
    [DllImport("user32.dll")] public static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32.dll")] public static extern nint SetCursor(nint cursor);
    [DllImport("user32.dll")] public static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int AppendMenuW(nint menu, uint flags, nint id, string text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("user32.dll")] public static extern int DestroyMenu(nint menu);
    [DllImport("user32.dll")] public static extern int SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int SetProcessDpiAwarenessContext(nint value);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32.dll")] public static extern int DeleteDC(nint hdc);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint hdc, nint obj);
    [DllImport("gdi32.dll")] public static extern int DeleteObject(nint obj);
    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern nint CreateDIBSection(nint hdc, BITMAPINFOHEADER* info, uint usage, void** bits, nint section, uint offset);

    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint hwnd, int attr, void* value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint hwnd, int attr, void* value, int size);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern nint CreateWaitableTimerExW(nint attrs, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern int SetWaitableTimer(nint timer, long* dueTime, int period, nint completion, nint arg, int resume);
    [DllImport("kernel32.dll")] public static extern int CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? name);

    [DllImport("shell32.dll")] public static extern nint SHAppBarMessage(uint msg, APPBARDATA* data);

    public static int LoWord(nint v) => (short)((long)v & 0xFFFF);
    public static int HiWord(nint v) => (short)(((long)v >> 16) & 0xFFFF);
}
