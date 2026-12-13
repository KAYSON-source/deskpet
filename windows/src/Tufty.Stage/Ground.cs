namespace Tufty.Stage;

/// 任务栏在哪、是不是自动隐藏（整个系统一个设置；副屏的任务栏跟主屏在同一条边）
public readonly record struct TaskbarInfo(Taskbar.Edge Edge, bool AutoHide);

/// 桌宠眼里的屏幕：「能站、能走、能躲」的范围（ScreenInfo.Visible）按任务栏和全屏调一调。
///
/// - 任务栏在下面：系统给的可用区域已经去掉了任务栏，地面就是任务栏的顶上
/// - 任务栏在左、右、上：可用区域去掉那一条，地面是屏幕底边；躲边就躲在任务栏旁边
/// - 自动隐藏：系统不留地方，可用区域就是整块屏幕。可鼠标要碰到屏幕最边上那一条任务栏才会弹出来，
///   桌宠要是站在那儿就挡住了。所以那条边让出 2 个像素
/// - 全屏（看视频、玩游戏、演示）：任务栏不见了，地面落到屏幕底边（不然悬在半空，原来任务栏那个高度）；
///   退出全屏时地面回到任务栏顶上，桌宠跟着站上去
public static class Ground
{
    /// 自动隐藏的任务栏那条边让出几个像素（真实像素，不随缩放变）
    public const double AutoHideGap = 2;

    public static List<ScreenInfo> Adjust(IReadOnlyList<ScreenInfo> screens, TaskbarInfo? taskbar, nint? fullscreen)
    {
        var list = new List<ScreenInfo>(screens.Count);
        foreach (var s in screens)
        {
            if (s.Handle == fullscreen) { list.Add(s with { Visible = s.Frame }); continue; }
            var v = s.Visible;
            if (taskbar is { AutoHide: true } tb)
            {
                // 只在那条边没有留地方时让（有的系统、别的工具栏可能已经留了）
                const double tol = 0.5;
                v = tb.Edge switch
                {
                    Taskbar.Edge.Bottom when v.MinY <= s.Frame.MinY + tol => v with { MinY = s.Frame.MinY + AutoHideGap },
                    Taskbar.Edge.Top when v.MaxY >= s.Frame.MaxY - tol => v with { MaxY = s.Frame.MaxY - AutoHideGap },
                    Taskbar.Edge.Left when v.MinX <= s.Frame.MinX + tol => v with { MinX = s.Frame.MinX + AutoHideGap },
                    Taskbar.Edge.Right when v.MaxX >= s.Frame.MaxX - tol => v with { MaxX = s.Frame.MaxX - AutoHideGap },
                    _ => v,
                };
            }
            list.Add(s with { Visible = v });
        }
        return list;
    }

    /// 最前面的窗口盖满了哪块屏幕（全屏）；没有 → null
    public static nint? FullscreenOn(Box? front, IReadOnlyList<ScreenInfo> screens)
    {
        if (front is not { } f) return null;
        foreach (var s in screens)
            if (f.MinX <= s.Frame.MinX + 1 && f.MinY <= s.Frame.MinY + 1 && f.MaxX >= s.Frame.MaxX - 1 && f.MaxY >= s.Frame.MaxY - 1)
                return s.Handle;
        return null;
    }
}
