using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 托盘面板出图用：几种情况并排（开发、自测用；按钮点了什么都不做）
public static class PanelSheet
{
    public const double Width = 3 * (PanelView.Width + 24) + 2 * 32;

    /// 每种情况：标题、面板里的桌宠、选中第几只、是不是全部隐藏
    public static IReadOnlyList<(string Title, PanelModel Model)> Cases(ImageSource? head)
    {
        PetInfo P(string name, PetStatus s, double hunger = 72, double aff = 46) => new(Guid.NewGuid(), name, head, hunger, aff, s);
        var dango = new PetInfo(Guid.NewGuid(), Text.One("app.default_pet.name"), null, 80, 30, PetStatus.OnDesk) { IsDefault = true };
        PanelModel M(PetInfo[] pets, int sel = 0, bool concealed = false, bool keys = true)
        {
            var m = new PanelModel { HideKeys = keys ? ["Ctrl", "Alt", "P"] : null };
            m.Update(pets, concealed);
            m.Select(pets[sel].Id);
            return m;
        }
        var a = P("小诗", PetStatus.OnDesk); var b = P("阿柒", PetStatus.Docked, 18, 70); var c = P("团团", PetStatus.Stored);
        return
        [
            ("在桌面上", M([a, b, c])),
            ("饿了、在边上", M([a, b, c], 1)),
            ("睡着", M([P("小诗", PetStatus.Sleeping, 55, 88), b, c])),
            ("收起来了", M([a, b, c], 2)),
            ("全部隐藏", M([P("小诗", PetStatus.Hidden), P("阿柒", PetStatus.Hidden, 18, 70), c], 0, true)),
            ("只有默认团子、名字很长", M([dango, P("一个名字特别特别长的桌宠朋友", PetStatus.Sleeping)], 1, false, false)),
            ("番茄钟：没开始", WithPomodoro(M([a, b, c]), new PomodoroInfo { Phase = Pomodoro.Phase.Idle, FocusMinutes = 25, DoneToday = 2 })),
            ("番茄钟：专注中", WithPomodoro(M([a, b, c]), new PomodoroInfo { Phase = Pomodoro.Phase.Focus, Clock = "18:24", RoundIndex = 2, DoneToday = 3, FocusMinutes = 25 })),
            ("番茄钟：休息、暂停", WithPomodoro(M([a, b, c]), new PomodoroInfo { Phase = Pomodoro.Phase.ShortBreak, Clock = "3:10", Paused = true, RoundIndex = 2, FocusMinutes = 25 })),
        ];
    }

    static PanelModel WithPomodoro(PanelModel m, PomodoroInfo p) { m.SetPomodoro(p); return m; }

    public static FrameworkElement Build(ImageSource? head)
    {
        var g = new UniformGrid { Columns = 3, Margin = new Thickness(32) };
        foreach (var (title, m) in Cases(head))
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 24, 28), VerticalAlignment = VerticalAlignment.Top };
            var t = UI.Label(title, DP.Caption, DP.Ink3);
            t.Margin = new Thickness(4, 0, 0, 8);
            sp.Children.Add(t);
            sp.Children.Add(PanelView.Build(m));
            g.Children.Add(sp);
        }
        return new Border { Background = DP.B(DP.Canvas), Child = g, Width = Width };
    }
}
