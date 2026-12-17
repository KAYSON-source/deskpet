using System.Runtime.InteropServices;
using Tufty.Stage.Interop;

namespace Tufty.App;

/// 托盘图标、全局快捷键、只开一个用到的系统调用
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
unsafe struct NOTIFYICONDATAW
{
    public uint cbSize;
    public nint hWnd;
    public uint uID, uFlags, uCallbackMessage;
    public nint hIcon;
    public fixed char szTip[128];
    public uint dwState, dwStateMask;
    public fixed char szInfo[256];
    public uint uVersion;
    public fixed char szInfoTitle[64];
    public uint dwInfoFlags;
    public Guid guidItem;
    public nint hBalloonIcon;
}

/// 托盘图标是哪一个（找它在屏幕上的位置用）
[StructLayout(LayoutKind.Sequential)]
struct NOTIFYICONIDENTIFIER
{
    public uint cbSize;
    public nint hWnd;
    public uint uID;
    public Guid guidItem;
}

[StructLayout(LayoutKind.Sequential)]
struct ICONINFO
{
    public int fIcon;
    public uint xHotspot, yHotspot;
    public nint hbmMask, hbmColor;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct MENUITEMINFOW
{
    public uint cbSize, fMask, fType, fState, wID;
    public nint hSubMenu, hbmpChecked, hbmpUnchecked;
    public nuint dwItemData;
    public char* dwTypeData;
    public uint cch;
    public nint hbmpItem;
}

static unsafe class AppNative
{
    public const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_SHOWTIP = 0x80;
    public const uint NOTIFYICON_VERSION_4 = 4;
    /// 版本 4 的托盘回调：lParam 低 16 位是什么事
    public const int NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401, WM_CONTEXTMENU = 0x7B;
    public const uint WM_HOTKEY = 0x0312, WM_APP = 0x8000;
    public const int SM_CXSMICON = 49;
    public const uint MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_SEPARATOR = 0x800, TPM_BOTTOMALIGN = 0x20, TPM_RIGHTALIGN = 0x8;

    public const uint MF_POPUP = 0x10, MIIM_STATE = 0x1, MIIM_FTYPE = 0x100, MIIM_BITMAP = 0x80, MFT_RADIOCHECK = 0x200;
    public const int SM_CXMENUCHECK = 71;
    [DllImport("user32.dll")] public static extern int GetMenuItemInfoW(nint menu, uint item, int byPosition, MENUITEMINFOW* info);
    [DllImport("user32.dll")] public static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] public static extern int SetMenuItemInfoW(nint menu, uint item, int byPosition, MENUITEMINFOW* info);

    [DllImport("shell32.dll")] public static extern int Shell_NotifyIconW(uint msg, NOTIFYICONDATAW* data);
    [DllImport("user32.dll", SetLastError = true)] public static extern int RegisterHotKey(nint hwnd, int id, uint mods, uint vk);
    public const uint WM_COPYDATA = 0x004A;
    [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public nint dwData; public int cbData; public nint lpData; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string cls, string title);
    [DllImport("user32.dll")] public static extern nint SendMessageTimeoutW(nint h, uint msg, nint wp, COPYDATASTRUCT* lp, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern int AllowSetForegroundWindow(uint pid);

    [DllImport("shell32.dll")] public static extern int Shell_NotifyIconGetRect(NOTIFYICONIDENTIFIER* id, RECT* rect);

    /// 把桌宠包的路径交给已经在跑的那个 Tufty（同一份数据的）。交到了返回 true
    public static bool ForwardOpen(string dataRoot, string path) => Forward(dataRoot, TrayWindow.CopyDataTag, path);

    /// 又双击了一次：叫已经在跑的那个露面（叫出桌宠、打开托盘面板）。交到了返回 true
    public static bool ForwardShow(string dataRoot) => Forward(dataRoot, TrayWindow.ShowTag, "show");

    static bool Forward(string dataRoot, nint tag, string text)
    {
        nint h = FindWindowW("TuftyTray", TrayWindow.TitleFor(dataRoot));
        if (h == 0) return false;
        if (GetWindowThreadProcessId(h, out uint pid) != 0) AllowSetForegroundWindow(pid);    // 让它能把窗口拿到前面
        fixed (char* p = text)
        {
            var cd = new COPYDATASTRUCT { dwData = tag, cbData = text.Length * 2, lpData = (nint)p };
            return SendMessageTimeoutW(h, WM_COPYDATA, 0, &cd, 0x0002 /* SMTO_ABORTIFHUNG */, 5000, out nint r) != 0 && r == 1;
        }
    }
    [DllImport("user32.dll")] public static extern int UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] public static extern nint CreateIconIndirect(ICONINFO* info);
    [DllImport("user32.dll")] public static extern int DestroyIcon(nint icon);
    [DllImport("user32.dll")] public static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    [DllImport("gdi32.dll")] public static extern nint CreateBitmap(int w, int h, uint planes, uint bits, void* data);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern nint CreateMutexW(nint attrs, int owner, string name);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint h);
    public const int ERROR_ALREADY_EXISTS = 183, ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

    /// 把字写进定长的字符数组（多的截掉）
    public static void Put(char* dst, int size, string s)
    {
        int n = Math.Min(s.Length, size - 1);
        for (int i = 0; i < n; i++) dst[i] = s[i];
        dst[n] = '\0';
    }
}
