using System.Runtime.InteropServices;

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
