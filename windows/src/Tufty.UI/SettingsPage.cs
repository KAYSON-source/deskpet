using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

/// 设置（和 Mac 版 DPSettingsPage 一样）：一页从上滚到下，改了马上生效、自动保存，没有「确定」按钮。
/// 内容变了整页重搭（滚动位置留着）；拖大小滑块时不重搭，免得手里的滑块没了
public sealed partial class SettingsPage
{
    readonly SettingsModel m;
    readonly ScrollViewer scroll;
    readonly Grid root = new();
    bool draggingSize;
    TextBlock? sizeLabel;

    public SettingsPage(SettingsModel model)
    {
        m = model;
        scroll = UI.Scroll(new Border());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(scroll, 1);
        Grid.SetColumn(scroll, 1);
        Grid.SetRow(rail, 1);
        Grid.SetColumn(directory, 1);
        root.Children.Add(scroll);
        root.Children.Add(rail);
        root.Children.Add(directory);
        root.SizeChanged += (_, e) => LayoutDirectory(e.NewSize.Width);
        LayoutDirectory(0);
        m.Changed += Refresh;
        Rebuild();
    }

    public FrameworkElement View => root;

    /// 滚到最下面（快捷键、通用在那儿；自测截图用）
    public void ScrollToBottom()
    {
        root.UpdateLayout();
        scroll.ScrollToBottom();
        root.UpdateLayout();
    }

    FrameworkElement? voiceSection;
    /// 自测截图用：「会说话」那一块
    public FrameworkElement? VoiceSectionView => voiceSection;

    /// 滚到「会说话」那一块（聊天框里点「去设置」）
    public void ScrollToVoice() => Navigate(3);

    readonly StackPanel rail = new() { Margin = new Thickness(14, 24, 0, 0), Width = 148 };
    readonly Border directory = new() { Margin = new Thickness(28, 10, 28, 0), HorizontalAlignment = HorizontalAlignment.Left };
    readonly List<FrameworkElement> sections = [];
    internal bool Wide => rail.Visibility == Visibility.Visible;
    internal double Offset => scroll.VerticalOffset;

    void LayoutDirectory(double width)
    {
        rail.Visibility = width >= 760 ? Visibility.Visible : Visibility.Collapsed;
        directory.Visibility = Wide ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void Navigate(int index)
    {
        root.UpdateLayout();
        if (index < 0 || index >= sections.Count || scroll.Content is not FrameworkElement content) return;
        var y = sections[index].TransformToAncestor(content).Transform(new Point()).Y;
        scroll.ScrollToVerticalOffset(Math.Max(0, y - 12));
        root.UpdateLayout();
    }

    void BuildDirectory()
    {
        rail.Children.Clear();
        var menu = new ContextMenu { Placement = PlacementMode.Bottom };
        var pick = UI.Button(Text.One("win.ui.sections"), ButtonKind.Secondary, ButtonSize.Small,
            () => menu.IsOpen = true, "chevron.down", symbolAfter: true);
        menu.PlacementTarget = pick;
        directory.Child = pick;
        string[] keys = ["settings.appearance.title", "settings.behavior.title", "settings.links.title",
                         "talk.title", "settings.hotKey.title", "settings.general.title"];
        for (int i = 0; i < keys.Length; i++)
        {
            int index = i;
            var label = Text.One(keys[i]);
            var link = UI.Button(label, ButtonKind.Ghost, ButtonSize.Small, () => Navigate(index));
            link.Margin = new Thickness(0, 0, 0, 6);
            link.ToolTip = label;
            rail.Children.Add(link);
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => Navigate(index);
            menu.Items.Add(item);
        }
    }

    /// 换风格：整页重搭
    public void Rebuild()
    {
        root.Background = Sticker.Paper();
        var sp = new StackPanel { MaxWidth = 620, Margin = new Thickness(28, 20, 28, 32) };
        void Add(UIElement e, double gap = DP.Space.XL)
        {
            if (sp.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, gap, 0, 0);
            sp.Children.Add(e);
        }
        var head = new StackPanel();
        head.Children.Add(UI.Label(Text.One("settings.title"), DP.Display, DP.Ink));
        var sub = UI.Label(Text.One("settings.subtitle"), DP.Callout, DP.Ink2);
        sub.Margin = new Thickness(0, 4, 0, 0);
        head.Children.Add(sub);
        Add(head);
        voiceSection = Voice();
        sections.Clear();
        sections.AddRange([Appearance(), Behavior(), Links(), voiceSection, HotKey(), General()]);
        foreach (var section in sections) Add(section);
        BuildDirectory();
        scroll.Content = sp;
    }

    void Refresh()
    {
        if (draggingSize)
        {
            // 拖滑块时只改那一行的字
            if (sizeLabel != null) sizeLabel.Text = PetSize.Label(m.State.PetScale);
            return;
        }
        Rebuild();
    }

    // MARK: 区块

    /// 一个区块：标题 + 一张卡片
    static FrameworkElement Section(string title, string? detail, params UIElement[] rows)
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.SectionHeader(title, detail));
        var inner = new StackPanel();
        foreach (var r in rows) inner.Children.Add(r);
        var card = UI.Card(inner, DP.Space.L);
        card.Margin = new Thickness(0, DP.Space.S + 2, 0, 0);
        sp.Children.Add(card);
        return sp;
    }

    static UIElement Div()
    {
        var d = UI.Divider();
        d.Margin = new Thickness(0, DP.Space.XS, 0, DP.Space.XS);
        return d;
    }

    /// 设置行 + 右边一个开关
    static FrameworkElement ToggleRow(string title, string? detail, string symbol, bool on, Action<bool> changed, DPColor? tint = null, bool enabled = true)
    {
        var t = UI.Toggle(title, on, changed);
        t.IsEnabled = enabled;
        return UI.SettingRow(title, detail, symbol, t, tint);
    }

    /// 和设置行的文字对齐（图标 28 + 间隔 12）
    static T Indent<T>(T e, double top = DP.Space.XS) where T : FrameworkElement
    {
        e.Margin = new Thickness(40, top, 0, DP.Space.XS);
        return e;
    }

    // MARK: 外观

    FrameworkElement Appearance()
    {
        var st = m.State;
        var t = UI.Label(Text.One("settings.appearance.theme.title"), DP.Headline, DP.Ink);
        var d = UI.Label(Text.One("settings.appearance.theme.detail"), DP.Callout, DP.Ink3, wrap: true, maxLines: 3);
        d.Margin = new Thickness(0, 2, 0, 0);
        var tiles = new UniformGrid { Columns = DPTheme.All.Count, Margin = new Thickness(-5, DP.Space.S + 4, -5, DP.Space.S) };
        foreach (var th in DPTheme.All)
            tiles.Children.Add(ThemeTile(th, th.Id == st.ThemeID, () => m.Send(new SettingsAction.SetTheme(th.Id))));
        return Section(Text.One("settings.appearance.title"), null, t, d, tiles, Div(), SizeRow());
    }

    /// 一种风格的小样：用它自己的颜色和字体画一张迷你卡片
    static Button ThemeTile(DPTheme t, bool selected, Action pick)
    {
        bool dark = DP.Dark;
        Brush C(DPColor c) => new SolidColorBrush(c.Resolve(dark));
        double r = 12 * t.Roundness;
        var mini = new StackPanel();
        mini.Children.Add(new TextBlock
        {
            Text = Text.One("settings.appearance.theme.sample"), FontFamily = Fonts.Family(t.TitleDesign), FontSize = 13, FontWeight = FontWeights.SemiBold,
            Foreground = C(t.Ink), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        foreach (var c in new[] { t.Amber, t.Rose, t.Sage })
            dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = C(c), Margin = new Thickness(0, 0, 3, 0) });
        mini.Children.Add(dots);
        mini.Children.Add(new Border { Width = 34, Height = 9, CornerRadius = new CornerRadius(4.5), Background = C(t.Accent), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 0) });
        var paper = new Border { Child = mini, Padding = new Thickness(8), CornerRadius = new CornerRadius(r * 0.7), Background = C(t.Surface) };
        var frame = new Border
        {
            Child = paper, Padding = new Thickness(7), CornerRadius = new CornerRadius(r), Background = C(t.Canvas),
            BorderBrush = DP.B(selected ? DP.Accent : DP.Hairline), BorderThickness = new Thickness(selected ? 2 : 0.5),
        };
        var g = new Grid();
        g.Children.Add(frame);
        if (selected)
        {
            var badge = new Grid { Width = 17, Height = 17, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -5, -5, 0) };
            badge.Children.Add(new Ellipse { Fill = DP.B(DP.OnAccent) });
            var ic = UI.Icon("checkmark.circle.fill", 15, DP.Accent);
            ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            badge.Children.Add(ic);
            g.Children.Add(badge);
        }
        var sp = new StackPanel();
        sp.Children.Add(g);
        var name = UI.Label(t.Id == DPTheme.Default.Id ? Text.One("settings.appearance.theme.defaultName", ("名字", t.Name)) : t.Name,
            Fonts.Body(12, selected ? FontWeights.SemiBold : FontWeights.Medium), DP.Ink);
        name.Margin = new Thickness(2, 7, 2, 0);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        sp.Children.Add(name);
        var pal = UI.Label(t.Palette, Fonts.Body(10), DP.Ink3);
        pal.Margin = new Thickness(2, 1, 2, 0);
        pal.TextTrimming = TextTrimming.CharacterEllipsis;
        sp.Children.Add(pal);
        var b = new Button { Content = sp, Template = Plain(), Cursor = Cursors.Hand, Margin = new Thickness(5, 0, 5, 0), ToolTip = t.Summary };
        b.Click += (_, _) => pick();
        if (!selected)
        {
            b.MouseEnter += (_, _) => { frame.BorderBrush = DP.B(DP.Ink3.Opacity(0.6)); frame.BorderThickness = new Thickness(1); };
            b.MouseLeave += (_, _) => { frame.BorderBrush = DP.B(DP.Hairline); frame.BorderThickness = new Thickness(0.5); };
        }
        AutomationProperties.SetName(b, Text.One("settings.appearance.theme.a11y", ("名字", t.Name)));
        if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
        return b;
    }

    /// 桌宠大小：滑块拖的时候桌面上的桌宠跟着变，松手才存
    FrameworkElement SizeRow()
    {
        double v = m.State.PetScale;
        var sp = new StackPanel { Margin = new Thickness(0, DP.Space.XS, 0, 0) };
        Button? reset = null;
        if (Math.Abs(v - PetSize.Standard) > 1e-9)
            reset = UI.Button(Text.One("settings.appearance.size.reset"), ButtonKind.Ghost, ButtonSize.Small,
                () => m.Send(new SettingsAction.SetPetScale(PetSize.Standard, true)));
        var row = UI.SettingRow(Text.One("settings.appearance.size.title"), PetSize.Label(v), "arrow.up.left.and.arrow.down.right", reset);
        sizeLabel = PanelViewFind<TextBlock>(row).FirstOrDefault(t => t.Text == PetSize.Label(v));
        sp.Children.Add(row);

        var line = new DockPanel();
        var small = UI.Icon("figure.stand", 11, DP.Ink3);
        small.Width = 18; small.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(small, Dock.Left);
        var big = UI.Icon("figure.stand", 19, DP.Ink3);
        big.Width = 18; big.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(big, Dock.Right);
        var slider = AccentSlider(PetSize.Min, PetSize.Max, v, 0.05, Text.One("settings.appearance.size.title"));
        slider.Margin = new Thickness(DP.Space.M, 0, DP.Space.M, 0);
        slider.ValueChanged += (_, e) =>
        {
            if (Math.Abs(PetSize.Clamp(e.NewValue) - m.State.PetScale) < 1e-9) return;
            draggingSize = slider.IsMouseCaptureWithin;
            m.Send(new SettingsAction.SetPetScale(e.NewValue, !draggingSize));
        };
        slider.LostMouseCapture += (_, _) =>
        {
            if (!draggingSize) return;
            draggingSize = false;
            m.Send(new SettingsAction.SetPetScale(m.State.PetScale, true));
        };
        line.Children.Add(small); line.Children.Add(big); line.Children.Add(slider);
        sp.Children.Add(Indent(line, DP.Space.S));
        return sp;
    }

    static IEnumerable<T> PanelViewFind<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T t) yield return t;
        foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var x in PanelViewFind<T>(c)) yield return x;
    }

    /// 强调色的细滑块（白色圆钮）
    static Slider AccentSlider(double min, double max, double value, double step, string name)
    {
        string Hex(DPColor c) { var x = DP.C(c); return $"#{x.A:X2}{x.R:X2}{x.G:X2}{x.B:X2}"; }
        var style = (Style)System.Windows.Markup.XamlReader.Parse($"""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
              <Setter Property="Template">
                <Setter.Value>
                  <ControlTemplate TargetType="Slider">
                    <Grid Height="20" Background="Transparent">
                      <Border Height="4" CornerRadius="2" Background="{Hex(DP.Ink.Opacity(DP.Dark ? 0.22 : 0.12))}" VerticalAlignment="Center"/>
                      <Track x:Name="PART_Track">
                        <Track.DecreaseRepeatButton>
                          <RepeatButton Command="Slider.DecreaseLarge" Focusable="False" AutomationProperties.Name="{UI.DecreaseLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="4" CornerRadius="2" Background="{Hex(DP.Accent)}" VerticalAlignment="Center"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.DecreaseRepeatButton>
                        <Track.Thumb>
                          <Thumb>
                            <Thumb.Template>
                              <ControlTemplate TargetType="Thumb">
                                <Ellipse Width="16" Height="16" Fill="White" Stroke="{Hex(DP.Ink.Opacity(0.18))}" StrokeThickness="0.5">
                                  <Ellipse.Effect><DropShadowEffect Opacity="0.25" BlurRadius="3" ShadowDepth="1" Direction="270"/></Ellipse.Effect>
                                </Ellipse>
                              </ControlTemplate>
                            </Thumb.Template>
                          </Thumb>
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton>
                          <RepeatButton Command="Slider.IncreaseLarge" Focusable="False" AutomationProperties.Name="{UI.IncreaseLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.IncreaseRepeatButton>
                      </Track>
                    </Grid>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """);
        var s = new Slider
        {
            Style = style, Minimum = min, Maximum = max, Value = value, VerticalAlignment = VerticalAlignment.Center,
            SmallChange = step, LargeChange = step * 2, TickFrequency = step, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true,
        };
        AutomationProperties.SetName(s, name);
        return s;
    }

    // MARK: 桌宠行为

    FrameworkElement Behavior()
    {
        var st = m.State;
        return Section(Text.One("settings.behavior.title"), null,
            ToggleRow(Text.One("settings.behavior.autoHide.title"), Text.One("settings.behavior.autoHide.detail"), "arrow.right.to.line",
                st.AutoHide, on => m.Send(new SettingsAction.SetAutoHide(on))),
            Div(),
            ToggleRow(Text.One("settings.behavior.windowPlay.title"), Text.One("settings.behavior.windowPlay.detail"), "macwindow",
                st.WindowPlay, on => m.Send(new SettingsAction.SetWindowPlay(on))),
            Div(),
            TagalongRow(),
            Div(),
            UI.SettingRow(Text.One("settings.behavior.reminders.title"), st.Reminders.Detail(), "bell.fill",
                Segmented(Enum.GetValues<ReminderFrequency>(), st.Reminders, f => f.Title(), f => m.Send(new SettingsAction.SetReminders(f)),
                    Text.One("settings.behavior.reminders.title")), DP.Amber));
    }

    /// 鼠标跟班：选谁（不要跟班 / 桌面上的每一只），下面一行选大小
    FrameworkElement TagalongRow()
    {
        var st = m.State;
        string? who = st.TagalongOptions.Where(o => o.Id == st.TagalongID).Select(o => o.Name).FirstOrDefault();
        string none = Text.One("settings.behavior.tagalong.none");
        var pick = UI.Button(who ?? none, ButtonKind.Secondary, ButtonSize.Small, null, "chevron.down", symbolAfter: true);
        var menu = new ContextMenu();
        var off = new MenuItem { Header = none, IsCheckable = true, IsChecked = who == null };
        off.Click += (_, _) => { if (m.State.TagalongID != null) m.Send(new SettingsAction.SetTagalong(null)); };
        menu.Items.Add(off);
        if (st.TagalongOptions.Count > 0) menu.Items.Add(new Separator());
        foreach (var (id, name) in st.TagalongOptions)
        {
            var i = new MenuItem { Header = name, IsCheckable = true, IsChecked = id == st.TagalongID };
            i.Click += (_, _) => { if (m.State.TagalongID != id) m.Send(new SettingsAction.SetTagalong(id)); };
            menu.Items.Add(i);
        }
        pick.ContextMenu = menu;
        pick.Click += (_, _) => { menu.PlacementTarget = pick; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        AutomationProperties.SetName(pick, Text.One("settings.behavior.tagalong.title"));
        var sp = new StackPanel();
        sp.Children.Add(UI.SettingRow(Text.One("settings.behavior.tagalong.title"),
            who != null ? Text.One("settings.behavior.tagalong.detailWho", ("名字", who)) : Text.One("settings.behavior.tagalong.detailNone"),
            "cursorarrow.motionlines", pick, DP.Accent));
        var size = new WrapPanel { Margin = new Thickness(40, DP.Space.S, 0, 0) };
        var label = UI.Label(Text.One("settings.behavior.tagalong.size"), DP.Caption, DP.Ink3);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 0, DP.Space.M, 0);
        size.Children.Add(label);
        var seg = Segmented(Enum.GetValues<TagalongSize>(), st.TagalongSize, s => s.Title(), s => m.Send(new SettingsAction.SetTagalongSize(s)),
            Text.One("settings.behavior.tagalong.size"));
        size.Children.Add(seg);
        var hint = UI.Label(Text.One("settings.behavior.tagalong.sizeHint"), DP.Caption, DP.Ink3);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(DP.Space.M, 0, 0, 0);
        size.Children.Add(hint);
        sp.Children.Add(size);
        return sp;
    }

    /// 几个选项选一个（灰底 + 浮起来的选中项）
    public static FrameworkElement Segmented<T>(IEnumerable<T> options, T selection, Func<T, string> title, Action<T> pick, string name) where T : notnull
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var o in options)
        {
            bool on = EqualityComparer<T>.Default.Equals(o, selection);
            var text = UI.Label(title(o), Fonts.Body(12, on ? FontWeights.SemiBold : FontWeights.Normal), on ? DP.Ink : DP.Ink2);
            text.VerticalAlignment = VerticalAlignment.Center;
            var cell = new Border
            {
                Child = text, Height = 24, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(Math.Max(2, DP.Radius.S - 1)),
                Background = on ? DP.B(DP.Raised) : Brushes.Transparent, Margin = new Thickness(1, 0, 1, 0),
                Effect = on ? new DropShadowEffect { Opacity = DP.Dark ? 0.3 : 0.1, BlurRadius = 3, ShadowDepth = 1, Direction = 270 } : null,
            };
            var b = new Button { Content = cell, Template = Plain(), Cursor = Cursors.Hand };
            b.Click += (_, _) => { if (!on) pick(o); };
            AutomationProperties.SetName(b, title(o));
            if (on) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
            row.Children.Add(b);
        }
        var bg = new Border { Child = row, Padding = new Thickness(2), CornerRadius = new CornerRadius(DP.Radius.S + 1), Background = DP.B(DP.Ink.Opacity(0.07)) };
        AutomationProperties.SetName(bg, name);
        return bg;
    }

    // MARK: 电脑联动

    FrameworkElement Links()
    {
        var st = m.State;
        var rows = new List<UIElement>();
        foreach (var se in st.Sensors)
        {
            if (rows.Count > 0) rows.Add(Div());
            rows.Add(ToggleRow(se.Name, se.Detail, se.Symbol, se.IsOn, on => m.Send(new SettingsAction.SetSensor(se.Id, on)), DP.Sage));
        }
        foreach (var l in st.Links)
        {
            if (rows.Count > 0) rows.Add(Div());
            rows.Add(LinkRow(l));
            if (l.Id == "calendar" && l.IsOn && l.Ready) rows.Add(Indent(CalendarOptions()));
        }
        if (rows.Count > 0) rows.Add(Div());
        string quiet = Text.One("settings.links.quiet.detail") + (st.QuietNow is { } why ? "\n" + Text.One("settings.links.quiet.now", ("原因", why)) : "");
        rows.Add(ToggleRow(Text.One("settings.links.quiet.title"), quiet, "moon.zzz.fill", st.QuietInFullscreen,
            on => m.Send(new SettingsAction.SetQuietInFullscreen(on)), DP.Sage));
        return Section(Text.One("settings.links.title"), Text.One("settings.links.detail"), [.. rows]);
    }

    /// 电脑联动的一行：「演示」+ 开关（还没接上真的感知的，开关灰着）
    FrameworkElement LinkRow(LinkInfo l)
    {
        string detail = l.Detail + (l.Ready ? "" : "\n" + Text.One("settings.links.notReady"));
        var acc = new StackPanel { Orientation = Orientation.Horizontal };
        var demo = UI.Button(Text.One("settings.links.demo"), ButtonKind.Ghost, ButtonSize.Small, () => m.Send(new SettingsAction.DemoLink(l.Id)));
        demo.ToolTip = Text.One("settings.links.demoHelp");
        demo.Margin = new Thickness(0, 0, DP.Space.S, 0);
        demo.VerticalAlignment = VerticalAlignment.Center;
        acc.Children.Add(demo);
        var t = UI.Toggle(l.Name, l.IsOn, on => m.Send(new SettingsAction.SetLink(l.Id, on)));
        t.IsEnabled = l.Ready;
        t.VerticalAlignment = VerticalAlignment.Center;
        acc.Children.Add(t);
        return UI.SettingRow(l.Name, detail, l.Symbol, acc, DP.Sage);
    }

    /// 会议提醒打开后：提前几分钟、看哪些日历（Windows：贴订阅链接）
    public static readonly int[] CalendarLeads = [1, 3, 5, 10, 15];
    /// 正在输入的链接（整页重搭时留着，不丢、不掉焦点）
    string calendarDraft = "";
    bool calendarDraftFocused;

    FrameworkElement CalendarOptions()
    {
        var st = m.State;
        var sp = new StackPanel();
        // 提前 [5 分钟] 提醒
        var lead = new StackPanel { Orientation = Orientation.Horizontal };
        var before = UI.Label(Text.One("settings.links.calendar.before"), DP.BodyText, DP.Ink2);
        before.VerticalAlignment = VerticalAlignment.Center;
        lead.Children.Add(before);
        var pick = UI.Button(Text.One("settings.links.calendar.minutes", ("分钟", $"{st.CalendarLead}")), ButtonKind.Secondary, ButtonSize.Small, null, "chevron.down", symbolAfter: true);
        pick.Margin = new Thickness(DP.Space.S, 0, DP.Space.S, 0);
        var menu = new ContextMenu();
        foreach (int mins in CalendarLeads)
        {
            var i = new MenuItem { Header = Text.One("settings.links.calendar.minutes", ("分钟", $"{mins}")), IsCheckable = true, IsChecked = mins == st.CalendarLead };
            i.Click += (_, _) => { if (mins != m.State.CalendarLead) m.Send(new SettingsAction.SetCalendarLead(mins)); };
            menu.Items.Add(i);
        }
        pick.ContextMenu = menu;
        pick.Click += (_, _) => { menu.PlacementTarget = pick; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        AutomationProperties.SetName(pick, Text.One("settings.links.calendar.pickerLabel"));
        lead.Children.Add(pick);
        var after = UI.Label(Text.One("settings.links.calendar.after"), DP.BodyText, DP.Ink2);
        after.VerticalAlignment = VerticalAlignment.Center;
        lead.Children.Add(after);
        sp.Children.Add(lead);

        // 看哪些日历
        var hint = UI.Label(Text.One(st.Calendars.Count == 0 ? "win.settings.calendar.empty" : "settings.links.calendar.hint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3);
        hint.Margin = new Thickness(0, DP.Space.M, 0, DP.Space.XS);
        sp.Children.Add(hint);
        foreach (var c in st.Calendars) sp.Children.Add(CalendarItem(c));

        // 加一个链接
        var add = new DockPanel { Margin = new Thickness(0, DP.Space.S, 0, 0) };
        var box = new TextBox
        {
            Text = calendarDraft,
            FontFamily = DP.BodyText.Family, FontSize = DP.BodyText.Size,
            Foreground = DP.B(DP.Ink), Background = DP.B(DP.Raised), CaretBrush = DP.B(DP.Ink),
            BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var placeholder = UI.Label(Text.One("win.settings.calendar.placeholder"), DP.BodyText, DP.Ink3);
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(11, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Visibility = calendarDraft.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(box, Text.One("win.settings.calendar.placeholder"));
        void Submit()
        {
            if (box.Text.Trim().Length == 0) return;
            var url = box.Text;
            calendarDraft = "";
            m.Send(new SettingsAction.AddCalendar(url));
        }
        box.TextChanged += (_, _) => { calendarDraft = box.Text; placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
        box.GotKeyboardFocus += (_, _) => calendarDraftFocused = true;
        box.LostKeyboardFocus += (_, _) => calendarDraftFocused = false;
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Submit(); e.Handled = true; } };
        if (calendarDraftFocused) box.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        var ok = UI.Button(Text.One("win.settings.calendar.add"), ButtonKind.Secondary, ButtonSize.Small, Submit, "plus");
        ok.Margin = new Thickness(DP.Space.S, 0, 0, 0);
        ok.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(ok, Dock.Right);
        add.Children.Add(ok);
        var g = new Grid();
        g.Children.Add(box);
        g.Children.Add(placeholder);
        add.Children.Add(g);
        sp.Children.Add(add);
        if (st.CalendarNote is { } note)
        {
            var w = Warning(note);
            w.Margin = new Thickness(0, DP.Space.S, 0, 0);
            sp.Children.Add(w);
        }
        var how = UI.Label(Text.One("win.settings.calendar.how"), DP.Caption, DP.Ink3, wrap: true, maxLines: 6);
        how.Margin = new Thickness(0, DP.Space.S, 0, 0);
        sp.Children.Add(how);
        return sp;
    }

    /// 一个日历：勾选框 + 颜色点 + 名字，下面一行读没读到；右边「移除」
    FrameworkElement CalendarItem(CalendarRow c)
    {
        var dock = new DockPanel { Margin = new Thickness(0, DP.Space.XS, 0, DP.Space.XS) };
        var remove = UI.IconButton("xmark", Text.One("win.settings.calendar.remove", ("日历", c.Name)), 24, () => m.Send(new SettingsAction.RemoveCalendar(c.Id)));
        remove.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(remove, Dock.Right);
        dock.Children.Add(remove);
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = new Ellipse
        {
            Width = 9, Height = 9, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            Fill = new SolidColorBrush(Color.FromRgb((byte)(c.Color >> 16), (byte)(c.Color >> 8), (byte)c.Color)),
        };
        var name = UI.Label(c.Name, DP.BodyText, DP.Ink);
        name.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(dot);
        head.Children.Add(name);
        var cb = new CheckBox { IsChecked = c.IsOn, Content = head, VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        cb.Click += (_, _) => m.Send(new SettingsAction.SetCalendarOn(c.Id, cb.IsChecked == true));
        AutomationProperties.SetName(cb, c.Name);
        var col = new StackPanel();
        col.Children.Add(cb);
        var status = UI.Label(c.Status, DP.Caption, c.Problem ? DP.Brick : DP.Ink3, wrap: true, maxLines: 2);
        status.Margin = new Thickness(22, 1, 0, 0);
        col.Children.Add(status);
        dock.Children.Add(col);
        return dock;
    }

    // MARK: 快捷键

    FrameworkElement HotKey()
    {
        var st = m.State;
        bool warn = st.HotKeyState == HotKeyState.Unavailable && st.HotKeyOn;
        var acc = new StackPanel { Orientation = Orientation.Horizontal };
        var caps = UI.KeyCaps(WinHotKey.Caps(st.HotKey));
        caps.Opacity = st.HotKeyOn && !m.Recording ? 1 : 0.4;
        caps.VerticalAlignment = VerticalAlignment.Center;
        caps.Margin = new Thickness(0, 0, DP.Space.M, 0);
        acc.Children.Add(caps);
        var tg = UI.Toggle(Text.One("settings.hotKey.toggle"), st.HotKeyOn, on => m.Send(new SettingsAction.SetHotKeyOn(on)));
        tg.VerticalAlignment = VerticalAlignment.Center;
        acc.Children.Add(tg);
        var rows = new List<UIElement>
        {
            UI.SettingRow(Text.One("settings.hotKey.row"), st.HotKeyDetail, "eye.slash.fill", acc, warn ? DP.Brick : DP.AccentText),
        };
        if (st.HotKeyOn)
        {
            if (m.Recording) rows.Add(Indent(Recorder()));
            else
            {
                var bs = new StackPanel { Orientation = Orientation.Horizontal };
                bs.Children.Add(UI.Button(Text.One("settings.hotKey.change"), ButtonKind.Secondary, ButtonSize.Small, m.StartRecording));
                if (st.HotKey != WinHotKey.HidePetsDefault)
                {
                    var r = UI.Button(Text.One("settings.hotKey.reset", ("快捷键", WinHotKey.Display(WinHotKey.HidePetsDefault))), ButtonKind.Ghost, ButtonSize.Small,
                        () => m.Send(new SettingsAction.ResetHotKey()));
                    r.Margin = new Thickness(DP.Space.S, 0, 0, 0);
                    bs.Children.Add(r);
                }
                rows.Add(Indent(bs));
            }
        }
        if (st.HotKeyNote is { } note) rows.Add(Indent(Warning(note)));
        return Section(Text.One("settings.hotKey.title"), null, [.. rows]);
    }

    static FrameworkElement Warning(string text)
    {
        var dock = new DockPanel();
        var ic = UI.Icon("exclamationmark.triangle.fill", 12, DP.Brick);
        ic.Margin = new Thickness(0, 2, 6, 0);
        ic.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        dock.Children.Add(UI.Label(text, DP.Callout, DP.Brick, wrap: true, maxLines: 4));
        return dock;
    }

    /// 录新快捷键：虚线框里显示已经按住的修饰键
    FrameworkElement Recorder()
    {
        var sp = new StackPanel();
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 7, Height = 7, Fill = DP.B(DP.Brick), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(0.7))
        { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        inner.Children.Add(dot);
        if (m.HeldModifiers.Count == 0) inner.Children.Add(UI.Label(Text.One("settings.hotKey.recorder.prompt"), DP.BodyText, DP.Ink2));
        else inner.Children.Add(UI.KeyCaps([.. m.HeldModifiers, "…"]));
        var box = new Grid { Height = 32, MinWidth = 220, MaxWidth = 260 };
        box.Children.Add(new Rectangle
        {
            RadiusX = DP.Radius.M, RadiusY = DP.Radius.M, Fill = DP.B(DP.AccentSoft), Stroke = DP.B(DP.Accent), StrokeThickness = 1, StrokeDashArray = [4, 3],
        });
        inner.Margin = new Thickness(10, 0, 10, 0);
        box.Children.Add(inner);
        line.Children.Add(box);
        var cancel = UI.Button(Text.One("settings.hotKey.recorder.cancel"), ButtonKind.Ghost, ButtonSize.Small, m.CancelRecording);
        cancel.Margin = new Thickness(DP.Space.M, 0, 0, 0);
        cancel.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(cancel);
        sp.Children.Add(line);
        var hint = UI.Label(m.RecordProblem ?? Text.One("settings.hotKey.recorder.hint"), DP.Callout, m.RecordProblem == null ? DP.Ink3 : DP.Brick, wrap: true, maxLines: 4);
        hint.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(hint);
        return sp;
    }

    /// 窗口转进来的按键（录快捷键时用）。返回 true = 吃掉了
    public bool HandleKey(Key key, ModifierKeys mods, bool down)
    {
        if (!m.Recording) return false;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), alt = mods.HasFlag(ModifierKeys.Alt), shift = mods.HasFlag(ModifierKeys.Shift), win = mods.HasFlag(ModifierKeys.Windows);
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            m.Hold(ctrl, alt, shift, win);
            return true;
        }
        if (!down) return true;
        m.Press(KeyName(key), ctrl, alt, shift, win);
        return true;
    }

    /// WPF 的键 → 键帽文字（存档里的写法，和 Mac 一样）。认不出的 → null；Esc → "Esc"
    public static string? KeyName(Key k) => k switch
    {
        Key.Escape => "Esc",
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (k - Key.NumPad0))).ToString(),
        >= Key.F1 and <= Key.F20 => $"F{k - Key.F1 + 1}",
        Key.Space => "空格",
        Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
        _ => null,
    };

    // MARK: 通用

    FrameworkElement General()
    {
        var st = m.State;
        string loginDetail = st.Login.Detail();
        var reveal = UI.Button(Text.One("settings.general.data.reveal"), ButtonKind.Secondary, ButtonSize.Small, () => m.Send(new SettingsAction.RevealData()));
        var quit = UI.Button(Text.One("settings.general.quit"), ButtonKind.Ghost, ButtonSize.Small, () => m.Send(new SettingsAction.Quit()));
        return Section(Text.One("settings.general.title"), null,
            LanguageRow(),
            Div(),
            ToggleRow(Text.One("settings.general.login.title"), loginDetail, "power", st.Login.Enabled(),
                on => m.Send(new SettingsAction.SetLoginItem(on)), DP.Sage),
            Div(),
            UI.SettingRow(Text.One("settings.general.data.title"), Text.One("settings.general.data.detail", ("路径", st.DataPath)), "folder.fill", reveal, DP.Ink2),
            Div(),
            UI.SettingRow(Text.One("settings.general.diagnostics.title"), Text.One("settings.general.diagnostics.detail"), "stethoscope",
                UI.Button(Text.One("settings.general.diagnostics.export"), ButtonKind.Secondary, ButtonSize.Small, () => m.Send(new SettingsAction.ExportDiagnostics())), DP.Ink2),
            Div(),
            UI.SettingRow(Text.One("settings.general.onboarding.title"), Text.One("settings.general.onboarding.detail"), "sparkles",
                UI.Button(Text.One("settings.general.onboarding.again"), ButtonKind.Secondary, ButtonSize.Small, () => m.Send(new SettingsAction.ShowOnboarding())), DP.Amber),
            Div(),
            UI.SettingRow("Tufty", st.Version.Length == 0 ? Text.One("settings.general.about.detail") : Text.One("settings.general.about.detailVersion", ("版本", st.Version)),
                "pawprint.fill", quit));
    }

    /// 界面语言：跟随系统 / 中文 / 한국어 / English。换了以后提示重开
    FrameworkElement LanguageRow()
    {
        var st = m.State;
        string detail = st.LanguageNeedsRelaunch
            ? Text.One("settings.general.language.pending", ("语言", SettingsState.LanguageName(Text.Resolve(st.Language, st.SystemLanguage))))
            : st.Language == null
                ? Text.One("settings.general.language.detailSystem", ("语言", SettingsState.LanguageName(Text.Language)))
                : Text.One("settings.general.language.detail");
        var acc = new StackPanel { Orientation = Orientation.Horizontal };
        if (st.LanguageNeedsRelaunch)
        {
            var r = UI.Button(Text.One("settings.general.language.relaunch"), ButtonKind.Primary, ButtonSize.Small, () => m.Send(new SettingsAction.Relaunch()));
            r.Margin = new Thickness(0, 0, DP.Space.S, 0);
            acc.Children.Add(r);
        }
        var pick = UI.Button(SettingsState.LanguageName(st.Language), ButtonKind.Secondary, ButtonSize.Small, null, "chevron.down", symbolAfter: true);
        var menu = new ContextMenu();
        foreach (var l in SettingsState.LanguageChoices)
        {
            var i = new MenuItem { Header = SettingsState.LanguageName(l), IsCheckable = true, IsChecked = l == st.Language };
            i.Click += (_, _) => { if (l != m.State.Language) m.Send(new SettingsAction.SetLanguage(l)); };
            menu.Items.Add(i);
            if (l == null) menu.Items.Add(new Separator());
        }
        pick.ContextMenu = menu;
        pick.Click += (_, _) => { menu.PlacementTarget = pick; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        AutomationProperties.SetName(pick, Text.One("settings.general.language.title"));
        acc.Children.Add(pick);
        return UI.SettingRow(Text.One("settings.general.language.title"), detail, "globe", acc, DP.Accent);
    }

    static ControlTemplate Plain()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }
}
