using Tufty.Stage.Interop;

namespace Tufty.Stage;

/// 别的 App 窗口的顶边上一段能站的地方（桌面坐标，y 朝上）。和 Mac 版 Platform 一样
public readonly record struct Platform(nint Window, double Y, double MinX, double MaxX, double WindowX)
{
    public bool Contains(double x, double margin = 0) => x >= MinX - margin && x <= MaxX + margin;
}

/// 从窗口列表算出能站的窗口顶边（和 Mac 版 PlatformFinder.platforms 同一套规则）
public static class PlatformFinder
{
    /// 一个窗口：编号 + 桌面坐标里的位置
    public readonly record struct Win(nint Id, Box Frame);

    public const double MinWindowWidth = 100, MinHeight = 40, MinSegment = 60;

    /// - windows：从前往后排（最前面的在第一个）
    /// - areas：各块屏幕的可用区域；顶边要在某块屏幕里，而且离屏幕顶留够桌宠的高度（headroom）
    /// - unit：长度单位（屏幕缩放）。Mac 版的长度都是「点」，这里乘上它
    public static List<Platform> Find(IReadOnlyList<Win> windows, IReadOnlyList<Box> areas, double headroom, double unit = 1)
    {
        var output = new List<Platform>();
        for (int i = 0; i < windows.Count; i++)
        {
            var f = windows[i].Frame;
            double y = f.MaxY;
            if (f.Width < MinWindowWidth * unit || f.Height < MinHeight * unit) continue;
            // 顶边可以横跨几块屏幕（Mac 审计加的）：每块屏幕里能站的那段接起来，再减去被前面窗口挡住的部分
            var segs = new List<(double a, double b)>();
            foreach (var ar in areas.OrderBy(a => a.MinX))
            {
                if (y < ar.MinY + 20 * unit || y > ar.MaxY - headroom) continue;
                double lo = Math.Max(f.MinX, ar.MinX), hi = Math.Min(f.MaxX, ar.MaxX);
                if (lo >= hi) continue;
                if (segs.Count > 0 && segs[^1].b >= lo) segs[^1] = (segs[^1].a, Math.Max(segs[^1].b, hi));
                else segs.Add((lo, hi));
            }
            if (segs.Count == 0) continue;
            for (int j = 0; j < i; j++)
            {
                var front = windows[j].Frame;
                if (front.MinY < y + 2 && front.MaxY > y - 2) segs = Subtract(segs, front.MinX, front.MaxX);
            }
            foreach (var (a, b) in segs)
                if (b - a >= MinSegment * unit) output.Add(new Platform(windows[i].Id, y, a, b, f.MinX));
        }
        return output;
    }

    /// 窗口顶边落在哪块屏幕的可用区域里（够宽够高、离屏幕顶留够桌宠的高度、不贴着地面）；站不了 → null
    public static Box? AreaFor(Box f, IReadOnlyList<Box> areas, double headroom, double unit = 1)
    {
        if (f.Width < MinWindowWidth * unit || f.Height < MinHeight * unit) return null;
        double y = f.MaxY;
        foreach (var a in areas)
            if (y >= a.MinY + 20 * unit && y <= a.MaxY - headroom && a.MaxX > f.MinX && a.MinX < f.MaxX) return a;
        return null;
    }

    static List<(double, double)> Subtract(List<(double a, double b)> segs, double lo, double hi)
    {
        var r = new List<(double, double)>();
        foreach (var (a, b) in segs)
        {
            if (hi <= a || lo >= b) { r.Add((a, b)); continue; }
            if (lo > a) r.Add((a, lo));
            if (hi < b) r.Add((hi, b));
        }
        return r;
    }
}

/// 读屏幕上别的 App 的窗口：只读位置和大小，不读标题、不读内容，不需要任何权限
public static unsafe class DesktopWindows
{
    /// 这些是系统自己的窗口（桌面、任务栏、开始菜单……），不能站
    static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow",
        "Xaml_WindowedPopupClass", "ForegroundStaging", "MultitaskingViewFrame", "TaskListThumbnailWnd",
    ];

    /// 为什么某个窗口不算（自测和调试时打印）
    public enum Skip { None, Invisible, Minimized, Cloaked, OwnProcess, ToolWindow, Topmost, ClickThrough, Transparent, Shell, NoFrame }

    /// 现在屏幕上看得见的普通窗口（不含自己这个程序的），从前往后
    /// - alsoOwn：自己程序里也要算上的窗口（只有自测的测试窗口）
    public static List<PlatformFinder.Win> Read(IReadOnlySet<nint>? alsoOwn = null)
    {
        var list = new List<PlatformFinder.Win>();
        uint me = (uint)Environment.ProcessId;
        Native.EnumWindows((h, _) =>
        {
            if (Check(h, me, alsoOwn, out var frame) == Skip.None) list.Add(new(h, frame));
            return 1;
        }, 0);
        return list;
    }

    /// 一个窗口算不算能站的普通窗口；算的话给出它看得见的外框
    public static Skip Check(nint h, uint myPid, IReadOnlySet<nint>? alsoOwn, out Box frame)
    {
        frame = default;
        if (Native.IsWindowVisible(h) == 0) return Skip.Invisible;
        if (Native.IsIconic(h) != 0) return Skip.Minimized;
        // 被「藏起来」的窗口：在别的虚拟桌面上的、挂起的商店 App、系统藏着的
        int cloaked = 0;
        if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, &cloaked, sizeof(int)) == 0 && cloaked != 0) return Skip.Cloaked;
        uint pid = 0;
        Native.GetWindowThreadProcessId(h, &pid);
        bool testWindow = alsoOwn?.Contains(h) == true;
        if (pid == myPid && !testWindow) return Skip.OwnProcess;
        long ex = Native.GetWindowLongPtrW(h, Native.GWL_EXSTYLE);
        // 工具小窗、置顶的、点得穿的：和 Mac 版只认「普通层」的窗口一样
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return Skip.ToolWindow;
        if ((ex & Native.WS_EX_TOPMOST) != 0) return Skip.Topmost;
        if ((ex & Native.WS_EX_TRANSPARENT) != 0) return Skip.ClickThrough;
        if ((ex & Native.WS_EX_LAYERED) != 0)
        {
            uint key = 0, flags = 0; byte alpha = 255;
            // 整个窗口几乎全透明的不算（Mac 版：alpha > 0.1）
            if (Native.GetLayeredWindowAttributes(h, &key, &alpha, &flags) != 0 && (flags & 0x2) != 0 && alpha < 26) return Skip.Transparent;
        }
        char* cls = stackalloc char[64];
        int n = Native.GetClassNameW(h, cls, 64);
        if (n > 0 && ShellClasses.Contains(new string(cls, 0, n))) return Skip.Shell;
        // 看得见的外框（不含 Windows 10/11 窗口四周看不见的拖拽边）
        RECT r;
        if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof(RECT)) != 0
            && Native.GetWindowRect(h, &r) == 0) return Skip.NoFrame;
        if (r.Width <= 0 || r.Height <= 0) return Skip.NoFrame;
        frame = Box.FromScreen(r);
        return Skip.None;
    }

    /// 只读一个窗口现在的外框（站在它上面时每帧读一次，窗口被拖着走时跟得紧）。
    /// 窗口没了、最小化了、藏起来了 → null
    public static Box? FrameOf(nint h, IReadOnlySet<nint>? alsoOwn = null) =>
        Check(h, (uint)Environment.ProcessId, alsoOwn, out var f) == Skip.None ? f : null;
}
