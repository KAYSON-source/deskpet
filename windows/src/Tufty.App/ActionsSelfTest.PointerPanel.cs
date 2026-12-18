using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using Tufty.Stage;
using Tufty.Stage.Interop;
using Tufty.UI;

namespace Tufty.App;

sealed partial class ActionsSelfTest
{
    // 在原窗口上走 WPF 路由事件，不发送系统输入。
    IEnumerable<Pause> ContinuousPanel(Guid one, Guid two, nint source)
    {
        static IEnumerable<Button> Buttons(DependencyObject node)
        {
            if (node is Button button) yield return button;
            foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach (var b in Buttons(child)) yield return b;
        }

        var panel = app.Panel;
        var hwnd = panel.Hwnd;
        var root = (Window)HwndSource.FromHwnd(hwnd)!.RootVisual;
        var m = app.PanelModel;
        var dispatch = m.Perform;
        int count = 0, closed = 0;
        var order = m.Pets.Select(p => p.Id).ToArray();
        void Closed() => closed++;
        panel.OnClose += Closed;
        bool Same(Guid pet) => panel.IsShown && closed == 0 && hwnd == panel.Hwnd &&
            Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST) == source &&
            m.Pets.Select(p => p.Id).SequenceEqual(order) && m.SelectedId == pet && (!root.IsKeyboardFocusWithin || root.IsActive);

        m.Perform = action =>
        {
            if (action is PetAction.Recall) count++;
            dispatch(action);
        };
        m.Select(two);
        m.Select(one);
        try
        {
            foreach (string mode in new[] { "普通", "指定屏", "鼠标附近" })
            {
                var buttons = Buttons(root).ToArray();
                var tile = buttons.Single(b => AutomationProperties.GetAutomationId(b) == $"Panel.Recall.{one:N}");
                if (mode == "普通") tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else
                {
                    var menu = tile.ContextMenu!;
                    var arrow = buttons.Single(b => b != tile && b.ContextMenu == menu);
                    arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    yield return Sleep(.1);
                    app.RefreshPanel();
                    var displays = m.Displays();
                    int index = mode == "指定屏" ? 1 : displays.Count + 1;
                    r.Check($"连续{mode}：刷新保留菜单", Same(one) && menu.IsOpen && menu.Items.Count == displays.Count + 2);
                    var item = (MenuItem)menu.Items[index];
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    r.Check($"连续{mode}：只收菜单", !menu.IsOpen && Same(one));
                    if (mode == "指定屏")
                        r.Check("指定屏目标", Screens.At(app.Desk.Screens, stage.Actor(one)!.Feet).Handle == displays[0].Handle);
                }
                yield return Sleep(.1);
                r.Check($"连续{mode}：同窗同屏同宠同序，派发一次", Same(one) && count == 1);
                count = 0;
            }
        }
        finally
        {
            m.Perform = dispatch;
            m.Select(two);
            m.Select(one);
        }
        int food = stage.FoodCount;
        for (int i = 1; i <= 2; i++)
        {
            m.Perform(new PetAction.Feed(one));
            r.Check($"连续投喂 {i}", Same(one) && stage.FoodCount == food + i);
        }
        m.Select(two);
        r.Check("连续切宠", Same(two));
        m.Perform(new PetAction.SetFollower(one));
        r.Check("连续换跟班", Same(two) && stage.Follower?.PetID == one);
        m.Perform(new PetAction.ToggleConcealed());
        var feet = stage.Actor(two)!.Feet;
        m.Perform(new PetAction.Recall(two, Pointer: true));
        r.Check("连续隐藏拒绝召回", Same(two) && stage.IsConcealed && stage.Actor(two)!.Feet == feet);
        m.Perform(new PetAction.UndoDesk());
        r.Check("连续撤销", Same(two) && !stage.IsConcealed && stage.Follower?.PetID == one);
        m.Perform(new PetAction.ToggleConcealed());
        m.Perform(new PetAction.ToggleConcealed());
        r.Check("连续恢复", Same(two) && !stage.IsConcealed && stage.Follower?.PetID == one);
        m.Perform(new PetAction.SetFollower(two));
        m.Select(one);
        m.BeginSelection();
        m.Check(two, false);
        panel.Escape();
        r.Check("首次 Esc 只取消草稿", Same(one) && m.Draft == null && stage.Follower?.PetID == two);
        panel.OnClose -= Closed;
    }
}
