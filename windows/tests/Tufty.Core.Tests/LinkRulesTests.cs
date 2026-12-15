using Tufty.Core;

namespace Tufty.Core.Tests;

/// Mac Tests/PetSensorsTests/LinkRulesTests.swift、SensorRulesTests.swift（规则部分）照搬，加上 Windows 自己的几条
public class LinkRulesTests
{
    public LinkRulesTests() => Text.Use("zh-Hans");

    // MARK: 用户离开 / 回来

    [Fact]
    public void UserAwayAfterThreeMinutesThenBackOnActivity()
    {
        var t = new IdleTracker();
        Assert.Null(t.Update(10));
        Assert.Null(t.Update(179));
        Assert.Equal(new PetEvent.UserAway(), t.Update(181));
        Assert.Null(t.Update(600));
        Assert.Equal(new PetEvent.UserBack(), t.Update(0.2));
        Assert.Null(t.Update(0.1));
    }

    [Fact]
    public void BriefPauseIsNotAway()
    {
        var t = new IdleTracker();
        for (double i = 0; i <= 170; i += 0.5) Assert.Null(t.Update(i));
        Assert.Null(t.Update(0));
    }

    // MARK: 深夜

    [Fact]
    public void LateNightOnlyWhenUsingComputerAfterMidnight()
    {
        var r = new LateNightRule(0);
        Assert.False(r.Check(10, 2, 1));
        Assert.False(r.Check(40, 23, 1));
        Assert.False(r.Check(40, 2, 120));
        Assert.True(r.Check(40, 2, 1));
    }

    [Fact]
    public void LateNightRepeatsAtMostEvery15Minutes()
    {
        var r = new LateNightRule(0);
        Assert.True(r.Check(100, 1, 0));
        Assert.False(r.Check(100 + 899, 1, 0));
        Assert.True(r.Check(100 + 900, 1, 0));
        Assert.False(r.Check(5000, 7, 0));
    }

    [Fact]
    public void LateNightCooldownFollowsReminderFrequency()
    {
        Assert.Equal(900, new LateNightRule(0).Cooldown);
        foreach (var f in Enum.GetValues<ReminderFrequency>())
        {
            var r = new LateNightRule(0, f.LateNightCooldown());
            Assert.True(r.Check(100, 1, 0));
            Assert.False(r.Check(100 + f.LateNightCooldown() - 1, 1, 0));
            Assert.True(r.Check(100 + f.LateNightCooldown(), 1, 0));
        }
    }

    [Fact]
    public void LateNightCooldownChangeAppliesImmediately()
    {
        var r = new LateNightRule(0, ReminderFrequency.Fewer.LateNightCooldown());
        Assert.True(r.Check(100, 1, 0));
        Assert.False(r.Check(100 + 480, 1, 0));
        r.Cooldown = ReminderFrequency.More.LateNightCooldown();
        Assert.True(r.Check(100 + 481, 1, 0));
        r.Cooldown = ReminderFrequency.Fewer.LateNightCooldown();
        Assert.False(r.Check(100 + 481 + 900, 1, 0));
        Assert.True(r.Check(100 + 481 + 2700, 1, 0));
    }

    // MARK: 电脑热

    static List<Happening> Feed(HeatRule r, double load, double t0, double seconds, Thermal thermal = Thermal.Nominal)
    {
        var o = new List<Happening>();
        for (double t = t0; t <= t0 + seconds; t += 2) o.AddRange(r.Update(load, thermal, t));
        return o;
    }

    [Fact]
    public void ShortSpikeIsNotHot()
    {
        var r = new HeatRule();
        Assert.Empty(Feed(r, 0.95, 0, 20));
        Assert.Empty(Feed(r, 0.2, 22, 10));
        Assert.Empty(Feed(r, 0.95, 34, 20));
        Assert.False(r.Hot);
    }

    [Fact]
    public void SustainedLoadIsHotThenCools()
    {
        var r = new HeatRule();
        Assert.Equal([new Happening.Busy()], Feed(r, 0.85, 0, 60));
        Assert.True(r.Hot);
        Assert.Empty(Feed(r, 0.55, 62, 60));
        Assert.Equal([new Happening.Cooled()], Feed(r, 0.1, 124, 30));
        Assert.False(r.Hot);
    }

    [Fact]
    public void ThermalPressureOverheats()
    {
        var r = new HeatRule();
        Assert.Equal([new Happening.Overheated()], r.Update(0.3, Thermal.Serious, 0));
        Assert.Empty(r.Update(0.3, Thermal.Critical, 2));
        Assert.Equal([new Happening.Cooled()], r.Update(0.5, Thermal.Fair, 4));
        Assert.False(r.Hot || r.Overheated);
    }

    // MARK: 电量

    [Fact]
    public void BatteryWarnsAt20And10ThenPlugIn()
    {
        var r = new BatteryRule();
        Assert.Empty(r.Update(35, false));
        Assert.Equal([new Happening.BatteryLow(20)], r.Update(20, false));
        Assert.Empty(r.Update(18, false));
        Assert.Equal([new Happening.BatteryLow(10)], r.Update(10, false));
        Assert.Empty(r.Update(9, false));
        Assert.Equal([new Happening.PluggedIn()], r.Update(9, true));
        Assert.Empty(r.Update(12, true));
        Assert.Equal([new Happening.BatteryLow(12)], r.Update(12, false));
    }

    [Fact]
    public void BatteryEdgeCases()
    {
        var r = new BatteryRule();
        Assert.Equal([new Happening.BatteryLow(8)], r.Update(8, false));
        Assert.Empty(r.Update(7, false));
        var quiet = new BatteryRule();
        Assert.Empty(quiet.Update(50, false));
        Assert.Empty(quiet.Update(50, true));
        var plugged = new BatteryRule();
        Assert.Empty(plugged.Update(5, true));
    }

    // MARK: 开会、游戏

    [Fact]
    public void MeetingNeedsAppAndMic()
    {
        var r = new MeetingRule();
        for (int i = 0; i < 5; i++) Assert.Null(r.Update("Zoom", false));
        for (int i = 0; i < 5; i++) Assert.Null(r.Update(null, true));
        Assert.Null(r.Update("Zoom", true));
        Assert.Equal(new Happening.MeetingStarted("Zoom"), r.Update("Zoom", true));
        Assert.Null(r.Update("Zoom", true));
        for (int i = 0; i < MeetingRule.EndAfter - 1; i++) Assert.Null(r.Update("Zoom", false));
        Assert.Null(r.Update("Zoom", true));
        for (int i = 0; i < MeetingRule.EndAfter - 1; i++) Assert.Null(r.Update("Zoom", false));
        Assert.Equal(new Happening.MeetingEnded(), r.Update(null, false));
        Assert.Null(r.InMeeting);
    }

    [Fact]
    public void MeetingAppsAndGames()
    {
        Assert.Contains("us.zoom.xos", MeetingRule.MeetingApps);
        Assert.Contains("com.tencent.meeting", MeetingRule.MeetingApps);
        Assert.True(GameRule.IsGame("public.app-category.games"));
        Assert.True(GameRule.IsGame("public.app-category.puzzle-games"));
        Assert.False(GameRule.IsGame("public.app-category.productivity"));
        Assert.False(GameRule.IsGame(null));
    }

    /// Windows：会议程序按文件名认（大小写不管）；游戏 = Game Bar 认得的，或者装在游戏平台的文件夹里
    [Fact]
    public void WindowsMeetingAppsAndGames()
    {
        Assert.Equal("Zoom", MeetingRule.WindowsMeetingApps["ZOOM.EXE"]);
        Assert.Equal("腾讯会议", MeetingRule.WindowsMeetingApps["WeMeetApp.exe"]);
        Assert.False(MeetingRule.WindowsMeetingApps.ContainsKey("chrome.exe"));
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"D:\Games\Minecraft\Minecraft.exe" };
        Assert.True(GameRule.IsGameExe(@"d:\games\minecraft\minecraft.exe", known));
        Assert.True(GameRule.IsGameExe(@"C:\Program Files (x86)\Steam\steamapps\common\Stardew Valley\Stardew Valley.exe", known));
        Assert.False(GameRule.IsGameExe(@"C:\Program Files (x86)\Steam\steam.exe", known));      // 启动器本身不算
        Assert.False(GameRule.IsGameExe(@"C:\Windows\explorer.exe", known));
        Assert.False(GameRule.IsGameExe(null, known));
    }

    // MARK: 复制

    [Fact]
    public void CopyCountsChangesOnly()
    {
        var r = new CopyRule();
        Assert.Null(r.Update(36, 0));
        Assert.Null(r.Update(36, 1));
        Assert.Equal(new Happening.Copied(false), r.Update(37, 2));
        Happening? last = null;
        for (int k = 0; k < 7; k++) last = r.Update(38 + k, 3 + k);
        Assert.Equal(new Happening.Copied(true), last);
        Assert.Equal(new Happening.Copied(false), r.Update(100, 200));
    }

    // MARK: 截图

    [Fact]
    public void ScreenshotOnlyFreshOnce()
    {
        var r = new ScreenshotRule();
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(new Happening.Screenshot(), r.Added(@"C:\a.png", now.AddSeconds(-1), now));
        Assert.Null(r.Added(@"C:\A.PNG", now.AddSeconds(-1), now));          // 同一张（Windows 不分大小写）
        Assert.Null(r.Added(@"C:\old.png", now.AddSeconds(-3600), now));
        Assert.Null(r.Added(@"C:\x.png", null, now));
    }

    // MARK: 下载完成

    static DownloadItem I(string name, long size = 1000, bool q = true, bool dir = false) => new(name, size, dir, q);

    [Fact]
    public void ChromeDownloadCountsAfterRenameAndSettle()
    {
        var r = new DownloadRule();
        Assert.Empty(r.Update([I("旧的.pdf")], 0));
        Assert.Empty(r.Update([I("旧的.pdf"), I("照片.zip.crdownload", 10)], 1));
        Assert.Empty(r.Update([I("旧的.pdf"), I("照片.zip.crdownload", 5000)], 2));
        Assert.Empty(r.Update([I("旧的.pdf"), I("照片.zip", 9000)], 3));
        Assert.Empty(r.Update([I("旧的.pdf"), I("照片.zip", 9000)], 4));
        Assert.Equal(["照片.zip"], r.Update([I("旧的.pdf"), I("照片.zip", 9000)], 5));
        Assert.Empty(r.Update([I("旧的.pdf"), I("照片.zip", 9000)], 9));
    }

    [Fact]
    public void FirefoxPlaceholderWaitsForPart()
    {
        var r = new DownloadRule();
        r.Update([], 0);
        for (int t = 1; t <= 6; t++) Assert.Empty(r.Update([I("a.dmg", 0), I("a.dmg.part", t * 100)], t));
        Assert.Empty(r.Update([I("a.dmg", 600)], 7));
        Assert.Equal(["a.dmg"], r.Update([I("a.dmg", 600)], 9));
    }

    [Fact]
    public void GrowingFileWaitsUntilStable()
    {
        var r = new DownloadRule();
        r.Update([], 0);
        Assert.Empty(r.Update([I("big.mov", 100)], 1));
        Assert.Empty(r.Update([I("big.mov", 200)], 2));
        Assert.Empty(r.Update([I("big.mov", 300)], 3.5));
        Assert.True(r.HasPending);
        Assert.Equal(["big.mov"], r.Update([I("big.mov", 300)], 5.5));
        Assert.False(r.HasPending);
    }

    [Fact]
    public void IgnoresNonDownloadsAndBatches()
    {
        var r = new DownloadRule();
        r.Update([], 0);
        DownloadItem[] mixed = [I("拖进来的.txt", q: false), I(".DS_Store"), I("x.download", dir: true), I("b.png"), I("a.png")];
        r.Update(mixed, 1);
        var done = r.Update(mixed, 3.2);
        Assert.Equal(["a.png", "b.png"], done);
        Assert.Equal(new Happening.Downloaded("a.png 等 2 个", Path.Combine(@"C:\dl", "a.png"), 2), DownloadRule.Happening(done, @"C:\dl"));
        Assert.Equal(new Happening.Downloaded("c.pdf", Path.Combine(@"C:\dl", "c.pdf")), DownloadRule.Happening(["c.pdf"], @"C:\dl"));
    }

    [Fact]
    public void RedownloadSameNameCountsAgain()
    {
        var r = new DownloadRule();
        r.Update([I("f.pdf")], 0);
        r.Update([], 1);
        r.Update([I("f.pdf", 50)], 2);
        Assert.Equal(["f.pdf"], r.Update([I("f.pdf", 50)], 4));
        r.Update([I("f.pdf", 50), I("g.pdf", 5)], 5);
        Assert.Empty(r.Update([I("f.pdf", 50)], 8));
        Assert.False(r.HasPending);
    }

    /// Windows：Office 打开文件时的 ~$ 临时文件不算
    [Fact]
    public void OfficeLockFileIgnored()
    {
        var r = new DownloadRule();
        r.Update([], 0);
        r.Update([I("~$报告.docx", 162)], 1);
        Assert.Empty(r.Update([I("~$报告.docx", 162)], 4));
    }

    // MARK: 会议前提醒

    static readonly DateTimeOffset Base = new(2026, 3, 2, 9, 0, 0, TimeSpan.FromHours(8));

    static CalendarEvent Ev(string id, double inMinutes, string title = "周会", bool allDay = false, double longMinutes = 30,
        bool declined = false, bool canceled = false, string cal = "work") =>
        new(id, title, Base.AddMinutes(inMinutes), Base.AddMinutes(inMinutes + longMinutes), allDay, cal, declined, canceled);

    [Fact]
    public void RemindsOnceInsideLead()
    {
        var r = new MeetingReminderRule();
        var e = Ev("a", 10);
        Assert.Empty(r.Due([e], Base, 300));
        Assert.Empty(r.Due([e], Base.AddSeconds(5 * 60 - 1), 300));
        Assert.Equal([e], r.Due([e], Base.AddSeconds(5 * 60), 300));
        Assert.Empty(r.Due([e], Base.AddSeconds(6 * 60), 300));
        var moved = Ev("a", 20);
        Assert.Equal([moved], r.Due([moved], Base.AddSeconds(16 * 60), 300));
    }

    [Fact]
    public void SkipsWhatShouldNotRemind()
    {
        var r = new MeetingReminderRule();
        CalendarEvent[] events = [Ev("allday", 3, allDay: true), Ev("long", 3, longMinutes: 24 * 60), Ev("no", 3, declined: true),
            Ev("gone", 3, canceled: true), Ev("home", 3, cal: "life"), Ev("started", -1), Ev("ok", 3)];
        Assert.Equal(["ok"], r.Due(events, Base, 300, ["life"]).Select(e => e.Id));
    }

    [Fact]
    public void LeadAndSignText()
    {
        var r = new MeetingReminderRule();
        var a = Ev("a", 9, "产品评审"); var b = Ev("b", 9, "1:1");
        Assert.Empty(r.Due([a, b], Base, 300));
        var due = r.Due([a, b], Base, 600);
        Assert.Equal(2, due.Count);
        var shanghai = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");
        Assert.Equal(new Happening.MeetingSoon("产品评审 等 2 个", "9:09"), MeetingReminderRule.Happening(due, shanghai));
        var tokyo = TimeZoneInfo.CreateCustomTimeZone("j", TimeSpan.FromHours(9), "j", "j");
        Assert.Equal("10:09", ((Happening.MeetingSoon)MeetingReminderRule.Happening([a], tokyo)!).Time);
        var longTitle = (Happening.MeetingSoon)MeetingReminderRule.Happening([Ev("l", 1, string.Concat(Enumerable.Repeat("很长的标题", 10)))])!;
        Assert.Equal(24, longTitle.Title.Length);
        Assert.Equal("（没有标题的日程）", ((Happening.MeetingSoon)MeetingReminderRule.Happening([Ev("x", 1, "  ")])!).Title);
        Assert.Null(MeetingReminderRule.Happening([]));
    }

    // MARK: 打字节奏

    static List<(double T, Happening H)> TypeAlong(TypingRule r, double t0, int[] keys, ref uint count)
    {
        var o = new List<(double, Happening)>();
        for (int i = 0; i < keys.Length; i++)
        {
            count += (uint)keys[i];
            double t = t0 + i;
            foreach (var h in r.Update(count, t)) o.Add((t, h));
        }
        return o;
    }

    static int[] Rep(int v, int n) => Enumerable.Repeat(v, n).ToArray();

    [Fact]
    public void TypingStartsAndStops()
    {
        var r = new TypingRule();
        uint c = 1000;
        r.Update(c, 0);
        Assert.Empty(TypeAlong(r, 1, [30, .. Rep(0, 11)], ref c));
        Assert.False(r.Typing);
        var a = TypeAlong(r, 20, [3, 4, 3, 5, 3], ref c);
        Assert.Equal([new Happening.TypingStarted()], a.Select(x => x.H));
        Assert.Equal(23, a[0].T);
        Assert.Empty(TypeAlong(r, 25, [.. Rep(0, 15), 3, 3], ref c));
        Assert.True(r.Typing);
        var b = TypeAlong(r, 42, Rep(0, 21), ref c);
        Assert.Equal([new Happening.TypingStopped()], b.Select(x => x.H));
        Assert.Equal(61, b[0].T);
        Assert.False(r.Typing);
    }

    [Fact]
    public void TypingCounterResetIgnored()
    {
        var r = new TypingRule();
        uint c = 5_000_000;
        r.Update(c, 0);
        c = 0;
        Assert.Empty(TypeAlong(r, 1, [0, 0, 0], ref c));
        Assert.False(r.Typing);
    }

    [Fact]
    public void TypingLongReminds()
    {
        var r = new TypingRule(new TypingRule.Tuning { LongAfter = 60, RestGap = 30, StopAfter = 5 });
        uint c = 0;
        r.Update(c, 0);
        var all = new List<(double T, Happening H)>();
        all.AddRange(TypeAlong(r, 1, Rep(3, 40), ref c));
        all.AddRange(TypeAlong(r, 41, Rep(0, 10), ref c));
        all.AddRange(TypeAlong(r, 51, Rep(3, 40), ref c));
        var longs = all.Where(x => x.H is Happening.TypedLong).ToList();
        Assert.Single(longs);
        Assert.Equal(72, longs[0].T);
        Assert.Equal(2, all.Count(x => x.H is Happening.TypingStarted));
        Assert.Equal(1, all.Count(x => x.H is Happening.TypingStopped));
        var more = TypeAlong(r, 91, Rep(0, 40), ref c);
        more.AddRange(TypeAlong(r, 131, Rep(3, 40), ref c));
        Assert.DoesNotContain(more, x => x.H is Happening.TypedLong);
        more = TypeAlong(r, 171, Rep(3, 50), ref c);
        Assert.Equal([191.0], more.Where(x => x.H is Happening.TypedLong).Select(x => x.T));
        more = TypeAlong(r, 221, Rep(3, 60), ref c);
        Assert.Equal([251.0], more.Where(x => x.H is Happening.TypedLong).Select(x => x.T));
    }
}
