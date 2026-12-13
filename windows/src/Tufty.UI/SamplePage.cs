using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 界面样板页（开发用，和 Mac 版 DesignSamplePage 一样）：颜色、字体、组件，再用组件拼一个托盘面板的样子。
/// 页面上的说明文字是给开发看的（只写中文）；组件里的文字都是文字表里的，三种语言都能看
public static class SamplePage
{
    public static FrameworkElement Build(ImageSource? avatar = null)
    {
        var page = new StackPanel();
        page.Children.Add(Header());
        var cols = new Grid { Margin = new Thickness(0, DP.Space.XL, 0, 0) };
        foreach (var w in new[] { 250.0, DP.Space.XL, 300, DP.Space.XL, 340 }) cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
        Put(cols, 0, Stack(Colors(), TypeCard()));
        Put(cols, 2, Stack(ComponentsCard()));
        Put(cols, 4, Stack(PanelMock(avatar)));
        page.Children.Add(cols);
        return Snapshot.OnCanvas(page, DP.Space.XXL);
    }

    public const double Width = 250 + 24 + 300 + 24 + 340 + 32 * 2;

    static void Put(Grid g, int col, UIElement e) { Grid.SetColumn(e, col); g.Children.Add(e); }

    static StackPanel Stack(params UIElement[] items)
    {
        var sp = new StackPanel();
        foreach (var i in items)
        {
            if (sp.Children.Count > 0 && i is FrameworkElement fe) fe.Margin = new Thickness(0, DP.Space.XL, 0, 0);
            sp.Children.Add(i);
        }
        return sp;
    }

    static FrameworkElement Header()
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.Label($"界面样板 · {DP.Theme.Name}", DP.Display, DP.Ink));
        var d = UI.Label($"{DP.Theme.Summary} · {(DP.Dark ? "深色" : "浅色")} · {Text.Language}", DP.BodyText, DP.Ink2);
        d.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(d);
        return sp;
    }

    static FrameworkElement Colors()
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.SectionHeader("颜色", $"{DP.Theme.Palette}，属性色每套风格都一样"));
        var grid = new Grid { Margin = new Thickness(0, DP.Space.M, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        (string, string, DPColor, bool)[] sw =
        [
            ("纸面", "窗口背景", DP.Canvas, true), ("卡片", "卡片、面板", DP.Surface, true),
            ("墨色", "正文", DP.Ink, false), ("强调色", "主要操作", DP.Accent, false),
            ("琥珀", Text.One("ui.stat.hunger.name"), DP.Amber, false), ("玫瑰", Text.One("ui.stat.affection.name"), DP.Rose, false),
            ("鼠尾草", Text.One("ui.stat.mood.name"), DP.Sage, false), ("砖红", "警告、删除", DP.Brick, false),
        ];
        for (int i = 0; i < sw.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var (name, use, c, outlined) = sw[i];
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var chip = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(DP.Radius.S),
                Background = DP.B(c), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(outlined ? 1 : 0.5),
                Margin = new Thickness(0, 0, 8, 0),
            };
            row.Children.Add(chip);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(UI.Label(name, Fonts.Body(12, FontWeights.SemiBold), DP.Ink));
            t.Children.Add(UI.Label(use, DP.Caption, DP.Ink3));
            row.Children.Add(t);
            Grid.SetRow(row, i / 2);
            Grid.SetColumn(row, i % 2 * 2);
            grid.Children.Add(row);
        }
        sp.Children.Add(grid);
        return sp;
    }

    static string DesignName(FontDesign d) => d switch
    {
        FontDesign.Serif => Text.One("ui.theme.font.serif"),
        FontDesign.Rounded => Text.One("ui.theme.font.rounded"),
        _ => Text.One("ui.theme.font.system"),
    };

    internal static FrameworkElement TypeCard()
    {
        var sp = new StackPanel();
        var t = DP.Theme;
        sp.Children.Add(UI.SectionHeader("字体", t.TitleDesign == t.BodyDesign ? $"标题、正文：{DesignName(t.TitleDesign)}"
                                                                              : $"标题：{DesignName(t.TitleDesign)}，正文：{DesignName(t.BodyDesign)}"));
        var rows = new StackPanel();
        (string, TextStyle, DPColor, string)[] r =
        [
            ("26", DP.Display, DP.Ink, Text.One("panel.header.pets")),
            ("19", DP.Title, DP.Ink, t.Name),
            ("14", DP.Headline, DP.Ink, Text.One("panel.footer.new")),
            ("13", DP.BodyText, DP.Ink, Text.One("panel.header.noPet.detail")),
            ("12", DP.Callout, DP.Ink2, Text.One("ui.followRow.on")),
            ("12#", DP.Number, DP.Ink, "72 · 38 · 100"),
        ];
        foreach (var (spec, style, c, sample) in r)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var s = UI.Label(spec, DP.Caption, DP.Ink3);
            s.Width = 26;
            s.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(s);
            row.Children.Add(UI.Label(sample, style, c));
            rows.Children.Add(row);
        }
        var card = UI.Card(rows);
        card.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(card);
        return sp;
    }

    static FrameworkElement Row(params UIElement[] items)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var i in items)
        {
            if (i is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 8, 6);
            w.Children.Add(i);
        }
        return w;
    }

    static FrameworkElement ComponentsCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.SectionHeader("组件", "按钮、标签、属性条、设置行"));
        var inner = new StackPanel();
        inner.Children.Add(Row(UI.Button(Text.One("panel.footer.new"), ButtonKind.Primary, symbol: "plus"),
                               UI.Button(Text.One("panel.menu.detail")),
                               UI.Button(Text.One("panel.action.recall"), ButtonKind.Ghost)));
        inner.Children.Add(Row(UI.Button(Text.One("panel.action.putAway"), ButtonKind.Destructive, ButtonSize.Small),
                               UI.Button(Text.One("panel.action.feed"), ButtonKind.Primary, ButtonSize.Small),
                               DisabledButton()));
        inner.Children.Add(Row(UI.StatusChip(PetStatus.OnDesk), UI.StatusChip(PetStatus.Sleeping), UI.StatusChip(PetStatus.Hidden),
                               UI.StatusChip(PetStatus.Following), UI.Chip(DP.Theme.Name, tone: ChipTone.Accent), UI.Chip(Text.One("ui.stat.hunger.low"), tone: ChipTone.Bad)));
        var bars = new StackPanel { Margin = new Thickness(0, 4, 0, 10) };
        bars.Children.Add(UI.StatBar(Stat.Hunger, 72));
        var b2 = UI.StatBar(Stat.Affection, 38); b2.Margin = new Thickness(0, 10, 0, 0); bars.Children.Add(b2);
        var b3 = UI.StatBar(Stat.Mood, 12); b3.Margin = new Thickness(0, 10, 0, 0); bars.Children.Add(b3);
        inner.Children.Add(bars);
        inner.Children.Add(UI.Divider());
        inner.Children.Add(UI.SettingRow(Text.One("ui.followRow.title"), Text.One("ui.followRow.off"), "cursorarrow.motionlines", UI.Toggle("follow", true)));
        inner.Children.Add(UI.SettingRow(Text.One("ui.showHide.label"), null, "eye", UI.Toggle("show", false), DP.Sage));
        inner.Children.Add(UI.Divider());
        var sw = UI.ShowHideSwitch(false, ["Win", "Alt", "H"]);
        sw.Margin = new Thickness(0, 10, 0, 8);
        inner.Children.Add(sw);
        inner.Children.Add(UI.FollowSwitch(true));
        var keys = UI.KeyCaps(["Win", "Alt", "H"]);
        keys.Margin = new Thickness(0, 10, 0, 0);
        inner.Children.Add(keys);
        var card = UI.Card(inner);
        card.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(card);
        return sp;
    }

    static Button DisabledButton()
    {
        var b = UI.Button(Text.One("panel.action.wake"), size: ButtonSize.Small);
        b.IsEnabled = false;
        return b;
    }

    /// 用组件拼一个托盘面板的样子（真的托盘面板是下一步）
    internal static FrameworkElement PanelMock(ImageSource? avatar)
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.SectionHeader("托盘面板", "用上面的组件拼出来的样子"));
        var inner = new StackPanel();
        var head = new DockPanel();
        var av = UI.Avatar(avatar, 48, PetStatus.OnDesk);
        av.Margin = new Thickness(0, 0, DP.Space.M, 0);
        head.Children.Add(av);
        var gear = UI.IconButton("gearshape", Text.One("panel.header.settings"));
        DockPanel.SetDock(gear, Dock.Right);
        head.Children.Add(gear);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(UI.Label("Tufty", DP.Name, DP.Ink));
        var chip = UI.StatusChip(PetStatus.OnDesk); chip.Margin = new Thickness(0, 4, 0, 0);
        who.Children.Add(chip);
        head.Children.Add(who);
        inner.Children.Add(head);
        var bars = new StackPanel { Margin = new Thickness(0, DP.Space.L, 0, DP.Space.L) };
        bars.Children.Add(UI.StatBar(Stat.Hunger, 18, compact: true));
        var a = UI.StatBar(Stat.Affection, 64, compact: true); a.Margin = new Thickness(0, 8, 0, 0); bars.Children.Add(a);
        var m = UI.StatBar(Stat.Mood, 90, compact: true); m.Margin = new Thickness(0, 8, 0, 0); bars.Children.Add(m);
        inner.Children.Add(bars);
        var tiles = new Grid();
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        (string, string, DPColor?)[] t =
        [
            (Text.One("panel.action.feed"), "fork.knife", DP.Amber), (Text.One("panel.action.sleep"), "moon.fill", null),
            (Text.One("panel.action.recall"), "arrow.down.to.line", null), (Text.One("panel.action.replace"), "photo", DP.Rose),
        ];
        for (int i = 0; i < t.Length; i++)
        {
            if (i % 2 == 0) tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tile = UI.ActionTile(t[i].Item1, t[i].Item2, t[i].Item3);
            tile.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(tile, i / 2); Grid.SetColumn(tile, i % 2 * 2);
            tiles.Children.Add(tile);
        }
        inner.Children.Add(tiles);
        var foot = new DockPanel { Margin = new Thickness(0, DP.Space.S, 0, 0) };
        var add = UI.Button(Text.One("panel.footer.new"), ButtonKind.Ghost, ButtonSize.Small, symbol: "plus");
        DockPanel.SetDock(add, Dock.Right);
        foot.Children.Add(add);
        foot.Children.Add(UI.ShowHideSwitch(false, ["Win", "Alt", "H"]));
        inner.Children.Add(foot);
        var panel = UI.GlassPanel(inner);
        panel.Effect = UI.CardShadow(2);
        panel.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(panel);
        return sp;
    }
}
