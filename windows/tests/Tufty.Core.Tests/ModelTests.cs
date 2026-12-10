using System.Text.Json.Nodes;
using Tufty.Core.Json;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 PreferencesTests、OutfitTests、StatsTests、PersonaTests、VoiceTests、PomodoroTests 里和存档有关的部分翻的
public class ModelTests
{
    static JsonNode J(string s) => JsonNode.Parse(s)!;

    // MARK: 设置

    [Fact]
    public void NewSettingsHaveSensibleDefaults()
    {
        var s = new AppSettings();
        Assert.Equal(1, s.PetScale);
        Assert.Equal(ReminderFrequency.Normal, s.Reminders);
        Assert.Equal(HotKeySpec.HidePetsDefault, s.HideHotKey);
        Assert.Equal("⌃⌥P", s.HideHotKey.Display);
        Assert.True(s.HideHotKeyOn);
    }

    [Fact]
    public void NewSettingsRoundTrip()
    {
        using var t = new TempStore();
        var key = new HotKeySpec(2, "D", Control: true, Shift: true);
        var s = new AppSettings { ThemeID = "mint", PetScale = 1.25, Reminders = ReminderFrequency.Fewer, HideHotKey = key, HideHotKeyOn = false };
        t.Store.SaveSettings(s);
        var back = t.Store.LoadSettings();
        Assert.Equal(s, back);
        Assert.Equal(["⌃", "⇧", "D"], back.HideHotKey.Caps);
    }

    [Fact]
    public void OldSettingsFileGetsNewDefaults()
    {
        using var t = new TempStore();
        t.Write("settings.json", """{"autoHide": false, "activePetIDs": [], "disabledSensors": ["idle"], "petsHidden": false, "themeID": "sakura"}""");
        var s = t.Store.LoadSettings();
        Assert.True(!s.AutoHide && s.DisabledSensors.SequenceEqual(["idle"]) && s.ThemeID == "sakura");
        Assert.True(s.PetScale == 1 && s.Reminders == ReminderFrequency.Normal && s.HideHotKey == HotKeySpec.HidePetsDefault && s.HideHotKeyOn);
    }

    [Fact]
    public void BrokenNewSettingsFallBackOneByOne()
    {
        // 每一项坏了只影响它自己，别的设置照常读出来
        using var t = new TempStore();
        t.Write("settings.json", """
            {"autoHide": false, "themeID": "mint",
             "petScale": 9, "reminders": "constantly",
             "hideHotKey": {"keyCode": 35, "key": "P", "control": false, "option": false, "shift": false, "command": false},
             "hideHotKeyOn": "yes"}
            """);
        var s = t.Store.LoadSettings();
        Assert.True(!s.AutoHide && s.ThemeID == "mint");
        Assert.Equal(1.5, s.PetScale);                              // 夹到最大
        Assert.Equal(ReminderFrequency.Normal, s.Reminders);        // 认不出的频率
        Assert.Equal(HotKeySpec.HidePetsDefault, s.HideHotKey);     // 没修饰键的快捷键不合规
        Assert.True(s.HideHotKeyOn);                                // 类型不对

        t.Write("settings.json", """{"petScale": "big", "hideHotKey": {"key": "P"}}""");
        Assert.Equal(1, t.Store.LoadSettings().PetScale);
        Assert.Equal(HotKeySpec.HidePetsDefault, t.Store.LoadSettings().HideHotKey);
    }

    [Fact]
    public void PetSizeClampsAndSnaps()
    {
        Assert.Equal(0.7, PetSize.Clamp(0.1));
        Assert.Equal(1.5, PetSize.Clamp(3));
        Assert.Equal(1.0, PetSize.Clamp(1.0));
        Assert.Equal(1.1, PetSize.Clamp(1.12));
        Assert.Equal(1.15, PetSize.Clamp(1.13));
        Assert.Equal(1, PetSize.Clamp(double.NaN));
        Assert.Equal(1, PetSize.Clamp(double.PositiveInfinity));
        Assert.Equal(0.7, new AppSettings { PetScale = 0.2 }.PetScale);
    }

    [Fact]
    public void PetSizeLabel()
    {
        Assert.Equal("标准 · 100%", PetSize.Label(1));
        Assert.Equal("小一点 · 70%", PetSize.Label(0.7));
        Assert.Equal("大一点 · 150%", PetSize.Label(1.5));
        Assert.Equal("标准 · 105%", PetSize.Label(1.05));
    }

    [Fact]
    public void ReminderFrequencyIsOrdered()
    {
        var all = Enum.GetValues<ReminderFrequency>();
        Assert.Equal([ReminderFrequency.Fewer, ReminderFrequency.Normal, ReminderFrequency.More], all);
        foreach (var (a, b) in all.Zip(all.Skip(1)))
        {
            Assert.True(a.LateNightCooldown() > b.LateNightCooldown());
            Assert.True(a.HungerInterval() > b.HungerInterval());
        }
        Assert.Equal(900, ReminderFrequency.Normal.LateNightCooldown());
        Assert.Equal(90, ReminderFrequency.Normal.HungerInterval());
        Assert.Equal(3, all.Select(f => f.Title()).Distinct().Count());
    }

    [Fact]
    public void ReminderFrequencyDecodesUnknownAsNormal() =>
        Assert.Equal([ReminderFrequency.More, ReminderFrequency.Fewer, ReminderFrequency.Normal],
            SwiftJson.List(J("""["more","fewer","sometimes"]"""), x => Raw.Or(x, ReminderFrequency.Normal)));

    [Fact]
    public void HotKeyNeedsARealModifier()
    {
        Assert.Null(HotKeySpec.HidePetsDefault.Problem);
        Assert.NotNull(new HotKeySpec(35, "P").Problem);
        Assert.Contains("⇧", new HotKeySpec(35, "P", Shift: true).Problem);
        Assert.Null(new HotKeySpec(96, "F5", Control: true).Problem);
        Assert.Null(new HotKeySpec(35, "P", Option: true).Problem);
    }

    [Fact]
    public void HotKeyRejectsEverydayCommandShortcuts()
    {
        Assert.Contains("⌘C", new HotKeySpec(8, "C", Command: true).Problem);
        Assert.NotNull(new HotKeySpec(9, "V", Command: true).Problem);
        Assert.NotNull(new HotKeySpec(12, "Q", Command: true).Problem);
        Assert.NotNull(new HotKeySpec(49, "空格", Command: true).Problem);
        Assert.Null(new HotKeySpec(8, "C", Control: true, Command: true).Problem);
        Assert.Contains("⌘⇧Z", new HotKeySpec(6, "Z", Shift: true, Command: true).Problem);
        Assert.Contains("截屏", new HotKeySpec(21, "4", Shift: true, Command: true).Problem);
        Assert.Null(new HotKeySpec(21, "4", Command: true).Problem);
        Assert.Null(new HotKeySpec(40, "K", Command: true).Problem);
    }

    [Fact]
    public void HotKeyCapsOrderMatchesSystemMenus()
    {
        var k = new HotKeySpec(35, "P", true, true, true, true);
        Assert.Equal(["⌃", "⌥", "⇧", "⌘", "P"], k.Caps);
        Assert.Equal("⌃⌥⇧⌘P", k.Display);
    }

    [Fact]
    public void OnboardingOnlyForBrandNewUsers()
    {
        Assert.True(AppSettings.NeedsOnboarding(new AppSettings(), 0));
        Assert.False(AppSettings.NeedsOnboarding(new AppSettings(), 2));
        Assert.False(AppSettings.NeedsOnboarding(new AppSettings { Onboarded = true }, 0));
        using var t = new TempStore();
        t.Write("settings.json", """{"autoHide": true}""");
        Assert.False(t.Store.LoadSettings().Onboarded);
        var s = t.Store.LoadSettings();
        s.Onboarded = true;
        t.Store.SaveSettings(s);
        Assert.True(t.Store.LoadSettings().Onboarded);
    }

    [Fact]
    public void TagalongSettingsDefaultsAndRoundTrip()
    {
        var s = new AppSettings();
        Assert.True(!s.TagalongOn && s.TagalongID == null && s.TagalongSize == TagalongSize.Medium);
        using var t = new TempStore();
        t.Write("settings.json", """{"autoHide": true, "activePetIDs": []}""");
        var old = t.Store.LoadSettings();
        Assert.True(!old.TagalongOn && old.TagalongID == null && old.TagalongSize == TagalongSize.Medium);
        var n = new AppSettings { TagalongOn = true, TagalongID = Guid.NewGuid(), TagalongSize = TagalongSize.Large };
        t.Store.SaveSettings(n);
        Assert.Equal(n, t.Store.LoadSettings());
        n.TagalongID = null;
        t.Store.SaveSettings(n);
        var back = t.Store.LoadSettings();
        Assert.True(back.TagalongOn && back.TagalongID == null);
        Assert.DoesNotContain("tagalongID", File.ReadAllText(t.PathOf("settings.json")));   // 没有就不写这个键
        t.Write("settings.json", """{"tagalongOn": true, "tagalongSize": "huge"}""");
        Assert.True(t.Store.LoadSettings().TagalongSize == TagalongSize.Medium && t.Store.LoadSettings().TagalongOn);
    }

    [Fact]
    public void TagalongSizes()
    {
        Assert.Equal(["小", "中", "大"], Enum.GetValues<TagalongSize>().Select(s => s.Title()));
        Assert.Equal(0.35, TagalongSize.Medium.Factor());
        Assert.Equal(0.5, TagalongSize.Large.Factor());
    }

    // MARK: 装扮

    [Fact]
    public void OutfitRoundTrip()
    {
        var o = new Outfit(HatKind.Crown, null, NeckKind.Bell);
        string json = o.ToJsonString();
        Assert.Equal(o, Outfit.From(J(json)));
        Assert.DoesNotContain("glasses", json);    // 没戴的项不写进文件
    }

    [Fact]
    public void OutfitToleratesUnknownKinds() =>
        Assert.Equal(new Outfit(glasses: GlassesKind.Round), Outfit.From(J("""{"hat":"wizard","glasses":"round","neck":42}""")));

    [Fact]
    public void OldProfileHasNoOutfit()
    {
        var p = new PetProfile { Name = "旧的" };
        var json = (JsonObject)p.ToJson();
        json.Remove("outfit");
        Assert.True(PetProfile.From(json).Wearing.IsEmpty);
        var dressed = p.Copy();
        dressed.Outfit = new Outfit(HatKind.Party);
        Assert.Equal(HatKind.Party, PetProfile.From(dressed.ToJson()).Wearing.Hat);
    }

    [Fact]
    public void OutfitSummary()
    {
        Assert.Equal("没戴东西", new Outfit().Summary);
        Assert.Equal("毛线帽、围巾", new Outfit(HatKind.Beanie, neck: NeckKind.Scarf).Summary);
        var names = Enum.GetValues<HatKind>().Select(k => k.Name())
            .Concat(Enum.GetValues<GlassesKind>().Select(k => k.Name()))
            .Concat(Enum.GetValues<NeckKind>().Select(k => k.Name())).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    // MARK: 属性

    static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    static DateTimeOffset Hours(double h) => T0.AddHours(h);

    [Fact]
    public void EightHoursOfflineDoesNotStarve()
    {
        var s = new PetStats { Hunger = 80, UpdatedAt = T0 }.CaughtUp(Hours(8));
        Assert.Equal(PetStats.OfflineHungerFloor, s.Hunger);
        Assert.Equal(Hours(8), s.UpdatedAt);
    }

    [Fact]
    public void OneHourOfflineIsSlowerThanOnline() => Assert.Equal(55, new PetStats { Hunger = 80, UpdatedAt = T0 }.CaughtUp(Hours(1)).Hunger);

    [Fact]
    public void OfflineNeverRaisesHunger() => Assert.Equal(10, new PetStats { Hunger = 10, UpdatedAt = T0 }.CaughtUp(Hours(8)).Hunger);

    [Fact]
    public void ClockGoingBackwardsChangesNothing() => Assert.Equal(70, new PetStats { Hunger = 70, UpdatedAt = T0 }.CaughtUp(Hours(-5)).Hunger);

    [Fact]
    public void CatchUpKeepsOtherStats()
    {
        var s = new PetStats { Hunger = 90, Affection = 33, TimesPetted = 4, FoodsEaten = 2, FilesEaten = 7, UpdatedAt = T0 }.CaughtUp(Hours(2));
        Assert.True(s.Affection == 33 && s.TimesPetted == 4 && s.FoodsEaten == 2 && s.FilesEaten == 7);
    }

    [Fact]
    public void OldOrPartialStatsFileStillLoads()
    {
        var s = PetStats.From(J("""{"hunger": 33}"""));
        Assert.True(s.Hunger == 33 && s.Affection == 0 && s.TimesPetted == 0);
    }

    // MARK: 人设、会说话、番茄钟、聊天、台词本

    [Fact]
    public void PersonaSavedInProfile()
    {
        var p = new PetProfile
        {
            Name = "阿呆",
            Persona = new PetPersona { Nickname = "老板", Catchphrases = ["绝了"], Style = "爱抬杠", Relationship = "室友", Examples = ["你又熬夜?"] },
        };
        var back = PetProfile.From(p.ToJson());
        Assert.Equal(p.Persona, back.Voice);
        var old = p.Copy();
        old.Persona = null;
        var oldBack = PetProfile.From(old.ToJson());
        Assert.True(oldBack.Voice.Equals(new PetPersona()) && oldBack.Voice.IsEmpty);
    }

    [Fact]
    public void PersonaCleaned()
    {
        var p = new PetPersona { Nickname = "  老板老板老板老板老板 ", Catchphrases = ["绝了", " 绝了 ", "", "好家伙"], Style = " 爱抬杠\n", Examples = ["a\nb"] };
        var c = p.Cleaned();
        Assert.Equal("老板老板老板老板", c.Nickname);           // 最多 8 个字
        Assert.Equal(["绝了", "好家伙"], c.Catchphrases);      // 去空、去重
        Assert.Equal("爱抬杠", c.Style);
        Assert.Equal(["a b"], c.Examples);                     // 换行变空格
        Assert.True(new PetPersona { Nickname = "  " }.IsEmpty);
    }

    [Fact]
    public void VoiceSettingsCoding()
    {
        var d = new VoiceSettings();
        Assert.True(!d.On && d.Engine == VoiceEngineKind.Apple && d.Model == ClaudeModel.Opus && d.DailyCap == 1 && !d.ShareDetails);
        var s = new VoiceSettings { On = true, Engine = VoiceEngineKind.Claude, Model = ClaudeModel.Haiku, DailyCap = null, ShareDetails = true };
        Assert.Equal(s, VoiceSettings.From(s.ToJson()));
        Assert.Contains("\"dailyCap\": -1", s.ToJsonString());   // 不设上限存成 -1
        Assert.Equal(new VoiceSettings(), VoiceSettings.From(J("{}")));
        Assert.Equal(new VoiceSettings(), VoiceSettings.From(J("""{"engine":"gpt","model":"x"}""")));
        var app = new AppSettings();
        app.Voice.On = true;
        Assert.True(AppSettings.From(app.ToJson()).Voice.On);
    }

    [Fact]
    public void PomodoroSurvivesRelaunch()
    {
        var p = new Pomodoro { CurrentPhase = Pomodoro.Phase.Focus, Round = 1 };
        p.EndsAt = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_123);
        var back = Pomodoro.From(J(p.ToJsonString()));
        Assert.Equal(p, back);
        Assert.Equal(p.EndsAtSeconds, back.EndsAtSeconds);      // 结束时间原样存（不取整到秒）
        var old = Pomodoro.From(J("{}"));                        // 旧版本存的设置里没有番茄钟：给一个空的
        Assert.True(old.CurrentPhase == Pomodoro.Phase.Idle && old.Length == Pomodoro.Lengths.Standard);
        // 认不出的阶段：番茄钟读不出来，设置里换成空的番茄钟，别的设置照常
        var s = AppSettings.From(J("""{"themeID": "mint", "pomodoro": {"phase": "nap"}}"""));
        Assert.True(s.ThemeID == "mint" && s.Pomodoro.CurrentPhase == Pomodoro.Phase.Idle);
    }

    [Fact]
    public void ChatLogKeepsTheLatestAndCleans()
    {
        var log = new ChatLog();
        for (int i = 0; i < ChatLog.Keep + 5; i++) log.Add(ChatWho.You, $"第 {i} 句", T0.AddSeconds(i));
        log.Add(ChatWho.Pet, "   ", T0);                       // 空的不记
        Assert.Equal(ChatLog.Keep, log.Count);
        Assert.Equal("第 5 句", log.Lines[0].Text);
        Assert.Equal(log, ChatLog.From(log.ToJson()));
        Assert.Equal("在吗", ChatLog.Clean("  在吗 \n"));
        Assert.Null(ChatLog.Clean("  "));
        Assert.Equal(ChatLog.MaxMessage, SwiftText.Count(ChatLog.Clean(new string('长', 300))!));
        Assert.Equal(3, SwiftText.Count("😄👍🏻好"));            // 表情符号按一个字算
    }

    [Fact]
    public void DayTallyAndLedgerRoundTrip()
    {
        var s = new AppSettings();
        s.Today.Day = "2026-12-10"; s.Today.Counts["fed"] = 3;
        s.VoiceSpend.Day = "2026-12-10"; s.VoiceSpend.DayUSD = 0.5; s.VoiceSpend.DayRequests = 2;
        var back = AppSettings.From(J(s.ToJsonString()));
        Assert.Equal(s.Today, back.Today);
        Assert.Equal(s.VoiceSpend, back.VoiceSpend);
    }

    // MARK: 写法

    [Fact]
    public void JsonLooksLikeTheMacOnes()
    {
        var p = new PetProfile { Id = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301"), Name = "阿呆", CreatedAt = DateTimeOffset.Parse("2026-11-20T18:15:00+09:00") };
        string s = p.ToJsonString();
        Assert.Contains("\"3F2504E0-4F89-11D3-9A0C-0305E82C3301\"", s);   // UUID 大写
        Assert.Contains("\"2026-11-20T09:15:00Z\"", s);                   // UTC、到秒、Z 结尾
        Assert.Contains("\"阿呆\"", s);                                    // 中文原样写
        Assert.DoesNotContain("algo", s);                                   // 没有的可选项不写
        var keys = ((JsonObject)JsonNode.Parse(s)!).Select(k => k.Key).ToList();
        Assert.Equal(keys.Order(StringComparer.Ordinal), keys);             // 键按字母排
        // 带小数秒的日期也读得懂（Mac 不写，以防万一）
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), SwiftJson.Date(JsonValue.Create("2027-01-15T08:00:00Z")));
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_500), SwiftJson.Date(JsonValue.Create("2027-01-15T08:00:00.5Z")));
    }
}
