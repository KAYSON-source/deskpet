using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkiaSharp;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;

namespace Tufty.App;

/// 托盘里的一项菜单（null 文字 = 分隔线）。Sub：子菜单；Swatch：左边画一个这个颜色（0xRRGGBB）的小圆点；Radio：打勾用圆点（几个里选一个）
sealed record TrayItem(int Id, string? Text, bool Checked = false, bool Enabled = true)
{
    public static TrayItem Separator => new(0, null);
    public IReadOnlyList<TrayItem>? Sub { get; init; }
    public uint? Swatch { get; init; }
    public bool Radio { get; init; }
    public Guid? FollowerId { get; init; }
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
    bool dimmed;
    readonly TrayRegistration registration = new();
    public void RetryRegistration() => registration.Retry(SendTray);
    string tip = "Tufty";

    /// 左键点了托盘图标：屏幕上的位置（Windows 坐标）
    public Action<int, int>? Clicked;
    /// 右键点了托盘图标（或者按了菜单键）；x, y 是屏幕上的位置
    public Action<int, int>? RightClicked;
    public Action? HotKeyPressed;
    public Action? WillSleep, DidWake, DisplayChanged;
    /// 又开了一个 Tufty 来打开桌宠包（双击 .tufty）：它把文件路径交过来
    public Action<string>? OpenFile;

    /// 又双击了一次 Tufty（已经在跑）：叫这个露面
    public Action? ShowRequested;

    /// 交文件路径时 WM_COPYDATA 里的暗号（别的程序发来的不认）
    public const nint CopyDataTag = 0x54554654;   // "TUFT"
    /// 「露个面」的暗号
    public const nint ShowTag = 0x54554653;       // "TUFS"

    /// 这份数据的 Tufty 的托盘窗口叫什么（不同的测试副本各是各的）
    public static string TitleFor(string dataRoot) =>
        "Tufty-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(dataRoot.ToLowerInvariant())))[..16];

    public TrayWindow() : this("Tufty") { }

    public TrayWindow(string title)
    {
        proc = Proc;
        var inst = Native.GetModuleHandleW(null);
        fixed (char* name = ClassName)
        {
            var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = inst, lpszClassName = name };
            Native.RegisterClassExW(&wc);
        }
        // 普通的顶层窗口（从不显示）：只有顶层窗口才收得到睡眠、屏幕变化、任务栏重启这些广播
        Hwnd = Native.CreateWindowExW(Native.WS_EX_TOOLWINDOW, ClassName, title, Native.WS_POPUP, 0, 0, 0, 0, 0, 0, inst, 0);
    }

    // MARK: 托盘图标

    /// 放上 / 更新托盘图标。dim：桌宠全隐藏着（图标变淡）
    public bool Show(bool dim, string tooltip)
    {
        dimmed = dim;
        tip = tooltip;
        MakeIcon();
        return registration.Show(SendTray);
    }

    bool SendTray(TrayRegistration.Request request)
    {
        uint command = request switch
        {
            TrayRegistration.Request.Add => AppNative.NIM_ADD,
            TrayRegistration.Request.Modify => AppNative.NIM_MODIFY,
            TrayRegistration.Request.SetVersion => AppNative.NIM_SETVERSION,
            TrayRegistration.Request.Delete => AppNative.NIM_DELETE,
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
        var d = Data(command == AppNative.NIM_DELETE ? 0 :
            AppNative.NIF_ICON | AppNative.NIF_TIP | AppNative.NIF_SHOWTIP | AppNative.NIF_MESSAGE);
        if (command == AppNative.NIM_SETVERSION) d.uVersion = AppNative.NOTIFYICON_VERSION_4;
        return AppNative.Shell_NotifyIconW(command, &d) != 0;
    }

    public bool IconShown => registration.Active;
    public bool Displays(bool hidden, string tooltip) => registration.Active && dimmed == hidden && tip == tooltip;

    /// 托盘图标在屏幕上的中心（Windows 坐标）；图标收在「隐藏的图标」里或者拿不到时 null
    public (int X, int Y)? IconCenter()
    {
        if (!registration.Active) return null;
        var id = new NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), hWnd = Hwnd, uID = TrayId };
        RECT r;
        if (AppNative.Shell_NotifyIconGetRect(&id, &r) != 0 || r.Width <= 0 || r.Height <= 0) return null;
        return ((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
    }
    public bool Dimmed => dimmed;
    public string Tooltip => tip;

    NOTIFYICONDATAW Data(uint flags)
    {
        var d = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = Hwnd, uID = TrayId, uFlags = flags, uCallbackMessage = TrayCallback, hIcon = icon };
        AppNative.Put(d.szTip, 128, tip);
        return d;
    }

    /// 任务栏是浅色的（白底黑字）
    static bool LightTaskbar() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is int v && v == 1;

    /// 托盘图标的图（自测出图用）
    public static SKImage PawImage(int px, bool light, bool dim)
    {
        using var s = SKSurface.Create(new SKImageInfo(px, px, SKColorType.Bgra8888, SKAlphaType.Premul));
        Paw.Draw(s.Canvas, px, light ? new SKColor(0x1A, 0x1A, 0x1A) : SKColors.White, dim ? 0.42f : 1f);
        if (dim)
        {
            using var pen = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round,
                StrokeWidth = px * 0.22f, BlendMode = SKBlendMode.Clear };
            s.Canvas.DrawLine(px * 0.12f, px * 0.13f, px * 0.88f, px * 0.87f, pen);
            pen.BlendMode = SKBlendMode.SrcOver;
            pen.StrokeWidth = Math.Max(1.5f, px * 0.105f);
            pen.Color = light ? SKColors.Black : SKColors.White;
            s.Canvas.DrawLine(px * 0.12f, px * 0.13f, px * 0.88f, px * 0.87f, pen);
        }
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
    /// below = 从鼠标往下弹（右键桌宠）；x、y 为 -1 时用鼠标现在的位置
    public int ShowMenu(IReadOnlyList<TrayItem> items, int x, int y, bool below = false)
    {
        if (!below && x == -1 && y == -1)
        {
            if (Tufty.Stage.Win32Desktop.ReadCursor() is not { } at) return 0;
            x = (int)at.X;
            y = (int)-at.Y;
        }
        var bitmaps = new List<nint>();
        var m = Build(items, bitmaps);
        Native.SetForegroundWindow(Hwnd);              // 你点了托盘图标 / 桌宠才弹；不这样点菜单外面它不会关
        int cmd = Native.TrackPopupMenu(m, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY | (below ? 0 : AppNative.TPM_BOTTOMALIGN), x, y, 0, Hwnd, 0);
        Native.PostMessageW(Hwnd, 0, 0, 0);            // 系统要求：弹完菜单发个空消息，菜单才能正常收起
        Native.DestroyMenu(m);                         // 子菜单跟着一起销毁
        foreach (var b in bitmaps) Native.DeleteObject(b);
        return cmd;
    }

    /// 搭一层菜单（子菜单递归）。小圆点的位图放进 bitmaps，菜单关了再删
    static nint Build(IReadOnlyList<TrayItem> items, List<nint> bitmaps)
    {
        var m = Native.CreatePopupMenu();
        uint pos = 0;
        foreach (var i in items)
        {
            if (i.Text == null) { Native.AppendMenuW(m, AppNative.MF_SEPARATOR, 0, ""); pos++; continue; }
            uint f = (i.Checked ? AppNative.MF_CHECKED : 0) | (i.Enabled ? 0 : AppNative.MF_GRAYED);
            if (i.Sub != null) Native.AppendMenuW(m, f | AppNative.MF_POPUP, Build(i.Sub, bitmaps), i.Text);
            else Native.AppendMenuW(m, f | Native.MF_STRING, i.Id, i.Text);
            if (i.Radio || i.Swatch != null)
            {
                var info = new MENUITEMINFOW { cbSize = (uint)sizeof(MENUITEMINFOW) };
                if (i.Radio)
                {
                    info.fMask |= AppNative.MIIM_FTYPE | AppNative.MIIM_STATE;
                    info.fType = AppNative.MFT_RADIOCHECK;
                    info.fState = f;
                }
                if (i.Swatch is { } c && SwatchBitmap(c) is var b and not 0)
                {
                    bitmaps.Add(b);
                    info.fMask |= AppNative.MIIM_BITMAP;
                    info.hbmpItem = b;
                }
                AppNative.SetMenuItemInfoW(m, pos, 1, &info);
            }
            pos++;
        }
        return m;
    }

    /// 搭好菜单但不弹出来，读回系统记下的样子（自测用：弹真的菜单会抢走你正在用的窗口的焦点）。
    /// 每项一行：编号、文字、是否打勾 / 单选 / 有小圆点；子菜单缩进
    public static List<string> Inspect(IReadOnlyList<TrayItem> items)
    {
        var bitmaps = new List<nint>();
        var m = Build(items, bitmaps);
        var lines = new List<string>();
        var text = new char[128];
        void Walk(nint menu, string indent)
        {
            int n = AppNative.GetMenuItemCount(menu);
            for (uint i = 0; i < n; i++)
            {
                Array.Clear(text);
                var info = new MENUITEMINFOW
                {
                    cbSize = (uint)sizeof(MENUITEMINFOW),
                    fMask = AppNative.MIIM_FTYPE | AppNative.MIIM_STATE | AppNative.MIIM_BITMAP | 0x4 /* MIIM_SUBMENU */ | 0x2 /* MIIM_ID */ | 0x40 /* MIIM_STRING */,
                    cch = 127,
                };
                fixed (char* buf = text)
                {
                    info.dwTypeData = buf;
                    AppNative.GetMenuItemInfoW(menu, i, 1, &info);
                }
                if ((info.fType & AppNative.MF_SEPARATOR) != 0) { lines.Add(indent + "---"); continue; }
                string flags = ((info.fState & AppNative.MF_CHECKED) != 0 ? " 勾" : "") + ((info.fType & AppNative.MFT_RADIOCHECK) != 0 ? " 单选" : "")
                             + (info.hbmpItem != 0 ? " 圆点" : "") + ((info.fState & AppNative.MF_GRAYED) != 0 ? " 灰" : "") + (info.hSubMenu != 0 ? " 子菜单" : "");
                lines.Add($"{indent}{info.wID} {new string(text).TrimEnd('\0')}{flags}");
                if (info.hSubMenu != 0) Walk(info.hSubMenu, indent + "  ");
            }
        }
        Walk(m, "");
        Native.DestroyMenu(m);
        foreach (var b in bitmaps) Native.DeleteObject(b);
        return lines;
    }

    /// 菜单里的小圆点（和 Mac 的风格菜单一样：强调色实心圆 + 一圈很淡的边）。托盘菜单是浅色的，用浅色那一套的颜色
    public static SKImage SwatchImage(int px, uint rgb)
    {
        using var s = SKSurface.Create(new SKImageInfo(px, px, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = s.Canvas;
        c.Clear(SKColors.Transparent);
        float d = px * 0.75f, o = (px - d) / 2;
        var rect = SKRect.Create(o + 0.5f, o + 0.5f, d - 1, d - 1);
        using (var fill = new SKPaint { IsAntialias = true, Color = new SKColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) })
            c.DrawOval(rect, fill);
        using (var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1, px / 24f), Color = new SKColor(0, 0, 0, 38) })
            c.DrawOval(rect, edge);
        return s.Snapshot();
    }

    static nint SwatchBitmap(uint rgb)
    {
        int px = AppNative.GetSystemMetricsForDpi(AppNative.SM_CXMENUCHECK, AppNative.GetDpiForSystem());
        if (px <= 0) px = 16;
        using var img = SwatchImage(px, rgb);
        using var bmp = SKBitmap.FromImage(img);
        var bi = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = px, biHeight = -px, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint dc = Native.GetDC(0);
        nint h = Native.CreateDIBSection(dc, &bi, 0, &bits, 0, 0);
        Native.ReleaseDC(0, dc);
        if (h == 0) return 0;
        Buffer.MemoryCopy((void*)bmp.GetPixels(), bits, px * px * 4, px * px * 4);
        return h;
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
            int x = (short)(wp & 0xFFFF), y = (short)((wp >> 16) & 0xFFFF);
            // 左键（或键盘选中）：面板；右键：完整菜单（和 Mac 一样）
            if (ev is AppNative.NIN_SELECT or AppNative.NIN_KEYSELECT) Clicked?.Invoke(x, y);
            else if (ev is AppNative.WM_CONTEXTMENU) RightClicked?.Invoke(x, y);
            return 0;
        }
        if (msg == taskbarCreated && taskbarCreated != 0)
        {
            MakeIcon();
            registration.Show(SendTray, restarted: true);
            return 0;
        }
        switch (msg)
        {
            case AppNative.WM_COPYDATA:
            {
                var cd = (AppNative.COPYDATASTRUCT*)lp;
                if (cd != null && cd->dwData == ShowTag)
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => ShowRequested?.Invoke());
                    return 1;
                }
                if (cd == null || cd->dwData != CopyDataTag || cd->cbData <= 0 || cd->cbData > 4096 * 2) return 0;
                var path = new string((char*)cd->lpData, 0, cd->cbData / 2);
                // 收到了先回话，过一会儿再打开（这时候对方还在等着，不在这里弹窗）
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => OpenFile?.Invoke(path));
                return 1;
            }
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
                if (registration.Active) Show(dimmed, tip);
                break;
        }
        return Native.DefWindowProcW(h, msg, wp, lp);
    }

    public void Dispose()
    {
        AppNative.UnregisterHotKey(Hwnd, HotKeyId);
        registration.Remove(SendTray);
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
