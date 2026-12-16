using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 托盘面板扁平样稿的评审图（V07 / V08）：同一份测试数据，左边现在的面板、右边扁平稿；另有扁平稿各种情况一览。
/// 只给出图用，App 还没换
public static class FlatPanelSheet
{
    const double Col = 300 + 28;
    public const double CompareWidth = 130 + 4 * Col + 32;
    public const double AllWidth = 3 * Col + 32;

    /// 每种情况：标题、面板数据。dango = 默认团子的头像（画出来的蘑菇头）
    public static IReadOnlyList<(string Title, PanelModel Model)> Cases(ImageSource? head, ImageSource? dango)
    {
        PetInfo P(string name, PetStatus s, double hunger = 72, double aff = 46) => new(Guid.NewGuid(), name, head ?? dango, hunger, aff, s);   // 没给照片就都用团子头（放进仓库的评审图不带私人照片）
        PetInfo Dango(PetStatus s = PetStatus.OnDesk) => new(Guid.NewGuid(), Text.One("app.default_pet.name"), dango, 80, 36, s) { IsDefault = true };
        PanelModel M(PetInfo[] pets, int sel = 0, bool concealed = false, PomodoroInfo? pomo = null)
        {
            var m = new PanelModel { HideKeys = ["Ctrl", "Alt", "P"], CanFollow = true };
            m.Update(pets, concealed);
            m.Select(pets[sel].Id);
            if (pomo != null) m.SetPomodoro(pomo);
            return m;
        }
        var idle = new PomodoroInfo { Phase = Pomodoro.Phase.Idle, FocusMinutes = 25, DoneToday = 2 };
        var a = P("小诗", PetStatus.OnDesk); var b = P("阿柒", PetStatus.Docked, 18, 70); var c = P("团团", PetStatus.Stored);
        return
        [
            ("只有默认团子（和概念稿同一个场景）", M([Dango()], 0, false, idle)),
            ("三只，选中在桌面上的", M([a, b, c], 0, false, idle)),
            ("饿了、躲在边上", M([a, b, c], 1)),
            ("当跟班中", M([P("小诗", PetStatus.Following), b, c])),
            ("收起来了", M([a, b, c], 2)),
            ("全部隐藏", M([P("小诗", PetStatus.Hidden), P("阿柒", PetStatus.Hidden, 18, 70), c], 0, true)),
            ("番茄钟：专注中", M([a, b, c], 0, false, new PomodoroInfo { Phase = Pomodoro.Phase.Focus, Clock = "18:24", RoundIndex = 2, DoneToday = 3, FocusMinutes = 25 })),
            ("番茄钟：休息、暂停", M([a, b, c], 0, false, new PomodoroInfo { Phase = Pomodoro.Phase.ShortBreak, Clock = "3:10", Paused = true, RoundIndex = 2, FocusMinutes = 25 })),
            ("名字很长、睡着、团子在旁边", M([Dango(), P("一个名字特别特别长的桌宠朋友", PetStatus.Sleeping, 55, 88)], 1, false, idle)),
        ];
    }

    /// 复杂壁纸（玻璃要在上面看可读性）：大块暖黄、天蓝、深色斜条和细纹。dark = 深色桌面
    static FrameworkElement Wallpaper(bool dark)
    {
        var c = new Canvas { ClipToBounds = true, Background = new LinearGradientBrush(
            dark ? Color.FromRgb(0x1B, 0x24, 0x36) : Color.FromRgb(0xCF, 0xE3, 0xF8),
            dark ? Color.FromRgb(0x2A, 0x1F, 0x2E) : Color.FromRgb(0xFF, 0xF1, 0xD6), 60) };
        void Blob(double x, double y, double w, double h, Color col)
        {
            var e = new System.Windows.Shapes.Ellipse { Width = w, Height = h, Fill = new SolidColorBrush(col) };
            Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
            c.Children.Add(e);
        }
        Blob(190, 40, 220, 220, dark ? Color.FromRgb(0xC2, 0x7A, 0x2C) : Color.FromRgb(0xFF, 0xC9, 0x6B));
        Blob(-80, 330, 260, 260, dark ? Color.FromRgb(0x2F, 0x5D, 0xA8) : Color.FromRgb(0x7F, 0xB4, 0xEE));
        Blob(160, 520, 180, 180, dark ? Color.FromRgb(0x8E, 0x3B, 0x5A) : Color.FromRgb(0xF2, 0x8A, 0xA6));
        for (int i = 0; i < 14; i++)
        {
            var r = new System.Windows.Shapes.Rectangle
            {
                Width = 420, Height = 6, Fill = new SolidColorBrush(dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(90, 40, 60, 90)),
                RenderTransform = new RotateTransform(-24),
            };
            Canvas.SetLeft(r, -40); Canvas.SetTop(r, 120 + i * 46);
            c.Children.Add(r);
        }
        return c;
    }

    /// 玻璃那一格：壁纸铺满，面板放上去，面板底下是同一块壁纸的柔化版
    static FrameworkElement GlassCell(PanelModel m)
    {
        const double inset = 14;
        var g = new Grid { Width = Col - 8 };
        var wall = Wallpaper(DP.Dark);
        g.Children.Add(wall);
        var brush = new VisualBrush(wall)
        {
            Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(inset, inset, CreamPanelView.Width, 1400),
            ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, CreamPanelView.Width, 1400),
        };
        var panel = CreamPanelView.Build(m, glass: true, backdrop: brush);
        panel.HorizontalAlignment = HorizontalAlignment.Left;
        panel.VerticalAlignment = VerticalAlignment.Top;
        panel.Margin = new Thickness(inset, inset, 0, inset);
        g.Children.Add(panel);
        return new Border { Child = g, CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 28) };
    }

    /// 前后对照：一行一种情况。现在 | 奶油贴纸（纯色回退）| 奶油贴纸 + 轻玻璃（复杂壁纸上，模拟）| 扁平稿
    public static FrameworkElement Compare(ImageSource? head, ImageSource? dango, int[]? only = null)
    {
        var all = Cases(head, dango);
        var g = new Grid { Margin = new Thickness(16, 24, 16, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        for (int i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Col) });
        void Cell(UIElement e, int row, int col) { Grid.SetRow(e, row); Grid.SetColumn(e, col); g.Children.Add(e); }
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        string[] heads = ["现在", "奶油贴纸 · 纯色回退", "奶油贴纸 + 轻玻璃（定稿方向）", "早期扁平稿"];
        for (int i = 0; i < 4; i++)
        {
            var h = UI.Label(heads[i], DP.Headline, i == 2 ? DP.AccentText : DP.Ink2);
            h.Margin = new Thickness(0, 0, 0, 4);
            Cell(h, 0, i + 1);
        }
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var note = UI.Label("玻璃一列：离屏出图看不到真桌面，用一张复杂壁纸模糊后模拟；App 里由 Windows 的 Acrylic 材质负责", DP.Caption, DP.Ink3);
        note.Margin = new Thickness(0, 0, 0, 14);
        Grid.SetColumnSpan(note, 4);
        Cell(note, 1, 1);
        int r = 2;
        for (int i = 0; i < all.Count; i++)
        {
            if (only != null && !only.Contains(i)) continue;
            var (title, m) = all[i];
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var t = UI.Label(title, DP.Callout, DP.Ink2, wrap: true, maxLines: 3);
            t.Margin = new Thickness(0, 8, 14, 0);
            Cell(t, r, 0);
            FrameworkElement Top(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Left; e.VerticalAlignment = VerticalAlignment.Top; return e; }
            var now = Top(PanelView.Build(m)); now.Margin = new Thickness(0, 0, 0, 28);
            Cell(now, r, 1);
            Cell(Top(CreamPanelView.Build(m)), r, 2);
            Cell(Top(GlassCell(m)), r, 3);
            Cell(Top(FlatPanelView.Build(m)), r, 4);
            r++;
        }
        return new Border { Background = DP.B(DP.Canvas), Child = g, Width = CompareWidth };
    }

    /// 奶油贴纸（纯色）各种情况一览（查长文案、各状态用）
    public static FrameworkElement AllCream(ImageSource? head, ImageSource? dango) => Grid3(head, dango, m => CreamPanelView.Build(m));

    /// 扁平稿各种情况一览（查长文案、各状态用）
    public static FrameworkElement All(ImageSource? head, ImageSource? dango) => Grid3(head, dango, FlatPanelView.Build);

    static FrameworkElement Grid3(ImageSource? head, ImageSource? dango, Func<PanelModel, FrameworkElement> build)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(16, 20, 0, 0) };
        foreach (var (title, m) in Cases(head, dango))
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 28, 24), VerticalAlignment = VerticalAlignment.Top };
            var t = UI.Label(title, DP.Caption, DP.Ink3);
            t.Margin = new Thickness(2, 0, 0, 8);
            sp.Children.Add(t);
            var p = build(m);
            p.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(p);
            g.Children.Add(sp);
        }
        return new Border { Background = DP.B(DP.Canvas), Child = g, Width = AllWidth };
    }
}
