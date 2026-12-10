using static Tufty.Core.Tests.B;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/PomodoroTests.swift 翻的：番茄钟的计时规则
public class PomodoroTests
{
    static bool Is<T>(List<Happening> h) where T : Happening => h.Count == 1 && h[0] is T;

    /// 25 分钟专注 → 5 分钟休息 → 接着下一个专注
    [Fact]
    public void FocusThenBreakThenFocus()
    {
        var p = new Pomodoro();
        Assert.True(Is<Happening.FocusStarted>(p.Start(T0)));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Focus && p.IsRunning);
        Assert.Equal(24 * 60, p.Remaining(At(60)));
        Assert.Empty(p.Tick(At(25 * 60 - 1), Utc));
        Assert.True(Is<Happening.BreakStarted>(p.Tick(At(25 * 60), Utc)));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.ShortBreak && p.DoneToday(At(25 * 60), Utc) == 1);
        Assert.True(Is<Happening.FocusStarted>(p.Tick(At(30 * 60), Utc)));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Focus && p.Round == 1);
    }

    /// 第 4 个之后长休息；长休息完一整轮结束
    [Fact]
    public void LongBreakEndsTheCycle()
    {
        var p = new Pomodoro(new Pomodoro.Lengths(10, 2, 5));
        p.Start(T0);
        double t = 0;
        for (int k = 1; k <= 4; k++)
        {
            t += 10;
            Assert.True(Is<Happening.BreakStarted>(p.Tick(At(t), Utc)));
            Assert.Equal(k == 4 ? Pomodoro.Phase.LongBreak : Pomodoro.Phase.ShortBreak, p.CurrentPhase);
            if (k < 4) { t += 2; Assert.True(Is<Happening.FocusStarted>(p.Tick(At(t), Utc))); }
        }
        Assert.Equal(4, p.DoneToday(At(t), Utc));
        Assert.Empty(p.Tick(At(t + 5), Utc));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Idle && !p.IsRunning && p.Round == 0);
        Assert.Equal(4, p.DoneToday(At(t + 5), Utc));     // 今天的数还在
    }

    /// 暂停时不走；继续接着剩下的时间
    [Fact]
    public void PauseResume()
    {
        var p = new Pomodoro();
        p.Start(T0);
        Assert.True(Is<Happening.FocusEnded>(p.Pause(At(600))));          // 桌宠先放下书
        Assert.True(p.IsPaused && p.Remaining(At(9999)) == 15 * 60);
        Assert.Empty(p.Tick(At(99_999), Utc));                            // 暂停着，多久都不算完
        Assert.Empty(p.Pause(At(700)));                                   // 重复按没事
        Assert.True(Is<Happening.FocusStarted>(p.Resume(At(1000))));
        Assert.Equal(15 * 60, p.Remaining(At(1000)));
        Assert.True(Is<Happening.BreakStarted>(p.Tick(At(1000 + 15 * 60), Utc)));
        // 休息暂停了再按「开始」= 不休息了，开始专注
        p.Pause(At(2000));
        Assert.True(Is<Happening.FocusStarted>(p.Start(At(2100))));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Focus && p.IsRunning && !p.IsPaused);
        // 专注暂停了按「开始」= 继续
        p.Pause(At(2200));
        Assert.True(Is<Happening.FocusStarted>(p.Start(At(2300))));
        Assert.Equal(25 * 60 - 100, p.Remaining(At(2300)));
    }

    /// 跳过：专注跳过不算完成、直接休息；休息跳过直接下一个
    [Fact]
    public void Skip()
    {
        var p = new Pomodoro();
        Assert.Empty(p.Skip(T0));                                          // 没开始：没东西可跳
        p.Start(T0);
        Assert.True(Is<Happening.BreakStarted>(p.Skip(At(60))));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.ShortBreak && p.DoneToday(At(60), Utc) == 0);
        Assert.True(Is<Happening.FocusStarted>(p.Skip(At(70))));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Focus && p.Remaining(At(70)) == 25 * 60);
        // 休息中按「开始」= 提前结束休息
        p.Skip(At(80));
        Assert.True(Is<Happening.FocusStarted>(p.Start(At(90))) && p.CurrentPhase == Pomodoro.Phase.Focus);
    }

    /// 结束：专注中结束桌宠放下书；暂停着结束不用再说一次
    [Fact]
    public void Stop()
    {
        var p = new Pomodoro();
        Assert.Empty(p.Stop());
        p.Start(T0);
        Assert.True(Is<Happening.FocusEnded>(p.Stop()));
        Assert.True(p.CurrentPhase == Pomodoro.Phase.Idle && !p.IsRunning);
        p.Start(T0);
        p.Pause(At(10));
        Assert.True(p.Stop().Count == 0 && p.CurrentPhase == Pomodoro.Phase.Idle);
    }

    /// App 重开：存下来的状态读回来接着算；中间过了太久（电脑睡着了）就停掉，不补发一串
    [Fact]
    public void SurvivesRelaunch()
    {
        var p = new Pomodoro();
        p.Start(T0);
        string data = p.ToJsonString();
        var back = Pomodoro.From(System.Text.Json.Nodes.JsonNode.Parse(data)!);
        Assert.Equal(p, back);
        Assert.Equal(20 * 60, back.Remaining(At(300)));
        Assert.True(Is<Happening.BreakStarted>(back.Tick(At(25 * 60 + 30), Utc)));     // 刚过一会儿：照常休息

        var slept = Pomodoro.From(System.Text.Json.Nodes.JsonNode.Parse(data)!);
        Assert.True(Is<Happening.FocusEnded>(slept.Tick(At(3 * 3600), Utc)));          // 睡了 3 小时：记上这个、停下
        Assert.True(slept.CurrentPhase == Pomodoro.Phase.Idle && slept.DoneToday(At(3 * 3600), Utc) == 1);
    }

    /// 休息时过了太久：不自己开始下一个专注
    [Fact]
    public void StaleBreakStops()
    {
        var p = new Pomodoro();
        p.Start(T0);
        p.Tick(At(25 * 60), Utc);
        Assert.Empty(p.Tick(At(25 * 60 + 5 * 60 + Pomodoro.StaleAfter + 1), Utc));
        Assert.Equal(Pomodoro.Phase.Idle, p.CurrentPhase);
    }

    /// 今天完成几个：跨过半夜清零
    [Fact]
    public void CountsPerDay()
    {
        var midnight = DateTimeOffset.FromUnixTimeSeconds(1_800_057_600);   // UTC 零点
        var p = new Pomodoro(new Pomodoro.Lengths(60, 10, 10));
        p.Start(midnight.AddSeconds(-120));
        p.Tick(midnight.AddSeconds(-60), Utc);
        Assert.Equal(1, p.DoneToday(midnight.AddSeconds(-30), Utc));
        Assert.Equal(0, p.DoneToday(midnight.AddSeconds(30), Utc));
        p.Tick(midnight.AddSeconds(-50), Utc);    // 休息完开始下一个
        p.Tick(midnight.AddSeconds(10), Utc);     // 过了零点完成
        Assert.Equal(1, p.DoneToday(midnight.AddSeconds(20), Utc));
    }

    [Fact]
    public void ClockText()
    {
        Assert.Equal("25:00", Pomodoro.Clock(25 * 60));
        Assert.Equal("1:06", Pomodoro.Clock(65.2));
        Assert.Equal("0:00", Pomodoro.Clock(0));
    }

    /// 和 App 一样经过设置文件存一次再读回来：一点不差
    [Fact]
    public void SavedInSettingsExactly()
    {
        using var t = new TempStore();
        var s = new AppSettings();
        var now = DateTimeOffset.UtcNow;
        s.Pomodoro.Start(now.AddTicks(1_234_567));
        s.Pomodoro.Tick(now.AddSeconds(25 * 60 + 0.5));
        t.Store.SaveSettings(s);
        Assert.Equal(s.Pomodoro, t.Store.LoadSettings().Pomodoro);
    }
}
