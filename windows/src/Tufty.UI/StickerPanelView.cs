using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

/// 「奶油贴纸 + 轻液态玻璃」托盘面板（V07 / V08 定稿，docs/design/panel-glass.png）。
/// 尺寸、颜色、顺序对照 Mac 校准版（Sources/PetUI/MenuPanel.swift、StickerPanel.swift）：
/// 宽 352、左右留白 20、圆角 25；四个操作依次是投喂、聊天、哄睡 / 叫醒、找到它；收起、换成朋友在头像右键菜单。
/// 外观两种：Glass.Solid = 不透明纸面（关了透明效果、高对比度、离屏出图）；Glass.Tinted = 半透明纸面，
/// 底下由窗口的系统亚克力（Acrylic）负责柔化；Glass.Simulated = 出图时拿一张壁纸模糊后模拟玻璃
public static partial class StickerPanelView
{
    public enum Glass { Solid, Tinted, Simulated }

    public const double Width = 352;
    public const double Inset = 20;
    public const double Radius = 25;
    static double Inner => Width - 2 * Inset;

    public static FrameworkElement Build(PanelModel m, Glass glass = Glass.Solid, Brush? backdrop = null, double width = Width)
    {
        var pet = m.Selected;
        var sp = new StackPanel();
        void Add(FrameworkElement e, double gap)
        {
            if (sp.Children.Count > 0) e.Margin = new Thickness(e.Margin.Left, e.Margin.Top + gap, e.Margin.Right, e.Margin.Bottom);
            sp.Children.Add(e);
        }
        if (m.Draft != null) Add(Manager(m), 0);
        else
        {
            Add(Header(m, pet), 0);
            if (pet != null)
            {
                Add(Stats(pet), 18);
                if (pet.Status == PetStatus.Stored) Add(StoredBlock(m, pet), 18);
                else Add(Actions(pet, m.Concealed, m.Perform, width - 2 * Inset, m.Displays), 18);
                var groups = new StackPanel();
                groups.Children.Add(new Border { Height = 1, Background = DP.B(Pal.Line), SnapsToDevicePixels = true, Margin = new Thickness(0, 0, 0, 10) });
                if (pet.Status != PetStatus.Stored && m.CanFollow) groups.Children.Add(FollowRow(m, pet));
                if (pet.Status == PetStatus.Following) groups.Children.Add(FollowHint());
                groups.Children.Add(Visibility(m, pet));
                if (m.Pomodoro is { } pomo)
                {
                    var card = PomodoroBlock(pomo, c => m.Perform(new PetAction.Pomodoro(c)));
                    card.Margin = new Thickness(0, 8, 0, 0);
                    groups.Children.Add(card);
                }
                Add(groups, 18);
            }
            Add(Footer(m, width), 18);
        }
        sp.Margin = new Thickness(Inset, 21, Inset, 20);

        var shell = new Grid { Width = width };
        var round = new CornerRadius(Radius);
        if (glass == Glass.Simulated && backdrop != null)
            shell.Children.Add(new Border
            {
                CornerRadius = round, Background = backdrop,
                Effect = new BlurEffect { Radius = 30, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality },
                Clip = null,
            });
        shell.Children.Add(new Border { CornerRadius = round, Background = DP.B(glass == Glass.Solid ? Pal.Paper : Pal.Paper.Opacity(DP.Dark ? 0.85 : 0.62)) });
        // 细亮边：左上亮、右下淡（纯色时淡一点，配一道发丝线）
        shell.Children.Add(new Border
        {
            CornerRadius = round, BorderThickness = new Thickness(1),
            BorderBrush = glass == Glass.Solid
                ? DP.B(DP.Dark ? new DPColor(0xFFFFFF, 0xFFFFFF, 0.10) : new DPColor(0x283746, 0x283746, 0.08))
                : new LinearGradientBrush(Color.FromArgb((byte)(DP.Dark ? 70 : 204), 255, 255, 255), Color.FromArgb((byte)(DP.Dark ? 18 : 64), 255, 255, 255), 45),
        });
        shell.Children.Add(sp);
        TextElement_SetForeground(shell, Pal.Ink);
        AutomationProperties.SetName(shell, "Tufty");
        return new Border { Child = shell, CornerRadius = round, ClipToBounds = false };
    }

    static void TextElement_SetForeground(FrameworkElement e, DPColor c) => System.Windows.Documents.TextElement.SetForeground(e, DP.B(c));

    /// 颜色（和 Mac StickerPalette 一样：雾蓝按定稿取色，其他主题用自己的强调色和纸色）
    public static class Pal
    {
        static bool Mist => DP.Theme.Id == DPTheme.Mist.Id;
        public static DPColor Key => Mist ? new(0x3469AE, 0xA5CDFF) : DP.AccentText;
        public static DPColor Ink => Mist ? new(0x283746, 0xF5F8FF) : DP.Ink;
        public static DPColor Muted => Mist ? new(0x536B82, 0xB9CDE0) : DP.Ink2;
        public static DPColor Soft => Mist ? new(0xEEF5FC, 0x344257) : DP.Raised;
        public static DPColor Avatar => Mist ? new(0xC9E3F9, 0x425E7C) : DP.AccentSoft;
        /// 面板纸面：雾蓝浅色是奶油白，其他用主题的 Surface
        public static DPColor Paper => Mist && !DP.Dark ? new(0xFFFDF8, 0xFFFDF8) : DP.Surface;
        public static DPColor Line => DP.Dark ? new DPColor(0xFFFFFF, 0xFFFFFF, 0.10) : Ink.Opacity(0.10);
        public static DPColor OnKey => new(0xFFFFFF, 0x14243A);
    }

    // MARK: 顶部：头像 + 名字 + 在哪；右边宠物屋、设置（去底的线性图标）

    static FrameworkElement Header(PanelModel m, PetInfo? pet)
    {
        var dock = new DockPanel { LastChildFill = true, MinHeight = 57 };
        if (m.HasSettingsPage) Dock(dock, Tool("gearshape", Text.One("panel.header.settings"), () => m.Perform(new PetAction.Settings())), System.Windows.Controls.Dock.Right);
        if (m.HasPetsPage) Dock(dock, Tool("square.grid.2x2", Text.One("panel.header.pets"), () => m.Perform(new PetAction.ShowPets(null))), System.Windows.Controls.Dock.Right);
        var who = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0) };
        var av = Avatar(pet, 55);
        av.Margin = new Thickness(0, 0, 10, 0);
        Dock(who, av, System.Windows.Controls.Dock.Left);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = UI.Label(pet?.Name ?? Text.One("panel.header.noPet"), Fonts.Title(22, FontWeights.Bold), Pal.Ink);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        lines.Children.Add(name);
        string sub = pet == null ? Text.One("panel.header.noPet.detail") : pet.PanelLocation ?? pet.MoodLine;
        var subLabel = UI.Label(sub, Fonts.Body(13, FontWeights.SemiBold), Pal.Muted, wrap: true, maxLines: 2);
        subLabel.Margin = new Thickness(0, 3, 0, 0);
        lines.Children.Add(subLabel);
        who.Children.Add(lines);
        if (pet != null)
        {
            who.ToolTip = Text.One("panel.header.help", ("名字", pet.Name));
            AutomationProperties.SetName(who, $"{pet.Name}，{sub}");
            AutomationProperties.SetHelpText(who, Text.One("panel.header.a11yHint"));
            who.Cursor = Cursors.Hand;
            if (m.HasPetsPage) who.MouseLeftButtonUp += (_, _) => m.Perform(new PetAction.ShowPets(pet.Id));
            who.ContextMenu = PanelView.AvatarMenu(m, pet);
        }
        dock.Children.Add(who);
        return dock;
    }

    static void Dock(DockPanel d, UIElement e, Dock side) { DockPanel.SetDock(e, side); d.Children.Add(e); }

    static Button Tool(string symbol, string help, Action click)
    {
        var b = Plain(UI.Icon(symbol, 17, Pal.Muted), help, 8);
        b.Width = 32; b.Height = 32;
        b.VerticalAlignment = VerticalAlignment.Center;
        b.ToolTip = help;
        b.Click += (_, _) => click();
        return b;
    }

    // MARK: 饱食、亲密：并排；饿了改成上下两行，给「饿了」让地方

    static FrameworkElement Stats(PetInfo pet)
    {
        bool low = Stat.Hunger.Low is { } t && pet.Hunger < t;
        var a = StatCell(Stat.Hunger, pet.Hunger, food: true);
        var b = StatCell(Stat.Affection, pet.Affection, food: false);
        if (low)
        {
            var v = new StackPanel();
            v.Children.Add(a);
            b.Margin = new Thickness(0, 8, 0, 0);
            v.Children.Add(b);
            return v;
        }
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(b, 2);
        g.Children.Add(a);
        g.Children.Add(b);
        return g;
    }

    static FrameworkElement StatCell(Stat stat, double value, bool food)
    {
        double v = Math.Clamp(value, 0, 100);
        bool low = stat.Low is { } t && v < t;
        var tint = low ? DP.Brick : food ? new DPColor(0xF1AB45, 0xFFBC64) : new DPColor(0xE47F7B, 0xFF9E9E);
        var sp = new StackPanel();
        var row = new DockPanel { LastChildFill = true };
        var num = UI.Label($"{Math.Round(v):0}", Fonts.Body(14, FontWeights.Bold, tabular: true), Pal.Ink);
        num.Margin = new Thickness(4, 0, 0, 0);
        num.VerticalAlignment = VerticalAlignment.Center;
        Dock(row, num, System.Windows.Controls.Dock.Right);
        FrameworkElement ic = food ? Glyph.Make(Glyph.Kind.Food, 17, tint, 1.6) : UI.Icon("heart.fill", 14, tint);
        ic.Margin = new Thickness(0, 0, 5, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        Dock(row, ic, System.Windows.Controls.Dock.Left);
        var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(UI.Label(stat.Name, Fonts.Body(13, FontWeights.SemiBold), Pal.Ink));
        if (low && stat.LowText is { } warn)
        {
            var w = UI.Label(warn, DP.Caption, DP.Brick);
            w.Margin = new Thickness(5, 0, 0, 0);
            w.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(w);
        }
        row.Children.Add(label);
        sp.Children.Add(row);
        var track = new Grid { Height = 6, Margin = new Thickness(0, 7, 0, 0) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = DP.B(Pal.Soft) });
        var fill = new Border { CornerRadius = new CornerRadius(3), Background = DP.B(tint), HorizontalAlignment = HorizontalAlignment.Left };
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * v / 100;
        track.Children.Add(fill);
        sp.Children.Add(track);
        AutomationProperties.SetName(sp, $"{stat.Name} {Math.Round(v):0}" + (low ? " " + stat.LowText : ""));
        return sp;
    }

    // MARK: 四个操作：投喂、聊天、哄睡 / 叫醒、找到它

    /// 四列放得下最长的那个名字就一排四个，放不下就两列（和 Mac columnCount 一样的算法）
    public static int ColumnCount(IEnumerable<string> labels, double width)
    {
        var f = Fonts.Body(13, FontWeights.SemiBold);
        double widest = labels.Max(s => Math.Ceiling(new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(f.Family, FontStyles.Normal, f.Weight, FontStretches.Normal), f.Size, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace));
        return 4 * (widest + 8) + 3 * 7 <= width ? 4 : 2;
    }

    // 哄睡/叫醒的名称会变，头像可能重名。优先按稳定标识，其余只接受唯一同名控件。
    public static ButtonBase? FocusTarget(FrameworkElement panel, ButtonBase old)
    {
        static IEnumerable<ButtonBase> Buttons(DependencyObject root)
        {
            if (root is ButtonBase b) { yield return b; yield break; }
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var button in Buttons(child)) yield return button;
        }
        string id = AutomationProperties.GetAutomationId(old);
        string name = AutomationProperties.GetName(old);
        var matches = Buttons(panel).Where(b => b.GetType() == old.GetType() && (id.Length > 0
            ? AutomationProperties.GetAutomationId(b) == id
            : name.Length > 0 && AutomationProperties.GetAutomationId(b).Length == 0 && AutomationProperties.GetName(b) == name))
            .Take(2).ToArray();
        return matches is [ { IsEnabled: true, Focusable: true } target ] ? target : null;
    }

    public static FrameworkElement Actions(PetInfo pet, bool concealed, Action<PetAction> perform, double width = Width - 2 * Inset,
        Func<IReadOnlyList<(nint Handle, string Name)>>? displays = null)
    {
        bool asleep = pet.Status == PetStatus.Sleeping, following = pet.Status == PetStatus.Following;
        string[] labels = [Text.One("panel.action.feed"), Text.One("panel.sticker.chat"),
                           Text.One(asleep ? "panel.action.wake" : "panel.action.sleep"), Text.One("panel.sticker.find")];
        int cols = ColumnCount(labels, width);
        var grid = new UniformGrid { Columns = cols, Margin = new Thickness(-3.5) };
        void Tile(string title, Glyph.Kind glyph, DPColor ink, DPColor fill, PetAction action, bool disabled = false, string? help = null)
        {
            var v = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ic = Glyph.Make(glyph, 23, ink, 1.85);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            v.Children.Add(ic);
            var t = UI.Label(title, Fonts.Body(13, FontWeights.SemiBold), ink, wrap: true, maxLines: 2);
            t.TextAlignment = TextAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(2, 7, 2, 0);
            v.Children.Add(t);
            var b = TileButton(v, title, fill);
            AutomationProperties.SetAutomationId(b, $"Panel.{action.GetType().Name}.{pet.Id:N}");
            b.Margin = new Thickness(3.5);
            b.IsEnabled = !disabled && !concealed;
            string? why = concealed ? Text.One("panel.action.concealed.help") : help;
            if (why != null) { b.ToolTip = why; ToolTipService.SetShowOnDisabled(b, true); AutomationProperties.SetHelpText(b, why); }
            b.Click += (_, _) => perform(action);
            grid.Children.Add(b);
        }
        Tile(labels[0], Glyph.Kind.Food, new(0x99531D, 0xFFCE8E), new(0xFFEDCF, 0x503C29), new PetAction.Feed(pet.Id));
        Tile(labels[1], Glyph.Kind.Chat, Pal.Key, Pal.Soft, new PetAction.Chat(pet.Id));
        Tile(labels[2], asleep ? Glyph.Kind.Wake : Glyph.Kind.Moon, new(0x70509F, 0xD8BEFF), new(0xEDE7FE, 0x433956), new PetAction.ToggleSleep(pet.Id),
             following, Text.One(following ? "panel.action.sleep.help.following" : asleep ? "panel.action.wake.help" : "panel.action.sleep.help"));
        Tile(labels[3], Glyph.Kind.Pin, new(0x327255, 0xA1E4BF), new(0xE0F4EA, 0x23493E), new PetAction.Recall(pet.Id),
             following, Text.One(following ? "panel.action.recall.help.following" : "panel.recall.help"));
        if (displays == null) return grid;
        var arrow = RecallMenu((Button)grid.Children[3], pet.Id, perform, displays);
        var shell = new Grid();
        for (int i = 0; i < 4 / cols; i++) shell.RowDefinitions.Add(new RowDefinition());
        Grid.SetRowSpan(grid, shell.RowDefinitions.Count);
        Grid.SetRow(arrow, shell.RowDefinitions.Count - 1);
        shell.Children.Add(grid);
        shell.Children.Add(arrow);
        return shell;
    }

    /// 彩色操作块：圆角 18、最小高 75，一道很淡的白边和小阴影；悬停略深，按下缩一点，用不了淡到 0.45
    static Button TileButton(FrameworkElement content, string name, DPColor fill)
    {
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true, MinHeight = 75 };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(18));
        bd.SetValue(Border.BackgroundProperty, DP.B(fill));
        bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(61, 255, 255, 255)));
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(0.7));
        bd.SetValue(Border.PaddingProperty, new Thickness(4, 10, 4, 10));
        bd.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
        bd.SetValue(UIElement.EffectProperty, new DropShadowEffect { Opacity = 0.045, BlurRadius = 4, ShadowDepth = 1, Direction = 270 });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DPColor.Mix(fill, DP.Dark ? new DPColor(0xFFFFFF, 0xFFFFFF) : new DPColor(0, 0), 0.05)), "bd"));
        var press = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);
        ButtonFeedback.Lift(b);
        press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.87, "bd"));
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press); tpl.Triggers.Add(off);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(18));
        AutomationProperties.SetName(b, name);
        return b;
    }

    // MARK: 收起来的那只：一个「放到桌面上」

    static FrameworkElement StoredBlock(PanelModel m, PetInfo pet)
    {
        var sp = new StackPanel();
        var put = KeyButton(Text.One("panel.stored.putOnDesk"), "arrow.down.to.line", () => m.Perform(new PetAction.PutOnDesk(pet.Id)));
        put.HorizontalAlignment = HorizontalAlignment.Stretch;
        sp.Children.Add(put);
        var hint = UI.Label(Text.One("panel.stored.hint"), DP.Caption, Pal.Muted, wrap: true, maxLines: 3);
        hint.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(hint);
        return sp;
    }

    // MARK: 这只宠物：桌面 / 跟班；全部宠物：显示 / 隐藏

    static FrameworkElement FollowRow(PanelModel m, PetInfo pet)
    {
        bool on = pet.Status == PetStatus.Following;
        var row = Choice(Glyph.Kind.Pointer, Text.One("panel.sticker.single"), Text.One("panel.sticker.desk"), Text.One("panel.sticker.follow"), on,
                         () => m.Perform(new PetAction.SetFollower(on ? null : pet.Id)));
        AutomationProperties.SetItemStatus(row, Text.One(on ? "ui.followSwitch.value.following" : "ui.followSwitch.value.desk"));
        row.IsEnabled = !m.Concealed;
        if (m.Concealed) row.Opacity = 0.45;
        row.ToolTip = on ? Text.One("ui.followRow.on") : m.FollowerName is { } f ? Text.One("ui.followRow.other", ("名字", f)) : Text.One("ui.followRow.off");
        return row;
    }

    static FrameworkElement Choice(Glyph.Kind glyph, string label, string first, string second, bool secondSelected, Action toggle)
    {
        var dock = new DockPanel { LastChildFill = true, MinHeight = 49, Background = Brushes.Transparent };
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        seg.Children.Add(Segment(first, !secondSelected, toggle));
        var s2 = Segment(second, secondSelected, toggle);
        s2.Margin = new Thickness(3, 0, 0, 0);
        seg.Children.Add(s2);
        var box = new Border
        {
            Child = seg, Padding = new Thickness(3), CornerRadius = new CornerRadius(11), Background = DP.B(Pal.Soft),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            Effect = new DropShadowEffect { Opacity = 0.05, BlurRadius = 4, ShadowDepth = 1, Direction = 270 },
        };
        Dock(dock, box, System.Windows.Controls.Dock.Right);
        var ic = Glyph.Make(glyph, 18, Pal.Muted, 1.6);
        ic.Margin = new Thickness(0, 0, 10, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        Dock(dock, ic, System.Windows.Controls.Dock.Left);
        var t = UI.Label(label, Fonts.Body(14, FontWeights.SemiBold), Pal.Ink);
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(t);
        AutomationProperties.SetName(dock, label);
        AutomationProperties.SetItemStatus(dock, secondSelected ? second : first);
        return dock;
    }

    static Button Segment(string title, bool selected, Action toggle)
    {
        var t = UI.Label(title, Fonts.Body(13, selected ? FontWeights.Bold : FontWeights.Medium), selected ? Pal.Key : Pal.Muted);
        t.VerticalAlignment = VerticalAlignment.Center;
        var b = new Button { Content = t, Cursor = Cursors.Hand, Focusable = true, MinHeight = 28 };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetValue(Border.PaddingProperty, new Thickness(12, 0, 12, 0));
        bd.SetValue(Border.BackgroundProperty, selected ? DP.B(DP.Surface) : Brushes.Transparent);
        if (selected) bd.SetValue(UIElement.EffectProperty, new DropShadowEffect { Opacity = 0.11, BlurRadius = 4, ShadowDepth = 1, Direction = 270 });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        if (!selected)
        {
            var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
            hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(Pal.Ink.Opacity(0.05)), "bd"));
            tpl.Triggers.Add(hover);
        }
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(8));
        AutomationProperties.SetName(b, title);
        if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
        b.Click += (_, _) => { if (!selected) toggle(); };
        return b;
    }

    // MARK: 番茄钟：浅色圆角块；没开始只有一行

    static FrameworkElement PomodoroBlock(PomodoroInfo info, Action<PomodoroCommand> send)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (info.Phase == Pomodoro.Phase.Idle)
        {
            var start = KeyButton(Text.One("ui.pomodoroCard.start", ("分钟", $"{info.FocusMinutes}")), null, () => send(PomodoroCommand.Start), small: true);
            start.ToolTip = Text.One("ui.pomodoroCard.startHelp");
            start.VerticalAlignment = VerticalAlignment.Center;
            start.Margin = new Thickness(8, 0, 0, 0);
            Dock(dock, start, System.Windows.Controls.Dock.Right);
            var ic = Glyph.Make(Glyph.Kind.Timer, 21, Pal.Key, 1.8);
            ic.VerticalAlignment = VerticalAlignment.Center;
            ic.Margin = new Thickness(0, 0, 8, 0);
            Dock(dock, ic, System.Windows.Controls.Dock.Left);
            var title = UI.Label(Text.One("ui.pomodoroCard.title"), Fonts.Body(14, FontWeights.SemiBold), Pal.Ink);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.ToolTip = info.DoneText;
            dock.Children.Add(title);
            AutomationProperties.SetName(dock, Text.One("ui.pomodoroCard.a11yIdle", ("完成情况", info.DoneText)));
        }
        else
        {
            bool brk = info.Phase != Pomodoro.Phase.Focus;
            var ctrls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            void Btn(string sym, string help, PomodoroCommand c)
            {
                var b = Plain(UI.Icon(sym, 13, Pal.Muted), help, 13);
                b.Width = 26; b.Height = 26; b.ToolTip = help;
                b.Margin = new Thickness(6, 0, 0, 0);
                b.Click += (_, _) => send(c);
                ctrls.Children.Add(b);
            }
            if (info.Paused) Btn("play.fill", Text.One("ui.pomodoroCard.resume"), PomodoroCommand.Resume);
            else Btn("pause.fill", Text.One("ui.pomodoroCard.pause"), PomodoroCommand.Pause);
            Btn("forward.end.fill", Text.One(brk ? "ui.pomodoroCard.skipBreak" : "ui.pomodoroCard.skipFocus"), PomodoroCommand.Skip);
            Btn("stop.fill", Text.One("ui.pomodoroCard.stop"), PomodoroCommand.Stop);
            Dock(dock, ctrls, System.Windows.Controls.Dock.Right);
            var tint = brk ? DP.Sage : DP.Brick;
            var badge = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = DP.B(tint.Opacity(0.16)), Margin = new Thickness(0, 0, 10, 0) };
            badge.Child = UI.Icon(brk ? "cup.and.saucer.fill" : "timer", 15, tint);
            ((FrameworkElement)badge.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((FrameworkElement)badge.Child).VerticalAlignment = VerticalAlignment.Center;
            Dock(dock, badge, System.Windows.Controls.Dock.Left);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(UI.Label(info.Paused ? Text.One("ui.pomodoroCard.paused") : Pomodoro.Title(info.Phase), DP.Headline, Pal.Ink));
            var clock = UI.Label(info.Clock, Fonts.Body(17, FontWeights.SemiBold, tabular: true), info.Paused ? DP.Ink3 : Pal.Ink);
            clock.Margin = new Thickness(6, -2, 0, 0);
            top.Children.Add(clock);
            text.Children.Add(top);
            var d = UI.Label(info.ProgressText, DP.Caption, Pal.Muted, wrap: true, maxLines: 2);
            text.Children.Add(d);
            dock.Children.Add(text);
            AutomationProperties.SetName(dock, Text.One("ui.pomodoroCard.a11y", ("状态", info.Summary), ("完成情况", info.DoneText)));
        }
        return new Border
        {
            Child = dock, Padding = new Thickness(12, 10, 12, 10), MinHeight = 55, CornerRadius = new CornerRadius(18),
            Background = DP.B(Pal.Soft),
        };
    }

    // MARK: 底部：头像（五只以上三张 + 管理列表）+ 新建一只

    static FrameworkElement Footer(PanelModel m, double width)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (m.HasCreate)
        {
            var add = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var plus = UI.Icon("plus", 12, Pal.Key);
            plus.VerticalAlignment = VerticalAlignment.Center;
            plus.Margin = new Thickness(0, 0, 5, 0);
            add.Children.Add(plus);
            add.Children.Add(UI.Label(Text.One("panel.footer.new"), Fonts.Body(13, FontWeights.SemiBold), Pal.Key));
            var b = Capsule(add, Text.One("panel.footer.new"));
            b.Click += (_, _) => m.Perform(new PetAction.NewPet());
            b.Margin = new Thickness(8, 0, 0, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            Dock(dock, b, System.Windows.Controls.Dock.Right);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var p in m.VisiblePets) row.Children.Add(AvatarButton(m, p));
        var more = m.MorePets;
        if (more.Count > 0)
        {
            var t = UI.Label($"+{more.Count}", Fonts.Body(12, FontWeights.SemiBold), Pal.Ink);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            var chip = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = DP.B(Pal.Avatar), Child = t };
            var mb = new Button { Content = chip, Cursor = Cursors.Hand, Template = PanelView.PlainTemplate(), Margin = new Thickness(0, 0, 10, 0) };
            mb.FocusVisualStyle = UI.FocusRing(new CornerRadius(17));
            string label = Text.One("panel.sticker.more", ("数量", $"{more.Count}"));
            mb.ToolTip = label;
            AutomationProperties.SetName(mb, label);
            mb.Click += (_, _) => m.BeginSelection();
            row.Children.Add(mb);
        }
        row.Margin = new Thickness(3);
        for (int i = 0; i < row.Children.Count; i++)
            ((Button)row.Children[i]).Margin = new Thickness(0, 0, i == row.Children.Count - 1 ? 0 : width < 330 ? 5 : 10, 0);
        dock.Children.Add(row);
        return dock;
    }

    static Button AvatarButton(PanelModel m, PetInfo p)
    {
        bool selected = p.Id == m.SelectedId, stored = p.Status == PetStatus.Stored;
        var av = Avatar(p, 34, gray: stored);
        if (stored) av.Opacity = 0.6;
        var ring = new Border
        {
            Child = av, Padding = new Thickness(1), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(20),
            BorderBrush = selected ? DP.B(Pal.Key) : Brushes.Transparent, Margin = new Thickness(-3),
        };
        var holder = new Grid { Width = 34, Height = 34, Children = { ring } };
        var btn = new Button { Content = holder, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand, Focusable = true, Template = PanelView.PlainTemplate() };
        btn.FocusVisualStyle = UI.FocusRing(new CornerRadius(20));
        AutomationProperties.SetAutomationId(btn, $"Panel.Avatar.{p.Id:N}");
        btn.Click += (_, _) => m.Select(p.Id);
        btn.ToolTip = stored ? Text.One("panel.avatar.stored.help", ("名字", p.Name)) : p.Name;
        AutomationProperties.SetName(btn, stored ? Text.One("panel.avatar.stored.a11y", ("名字", p.Name)) : p.Name);
        if (selected) AutomationProperties.SetItemStatus(btn, Text.One("win.ui.selected"));
        btn.ContextMenu = PanelView.AvatarMenu(m, p);
        return btn;
    }

    /// 圆形头像：浅蓝底，头像稍微往下放一点（脸在圆中间）
    static FrameworkElement Avatar(PetInfo? pet, double size, bool gray = false)
    {
        var g = new Grid { Width = size, Height = size, Clip = new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2) };
        g.Children.Add(new Ellipse { Fill = DP.B(Pal.Avatar) });
        if (pet?.Head is { } head)
        {
            var src = gray && head is BitmapSource b ? PanelView.Grayscale(b) : head;
            // 和 Mac DPAvatar 一样：四周只留 2.5%，往下挪 3%。内置团子的头像是这套造型的半身像（领口、衣服都在图里）
            var img = new Image
            {
                Source = src, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.025),
                RenderTransform = new TranslateTransform(0, size * 0.03),
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            g.Children.Add(img);
        }
        else
        {
            var paw = UI.Icon("pawprint.fill", size * 0.38, Pal.Key);
            paw.HorizontalAlignment = HorizontalAlignment.Center;
            paw.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(paw);
        }
        return g;
    }

    // MARK: 按钮

    /// 没有底色的按钮（顶部工具、番茄钟控制）：悬停才出现淡底
    static Button Plain(FrameworkElement content, string name, double radius)
    {
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(Pal.Ink.Opacity(0.07)), "bd"));
        var press = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);
        press.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(Pal.Ink.Opacity(0.12)), "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(radius));
        AutomationProperties.SetName(b, name);
        return b;
    }

    /// 「新建一只」：浅色胶囊
    static Button Capsule(FrameworkElement content, string name)
    {
        var b = new Button { Content = content, Cursor = Cursors.Hand, Focusable = true, Height = 34 };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(17));
        bd.SetValue(Border.BackgroundProperty, DP.B(Pal.Soft));
        bd.SetValue(Border.PaddingProperty, new Thickness(12, 0, 12, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DPColor.Mix(Pal.Soft, Pal.Key, 0.08)), "bd"));
        tpl.Triggers.Add(hover);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(17));
        AutomationProperties.SetName(b, name);
        return b;
    }

    /// 主操作：主题蓝填满（开始番茄钟、放到桌面上）
    static Button KeyButton(string title, string? symbol, Action click, bool small = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (symbol != null)
        {
            var ic = UI.Icon(symbol, 13, Pal.OnKey);
            ic.Margin = new Thickness(0, 0, 6, 0);
            ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic);
        }
        sp.Children.Add(UI.Label(title, Fonts.Body(13, FontWeights.SemiBold), Pal.OnKey));
        var b = new Button { Content = sp, Cursor = Cursors.Hand, Focusable = true, MinHeight = small ? 33 : 38 };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        bd.SetValue(Border.BackgroundProperty, DP.B(Pal.Key));
        bd.SetValue(Border.PaddingProperty, new Thickness(13, 0, 13, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.92, "bd"));
        var press = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);
        press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press);
        b.Template = tpl;
        b.FocusVisualStyle = UI.FocusRing(new CornerRadius(11));
        AutomationProperties.SetName(b, title);
        b.Click += (_, _) => click();
        return b;
    }
}

/// 定稿里的线性图标，按 24 点网格画（和 Mac StickerGlyph 同一套路径），不随系统字体变形
public static class Glyph
{
    public enum Kind { Food, Chat, Moon, Wake, Pin, Pointer, Eye, Timer }

    public static FrameworkElement Make(Kind kind, double size, DPColor color, double lineWidth)
    {
        var path = new Path
        {
            Data = Geometry(kind), Stroke = DP.B(color), StrokeThickness = lineWidth * 24 / size,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Width = 24, Height = 24, Stretch = Stretch.None,
        };
        return new Viewbox { Child = new Canvas { Width = 24, Height = 24, Children = { path } }, Width = size, Height = size, Stretch = Stretch.Uniform };
    }

    public static Geometry Geometry(Kind kind)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            bool open = false;
            void Move(double x, double y) { c.BeginFigure(new Point(x, y), false, false); open = true; }
            void Line(double x, double y) => c.LineTo(new Point(x, y), true, true);
            void Quad(double x, double y, double a, double b) => c.QuadraticBezierTo(new Point(a, b), new Point(x, y), true, true);
            void Curve(double x, double y, double a1, double b1, double a2, double b2) => c.BezierTo(new Point(a1, b1), new Point(a2, b2), new Point(x, y), true, true);
            void Circle(double x, double y, double r)
            {
                c.BeginFigure(new Point(x - r, y), false, true);
                c.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
                c.ArcTo(new Point(x - r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
            }
            switch (kind)
            {
                case Kind.Food:
                    Move(2, 11); Line(22, 11); Quad(12, 21, 21, 21); Quad(2, 11, 3, 21);
                    Move(5, 11); Quad(9, 6, 5, 6); Quad(17, 7, 13, 0); Quad(20, 11, 20, 7);
                    Move(9, 15); Line(15, 15);
                    break;
                case Kind.Chat:
                    c.BeginFigure(new Point(5, 18), false, true);
                    Quad(2, 12, 2, 16); Curve(22, 12, 2, 0, 22, 0); Quad(9, 20, 22, 22); Line(3, 22);
                    foreach (var x in new[] { 8.0, 12, 16 }) { Move(x, 12); Line(x + 0.2, 12); }
                    break;
                case Kind.Moon:
                    Move(10, 3); Curve(21, 14, 8, 10, 14, 16); Curve(10, 3, 17, 29, -5, 13);
                    Move(18, 3); Line(18, 9); Move(15, 6); Line(21, 6);
                    break;
                case Kind.Wake:
                    Circle(12, 12, 5);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        Move(12 + Math.Cos(a) * 8, 12 + Math.Sin(a) * 8); Line(12 + Math.Cos(a) * 10, 12 + Math.Sin(a) * 10);
                    }
                    break;
                case Kind.Pin:
                    c.BeginFigure(new Point(4.5, 10), false, false);
                    c.ArcTo(new Point(19.5, 10), new Size(7.5, 7.5), 0, false, SweepDirection.Clockwise, true, true);
                    Quad(12, 22, 19.5, 15); Quad(4.5, 10, 4.5, 15);
                    Circle(12, 10, 3);
                    break;
                case Kind.Pointer:
                    c.BeginFigure(new Point(4, 3), false, true);
                    Line(20, 13); Line(13, 14); Line(16, 20); Line(13, 21); Line(10, 15); Line(5, 20);
                    break;
                case Kind.Eye:
                    Move(2, 12); Quad(22, 12, 12, -4); Quad(2, 12, 12, 28);
                    Circle(12, 12, 3.5);
                    break;
                case Kind.Timer:
                    Circle(12, 13.5, 8.5); Move(9, 2); Line(15, 2); Move(12, 2); Line(12, 5);
                    Move(18, 7); Line(20, 5); Move(12, 9); Line(12, 14); Line(15, 16);
                    break;
            }
            _ = open;
        }
        g.Freeze();
        return g;
    }
}
