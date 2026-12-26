using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Tufty.UI;

namespace Tufty.App;

/// 点托盘爪印弹出来的面板窗口（和 Mac 版 DPMenuPanelWindow 一样）：贴着任务栏、在爪印旁边；
/// 点别的地方、按 Esc、再点一次爪印都会收起。
/// 轻玻璃：面板下面垫一个切成同样圆角的小窗口，交给系统亚克力柔化桌面；面板本身铺半透明奶油纸面，
/// 文字、图标、桌宠都不透明。系统关了透明效果、开了高对比度、亚克力打不开时直接用不透明纸面
sealed class PanelWindow : IDisposable
{
    /// 面板四周留给阴影的透明边（和 Mac 一样）
    public const double Pad = 22;
    /// 离任务栏多远（和 Mac 离菜单栏一样 6 点）
    const double Gap = 6;
    readonly PanelModel model;
    Window? win;
    Border? holder;
    /// 面板底下那块亚克力（只在用玻璃时显示）
    PanelGlass? backdrop;
    Window? glassWin;  // Windows 10 仍使用旧版系统亚克力
    /// 这次打开用不用玻璃
    bool glass;
    /// 自测用：强制用纯色（检查回退）
    public bool ForceSolid { get; set; }
    /// 现在是不是玻璃外观（自测看）
    public bool UsingGlass => glass && (backdrop?.Visible == true || glassWin?.IsVisible == true);
    public nint GlassHwnd => backdrop?.Handle ?? (glassWin == null ? 0 : new WindowInteropHelper(glassWin).Handle);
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
        if (win?.IsVisible == true)
        {
            Place(x, y);
            if (focus) win.Activate();
            return;
        }
        win ??= Make();
        glass = !ForceSolid && GlassAllowed();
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
        if (holder != null && OpenMenu(holder) is { } menu) menu.IsOpen = false;
        win.Hide();
        model.CancelSelection();
        backdrop?.Hide();
        glassWin?.Hide();
        OnClose?.Invoke();
    }

    /// 系统允许半透明：没开高对比度、「透明效果」开着（设置 → 个性化 → 颜色）
    public static bool GlassAllowed()
    {
        // 远程会话或纯软件渲染环境里，亚克力调用可能成功，实际却只画出一块纯色。
        if (SystemParameters.HighContrast || SystemParameters.IsRemoteSession || RenderCapability.Tier == 0) return false;
        try
        {
            if (!new Windows.UI.ViewManagement.UISettings().AdvancedEffectsEnabled) return false;
        }
        catch (Exception e) when (e is COMException or TypeLoadException or PlatformNotSupportedException) { return false; }
        try
        {
            // Server 的桌面体验可以报告透明可用、接受亚克力参数，实际却返回不透明填充。
            using var os = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (os?.GetValue("InstallationType") is string kind && kind.StartsWith("Server", StringComparison.OrdinalIgnoreCase)) return false;
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (k?.GetValue("EnableTransparency") is int v && v == 0) return false;
        }
        catch { }
        return Environment.OSVersion.Version.Build >= 17763;   // 亚克力从 Windows 10 1809 起才稳定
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
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Escape(); e.Handled = true; } };
        // 内容变了，高度跟着变：底边（贴任务栏那边）不动
        w.SizeChanged += (_, e) => { if (w.IsVisible && e.HeightChanged && lastAnchor is { } a) Place(a.X, a.Y); };
        return w;
    }

    internal void Escape()
    {
        if (holder != null && OpenMenu(holder) is { } menu) menu.IsOpen = false;
        else if (model.Draft != null) model.CancelSelection();
        else Close();
    }

    ContextMenu? pendingMenu;
    Guid? renderedPet;

    static ContextMenu? OpenMenu(DependencyObject node)
    {
        if (node is FrameworkElement { ContextMenu: { IsOpen: true } menu }) return menu;
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            if (OpenMenu(child) is { } open) return open;
        return null;
    }

    void MenuClosed(object sender, RoutedEventArgs e)
    {
        if (pendingMenu == null) return;
        pendingMenu.Closed -= MenuClosed;
        pendingMenu = null;
        // 让菜单项先完成点击派发。若用户已经离开则不再重建。
        win?.Dispatcher.BeginInvoke(() => { if (IsShown) Rebuild(); });
    }

    void Rebuild()
    {
        if (holder == null) return;
        // 拆掉放置目标会强制关掉 WPF 菜单。仅在同一只宠物仍可召回时延后重建。
        if (IsShown && !model.Concealed && model.Draft == null && model.Selected is { } pet
            && pet.Id == renderedPet && pet.Status is not (PetStatus.Stored or PetStatus.Following)
            && OpenMenu(holder) is { } menu)
        {
            if (pendingMenu == null)
            {
                pendingMenu = menu;
                menu.Closed += MenuClosed;
            }
            return;
        }
        renderedPet = model.Selected?.Id;
        var panel = StickerPanelView.Build(model, glass ? StickerPanelView.Glass.Tinted : StickerPanelView.Glass.Solid);
        // 阴影单独一层，只留面板外面那一圈（玻璃纸面是半透明的，阴影不能透到面板里面去把它压暗）
        var shade = new Border
        {
            CornerRadius = new CornerRadius(StickerPanelView.Radius), Background = Brushes.Black,
            Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.22, BlurRadius = 32, ShadowDepth = 8, Direction = 270 },
        };
        shade.SizeChanged += (_, e) =>
        {
            var outside = new RectangleGeometry(new Rect(-60, -60, e.NewSize.Width + 120, e.NewSize.Height + 120));
            var inside = new RectangleGeometry(new Rect(e.NewSize), StickerPanelView.Radius, StickerPanelView.Radius);
            shade.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outside, inside);
        };
        // 只在旧面板仍持有键盘焦点时交接，不从聊天框、菜单或别的应用抢焦点。
        var target = holder.IsKeyboardFocusWithin && Keyboard.FocusedElement is ButtonBase old
            ? StickerPanelView.FocusTarget(panel, old) : null;
        holder.Child = new Grid { Children = { shade, panel } };
        if (target != null && win?.IsActive == true) target.Focus();
    }

    public void Dispose()
    {
        Close();
        backdrop?.Dispose();
        backdrop = null;
        glassWin?.Close();
    }

    Window MakeGlass()
    {
        var g = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            ShowActivated = false, Focusable = false, Background = Brushes.Transparent, Width = 10, Height = 10, Title = "Tufty glass",
        };
        g.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(g).Handle;
            var src = HwndSource.FromHwnd(h);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            SetWindowLongPtrW(h, -20 /* EXSTYLE */, GetWindowLongPtrW(h, -20) | 0x08000000 /* NOACTIVATE */ | 0x00000080 /* TOOLWINDOW */ | 0x00000020 /* TRANSPARENT */);
            int round = 1;   // 不要系统圆角和阴影：形状由下面的圆角区域决定
            DwmSetWindowAttribute(h, 33 /* WINDOW_CORNER_PREFERENCE */, ref round, 4);
        };
        return g;
    }

    /// 亚克力：系统把窗口底下的桌面柔化，再铺一层淡淡的纸色。成功返回 true
    static bool Acrylic(nint h)
    {
        var c = StickerPanelView.Pal.Paper.Resolve(DP.Dark);
        var accent = new AccentPolicy { AccentState = 4 /* ACRYLICBLURBEHIND */, GradientColor = (uint)((DP.Dark ? 0x60 : 0x30) << 24 | c.B << 16 | c.G << 8 | c.R) };
        int size = Marshal.SizeOf(accent);
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = 19 /* ACCENT_POLICY */, Data = ptr, SizeOfData = size };
            return SetWindowCompositionAttribute(h, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// 玻璃垫在面板正下方：同样的位置、同样的圆角（往里缩 1 像素，锯齿藏在面板的亮边底下）
    void PlaceGlass(nint content)
    {
        if (!glass) { backdrop?.Hide(); glassWin?.Hide(); return; }
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            try
            {
                backdrop ??= new PanelGlass();
                if (backdrop.Place(content, PanelPixels)) return;
            }
            catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException
                or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 合成目标不可用时沿用纯色回退，不显示矩形底窗。
            }
            backdrop?.Hide();
            glass = false;
            Rebuild();
            return;
        }
        glassWin ??= MakeGlass();
        if (!glassWin.IsVisible) glassWin.Show();
        var h = new WindowInteropHelper(glassWin).Handle;
        if (!glassApplied.Contains(h))
        {
            if (!Acrylic(h)) { glass = false; glassWin.Hide(); Rebuild(); return; }
            glassApplied.Add(h);
        }
        var p = PanelPixels;
        int x = (int)Math.Round(p.X), y = (int)Math.Round(p.Y), w = (int)Math.Round(p.Width), ht = (int)Math.Round(p.Height);
        SetWindowPos(h, content, x, y, w, ht, 0x0010 /* NOACTIVATE */);
        double k = p.Width / StickerPanelView.Width;
        int d = (int)Math.Round(2 * StickerPanelView.Radius * k);
        var rgn = CreateRoundRectRgn(1, 1, w, ht, d, d);
        SetWindowRgn(h, rgn, true);
    }
    readonly HashSet<nint> glassApplied = [];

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
        PlaceGlass(h);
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
    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int AccentState, AccentFlags; public uint GradientColor; public int AnimationId; }
    [StructLayout(LayoutKind.Sequential)] struct WindowCompositionAttributeData { public int Attribute; public nint Data; public int SizeOfData; }
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(nint h, ref WindowCompositionAttributeData data);
    [DllImport("gdi32.dll")] static extern nint CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint h, nint rgn, bool redraw);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint h, int i, nint v);
}
