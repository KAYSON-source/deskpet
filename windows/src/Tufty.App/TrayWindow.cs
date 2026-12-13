using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkiaSharp;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;

namespace Tufty.App;

/// 托盘里的一项菜单（null 文字 = 分隔线）
sealed record TrayItem(int Id, string? Text, bool Checked = false, bool Enabled = true)
{
    public static TrayItem Separator => new(0, null);
}

/// 一个看不见的窗口：任务栏右下角的托盘图标、全局快捷键，还有系统的通知（睡眠 / 醒来、屏幕变了、任务栏重启了、深浅色换了）都交给它。
/// 照着 Mac 版菜单栏图标（AppDelegate.statusItem）做：爪印图标，隐藏时变淡
sealed unsafe class TrayWindow : IDisposable
{
    const string ClassName = "TuftyTray";
    const uint TrayCallback = AppNative.WM_APP + 1;
    const uint TrayId = 1;
    const int HotKeyId = 1;

    public nint Hwnd { get; }
    readonly Native.WndProc proc;
    /// 资源管理器重启后任务栏会发这个消息：托盘图标要重新放
    readonly uint taskbarCreated = AppNative.RegisterWindowMessageW("TaskbarCreated");
    nint icon;
    bool added, dimmed;
    string tip = "Tufty";

    /// 左键 / 右键点了托盘图标：屏幕上的位置（Windows 坐标）
    public Action<int, int>? Clicked;
    public Action? HotKeyPressed;
    public Action? WillSleep, DidWake, DisplayChanged;

    public TrayWindow()
    {
        proc = Proc;
        var inst = Native.GetModuleHandleW(null);
        fixed (char* name = ClassName)
        {
            var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = inst, lpszClassName = name };
            Native.RegisterClassExW(&wc);
        }
        // 普通的顶层窗口（从不显示）：只有顶层窗口才收得到睡眠、屏幕变化、任务栏重启这些广播
        Hwnd = Native.CreateWindowExW(Native.WS_EX_TOOLWINDOW, ClassName, "Tufty", Native.WS_POPUP, 0, 0, 0, 0, 0, 0, inst, 0);
    }

    // MARK: 托盘图标

    /// 放上 / 更新托盘图标。dim：桌宠全隐藏着（图标变淡）
    public bool Show(bool dim, string tooltip)
    {
        dimmed = dim;
        tip = tooltip;
        MakeIcon();
        var d = Data(AppNative.NIF_ICON | AppNative.NIF_TIP | AppNative.NIF_SHOWTIP | AppNative.NIF_MESSAGE);
        if (added) return AppNative.Shell_NotifyIconW(AppNative.NIM_MODIFY, &d) != 0;
        if (AppNative.Shell_NotifyIconW(AppNative.NIM_ADD, &d) == 0) return false;
        d.uVersion = AppNative.NOTIFYICON_VERSION_4;
        AppNative.Shell_NotifyIconW(AppNative.NIM_SETVERSION, &d);
        added = true;
        return true;
    }

    public bool IconShown => added;
    public bool Dimmed => dimmed;
    public string Tooltip => tip;

    NOTIFYICONDATAW Data(uint flags)
    {
        var d = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = Hwnd, uID = TrayId, uFlags = flags, uCallbackMessage = TrayCallback, hIcon = icon };
        AppNative.Put(d.szTip, 128, tip);
        return d;
    }

    void Remove()
    {
        if (!added) return;
        var d = Data(0);
        AppNative.Shell_NotifyIconW(AppNative.NIM_DELETE, &d);
        added = false;
    }

    /// 任务栏是浅色的（白底黑字）
    static bool LightTaskbar() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is int v && v == 1;

    /// 托盘图标的图（自测出图用）
    public static SKImage PawImage(int px, bool light, bool dim)
    {
        using var s = SKSurface.Create(new SKImageInfo(px, px, SKColorType.Bgra8888, SKAlphaType.Premul));
        Paw.Draw(s.Canvas, px, light ? new SKColor(0x1A, 0x1A, 0x1A) : SKColors.White, dim ? 0.42f : 1f);
        return s.Snapshot();
    }

    void MakeIcon()
    {
        int px = AppNative.GetSystemMetricsForDpi(AppNative.SM_CXSMICON, AppNative.GetDpiForSystem());
        if (px <= 0) px = 16;
        using var img = PawImage(px, LightTaskbar(), dimmed);
        using var bmp = SKBitmap.FromImage(img);
        var bi = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = px, biHeight = -px, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint dc = Native.GetDC(0);
        nint color = Native.CreateDIBSection(dc, &bi, 0, &bits, 0, 0);
        Native.ReleaseDC(0, dc);
        Buffer.MemoryCopy((void*)bmp.GetPixels(), bits, px * px * 4, px * px * 4);
        nint mask = AppNative.CreateBitmap(px, px, 1, 1, null);
        var ii = new ICONINFO { fIcon = 1, hbmMask = mask, hbmColor = color };
        nint next = AppNative.CreateIconIndirect(&ii);
        Native.DeleteObject(color);
        Native.DeleteObject(mask);
        if (icon != 0) AppNative.DestroyIcon(icon);
        icon = next;
    }

    // MARK: 菜单

    /// 弹出菜单，返回点了哪一项（0 = 没点）。会一直等到菜单关掉
    public int ShowMenu(IReadOnlyList<TrayItem> items, int x, int y)
    {
        var m = Native.CreatePopupMenu();
        foreach (var i in items)
        {
            if (i.Text == null) { Native.AppendMenuW(m, AppNative.MF_SEPARATOR, 0, ""); continue; }
            uint f = Native.MF_STRING | (i.Checked ? AppNative.MF_CHECKED : 0) | (i.Enabled ? 0 : AppNative.MF_GRAYED);
            Native.AppendMenuW(m, f, i.Id, i.Text);
        }
        Native.SetForegroundWindow(Hwnd);              // 你点了托盘图标才弹；不这样点菜单外面它不会关
        int cmd = Native.TrackPopupMenu(m, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY | AppNative.TPM_BOTTOMALIGN, x, y, 0, Hwnd, 0);
        Native.PostMessageW(Hwnd, 0, 0, 0);            // 系统要求：弹完菜单发个空消息，菜单才能正常收起
        Native.DestroyMenu(m);
        return cmd;
    }

    // MARK: 全局快捷键

    /// 注册（换成）这个快捷键。返回：0 = 好了，其他 = 系统给的错误号（1409 = 被别的程序占了），-1 = 这个键 Windows 上对应不上
    public int SetHotKey(HotKeySpec? spec)
    {
        AppNative.UnregisterHotKey(Hwnd, HotKeyId);
        if (spec == null) return 0;
        if (WinHotKey.ToWin32(spec) is not var (mods, vk)) return -1;
        return AppNative.RegisterHotKey(Hwnd, HotKeyId, mods, vk) != 0 ? 0 : Marshal.GetLastWin32Error();
    }

    /// 只试一下这个键能不能注册（马上放开）：自测用，测试副本不真的占着快捷键
    public static int TryHotKey(HotKeySpec spec)
    {
        if (WinHotKey.ToWin32(spec) is not var (mods, vk)) return -1;
        if (AppNative.RegisterHotKey(0, 0x7A11, mods, vk) == 0) return Marshal.GetLastWin32Error();
        AppNative.UnregisterHotKey(0, 0x7A11);
        return 0;
    }

    // MARK: 消息

    nint Proc(nint h, uint msg, nint wp, nint lp)
    {
        if (msg == TrayCallback)
        {
            int ev = (int)(lp & 0xFFFF);
            if (ev is AppNative.NIN_SELECT or AppNative.NIN_KEYSELECT or AppNative.WM_CONTEXTMENU)
                Clicked?.Invoke((short)(wp & 0xFFFF), (short)((wp >> 16) & 0xFFFF));
            return 0;
        }
        if (msg == taskbarCreated && taskbarCreated != 0)
        {
            added = false;                          // 资源管理器重启了：图标没了，重新放
            Show(dimmed, tip);
            return 0;
        }
        switch (msg)
        {
            case AppNative.WM_HOTKEY when (int)wp == HotKeyId:
                HotKeyPressed?.Invoke();
                return 0;
            case Native.WM_POWERBROADCAST:
                if ((int)wp == Native.PBT_APMSUSPEND) WillSleep?.Invoke();
                else if ((int)wp is Native.PBT_APMRESUMEAUTOMATIC or Native.PBT_APMRESUMESUSPEND) DidWake?.Invoke();
                return 1;
            case Native.WM_DISPLAYCHANGE:
                DisplayChanged?.Invoke();
                break;
            case Native.WM_SETTINGCHANGE:
                // 工作区变了（任务栏挪了、自动隐藏）、深浅色换了
                DisplayChanged?.Invoke();
                if (added) Show(dimmed, tip);
                break;
        }
        return Native.DefWindowProcW(h, msg, wp, lp);
    }

    public void Dispose()
    {
        AppNative.UnregisterHotKey(Hwnd, HotKeyId);
        Remove();
        if (icon != 0) AppNative.DestroyIcon(icon);
        Native.DestroyWindow(Hwnd);
    }
}

/// 爪印（Mac 菜单栏用系统的 pawprint.fill；这里照着画）：一个肉垫 + 四个脚趾
static class Paw
{
    public static void Draw(SKCanvas c, int px, SKColor color, float alpha)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = color.WithAlpha((byte)(255 * alpha)) };
        float k = px / 16f;
        c.Save();
        c.Scale(k);
        // 肉垫：下面圆、上面窄一点的软三角
        using (var pb = new SKPathBuilder())
        {
            pb.MoveTo(8, 7.6f);
            pb.CubicTo(10.1f, 7.6f, 12.6f, 10.6f, 12.6f, 12.5f);
            pb.CubicTo(12.6f, 14.3f, 11.1f, 14.9f, 9.9f, 14.6f);
            pb.CubicTo(9.1f, 14.4f, 8.6f, 14.1f, 8, 14.1f);
            pb.CubicTo(7.4f, 14.1f, 6.9f, 14.4f, 6.1f, 14.6f);
            pb.CubicTo(4.9f, 14.9f, 3.4f, 14.3f, 3.4f, 12.5f);
            pb.CubicTo(3.4f, 10.6f, 5.9f, 7.6f, 8, 7.6f);
            pb.Close();
            using var pad = pb.Detach();
            c.DrawPath(pad, paint);
        }
        // 四个脚趾：两边低一点、往外斜
        void Toe(float x, float y, float rx, float ry, float deg)
        {
            c.Save();
            c.Translate(x, y);
            c.RotateDegrees(deg);
            c.DrawOval(0, 0, rx, ry, paint);
            c.Restore();
        }
        Toe(2.7f, 7.4f, 1.45f, 1.9f, -22);
        Toe(5.75f, 3.9f, 1.55f, 2.05f, -8);
        Toe(10.25f, 3.9f, 1.55f, 2.05f, 8);
        Toe(13.3f, 7.4f, 1.45f, 1.9f, 22);
        c.Restore();
    }
}
