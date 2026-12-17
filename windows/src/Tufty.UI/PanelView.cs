using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tufty.Core;

namespace Tufty.UI;

/// 点托盘爪印弹出来的面板（和 Mac 版 DPMenuPanel 一样）：选中那只的头像、属性、快捷按钮；底部切换桌宠、新建一只。
/// 每次内容变了整块重搭（和换风格一样）
public static class PanelView
{
    public const double Width = 300;

    /// translucent：窗口开了 Windows 11 的半透明背景（Mica / Acrylic）。截图时用不透明的纸面
    public static FrameworkElement Build(PanelModel m, bool translucent = false)
    {
        var pet = m.Selected;
        var sp = new StackPanel();
        void Add(UIElement e, double gap = 14)
        {
            if (sp.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            sp.Children.Add(e);
        }
        Add(Header(m, pet));
        if (pet != null)
        {
            var bars = new StackPanel();
            bars.Children.Add(UI.StatBar(Stat.Hunger, pet.Hunger));
            var aff = UI.StatBar(Stat.Affection, pet.Affection);
            aff.Margin = new Thickness(0, 10, 0, 0);
            bars.Children.Add(aff);
            Add(bars);
        }
        foreach (var e in Content(m, pet)) Add(e);
        if (m.Pomodoro is { } pomo)
        {
            Add(UI.Divider());
            Add(PomodoroCard.Build(pomo, c => m.Perform(new PetAction.Pomodoro(c))));
        }
        Add(UI.Divider());
        Add(Footer(m));
        var panel = UI.GlassPanel(sp, DP.Space.L, translucent);
        panel.Width = Width;
        AutomationProperties.SetName(panel, "Tufty");
        return panel;
    }

    // MARK: 顶部：选中的那只

    static FrameworkElement Header(PanelModel m, PetInfo? pet)
    {
        var dock = new DockPanel { LastChildFill = true };
        var grid = UI.IconButton("square.grid.2x2", Text.One("panel.header.pets"), 28, () => m.Perform(new PetAction.ShowPets(null)));
        var gear = UI.IconButton("gearshape", Text.One("panel.header.settings"), 28, () => m.Perform(new PetAction.Settings()));
        gear.Margin = new Thickness(6, 0, 0, 0);
        grid.Margin = new Thickness(4, 0, 0, 0);
        DockPanel.SetDock(gear, Dock.Right);
        DockPanel.SetDock(grid, Dock.Right);
        if (m.HasSettingsPage) dock.Children.Add(gear);
        if (m.HasPetsPage) dock.Children.Add(grid);

        // 点头像、名字：去「我的桌宠」看这只的详情
        var who = new DockPanel { Background = Brushes.Transparent };
        var av = UI.Avatar(pet?.Head, 44, pet?.Status);
        av.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(av, Dock.Left);
        who.Children.Add(av);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameRow = new DockPanel { LastChildFill = true };
        // 状态标签永远完整显示，名字太长就让名字省略
        if (pet != null && pet.Status != PetStatus.OnDesk)
        {
            var chip = UI.StatusChip(pet.Status);
            chip.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(chip, Dock.Right);
            nameRow.Children.Add(chip);
        }
        var name = UI.Label(pet?.Name ?? Text.One("panel.header.noPet"), DP.Name, DP.Ink);
        name.VerticalAlignment = VerticalAlignment.Center;
        nameRow.Children.Add(name);
        // 名字短的时候标签紧跟在名字后面，不被推到最右边
        nameRow.HorizontalAlignment = HorizontalAlignment.Left;
        lines.Children.Add(nameRow);
        var mood = UI.Label(pet?.MoodLine ?? Text.One("panel.header.noPet.detail"), DP.Callout, DP.Ink2);
        mood.Margin = new Thickness(0, 3, 0, 0);
        lines.Children.Add(mood);
        who.Children.Add(lines);
        if (pet != null)
        {
            AutomationProperties.SetName(who, $"{pet.Name}，{pet.MoodLine}");
            if (m.HasPetsPage)
            {
                who.Cursor = Cursors.Hand;
                who.ToolTip = Text.One("panel.header.help", ("名字", pet.Name));
                who.MouseLeftButtonUp += (_, _) => m.Perform(new PetAction.ShowPets(pet.Id));
                AutomationProperties.SetHelpText(who, Text.One("panel.header.a11yHint"));
            }
        }
        dock.Children.Add(who);
        return dock;
    }

    // MARK: 中间：能做的事

    static IEnumerable<UIElement> Content(PanelModel m, PetInfo? pet)
    {
        switch (PanelModel.BodyFor(pet, m.Concealed))
        {
            case PanelModel.Body.Stored:
            {
                var sp = new StackPanel();
                var put = UI.Button(Text.One("panel.stored.putOnDesk"), ButtonKind.Primary, symbol: "arrow.down.to.line",
                                    click: () => m.Perform(new PetAction.PutOnDesk(pet!.Id)));
                put.HorizontalAlignment = HorizontalAlignment.Stretch;
                sp.Children.Add(put);
                var hint = UI.Label(Text.One("panel.stored.hint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3);
                hint.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(hint);
                yield return sp;
                break;
            }
            default:
                // 全部隐藏时按钮照样摆着，只是灰掉（不整块换掉）；显示 / 隐藏在下面那一行
                if (pet != null)
                {
                    yield return ActionGrid(pet, m.Pets, m.Concealed, m.Perform, m.HasCreate, m.Displays);
                    if (m.CanFollow) yield return FollowRow(pet, m.FollowerName, m.Concealed, m.Perform);
                }
                break;
        }
        if (m.Pets.Count > 0) yield return ShowHideRow(m);
    }

    /// 一只桌宠的四个快捷按钮：投喂、哄睡 / 叫醒、叫回来、收起（默认团子是「换成朋友」）。全部隐藏时也摆着，只是灰掉
    public static FrameworkElement ActionGrid(PetInfo pet, IReadOnlyList<PetInfo> pets, bool disabled, Action<PetAction> perform, bool canCreate = true,
        Func<IReadOnlyList<(nint Handle, string Name)>>? displays = null)
    {
        bool sleeping = pet.Status == PetStatus.Sleeping, following = pet.Status == PetStatus.Following;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void Put(Button b, int i, bool enabled, string? help)
        {
            // 用不了的按钮自己会淡到 0.45（StyledButton 的 disabled），这里不再叠一层
            b.IsEnabled = enabled && !disabled;
            if (help != null) { b.ToolTip = help; ToolTipService.SetShowOnDisabled(b, true); }
            Grid.SetRow(b, i / 2 * 2); Grid.SetColumn(b, i % 2 * 2);
            g.Children.Add(b);
        }
        Put(UI.ActionTile(Text.One("panel.action.feed"), "fork.knife", DP.Amber, click: () => perform(new PetAction.Feed(pet.Id))), 0, true, null);
        Put(UI.ActionTile(Text.One(sleeping ? "panel.action.wake" : "panel.action.sleep"), sleeping ? "sun.max.fill" : "moon.fill", DP.Ink2,
                          click: () => perform(new PetAction.ToggleSleep(pet.Id))), 1, !following,
            Text.One(following ? "panel.action.sleep.help.following" : sleeping ? "panel.action.wake.help" : "panel.action.sleep.help"));
        Put(UI.ActionTile(Text.One("panel.action.recall"), "arrow.down.to.line", DP.AccentText, click: () => perform(new PetAction.Recall(pet.Id))), 2, !following,
            Text.One(following ? "panel.action.recall.help.following" : "panel.action.recall.help"));
        if (displays != null)
        {
            var arrow = StickerPanelView.RecallMenu((Button)g.Children[2], pet.Id, perform, displays);
            Grid.SetRow(arrow, 2);
            g.Children.Add(arrow);
        }
        if (pet.IsDefault)
            Put(UI.ActionTile(Text.One("panel.action.replace"), "photo.badge.plus", DP.Sage, click: () => perform(new PetAction.NewPet())), 3, canCreate,
                Text.One("panel.action.replace.help"));
        else
        {
            bool can = PanelModel.CanPutAway(pet, pets);
            Put(UI.ActionTile(Text.One("panel.action.putAway"), "archivebox", DP.Ink2, click: () => perform(new PetAction.PutAway(pet.Id))), 3, can,
                Text.One(can ? "panel.action.putAway.help" : "panel.action.putAway.lastOne"));
        }
        if (disabled)
        {
            g.Background = Brushes.Transparent;     // 鼠标停在格子缝里也有提示
            g.ToolTip = Text.One("panel.action.concealed.help");
            ToolTipService.SetShowOnDisabled(g, true);
        }
        return g;
    }

    /// 「鼠标跟班」那一行：说明 + 开关
    public static FrameworkElement FollowRow(PetInfo pet, string? follower, bool disabled, Action<PetAction> perform)
    {
        bool on = pet.Status == PetStatus.Following;
        var dock = new DockPanel();
        var sw = UI.FollowSwitch(on, () => perform(new PetAction.SetFollower(on ? null : pet.Id)));
        sw.Margin = new Thickness(4, 0, 0, 0);
        sw.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(sw, Dock.Right);
        dock.Children.Add(sw);
        var t = new StackPanel();
        t.Children.Add(UI.Label(Text.One("ui.followRow.title"), Fonts.Body(12, FontWeights.Medium), DP.Ink));
        var d = UI.Label(on ? Text.One("ui.followRow.on") : follower != null ? Text.One("ui.followRow.other", ("名字", follower)) : Text.One("ui.followRow.off"),
                         DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        d.Margin = new Thickness(0, 2, 0, 0);
        t.Children.Add(d);
        dock.Children.Add(t);
        dock.IsEnabled = !disabled;
        if (disabled) dock.Opacity = 0.45;
        return dock;
    }

    /// 「全部桌宠」：标题和显示 / 隐藏开关一行，说明在下面占满一行。
    /// （Mac 是说明在标题下、开关在右边；Windows 的快捷键 Ctrl+Alt+P 比 ⌃⌥P 宽，那样说明会被挤成两行、韩文从词中间断开）
    static FrameworkElement ShowHideRow(PanelModel m)
    {
        var sp = new StackPanel();
        var dock = new DockPanel();
        var sw = UI.ShowHideSwitch(m.Concealed, m.HideKeys, () => m.Perform(new PetAction.ToggleConcealed()));
        sw.Margin = new Thickness(4, 0, 0, 0);
        sw.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(sw, Dock.Right);
        dock.Children.Add(sw);
        var title = UI.Label(Text.One("panel.showHide.title"), Fonts.Body(12, FontWeights.Medium), DP.Ink);
        title.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(title);
        sp.Children.Add(dock);
        var d = UI.Label(Text.One(m.Concealed ? "panel.showHide.detail.hidden" : "panel.showHide.detail.shown"), DP.Caption, DP.Ink3);
        d.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(d);
        return sp;
    }

    // MARK: 底部：所有桌宠 + 新建

    static FrameworkElement Footer(PanelModel m)
    {
        var dock = new DockPanel();
        var add = UI.Button(Text.One("panel.footer.new"), ButtonKind.Primary, ButtonSize.Small, () => m.Perform(new PetAction.NewPet()), "plus");
        add.Margin = new Thickness(8, 0, 0, 0);
        add.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(add, Dock.Right);
        if (m.HasCreate) dock.Children.Add(add);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3) };   // 给选中的圈留地方
        foreach (var p in m.Pets) row.Children.Add(AvatarButton(m, p));
        dock.Children.Add(new ScrollViewer
        {
            Content = row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        });
        return dock;
    }

    static Button AvatarButton(PanelModel m, PetInfo p)
    {
        bool selected = p.Id == m.SelectedId, stored = p.Status == PetStatus.Stored;
        // 收起来的：灰掉、淡一点，一眼能看出不在桌面上
        var av = UI.Avatar(stored && p.Head is BitmapSource b ? Grayscale(b) : p.Head, 28);
        if (stored) av.Opacity = 0.6;
        var ring = new Border
        {
            Child = av,
            Padding = new Thickness(1),
            BorderThickness = new Thickness(2),
            BorderBrush = selected ? DP.B(DP.Accent) : Brushes.Transparent,
            CornerRadius = new CornerRadius(17),
        };
        var btn = new Button { Content = ring, Margin = new Thickness(0, 0, 3, 0), Cursor = Cursors.Hand, Focusable = true };
        btn.Template = PlainTemplate();
        btn.Click += (_, _) => m.Select(p.Id);
        btn.ToolTip = stored ? Text.One("panel.avatar.stored.help", ("名字", p.Name)) : p.Name;
        AutomationProperties.SetName(btn, stored ? Text.One("panel.avatar.stored.a11y", ("名字", p.Name)) : p.Name);
        if (selected) AutomationProperties.SetItemStatus(btn, Text.One("win.ui.selected"));
        btn.ContextMenu = AvatarMenu(m, p);
        return btn;
    }

    /// 头像右键：详情、放到桌面上 / 收起、删除（造型、装扮在 W2 的画法做好后加）
    internal static ContextMenu AvatarMenu(PanelModel m, PetInfo p)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = p.Name, IsEnabled = false });
        MenuItem Item(string text, Action a, bool enabled = true)
        {
            var i = new MenuItem { Header = text, IsEnabled = enabled };
            i.Click += (_, _) => a();
            return i;
        }
        if (m.HasPetsPage) menu.Items.Add(Item(Text.One("panel.menu.detail"), () => m.Perform(new PetAction.ShowPets(p.Id))));
        if (p.Status == PetStatus.Stored)
            menu.Items.Add(Item(Text.One("panel.menu.putOnDesk"), () => m.Perform(new PetAction.PutOnDesk(p.Id))));
        else if (p.IsDefault)
        {
            if (m.HasCreate) menu.Items.Add(Item(Text.One("panel.action.replace"), () => m.Perform(new PetAction.NewPet())));
        }
        else
            menu.Items.Add(Item(Text.One("panel.menu.putAway"), () => m.Perform(new PetAction.PutAway(p.Id)), m.OnDeskCount > 1));
        if (!p.IsDefault && m.Pets.Count > 1)
            menu.Items.Add(Item(Text.One("panel.visibility.only"), () => m.Perform(new PetAction.ShowOnly(p.Id))));
        if (p.Status != PetStatus.Stored)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(PetMenus.Style(p, m.Perform));
        }
        if (!p.IsDefault)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Text.One("panel.menu.delete", ("名字", p.Name)), () => m.Perform(new PetAction.Delete(p.Id))));
        }
        return menu;
    }

    internal static ControlTemplate PlainTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        t.VisualTree = cp;
        return t;
    }

    /// 灰度（保留透明）：收起来的桌宠头像
    public static BitmapSource Grayscale(BitmapSource src)
    {
        var s = src.Format == PixelFormats.Pbgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
        int w = s.PixelWidth, h = s.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        s.CopyPixels(px, stride, 0);
        for (int i = 0; i < px.Length; i += 4)
        {
            byte y = (byte)Math.Round(0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]);
            px[i] = px[i + 1] = px[i + 2] = y;
        }
        var o = BitmapSource.Create(w, h, s.DpiX, s.DpiY, PixelFormats.Pbgra32, null, px, stride);
        o.Freeze();
        return o;
    }
}
