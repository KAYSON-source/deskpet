using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Tufty.Core;

namespace Tufty.UI;

/// 托盘面板「奶油贴纸 + 轻液态玻璃」样稿（V07 / V08 定稿方向，docs/design/panel-glass.png；App 还没用它）。
/// 和 PanelView 同一个 PanelModel、同样的操作（Windows 保留自己的四个操作和团子），只换排版和外壳：
/// 暖白底、大圆角、低饱和彩色操作块、蓝色主按钮；glass = 外壳用轻玻璃（背景柔化、微透、细亮边），
/// 文字、图标、状态条、角色都不透明。glass = false 就是纯色回退
public static class CreamPanelView
{
    public const double Width = 300;
    const double Pad = 18;
    static double Inner => Width - 2 * Pad;

    /// backdrop：玻璃底下要柔化的画面（出图时是模拟的壁纸；App 里由系统的 Acrylic 负责，这里传 null）
    public static FrameworkElement Build(PanelModel m, bool glass = false, Brush? backdrop = null)
    {
        var pet = m.Selected;
        var sp = new StackPanel();
        void Add(UIElement e, double gap)
        {
            if (sp.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            sp.Children.Add(e);
        }
        Add(Header(m, pet), 0);
        if (pet != null) Add(Stats(pet), 16);
        var body = PanelModel.BodyFor(pet, m.Concealed);
        if (body == PanelModel.Body.Stored && pet != null) Add(StoredBlock(m, pet), 16);
        else if (pet != null) Add(Actions(pet, m.Pets, m.Concealed, m.Perform, m.HasCreate), 16);
        if (m.Pets.Count > 0)
        {
            Add(Line(), 16);
            if (pet != null && body != PanelModel.Body.Stored && m.CanFollow) Add(FollowRow(m, pet), 12);
            Add(ShowHideRow(m), 10);
        }
        if (m.Pomodoro is { } pomo) Add(PomodoroBlock(pomo, c => m.Perform(new PetAction.Pomodoro(c))), 14);
        Add(Footer(m), 14);

        const double radius = 22;
        var shell = new Grid { Width = Width };
        if (glass)
        {
            // 底下的画面：柔化（模糊）后铺一层半透明暖白，再加一道细亮边
            if (backdrop != null)
                shell.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(radius), Background = backdrop, ClipToBounds = true,
                    Effect = new BlurEffect { Radius = 28, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality },
                });
            shell.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = DP.B(Paper.Opacity(DP.Dark ? 0.78 : 0.72)) });
            shell.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush(DP.C(new DPColor(0xFFFFFF, 0xFFFFFF, DP.Dark ? 0.22 : 0.9)),
                                                      DP.C(new DPColor(0xFFFFFF, 0xFFFFFF, DP.Dark ? 0.06 : 0.35)), 90),
            });
        }
        else
            shell.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(radius), Background = DP.B(Paper),
                BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(1),
            });
        sp.Margin = new Thickness(Pad, Pad, Pad, 16);
        shell.Children.Add(sp);
        AutomationProperties.SetName(shell, "Tufty");
        return shell;
    }

    /// 面板的纸面：浅色是暖白（奶油），深色是主题的面板色
    static DPColor Paper => DP.Dark ? DP.Raised : DPColor.Mix(DP.Raised, new DPColor(0xFFF9EC, 0xFFF9EC), 0.55);

    static Border Line() => new() { Height = 1, Background = DP.B(DP.Hairline), SnapsToDevicePixels = true };

    // MARK: 顶部

    static FrameworkElement Header(PanelModel m, PetInfo? pet)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (m.HasSettingsPage)
        {
            var gear = IconButton("gearshape", Text.One("panel.header.settings"), () => m.Perform(new PetAction.Settings()), 18);
            gear.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(gear, Dock.Right);
            dock.Children.Add(gear);
        }
        if (m.HasPetsPage)
        {
            var grid = IconButton("square.grid.2x2", Text.One("panel.header.pets"), () => m.Perform(new PetAction.ShowPets(null)), 18);
            grid.Margin = new Thickness(2, 0, 2, 0);
            grid.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(grid, Dock.Right);
            dock.Children.Add(grid);
        }
        var who = new DockPanel { Background = Brushes.Transparent };
        var av = Avatar(pet?.Head, 52);
        av.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(av, Dock.Left);
        who.Children.Add(av);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = UI.Label(pet?.Name ?? Text.One("panel.header.noPet"), Fonts.Title(18, FontWeights.SemiBold), DP.Ink);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        lines.Children.Add(name);
        string where = pet == null ? Text.One("panel.header.noPet.detail") : UI.ChipOf(pet.Status).Text;
        string line2 = pet == null ? where : $"{where} · {pet.MoodLine}";
        var sub = UI.Label(line2, Fonts.Body(12), DP.Ink2);
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sub.Margin = new Thickness(0, 3, 0, 0);
        lines.Children.Add(sub);
        who.Children.Add(lines);
        if (pet != null)
        {
            who.ToolTip = $"{pet.Name}\n{line2}";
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

    // MARK: 饱食、亲密：并排，图标 + 数字 + 彩色细条

    static FrameworkElement Stats(PetInfo pet)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var hunger = Stat.Hunger;
        bool low = hunger.Low is { } t && pet.Hunger < t;
        var a = StatCell(hunger, pet.Hunger, low ? DP.Brick : DP.Amber, low ? hunger.LowText : null);
        var b = StatCell(Stat.Affection, pet.Affection, DP.Rose, null);
        Grid.SetColumn(b, 2);
        g.Children.Add(a);
        g.Children.Add(b);
        return g;
    }

    static FrameworkElement StatCell(Stat stat, double value, DPColor tint, string? warning)
    {
        var sp = new StackPanel();
        var row = new DockPanel();
        var num = UI.Label($"{value:0}", Fonts.Body(14, FontWeights.SemiBold, tabular: true), warning != null ? DP.Brick : DP.Ink);
        num.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(num, Dock.Right);
        row.Children.Add(num);
        var ic = UI.Icon(stat.Symbol, 14, tint);
        ic.Margin = new Thickness(0, 0, 6, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(ic, Dock.Left);
        row.Children.Add(ic);
        var label = UI.Label(stat.Name, Fonts.Body(13, FontWeights.Medium), warning != null ? DP.Brick : DP.Ink);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        sp.Children.Add(row);
        var track = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 0) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = DP.B(DP.Accent.Opacity(DP.Dark ? 0.16 : 0.08)) });
        var fill = new Border { CornerRadius = new CornerRadius(3), Background = DP.B(tint), HorizontalAlignment = HorizontalAlignment.Left };
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * Math.Clamp(value / 100, 0, 1);
        track.Children.Add(fill);
        sp.Children.Add(track);
        if (warning != null)
        {
            // 「饿了」单独一行小红字，放在条下面（长语言里不和名字、数字挤在一起）
            var w = UI.Label(warning, Fonts.Body(11, FontWeights.Medium), DP.Brick);
            w.TextTrimming = TextTrimming.CharacterEllipsis;
            w.Margin = new Thickness(0, 4, 0, 0);
            sp.Children.Add(w);
        }
        AutomationProperties.SetName(sp, $"{stat.Name} {value:0}" + (warning != null ? $"，{warning}" : ""));
        return sp;
    }

    // MARK: 四个操作：低饱和彩色块，先试一排四个，字放不下就两行两列

    static readonly DPColor Lavender = new(0x7B5CC7, 0xB7A3F0);

    public static FrameworkElement Actions(PetInfo pet, IReadOnlyList<PetInfo> pets, bool concealed, Action<PetAction> perform, bool canCreate = true)
    {
        bool sleeping = pet.Status == PetStatus.Sleeping, following = pet.Status == PetStatus.Following;
        var items = new List<(string Title, string Symbol, DPColor Tint, bool Enabled, string? Help, Action Click)>
        {
            (Text.One("panel.action.feed"), "fork.knife", DP.Amber, true, null, () => perform(new PetAction.Feed(pet.Id))),
            (Text.One(sleeping ? "panel.action.wake" : "panel.action.sleep"), sleeping ? "sun.max.fill" : "moon.fill", Lavender, !following,
                Text.One(following ? "panel.action.sleep.help.following" : sleeping ? "panel.action.wake.help" : "panel.action.sleep.help"),
                () => perform(new PetAction.ToggleSleep(pet.Id))),
            (Text.One("panel.action.recall"), "arrow.down.to.line", DP.Sage, !following,
                Text.One(following ? "panel.action.recall.help.following" : "panel.action.recall.help"), () => perform(new PetAction.Recall(pet.Id))),
        };
        if (pet.IsDefault)
            items.Add((Text.One("panel.action.replace"), "photo.badge.plus", DP.AccentText, canCreate, Text.One("panel.action.replace.help"), () => perform(new PetAction.NewPet())));
        else
        {
            bool can = PanelModel.CanPutAway(pet, pets);
            items.Add((Text.One("panel.action.putAway"), "archivebox", DP.AccentText, can, Text.One(can ? "panel.action.putAway.help" : "panel.action.putAway.lastOne"),
                       () => perform(new PetAction.PutAway(pet.Id))));
        }
        var font = Fonts.Body(13, FontWeights.SemiBold);
        const double gap = 8;
        double col4 = (Inner - 3 * gap) / 4 - 8;
        bool oneRow = items.All(i => TextWidth(i.Title, font) <= col4);
        var grid = new UniformGrid { Columns = oneRow ? 4 : 2, Margin = new Thickness(-gap / 2) };
        foreach (var (title, symbol, tint, enabled, help, click) in items)
        {
            FrameworkElement content;
            var ink = DPColor.Mix(tint, DP.Ink, DP.Dark ? 0.1 : 0.35);       // 字比图标深一点，浅底上看得清
            if (oneRow)
            {
                var v = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                var ic = UI.Icon(symbol, 22, tint);
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                v.Children.Add(ic);
                var l = UI.Label(title, font, ink);
                l.HorizontalAlignment = HorizontalAlignment.Center;
                l.Margin = new Thickness(0, 7, 0, 0);
                v.Children.Add(l);
                content = v;
            }
            else
            {
                var h = new DockPanel();
                var ic = UI.Icon(symbol, 18, tint);
                ic.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(ic, Dock.Left);
                h.Children.Add(ic);
                var l = UI.Label(title, font, ink);
                l.TextTrimming = TextTrimming.CharacterEllipsis;
                l.VerticalAlignment = VerticalAlignment.Center;
                h.Children.Add(l);
                content = h;
            }
            var b = Tile(content, title, tint, oneRow ? new Thickness(4, 14, 4, 12) : new Thickness(12, 12, 8, 12),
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
        hint.Margin = new Thickness(2, 8, 0, 0);
        sp.Children.Add(hint);
        return sp;
    }

    // MARK: 这只跟不跟鼠标、全部显示还是隐藏：图标 + 标题 + 两段切换

    static FrameworkElement FollowRow(PanelModel m, PetInfo pet)
    {
        bool on = pet.Status == PetStatus.Following;
        string? detail = !on && m.FollowerName is { } f ? Text.One("ui.followRow.other", ("名字", f)) : null;
        var seg = Pill([Text.One("ui.followSwitch.desk"), Text.One("ui.followSwitch.follow")], on ? 1 : 0,
                       i => { if ((i == 1) != on) m.Perform(new PetAction.SetFollower(on ? null : pet.Id)); }, Text.One("ui.followSwitch.label"));
        var row = Row("cursorarrow.motionlines", Text.One("ui.followRow.title"), detail, seg);
        row.IsEnabled = !m.Concealed;
        if (m.Concealed) row.Opacity = 0.45;
        row.ToolTip = Text.One(on ? "ui.followRow.on" : "ui.followRow.off");
        return row;
    }

    static FrameworkElement ShowHideRow(PanelModel m)
    {
        var seg = Pill([Text.One("ui.showHide.show"), Text.One("ui.showHide.hide")], m.Concealed ? 1 : 0,
                       i => { if ((i == 1) != m.Concealed) m.Perform(new PetAction.ToggleConcealed()); }, Text.One("ui.showHide.label"));
        string? keys = m.HideKeys is { } k ? string.Join("+", k) : null;
        var row = Row(m.Concealed ? "eye.slash.fill" : "eye", Text.One("panel.showHide.title"), keys, seg);
        row.ToolTip = Text.One(m.Concealed ? "panel.showHide.detail.hidden" : "panel.showHide.detail.shown")
                      + (keys != null ? "\n" + Text.One("ui.showHide.keysHelp") : "");
        return row;
    }

    static DockPanel Row(string symbol, string title, string? detail, FrameworkElement right)
    {
        var dock = new DockPanel { LastChildFill = true };
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        var ic = UI.Icon(symbol, 16, DP.Ink2);
        ic.VerticalAlignment = VerticalAlignment.Center;
        ic.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var tl = UI.Label(title, Fonts.Body(14, FontWeights.SemiBold), DP.Ink);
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

    /// 两段切换：浅蓝底槽里，选中的是一块白色小贴纸（浮起一点），字用强调色加粗
    static FrameworkElement Pill(IReadOnlyList<string> options, int selected, Action<int> pick, string label)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < options.Count; i++)
        {
            int k = i;
            bool on = i == selected;
            var t = UI.Label(options[i], Fonts.Body(13, on ? FontWeights.SemiBold : FontWeights.Normal), on ? DP.AccentText : DP.Ink2);
            var b = new Button { Content = t, Cursor = Cursors.Hand, Focusable = true, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0) };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.BackgroundProperty, on ? DP.B(DP.Dark ? DP.Accent.Opacity(0.22) : new DPColor(0xFFFFFF, 0xFFFFFF)) : Brushes.Transparent);
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            if (on && !DP.Dark) bd.SetValue(UIElement.EffectProperty, new DropShadowEffect { Opacity = 0.10, BlurRadius = 4, ShadowDepth = 1, Direction = 270 });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            if (!on)
            {
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Ink.Opacity(0.05)), "bd"));
                tpl.Triggers.Add(hover);
            }
            b.Template = tpl;
            b.FocusVisualStyle = UI.FocusRing(new CornerRadius(8));
            AutomationProperties.SetName(b, options[i]);
            if (on) AutomationProperties.SetItemStatus(b, "selected");
            b.Click += (_, _) => pick(k);
            sp.Children.Add(b);
        }
        var box = new Border
        {
            Child = sp, Padding = new Thickness(3), CornerRadius = new CornerRadius(11),
            Background = DP.B(DP.Accent.Opacity(DP.Dark ? 0.12 : 0.07)),
        };
        AutomationProperties.SetName(box, label);
        return box;
    }

    // MARK: 番茄钟：一块浅蓝圆角块；没开始只一行，进行中显示时间和控制

    static FrameworkElement PomodoroBlock(PomodoroInfo info, Action<PomodoroCommand> send)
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
        var ic = UI.Icon(idle || info.Phase == Pomodoro.Phase.Focus ? "timer" : "cup.and.saucer.fill", 18, DP.AccentText);
        ic.VerticalAlignment = VerticalAlignment.Center;
        ic.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (idle)
        {
            text.Children.Add(UI.Label(Text.One("ui.pomodoroCard.title"), Fonts.Body(14, FontWeights.SemiBold), DP.Ink));
            var d = UI.Label(info.DoneText, Fonts.Body(11), DP.Ink3);
            d.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(d);
        }
        else
        {
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(UI.Label(info.Paused ? Text.One("ui.pomodoroCard.paused") : Pomodoro.Title(info.Phase), Fonts.Body(14, FontWeights.SemiBold), DP.Ink));
            var clock = UI.Label(info.Clock, Fonts.Body(16, FontWeights.SemiBold, tabular: true), info.Paused ? DP.Ink3 : DP.AccentText);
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
        return new Border
        {
            Child = dock, Padding = new Thickness(14, 12, 12, 12), CornerRadius = new CornerRadius(16),
            Background = DP.B(DP.Accent.Opacity(DP.Dark ? 0.12 : 0.07)),
        };
    }

    // MARK: 底部：头像（多了收成 +N）+ 新建

    const int MaxAvatars = 4;

    static FrameworkElement Footer(PanelModel m)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (m.HasCreate)
        {
            var add = new StackPanel { Orientation = Orientation.Horizontal };
            var plus = UI.Icon("plus", 13, DP.AccentText);
            plus.VerticalAlignment = VerticalAlignment.Center;
            plus.Margin = new Thickness(0, 0, 6, 0);
            add.Children.Add(plus);
            add.Children.Add(UI.Label(Text.One("panel.footer.new"), Fonts.Body(13, FontWeights.SemiBold), DP.AccentText));
            var b = SoftButton(add, Text.One("panel.footer.new"));
            b.Click += (_, _) => m.Perform(new PetAction.NewPet());
            b.Margin = new Thickness(8, 0, 0, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(b, Dock.Right);
            dock.Children.Add(b);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        // 多于 MaxAvatars 只：先摆选中的那只和它前后的，剩下的收成「+N」（点了去宠物屋看全部）
        var shown = m.Pets.Count <= MaxAvatars ? m.Pets.ToList()
            : m.Pets.Where(p => p.Id == m.SelectedId).Concat(m.Pets.Where(p => p.Id != m.SelectedId)).Take(MaxAvatars - 1).ToList();
        foreach (var p in m.Pets.Where(shown.Contains)) row.Children.Add(AvatarButton(m, p));
        int more = m.Pets.Count - shown.Count;
        if (more > 0)
        {
            var t = UI.Label($"+{more}", Fonts.Body(12, FontWeights.SemiBold), DP.AccentText);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            var chip = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = DP.B(DP.Accent.Opacity(DP.Dark ? 0.2 : 0.12)), Child = t };
            var mb = new Button { Content = chip, Cursor = Cursors.Hand, Template = PanelView.PlainTemplate(), Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            mb.FocusVisualStyle = UI.FocusRing(new CornerRadius(17));
            string help = Text.One("panel.header.pets");
            mb.ToolTip = help;
            AutomationProperties.SetName(mb, $"+{more}，{help}");
            if (m.HasPetsPage) mb.Click += (_, _) => m.Perform(new PetAction.ShowPets(null));
            row.Children.Add(mb);
        }
        if (m.Pets.Count == 1)
        {
            var n = UI.Label(m.Pets[0].Name, Fonts.Body(13), DP.Ink2);
            n.VerticalAlignment = VerticalAlignment.Center;
            n.Margin = new Thickness(8, 0, 0, 0);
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
        var av = Avatar(stored && p.Head is BitmapSource b ? PanelView.Grayscale(b) : p.Head, 32);
        if (stored) av.Opacity = 0.6;
        var ring = new Border
        {
            Child = av, Padding = new Thickness(1.5), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(20),
            BorderBrush = selected ? DP.B(DP.Accent) : Brushes.Transparent,
        };
        var btn = new Button { Content = ring, Margin = new Thickness(0, 0, 2, 0), Cursor = Cursors.Hand, Focusable = true, Template = PanelView.PlainTemplate() };
        btn.FocusVisualStyle = UI.FocusRing(new CornerRadius(20));
        btn.Click += (_, _) => m.Select(p.Id);
        btn.ToolTip = stored ? Text.One("panel.avatar.stored.help", ("名字", p.Name)) : p.Name;
        AutomationProperties.SetName(btn, stored ? Text.One("panel.avatar.stored.a11y", ("名字", p.Name)) : p.Name);
        if (selected) AutomationProperties.SetItemStatus(btn, "selected");
        btn.ContextMenu = PanelView.AvatarMenu(m, p);
        return btn;
    }

    /// 头像：浅蓝底圆（不透明，玻璃上也清楚）
    static FrameworkElement Avatar(ImageSource? image, double size)
    {
        var circle = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Background = DP.B(DP.Dark ? DPColor.Mix(DP.Raised, DP.Accent, 0.18) : DPColor.Mix(new DPColor(0xFFFFFF, 0xFFFFFF), DP.Accent, 0.12)),
            ClipToBounds = true,
        };
        if (image != null)
        {
            var img = new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.06), RenderTransform = new TranslateTransform(0, size * 0.04) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            circle.Child = img;
            circle.Clip = new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2);
        }
        else circle.Child = UI.Icon("pawprint.fill", size * 0.38, DP.AccentText);
        return circle;
    }

    // MARK: 按钮

    /// 彩色操作块：浅色底（不透明），悬停深一点，按下缩一点，用不了淡到 0.4
    static Button Tile(FrameworkElement content, string name, DPColor tint, Thickness padding, HorizontalAlignment align)
    {
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true, HorizontalContentAlignment = align };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        var bg = DP.Dark ? DPColor.Mix(DP.Raised, tint, 0.20) : DPColor.Mix(new DPColor(0xFFFFFF, 0xFFFFFF), tint, 0.16);
        var bgHover = DP.Dark ? DPColor.Mix(DP.Raised, tint, 0.28) : DPColor.Mix(new DPColor(0xFFFFFF, 0xFFFFFF), tint, 0.24);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        bd.SetValue(Border.BackgroundProperty, DP.B(bg));
        bd.SetValue(Border.PaddingProperty, padding);
        bd.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(bgHover), "bd"));
        var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        press.Setters.Add(new Setter(UIElement.RenderTransformProperty, new ScaleTransform(0.96, 0.96), "bd"));
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press); tpl.Triggers.Add(off);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(16));
        AutomationProperties.SetName(b, name);
        return b;
    }

    /// 浅蓝底的圆角按钮（「新建一只」）
    static Button SoftButton(FrameworkElement content, string name)
    {
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(17));
        bd.SetValue(Border.BackgroundProperty, DP.B(DP.Accent.Opacity(DP.Dark ? 0.16 : 0.08)));
        bd.SetValue(Border.PaddingProperty, new Thickness(14, 8, 16, 8));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Accent.Opacity(DP.Dark ? 0.24 : 0.14)), "bd"));
        tpl.Triggers.Add(hover);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(17));
        AutomationProperties.SetName(b, name);
        return b;
    }

    static Button IconButton(string symbol, string help, Action click, double size = 16)
    {
        var b = new Button { Content = UI.Icon(symbol, size, DP.Ink2), Cursor = Cursors.Hand, Focusable = true, ToolTip = help };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.PaddingProperty, new Thickness(6));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Ink.Opacity(0.06)), "bd"));
        tpl.Triggers.Add(hover);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(8));
        AutomationProperties.SetName(b, help);
        b.Click += (_, _) => click();
        return b;
    }

    /// 主操作：蓝色填满（开始番茄钟、放到桌面上）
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
        sp.Children.Add(UI.Label(title, Fonts.Body(13, FontWeights.SemiBold), DP.OnAccent));
        var b = new Button { Content = sp, Cursor = Cursors.Hand, Focusable = true };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        bd.SetValue(Border.BackgroundProperty, DP.B(DP.Accent));
        bd.SetValue(Border.PaddingProperty, small ? new Thickness(14, 8, 14, 8) : new Thickness(14, 10, 14, 10));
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
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(12));
        AutomationProperties.SetName(b, title);
        b.Click += (_, _) => click();
        return b;
    }
}
