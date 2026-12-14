using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Tufty.Core;

namespace Tufty.UI;

/// 面板上番茄钟那一块要显示的（App 每半秒填一次；和 Mac 版 DPPomodoroInfo 一样）
public sealed record PomodoroInfo
{
    public Pomodoro.Phase Phase { get; init; }
    /// 剩余时间「18:24」
    public string Clock { get; init; } = "";
    public bool Paused { get; init; }
    public int DoneToday { get; init; }
    /// 这一轮第几个（1…4）
    public int RoundIndex { get; init; }
    /// 专注多少分钟（按钮上写）
    public int FocusMinutes { get; init; }

    public PomodoroInfo() { }

    public PomodoroInfo(Pomodoro p, DateTimeOffset now)
    {
        Phase = p.CurrentPhase;
        Clock = Pomodoro.Clock(p.Remaining(now));
        Paused = p.IsPaused;
        DoneToday = p.DoneToday(now);
        RoundIndex = Math.Min(Pomodoro.RoundsPerCycle, p.Round + (p.CurrentPhase == Pomodoro.Phase.Focus ? 1 : 0));
        FocusMinutes = Math.Max(1, (int)Math.Round(p.Length.Focus / 60, MidpointRounding.AwayFromZero));
    }

    public bool IsBreak => Phase is Pomodoro.Phase.ShortBreak or Pomodoro.Phase.LongBreak;

    /// 菜单里一行：「专注中 18:24」「休息中 3:10（暂停）」
    public string Summary => Phase == Pomodoro.Phase.Idle ? Text.One("ui.pomodoroCard.title")
        : Text.One(Paused ? "ui.pomodoroCard.summaryPaused" : "ui.pomodoroCard.summary", ("阶段", Pomodoro.Title(Phase)), ("时间", Clock));

    public string DoneText => DoneToday == 0 ? Text.One("ui.pomodoroCard.noneToday") : Text.One("ui.pomodoroCard.doneToday", ("个数", $"{DoneToday}"));

    /// 开始了之后的小字（右边有三个按钮，要短）：「第 2/4 个 · 今天 3 🍅」
    public string ProgressText => Text.One(DoneToday > 0 ? "ui.pomodoroCard.progressDone" : "ui.pomodoroCard.progress",
        ("第几个", $"{RoundIndex}"), ("一轮几个", $"{Pomodoro.RoundsPerCycle}"), ("个数", $"{DoneToday}"));
}

public enum PomodoroCommand { Start, Pause, Resume, Skip, Stop }

/// 面板里的番茄钟：没开始时一个「开始专注」按钮；开始了显示剩余时间 + 暂停 / 跳过 / 结束
public static class PomodoroCard
{
    public static FrameworkElement Build(PomodoroInfo info, Action<PomodoroCommand> send)
    {
        bool idle = info.Phase == Pomodoro.Phase.Idle;
        var tint = info.IsBreak ? DP.Sage : DP.Brick;
        var dock = new DockPanel { LastChildFill = true };

        var badge = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
            Background = DP.B(tint.Opacity(0.16)),
            Child = UI.Icon(info.IsBreak ? "cup.and.saucer.fill" : "timer", 15, tint),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (badge.Child is FrameworkElement ic) { ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center; }
        DockPanel.SetDock(badge, Dock.Left);
        dock.Children.Add(badge);

        FrameworkElement right;
        if (idle)
        {
            var b = UI.Button(Text.One("ui.pomodoroCard.start", ("分钟", $"{info.FocusMinutes}")), ButtonKind.Secondary, ButtonSize.Small, () => send(PomodoroCommand.Start));
            b.ToolTip = Text.One("ui.pomodoroCard.startHelp");
            right = b;
        }
        else
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Button Btn(string sym, string help, PomodoroCommand c)
            {
                var x = UI.IconButton(sym, help, 26, () => send(c));
                if (row.Children.Count > 0) x.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(x);
                return x;
            }
            if (info.Paused) Btn("play.fill", Text.One("ui.pomodoroCard.resume"), PomodoroCommand.Resume);
            else Btn("pause.fill", Text.One("ui.pomodoroCard.pause"), PomodoroCommand.Pause);
            Btn("forward.end.fill", Text.One(info.Phase == Pomodoro.Phase.Focus ? "ui.pomodoroCard.skipFocus" : "ui.pomodoroCard.skipBreak"), PomodoroCommand.Skip);
            Btn("stop.fill", Text.One("ui.pomodoroCard.stop"), PomodoroCommand.Stop);
            right = row;
        }
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(4, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (idle) text.Children.Add(UI.Label(Text.One("ui.pomodoroCard.title"), DP.Headline, DP.Ink));
        else
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var phase = UI.Label(info.Paused ? Text.One("ui.pomodoroCard.paused") : Pomodoro.Title(info.Phase), DP.Headline, DP.Ink);
            phase.VerticalAlignment = VerticalAlignment.Bottom;
            var clock = UI.Label(info.Clock, Fonts.Body(17, FontWeights.SemiBold, tabular: true), info.Paused ? DP.Ink3 : DP.Ink);
            clock.Margin = new Thickness(6, 0, 0, 0);
            clock.VerticalAlignment = VerticalAlignment.Bottom;
            line.Children.Add(phase);
            line.Children.Add(clock);
            text.Children.Add(line);
        }
        var small = UI.Label(idle ? info.DoneText : info.ProgressText, DP.Caption, DP.Ink3);
        small.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(small);
        dock.Children.Add(text);

        AutomationProperties.SetName(dock, idle ? Text.One("ui.pomodoroCard.a11yIdle", ("完成情况", info.DoneText))
            : Text.One("ui.pomodoroCard.a11y", ("状态", info.Summary), ("完成情况", info.DoneText)));
        return dock;
    }
}
