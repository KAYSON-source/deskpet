using System.Windows;
using System.Windows.Controls;
using Tufty.Core;

namespace Tufty.UI;

/// 图标对比（开发用）：几个候选和旁边的系统图标放在一起，各种大小、放在属性条和快捷方块里看
public static class IconLab
{
    public static List<string> Render(string outDir, string[] candidates, string[] neighbours) =>
        Gallery.RenderAll(outDir, "icons", _ => Page(candidates, neighbours), 760, ["zh-Hans"], ["mist", "candy", "clay"]);

    static FrameworkElement Page(string[] candidates, string[] neighbours)
    {
        var page = new StackPanel();
        var grid = new Grid();
        int[] sizes = [9, 10, 12, 16, 24];
        var all = neighbours.Concat(candidates).ToArray();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        foreach (var _ in all) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < all.Length; c++)
        {
            var t = UI.Label(all[c], DP.Caption, candidates.Contains(all[c]) ? DP.AccentText : DP.Ink3);
            Grid.SetColumn(t, c + 1); grid.Children.Add(t);
        }
        for (int r = 0; r < sizes.Length; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            var l = UI.Label($"{sizes[r]}", DP.Caption, DP.Ink3);
            l.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(l, r + 1); grid.Children.Add(l);
            for (int c = 0; c < all.Length; c++)
            {
                var ic = UI.Icon(all[c], sizes[r], DP.Ink);
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetRow(ic, r + 1); Grid.SetColumn(ic, c + 1); grid.Children.Add(ic);
            }
        }
        page.Children.Add(UI.Card(grid));
        // 用在属性条（饱食，10 号琥珀色）和快捷方块（投喂，12 号）里
        var row = new Grid { Margin = new Thickness(0, DP.Space.L, 0, 0) };
        foreach (var _ in candidates) row.ColumnDefinitions.Add(new ColumnDefinition());
        for (int c = 0; c < candidates.Length; c++)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, DP.Space.M, 0) };
            sp.Children.Add(UI.Label(candidates[c], DP.Caption, DP.AccentText));
            var bar = UI.StatBar(Stat.Hunger with { Symbol = candidates[c] }, 18);
            bar.Margin = new Thickness(0, 6, 0, 10);
            sp.Children.Add(bar);
            sp.Children.Add(UI.ActionTile(Text.One("panel.action.feed"), candidates[c], DP.Amber));
            Grid.SetColumn(sp, c); row.Children.Add(sp);
        }
        page.Children.Add(UI.Card(row));
        return Snapshot.OnCanvas(page);
    }
}
