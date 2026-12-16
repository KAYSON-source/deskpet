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
    public const double CompareWidth = 150 + 2 * Col + 32;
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

    /// 前后对照：一行一种情况，左边现在、右边扁平稿
    public static FrameworkElement Compare(ImageSource? head, ImageSource? dango, int[]? only = null)
    {
        var all = Cases(head, dango);
        var g = new Grid { Margin = new Thickness(16, 24, 16, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Col) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Col) });
        void Cell(UIElement e, int row, int col) { Grid.SetRow(e, row); Grid.SetColumn(e, col); g.Children.Add(e); }
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var h1 = UI.Label("现在", DP.Headline, DP.Ink2);
        var h2 = UI.Label("扁平稿（待选）", DP.Headline, DP.AccentText);
        h1.Margin = h2.Margin = new Thickness(0, 0, 0, 12);
        Cell(h1, 0, 1); Cell(h2, 0, 2);
        int r = 1;
        for (int i = 0; i < all.Count; i++)
        {
            if (only != null && !only.Contains(i)) continue;
            var (title, m) = all[i];
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var t = UI.Label(title, DP.Callout, DP.Ink2, wrap: true, maxLines: 3);
            t.Margin = new Thickness(0, 8, 16, 0);
            Cell(t, r, 0);
            var now = PanelView.Build(m);
            now.HorizontalAlignment = HorizontalAlignment.Left;
            now.VerticalAlignment = VerticalAlignment.Top;
            now.Margin = new Thickness(0, 0, 0, 28);
            Cell(now, r, 1);
            var flat = FlatPanelView.Build(m);
            flat.HorizontalAlignment = HorizontalAlignment.Left;
            flat.VerticalAlignment = VerticalAlignment.Top;
            Cell(flat, r, 2);
            r++;
        }
        return new Border { Background = DP.B(DP.Canvas), Child = g, Width = CompareWidth };
    }

    /// 扁平稿各种情况一览（查长文案、各状态用）
    public static FrameworkElement All(ImageSource? head, ImageSource? dango)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(16, 20, 0, 0) };
        foreach (var (title, m) in Cases(head, dango))
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 28, 24), VerticalAlignment = VerticalAlignment.Top };
            var t = UI.Label(title, DP.Caption, DP.Ink3);
            t.Margin = new Thickness(2, 0, 0, 8);
            sp.Children.Add(t);
            var p = FlatPanelView.Build(m);
            p.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(p);
            g.Children.Add(sp);
        }
        return new Border { Background = DP.B(DP.Canvas), Child = g, Width = AllWidth };
    }
}
