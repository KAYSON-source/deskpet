using Tufty.Stage.Interop;

namespace Tufty.Stage;

/// 一块屏幕。Frame = 整块屏幕，Visible = 去掉任务栏后的可用区域（Mac 的 visibleFrame）。都是桌面坐标（y 朝上、真实像素）
public sealed record ScreenInfo(nint Handle, string Device, Box Frame, Box Visible, int Dpi, bool Primary, int RefreshHz)
{
    /// 这块屏幕的缩放：100% = 1，150% = 1.5
    public double Scale => Dpi / 96.0;

    /// 地面：可用区域的底边。任务栏在下面时就是任务栏的顶上；任务栏在左右、上面或者自动隐藏时，就是屏幕底边
    public double Floor => Visible.MinY;

    public override string ToString() =>
        $"{Device}{(Primary ? "（主屏）" : "")} {Frame.Width:0}×{Frame.Height:0} 缩放 {Scale * 100:0}% {RefreshHz}Hz 屏幕 {Frame} 可用 {Visible}";
}

public static class Screens
{
    /// 读现在所有屏幕
    public static unsafe List<ScreenInfo> Read()
    {
        var handles = new List<nint>();
        Native.EnumDisplayMonitors(0, 0, (h, _, _, _) => { handles.Add(h); return 1; }, 0);
        var list = new List<ScreenInfo>();
        foreach (var h in handles)
        {
            var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
            if (Native.GetMonitorInfoW(h, &mi) == 0) continue;
            uint dx = 96, dy = 96;
            if (Native.GetDpiForMonitor(h, Native.MDT_EFFECTIVE_DPI, &dx, &dy) != 0) dx = 96;
            string device = new(mi.szDevice);
            var dm = new DEVMODEW { dmSize = 220 };
            int hz = Native.EnumDisplaySettingsW(device, Native.ENUM_CURRENT_SETTINGS, &dm) != 0 ? (int)dm.dmDisplayFrequency : 0;
            list.Add(new ScreenInfo(h, device, Box.FromScreen(mi.rcMonitor), Box.FromScreen(mi.rcWork), (int)dx,
                (mi.dwFlags & Native.MONITORINFOF_PRIMARY) != 0, hz));
        }
        // 主屏排第一个（和 Mac 的 NSScreen.screens 一样）
        return list.OrderByDescending(s => s.Primary).ThenBy(s => s.Frame.MinX).ToList();
    }

    /// 脚底是身体下边界，站在上下屏接缝时身体属于上屏。先精确匹配，再容错。
    /// 指针仍按 Windows 像素坐标选择，不能与脚底共用接缝规则。
    public static ScreenInfo AtFeet(IReadOnlyList<ScreenInfo> screens, Vec feet)
    {
        foreach (var s in screens)
            if (feet.X >= s.Frame.MinX && feet.X < s.Frame.MaxX
                && feet.Y >= s.Frame.MinY && feet.Y < s.Frame.MaxY) return s;
        return At(screens, feet);
    }

    /// 点在哪块屏幕上：在某块屏幕里（边上留 1 像素）就是那块，不在任何屏幕里就取最近的
    public static ScreenInfo At(IReadOnlyList<ScreenInfo> screens, Vec p)
    {
        foreach (var s in screens)
            if (s.Frame.Contains(p, tol: 1)) return s;
        return screens.MinBy(s => s.Frame.Distance(p))!;
    }

    /// 某块屏幕左边（side = -1）或右边（side = 1）紧挨着的屏幕，在 y 这个高度上连着的那块
    public static ScreenInfo? Neighbor(IReadOnlyList<ScreenInfo> screens, ScreenInfo s, int side, double y)
    {
        foreach (var o in screens)
        {
            if (o == s) continue;
            bool touches = side > 0 ? Math.Abs(o.Frame.MinX - s.Frame.MaxX) < 2 : Math.Abs(o.Frame.MaxX - s.Frame.MinX) < 2;
            if (touches && y >= o.Frame.MinY - 1 && y < o.Frame.MaxY) return o;
        }
        // 高度不在旁边那块屏幕的范围里（比如它的地面比这块高）：还是算挨着，让身体决定跳不跳得上去
        return screens.Where(o => o != s && (side > 0 ? Math.Abs(o.Frame.MinX - s.Frame.MaxX) < 2 : Math.Abs(o.Frame.MaxX - s.Frame.MinX) < 2))
            .MinBy(o => Math.Abs(o.Floor - y));
    }
}

/// 任务栏：在哪条边、是不是自动隐藏（只读，给报告和自测看）
public static class Taskbar
{
    public enum Edge { Left = 0, Top = 1, Right = 2, Bottom = 3 }

    public static unsafe (Edge edge, Box rect, bool autoHide)? Read()
    {
        var d = new APPBARDATA { cbSize = (uint)sizeof(APPBARDATA) };
        if (Native.SHAppBarMessage(Native.ABM_GETTASKBARPOS, &d) == 0) return null;
        var state = (uint)Native.SHAppBarMessage(Native.ABM_GETSTATE, &d);
        return ((Edge)d.uEdge, Box.FromScreen(d.rc), (state & Native.ABS_AUTOHIDE) != 0);
    }
}
