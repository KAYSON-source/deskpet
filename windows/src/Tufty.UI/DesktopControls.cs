using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Tufty.Core;

namespace Tufty.UI;

public static partial class StickerPanelView
{
    static string Count(int shown, int total) =>
        Text.One("panel.visibility.count", ("数量", $"{shown}"), ("总数", $"{total}"));

    static Button Small(string title, Action click) => UI.Button(title, ButtonKind.Secondary, ButtonSize.Small, click);

    internal static FrameworkElement UndoBar(Action<PetAction> send)
    {
        var row = new DockPanel();
        var undo = Small(Text.One("panel.manage.undo"), () => send(new PetAction.UndoDesk()));
        undo.Margin = new Thickness(6,0,0,0);
        Dock(row, undo, System.Windows.Controls.Dock.Right);
        var label = UI.Label(Text.One("panel.manage.changed"), DP.Caption, DP.Ink, wrap: true);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        return new Border { Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : DP.B(new DPColor(0xDEF4EA, 0x24463E)), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10,4,6,4), Child = row };
    }

    internal static FrameworkElement Visibility(PanelModel m, PetInfo pet)
    {
        var sp = new StackPanel();
        var title = Count(m.Concealed ? 0 : m.OnDeskCount, m.Pets.Count);
        var count = Small(title, m.BeginSelection);
        count.ToolTip = Text.One("panel.manage.title");
        AutomationProperties.SetHelpText(count, (string)count.ToolTip);
        var row = new WrapPanel();
        row.Children.Add(count);
        if (!pet.IsDefault && m.Pets.Count > 1)
        {
            var only = Small(Text.One("panel.visibility.only"), () => m.Perform(new PetAction.ShowOnly(pet.Id)));
            only.IsEnabled = m.Concealed || m.OnDeskCount > 1 || pet.Status == PetStatus.Stored;
            only.Margin = new Thickness(4,0,0,0);
            row.Children.Add(only);
        }
        if (PanelModel.CanPutAway(pet, m.Pets))
        {
            var away = Small(Text.One("panel.visibility.away"), () => m.Perform(new PetAction.PutAway(pet.Id)));
            away.Margin = new Thickness(4,0,0,0);
            row.Children.Add(away);
        }
        sp.Children.Add(row);
        bool paused = m.Concealed;
        var pause = Small(m.Concealed ? Text.One("panel.visibility.restore", ("数量", $"{m.OnDeskCount}"))
            : Text.One("panel.visibility.pause"), () => m.Perform(new PetAction.PauseDesk(!paused)));
        pause.ToolTip = Text.One("panel.visibility.hint") + (m.HideKeys is { } keys ? " · " + string.Join("+",keys) : "");
        AutomationProperties.SetHelpText(pause, (string)pause.ToolTip);
        if (m.HideKeys != null) AutomationProperties.SetAcceleratorKey(pause, string.Join("+", m.HideKeys));
        pause.Margin = new Thickness(0,5,0,0);
        sp.Children.Add(pause);
        if (m.CanUndo)
        {
            var undo = UndoBar(m.Perform);
            undo.Margin = new Thickness(0,5,0,0);
            sp.Children.Add(undo);
        }
        return sp;
    }

    internal static FrameworkElement Manager(PanelModel m)
    {
        var page = new StackPanel();
        var count = UI.Label("", DP.Caption, DP.Ink2);
        page.Children.Add(UI.Label(Text.One("panel.manage.title"), Fonts.Body(17, FontWeights.SemiBold), DP.Ink));
        count.Margin = new Thickness(0,5,0,8);
        page.Children.Add(count);
        var rows = new StackPanel();
        var hint = UI.Label("", DP.Caption, DP.Ink2, wrap: true);
        var checks = new Dictionary<Guid, CheckBox>();
        var arrows = new List<Button>();
        var labels = new Dictionary<Guid, TextBlock>();
        void Refresh()
        {
            if (m.Draft == null) return;
            count.Text = Count(m.Draft.Count, m.Pets.Count);
            hint.Text = Text.One(m.Draft.Count == 0 ? "panel.manage.empty" : "panel.manage.hint");
            foreach (var pet in m.Pets)
            {
                var check = checks[pet.Id];
                check.IsChecked = m.Draft.Contains(pet.Id);
                var status = labels[pet.Id];
                var pending = m.Pending(pet);
                status.Text = pending == null ? UI.ChipOf(pet.Status).Text : Text.One(pending);
                status.Foreground = DP.B(pending == null ? DP.Ink2 : DP.AccentText);
                AutomationProperties.SetName(check, pet.Name + " · " + status.Text);
            }
            foreach (var arrow in arrows) arrow.IsEnabled = !m.Dirty;
        }
        foreach (var p in m.Pets)
        {
            var status = UI.Label("", DP.Caption, DP.Ink2, wrap: true, maxLines: 2);
            labels[p.Id] = status;
            var row = new DockPanel { Height = 50 };
            var arrow = Small("›", () => m.Select(p.Id));
            arrow.ToolTip = Text.One("panel.manage.open", ("名字", p.Name));
            AutomationProperties.SetName(arrow, (string)arrow.ToolTip);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrows.Add(arrow);
            Dock(row, arrow, System.Windows.Controls.Dock.Right);
            var face = Avatar(p, 32);
            face.Margin = new Thickness(7,0,8,0);
            var body = new DockPanel();
            Dock(body,face,System.Windows.Controls.Dock.Left);
            var name = UI.Label(p.Name, Fonts.Body(13, FontWeights.SemiBold), DP.Ink);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                Children = { name, status } });
            var box = new CheckBox { Content = body, ToolTip = p.Name, VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = Cursors.Hand };
            box.Click += (_, _) => { m.Check(p.Id, box.IsChecked == true); Refresh(); };
            AutomationProperties.SetAutomationId(box, $"Panel.Check.{p.Id:N}");
            checks[p.Id] = box;
            row.Children.Add(box);
            rows.Children.Add(row);
        }
        var tools = new WrapPanel();
        tools.Children.Add(Small(Text.One("panel.manage.all"), () => { m.CheckAll(true); Refresh(); }));
        var empty = Small(Text.One("panel.visibility.pause"), () => { m.CheckAll(false); Refresh(); });
        empty.Margin = new Thickness(6,0,0,0);
        tools.Children.Add(empty);
        page.Children.Add(tools);
        page.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 250, Margin = new Thickness(0,6,0,6),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        hint.MinHeight = 38;
        page.Children.Add(hint);
        var buttons = new UniformGrid { Columns = 2 };
        buttons.Children.Add(Small(Text.One("panel.manage.cancel"), m.CancelSelection));
        var done = KeyButton(Text.One("panel.manage.done"), null, m.CommitSelection, small:true);
        done.Margin = new Thickness(6,0,0,0);
        buttons.Children.Add(done);
        page.Children.Add(buttons);
        Refresh();
        return page;
    }

    internal static FrameworkElement FollowHint()
    {
        var hint = UI.Label(Text.One("panel.manage.followHint"), DP.Caption, DP.Ink2, wrap:true);
        hint.Margin = new Thickness(0,6,0,0);
        return hint;
    }

    internal static Button RecallMenu(Button tile, Guid id, Action<PetAction> send,
        Func<IReadOnlyList<(nint Handle, string Name)>> displays)
    {
        var menu = new ContextMenu();
        void Add(string label, PetAction.Recall action)
        {
            var item = new MenuItem { Header = label, StaysOpenOnClick = true };
            item.Click += (_, e) =>
            {
                e.Handled = true;
                // 只接受这一轮打开的菜单项。先收起菜单，再让命令刷新面板内容。
                if (!menu.IsOpen || !menu.Items.Contains(item)) return;
                menu.IsOpen = false;
                send(action);
            };
            menu.Items.Add(item);
        }
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear();
            Add(Text.One("panel.recall.here"), new(id));
            foreach (var (handle, name) in displays()) Add(name, new(id, handle));
            Add(Text.One("panel.recall.pointer"), new(id, Pointer:true));
        };
        tile.ContextMenu = menu;
        var arrow = Plain(UI.Label("⌄", Fonts.Body(15, FontWeights.Bold), DP.Ink), Text.One("panel.recall.help"), 7);
        arrow.Width = 22;
        arrow.Height = 22;
        arrow.VerticalAlignment = VerticalAlignment.Top;
        arrow.HorizontalAlignment = HorizontalAlignment.Right;
        arrow.ToolTip = Text.One("panel.recall.help");
        arrow.IsEnabled = tile.IsEnabled;
        if (!tile.IsEnabled) arrow.Opacity = 0.45;
        arrow.Click += (_, _) => { menu.PlacementTarget = tile; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        arrow.ContextMenu = menu;
        return arrow;
    }
}
