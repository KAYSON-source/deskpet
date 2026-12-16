using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tufty.Core;

namespace Tufty.UI;

/// 托盘面板的扁平样稿（V07 / V08，待用户选稿；App 还没用它）。和 PanelView 用同一个 PanelModel、同样的操作，只换排版：
/// 一块纯色面板，左右内边距 16；靠字号、留白和 1 DIP 分隔线分组；不要内层卡片、彩色图标底、渐变和按钮投影；
/// 只有主操作（放到桌面上、开始番茄钟）填强调色
public static class FlatPanelView
{
    public const double Width = 300;
    const double Pad = 16, Gap = 14;
    static double Inner => Width - 2 * Pad;

    public static FrameworkElement Build(PanelModel m)
    {
        var pet = m.Selected;
        var sp = new StackPanel();
        void Add(UIElement e, double gap = Gap)
        {
            if (sp.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            sp.Children.Add(e);
        }
        Add(Header(m, pet));
        if (pet != null) Add(Stats(pet), 16);
        var body = PanelModel.BodyFor(pet, m.Concealed);
        if (body == PanelModel.Body.Stored && pet != null) Add(StoredBlock(m, pet), 16);
        else if (pet != null) Add(Actions(pet, m.Pets, m.Concealed, m.Perform, m.HasCreate), 14);
        if (m.Pets.Count > 0)
        {
            Add(Line(), 12);
            if (pet != null && body != PanelModel.Body.Stored && m.CanFollow) Add(FollowRow(m, pet), 12);
            Add(ShowHideRow(m), 10);
        }
        if (m.Pomodoro is { } pomo)
        {
            Add(Line(), 12);
            Add(PomodoroRow(pomo, c => m.Perform(new PetAction.Pomodoro(c))), 12);
        }
        Add(Line(), 12);
        Add(Footer(m), 10);
        var panel = new Border
        {
            Child = sp,
            Width = Width,
            Padding = new Thickness(Pad, Pad, Pad, 12),
            Background = DP.B(DP.Raised),
            BorderBrush = DP.B(DP.Hairline),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),       // Windows 11 弹出面板的圆角
        };
        AutomationProperties.SetName(panel, "Tufty");
        return panel;
    }

    static Border Line() => new() { Height = 1, Background = DP.B(DP.Hairline), SnapsToDevicePixels = true };

    // MARK: 顶部

    static FrameworkElement Header(PanelModel m, PetInfo? pet)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (m.HasSettingsPage)
        {
            var gear = IconButton("gearshape", Text.One("panel.header.settings"), () => m.Perform(new PetAction.Settings()));
            DockPanel.SetDock(gear, Dock.Right);
            dock.Children.Add(gear);
        }
        if (m.HasPetsPage)
        {
            var grid = IconButton("square.grid.2x2", Text.One("panel.header.pets"), () => m.Perform(new PetAction.ShowPets(null)));
            grid.Margin = new Thickness(4, 0, 2, 0);
            DockPanel.SetDock(grid, Dock.Right);
            dock.Children.Add(grid);
        }
        var who = new DockPanel { Background = Brushes.Transparent };
        var av = Avatar(pet?.Head, 44);
        av.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(av, Dock.Left);
        who.Children.Add(av);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = UI.Label(pet?.Name ?? Text.One("panel.header.noPet"), Fonts.Title(16, FontWeights.SemiBold), DP.Ink);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        lines.Children.Add(name);
        // 第二行：在哪（状态）· 心情。状态排前面，放不下先省略心情
        string where = pet == null ? Text.One("panel.header.noPet.detail") : UI.ChipOf(pet.Status).Text;
        string line2 = pet == null ? where : $"{where} · {pet.MoodLine}";
        var sub = UI.Label(line2, Fonts.Body(12), DP.Ink2);
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sub.Margin = new Thickness(0, 2, 0, 0);
        lines.Children.Add(sub);
        who.Children.Add(lines);
        if (pet != null)
        {
            who.ToolTip = $"{pet.Name}\n{line2}";          // 省略了也能看到全名
            AutomationProperties.SetName(who, $"{pet.Name}，{line2}");
            if (m.HasPetsPage)
            {
                who.Cursor = Cursors.Hand;
                who.MouseLeftButtonUp += (_, _) => m.Perform(new PetAction.ShowPets(pet.Id));
                AutomationProperties.SetHelpText(who, Text.One("panel.header.a11yHint"));
            }
        }
        dock.Children.Add(who);
        return dock;
    }

    // MARK: 饱食、亲密：并排，数字 + 细条

    static FrameworkElement Stats(PetInfo pet)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var hunger = Stat.Hunger;
        bool low = hunger.Low is { } t && pet.Hunger < t;
        var a = StatCell(hunger.Name, pet.Hunger, low ? DP.Brick : DP.Accent, low ? hunger.LowText : null);
        var b = StatCell(Stat.Affection.Name, pet.Affection, DP.Accent, null);
        Grid.SetColumn(b, 2);
        g.Children.Add(a);
        g.Children.Add(b);
        return g;
    }

    static FrameworkElement StatCell(string name, double value, DPColor tint, string? warning)
    {
        var sp = new StackPanel();
        var row = new DockPanel();
        var num = UI.Label($"{value:0}", Fonts.Body(13, FontWeights.SemiBold, tabular: true), warning != null ? DP.Brick : DP.Ink);
        DockPanel.SetDock(num, Dock.Right);
        row.Children.Add(num);
        var label = UI.Label(warning != null ? $"{name} · {warning}" : name, Fonts.Body(12, FontWeights.Medium), warning != null ? DP.Brick : DP.Ink2);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(label);
        sp.Children.Add(row);
        var track = new Grid { Height = 4, Margin = new Thickness(0, 7, 0, 0) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = DP.B(DP.Ink.Opacity(DP.Dark ? 0.14 : 0.08)) });
        var fill = new Border { CornerRadius = new CornerRadius(2), Background = DP.B(tint), HorizontalAlignment = HorizontalAlignment.Left };
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * Math.Clamp(value / 100, 0, 1);
        track.Children.Add(fill);
        sp.Children.Add(track);
        AutomationProperties.SetName(sp, $"{name} {value:0}" + (warning != null ? $"，{warning}" : ""));
        return sp;
    }

    // MARK: 四个操作：先试一排四个，字放不下就两行两列

    public static FrameworkElement Actions(PetInfo pet, IReadOnlyList<PetInfo> pets, bool concealed, Action<PetAction> perform, bool canCreate = true)
    {
        bool sleeping = pet.Status == PetStatus.Sleeping, following = pet.Status == PetStatus.Following;
        var items = new List<(string Title, string Symbol, bool Enabled, string? Help, Action Click)>
        {
            (Text.One("panel.action.feed"), "fork.knife", true, null, () => perform(new PetAction.Feed(pet.Id))),
            (Text.One(sleeping ? "panel.action.wake" : "panel.action.sleep"), sleeping ? "sun.max.fill" : "moon.fill", !following,
                Text.One(following ? "panel.action.sleep.help.following" : sleeping ? "panel.action.wake.help" : "panel.action.sleep.help"),
                () => perform(new PetAction.ToggleSleep(pet.Id))),
            (Text.One("panel.action.recall"), "arrow.down.to.line", !following,
                Text.One(following ? "panel.action.recall.help.following" : "panel.action.recall.help"), () => perform(new PetAction.Recall(pet.Id))),
        };
        if (pet.IsDefault)
            items.Add((Text.One("panel.action.replace"), "photo.badge.plus", canCreate, Text.One("panel.action.replace.help"), () => perform(new PetAction.NewPet())));
        else
        {
            bool can = PanelModel.CanPutAway(pet, pets);
            items.Add((Text.One("panel.action.putAway"), "archivebox", can, Text.One(can ? "panel.action.putAway.help" : "panel.action.putAway.lastOne"),
                       () => perform(new PetAction.PutAway(pet.Id))));
        }
        var font = Fonts.Body(12, FontWeights.Medium);
        const double gap = 4;
        double col4 = (Inner - 3 * gap) / 4 - 8;          // 一格里字能用的宽度（左右各留 4）
        bool oneRow = items.All(i => TextWidth(i.Title, font) <= col4);
        var grid = new UniformGrid { Columns = oneRow ? 4 : 2, Margin = new Thickness(-gap / 2) };
        foreach (var (title, symbol, enabled, help, click) in items)
        {
            FrameworkElement content;
            if (oneRow)
            {
                var v = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                var ic = UI.Icon(symbol, 20, DP.AccentText);
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                v.Children.Add(ic);
                var l = UI.Label(title, font, DP.Ink);
                l.HorizontalAlignment = HorizontalAlignment.Center;
                l.Margin = new Thickness(0, 6, 0, 0);
                v.Children.Add(l);
                content = v;
            }
            else
            {
                var h = new DockPanel();
                var ic = UI.Icon(symbol, 16, DP.AccentText);
                ic.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(ic, Dock.Left);
                h.Children.Add(ic);
                var l = UI.Label(title, font, DP.Ink);
                l.TextTrimming = TextTrimming.CharacterEllipsis;
                l.VerticalAlignment = VerticalAlignment.Center;
                h.Children.Add(l);
                content = h;
            }
            var b = FlatButton(content, title, oneRow ? new Thickness(4, 10, 4, 8) : new Thickness(10, 9, 8, 9),
                               oneRow ? HorizontalAlignment.Center : HorizontalAlignment.Left);
            b.Margin = new Thickness(gap / 2);
            b.IsEnabled = enabled && !concealed;
            string? why = concealed ? Text.One("panel.action.concealed.help") : help;
            if (why != null) { b.ToolTip = why; ToolTipService.SetShowOnDisabled(b, true); AutomationProperties.SetHelpText(b, why); }
            b.Click += (_, _) => click();
            grid.Children.Add(b);
        }
        return grid;
    }

    static double TextWidth(string s, TextStyle f) =>
        new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(f.Family, FontStyles.Normal, f.Weight, FontStretches.Normal),
                          f.Size, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace;

    // MARK: 收起来的那只

    static FrameworkElement StoredBlock(PanelModel m, PetInfo pet)
    {
        var sp = new StackPanel();
        var put = PrimaryButton(Text.One("panel.stored.putOnDesk"), "arrow.down.to.line", () => m.Perform(new PetAction.PutOnDesk(pet.Id)));
        put.HorizontalAlignment = HorizontalAlignment.Stretch;
        sp.Children.Add(put);
        var hint = UI.Label(Text.One("panel.stored.hint"), Fonts.Body(11), DP.Ink3, wrap: true, maxLines: 3);
        hint.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(hint);
        return sp;
    }

    // MARK: 这只跟不跟鼠标、全部显示还是隐藏：各一行

    static FrameworkElement FollowRow(PanelModel m, PetInfo pet)
    {
        bool on = pet.Status == PetStatus.Following;
        string? detail = !on && m.FollowerName is { } f ? Text.One("ui.followRow.other", ("名字", f)) : null;
        var seg = Choice([Text.One("ui.followSwitch.desk"), Text.One("ui.followSwitch.follow")], on ? 1 : 0,
                         i => { if ((i == 1) != on) m.Perform(new PetAction.SetFollower(on ? null : pet.Id)); }, Text.One("ui.followSwitch.label"));
        var row = Row(Text.One("ui.followRow.title"), detail, seg);
        row.IsEnabled = !m.Concealed;
        if (m.Concealed) row.Opacity = 0.45;
        row.ToolTip = Text.One(on ? "ui.followRow.on" : "ui.followRow.off");
        return row;
    }

    static FrameworkElement ShowHideRow(PanelModel m)
    {
        var seg = Choice([Text.One("ui.showHide.show"), Text.One("ui.showHide.hide")], m.Concealed ? 1 : 0,
                         i => { if ((i == 1) != m.Concealed) m.Perform(new PetAction.ToggleConcealed()); }, Text.One("ui.showHide.label"));
        string? keys = m.HideKeys is { } k ? string.Join("+", k) : null;
        var row = Row(Text.One("panel.showHide.title"), keys, seg);
        row.ToolTip = Text.One(m.Concealed ? "panel.showHide.detail.hidden" : "panel.showHide.detail.shown")
                      + (keys != null ? "\n" + Text.One("ui.showHide.keysHelp") : "");
        return row;
    }

    /// 一行：左边标题（下面一行小字），右边控件
    static DockPanel Row(string title, string? detail, FrameworkElement right)
    {
        var dock = new DockPanel { LastChildFill = true };
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var tl = UI.Label(title, Fonts.Body(13, FontWeights.Medium), DP.Ink);
        tl.TextTrimming = TextTrimming.CharacterEllipsis;
        t.Children.Add(tl);
        if (detail != null)
        {
            var d = UI.Label(detail, Fonts.Body(11), DP.Ink3);
            d.TextTrimming = TextTrimming.CharacterEllipsis;
            d.Margin = new Thickness(0, 1, 0, 0);
            t.Children.Add(d);
        }
        dock.Children.Add(t);
        return dock;
    }

    /// 两个选项：选中的用强调色字 + 底下一道短线（形状和文字都表达选中，不只靠颜色）
    static FrameworkElement Choice(IReadOnlyList<string> options, int selected, Action<int> pick, string label)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < options.Count; i++)
        {
            int k = i;
            bool on = i == selected;
            var v = new StackPanel();
            var t = UI.Label(options[i], Fonts.Body(12, on ? FontWeights.SemiBold : FontWeights.Normal), on ? DP.AccentText : DP.Ink2);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            v.Children.Add(t);
            v.Children.Add(new Border
            {
                Height = 2, Width = 14, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 3, 0, 0),
                Background = on ? DP.B(DP.Accent) : Brushes.Transparent,
            });
            var b = FlatButton(v, options[i], new Thickness(9, 5, 9, 3), HorizontalAlignment.Center, radius: 5);
            if (on) AutomationProperties.SetItemStatus(b, "selected");
            b.Click += (_, _) => pick(k);
            sp.Children.Add(b);
        }
        var box = new Border
        {
            Child = sp, Padding = new Thickness(2), CornerRadius = new CornerRadius(7),
            Background = DP.B(DP.Ink.Opacity(DP.Dark ? 0.08 : 0.05)),
        };
        AutomationProperties.SetName(box, label);
        return box;
    }

    // MARK: 番茄钟：没开始只占一行；进行中显示时间和控制

    static FrameworkElement PomodoroRow(PomodoroInfo info, Action<PomodoroCommand> send)
    {
        bool idle = info.Phase == Pomodoro.Phase.Idle;
        var dock = new DockPanel { LastChildFill = true };
        if (idle)
        {
            var start = PrimaryButton(Text.One("ui.pomodoroCard.start", ("分钟", $"{info.FocusMinutes}")), null, () => send(PomodoroCommand.Start), small: true);
            start.ToolTip = Text.One("ui.pomodoroCard.startHelp");
            start.VerticalAlignment = VerticalAlignment.Center;
            start.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(start, Dock.Right);
            dock.Children.Add(start);
        }
        else
        {
            var ctrls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            void Btn(string sym, string help, PomodoroCommand c)
            {
                var b = IconButton(sym, help, () => send(c), 14);
                b.Margin = new Thickness(2, 0, 0, 0);
                ctrls.Children.Add(b);
            }
            if (info.Paused) Btn("play.fill", Text.One("ui.pomodoroCard.resume"), PomodoroCommand.Resume);
            else Btn("pause.fill", Text.One("ui.pomodoroCard.pause"), PomodoroCommand.Pause);
            Btn("forward.end.fill", Text.One(info.Phase == Pomodoro.Phase.Focus ? "ui.pomodoroCard.skipFocus" : "ui.pomodoroCard.skipBreak"), PomodoroCommand.Skip);
            Btn("stop.fill", Text.One("ui.pomodoroCard.stop"), PomodoroCommand.Stop);
            DockPanel.SetDock(ctrls, Dock.Right);
            dock.Children.Add(ctrls);
        }
        var ic = UI.Icon(idle ? "timer" : info.Phase == Pomodoro.Phase.Focus ? "timer" : "cup.and.saucer.fill", 16, idle ? DP.Ink2 : DP.AccentText);
        ic.VerticalAlignment = VerticalAlignment.Center;
        ic.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (idle)
        {
            text.Children.Add(UI.Label(Text.One("ui.pomodoroCard.title"), Fonts.Body(13, FontWeights.Medium), DP.Ink));
            var d = UI.Label(info.DoneText, Fonts.Body(11), DP.Ink3);
            d.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(d);
        }
        else
        {
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(UI.Label(info.Paused ? Text.One("ui.pomodoroCard.paused") : Pomodoro.Title(info.Phase), Fonts.Body(13, FontWeights.Medium), DP.Ink));
            var clock = UI.Label(info.Clock, Fonts.Body(15, FontWeights.SemiBold, tabular: true), info.Paused ? DP.Ink3 : DP.Ink);
            clock.Margin = new Thickness(6, -1, 0, 0);
            top.Children.Add(clock);
            text.Children.Add(top);
            var d = UI.Label(info.ProgressText, Fonts.Body(11), DP.Ink3);
            d.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(d);
        }
        dock.Children.Add(text);
        AutomationProperties.SetName(dock, idle ? Text.One("ui.pomodoroCard.a11yIdle", ("完成情况", info.DoneText))
            : Text.One("ui.pomodoroCard.a11y", ("状态", info.Summary), ("完成情况", info.DoneText)));
        return dock;
    }

    // MARK: 底部：切换桌宠 + 新建

    static FrameworkElement Footer(PanelModel m)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (m.HasCreate)
        {
            var add = new StackPanel { Orientation = Orientation.Horizontal };
            var plus = UI.Icon("plus", 13, DP.AccentText);
            plus.VerticalAlignment = VerticalAlignment.Center;
            plus.Margin = new Thickness(0, 0, 5, 0);
            add.Children.Add(plus);
            add.Children.Add(UI.Label(Text.One("panel.footer.new"), Fonts.Body(13, FontWeights.SemiBold), DP.AccentText));
            var b = FlatButton(add, Text.One("panel.footer.new"), new Thickness(8, 6, 8, 6), HorizontalAlignment.Center);
            b.Click += (_, _) => m.Perform(new PetAction.NewPet());
            b.Margin = new Thickness(8, 0, -8, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(b, Dock.Right);
            dock.Children.Add(b);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var p in m.Pets) row.Children.Add(AvatarButton(m, p));
        // 只有一只：头像旁边写上名字（和概念稿一样）
        if (m.Pets.Count == 1)
        {
            var n = UI.Label(m.Pets[0].Name, Fonts.Body(12), DP.Ink2);
            n.VerticalAlignment = VerticalAlignment.Center;
            n.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(n);
        }
        dock.Children.Add(new ScrollViewer
        {
            Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
        });
        return dock;
    }

    static Button AvatarButton(PanelModel m, PetInfo p)
    {
        bool selected = p.Id == m.SelectedId, stored = p.Status == PetStatus.Stored;
        var av = Avatar(stored && p.Head is BitmapSource b ? PanelView.Grayscale(b) : p.Head, 28);
        if (stored) av.Opacity = 0.6;
        var ring = new Border
        {
            Child = av, Padding = new Thickness(1), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(17),
            BorderBrush = selected ? DP.B(DP.Accent) : Brushes.Transparent,
        };
        var btn = new Button { Content = ring, Margin = new Thickness(0, 0, 2, 0), Cursor = Cursors.Hand, Focusable = true, Template = PanelView.PlainTemplate() };
        btn.FocusVisualStyle = UI.FocusRing(new CornerRadius(17));
        btn.Click += (_, _) => m.Select(p.Id);
        btn.ToolTip = stored ? Text.One("panel.avatar.stored.help", ("名字", p.Name)) : p.Name;
        AutomationProperties.SetName(btn, stored ? Text.One("panel.avatar.stored.a11y", ("名字", p.Name)) : p.Name);
        if (selected) AutomationProperties.SetItemStatus(btn, "selected");
        btn.ContextMenu = PanelView.AvatarMenu(m, p);
        return btn;
    }

    /// 头像：纯色浅底圆（不用渐变），照片头稍微往下放一点，和现在的一样
    static FrameworkElement Avatar(ImageSource? image, double size)
    {
        var circle = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Background = DP.B(DP.Ink.Opacity(DP.Dark ? 0.10 : 0.05)), ClipToBounds = true,
        };
        if (image != null)
        {
            var img = new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.07), RenderTransform = new TranslateTransform(0, size * 0.03) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            circle.Child = img;
            circle.Clip = new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2);
        }
        else circle.Child = UI.Icon("pawprint.fill", size * 0.38, DP.AccentText);
        return circle;
    }

    // MARK: 扁平按钮

    /// 平时透明，悬停浅浅一层底，按下深一点；用不了的淡到 0.4；键盘焦点一圈强调色
    static Button FlatButton(FrameworkElement content, string name, Thickness padding, HorizontalAlignment align, double radius = 6)
    {
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true, HorizontalContentAlignment = align };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.PaddingProperty, padding);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Ink.Opacity(DP.Dark ? 0.08 : 0.05)), "bd"));
        var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Ink.Opacity(DP.Dark ? 0.13 : 0.09)), "bd"));
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press); tpl.Triggers.Add(off);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(radius));
        AutomationProperties.SetName(b, name);
        return b;
    }

    static Button IconButton(string symbol, string help, Action click, double size = 16)
    {
        var b = FlatButton(UI.Icon(symbol, size, DP.Ink2), help, new Thickness(6), HorizontalAlignment.Center);
        b.ToolTip = help;
        b.Click += (_, _) => click();
        return b;
    }

    /// 主操作：唯一填强调色的按钮（不加投影）
    static Button PrimaryButton(string title, string? symbol, Action click, bool small = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (symbol != null)
        {
            var ic = UI.Icon(symbol, 14, DP.OnAccent);
            ic.Margin = new Thickness(0, 0, 6, 0);
            ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic);
        }
        sp.Children.Add(UI.Label(title, Fonts.Body(small ? 12 : 13, FontWeights.SemiBold), DP.OnAccent));
        var b = new Button { Content = sp, Cursor = Cursors.Hand, Focusable = true };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetValue(Border.BackgroundProperty, DP.B(DP.Accent));
        bd.SetValue(Border.PaddingProperty, small ? new Thickness(12, 6, 12, 6) : new Thickness(12, 8, 12, 8));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.AccentPressed), "bd"));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.92, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(6));
        AutomationProperties.SetName(b, title);
        b.Click += (_, _) => click();
        return b;
    }
}
