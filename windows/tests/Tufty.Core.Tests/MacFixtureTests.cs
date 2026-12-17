using System.Text.Json.Nodes;
using Tufty.Core.Json;

namespace Tufty.Core.Tests;

/// Mac 格式的存档（Fixtures/mac-data）：Windows 每一项都读对；读进来再存回去，内容一点不变
public class MacFixtureTests
{
    static readonly Guid Adai = Guid.Parse("3F2504E0-4F89-11D3-9A0C-0305E82C3301");
    static readonly Guid Old = Guid.Parse("B1E2D3C4-0000-4000-8000-00000000BEEF");

    [Fact]
    public void ReadsEverySetting()
    {
        var s = new PetStore(Fixture.MacData).LoadSettings();
        Assert.Equal([Adai, Old], s.ActivePetIDs);
        Assert.False(s.AutoHide);
        Assert.Equal(10, s.CalendarLead);
        Assert.Equal(["工作"], s.CalendarsOff);
        Assert.Equal(PetStyle.Cat, s.DefaultPetStyle);
        Assert.Equal(["idle"], s.DisabledSensors);
        Assert.Equal(new HotKeySpec(2, "D", Control: true, Shift: true), s.HideHotKey);
        Assert.False(s.HideHotKeyOn);
        Assert.Equal(new Dictionary<string, bool> { ["battery"] = false, ["clipboard"] = true }, s.LinkSwitches);
        Assert.True(s.Onboarded);
        Assert.Equal(1.25, s.PetScale);
        Assert.False(s.PetsHidden);
        Assert.Equal(Pomodoro.Phase.Focus, s.Pomodoro.CurrentPhase);
        Assert.Equal(786960300.5, s.Pomodoro.EndsAtSeconds);
        // 2001-01-01 + 786960300.5 秒 = 2025-12-09 08:05:00.5 UTC
        Assert.Equal(new DateTimeOffset(2025, 12, 9, 8, 5, 0, 500, TimeSpan.Zero), s.Pomodoro.EndsAt);
        Assert.Equal((2, 3, "2026-12-9"), (s.Pomodoro.Round, s.Pomodoro.DoneCount, s.Pomodoro.DoneDay));
        Assert.False(s.QuietInFullscreen);
        Assert.Equal(ReminderFrequency.Fewer, s.Reminders);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 3, 4, 5, TimeSpan.Zero), s.SeenCrashAt);
        Assert.Equal(Adai, s.TagalongID);
        Assert.True(s.TagalongOn);
        Assert.Equal(TagalongSize.Large, s.TagalongSize);
        Assert.Equal("sakura", s.ThemeID);
        Assert.Equal(("2026-12-9", 2, 5), (s.Today.Day, s.Today.Counts["fed"], s.Today.Counts["petted"]));
        Assert.True(s.Voice.On);
        Assert.Equal(VoiceEngineKind.Claude, s.Voice.Engine);
        Assert.Equal(ClaudeModel.Haiku, s.Voice.Model);
        Assert.Null(s.Voice.DailyCap);                    // -1 = 不设上限
        Assert.True(s.Voice.ShareDetails);
        Assert.Equal(4, s.VoiceSpend.DayRequests);
        Assert.Equal(0.25, s.VoiceSpend.MonthUSD);
        Assert.True(s.WindowPlay);
    }

    [Fact]
    public void ReadsBothPets()
    {
        var store = new PetStore(Fixture.MacData);
        var pets = store.ListPets();
        Assert.Equal(["我的桌宠", "阿呆"], pets.Select(p => p.Name));   // 按创建时间排

        var a = pets[1];
        Assert.Equal(Adai, a.Id);
        Assert.Equal(PetStyle.Mochi, a.Style);
        Assert.Equal(3, a.Algo);
        Assert.True(a.HasFace);
        Assert.Equal(new Rgb(0.1, 0.2, 0.3), a.Shirt);
        Assert.Equal(PetDefaults.Skin, a.Skin);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 9, 15, 0, TimeSpan.Zero), a.CreatedAt);
        Assert.Equal(PetPersonality.Tsundere, a.Personality);
        Assert.Equal(new Outfit(HatKind.Crown, GlassesKind.Heart), a.Outfit);
        Assert.Equal("老板", a.Voice.Nickname);
        Assert.Equal(["绝了", "好家伙"], a.Voice.Catchphrases);
        Assert.Equal("大学室友", a.Voice.Relationship);
        Assert.Null(a.Origin);

        var o = pets[0];
        Assert.True(o.Style == PetStyle.Hoodie && o.Algo == null && o.Personality == null && o.Outfit == null && o.Persona == null);
        Assert.Equal(PetPersonality.Easygoing, o.Temper);
        Assert.True(o.Wearing.IsEmpty && o.Voice.IsEmpty);
    }

    [Fact]
    public void ReadsStatsChatBookAndEdits()
    {
        var store = new PetStore(Fixture.MacData);
        var st = store.LoadStats(Adai)!;
        Assert.Equal((42.5, 33.0, 4, 2, 7), (st.Hunger, st.Affection, st.TimesPetted, st.FoodsEaten, st.FilesEaten));
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 22, 0, 0, TimeSpan.Zero), st.UpdatedAt);
        Assert.Null(store.LoadStats(Old));

        var chat = store.LoadChat(Adai);
        Assert.Equal([ChatWho.You, ChatWho.Pet], chat.Lines.Select(l => l.Who));
        Assert.Equal("在呢，老板 😄", chat.Lines[1].Text);
        Assert.Equal("早", store.LoadChat(null).Lines.Single().Text);
        Assert.Equal(3, store.ChatCount());

        var book = store.LoadBook(Adai)!;
        Assert.Equal(["咔嚓", "茄子"], book.Lines["screenshot"]);
        Assert.Equal("Claude Opus 5.5", book.Author);
        Assert.Equal(3, book.Count);

        var e = store.LoadEdits(Adai);
        Assert.Equal(2, e.Strokes.Count);
        Assert.True(e.Strokes[0].Erase && !e.Strokes[1].Erase);
        Assert.Equal([(0.2, 0.3), (0.25, 0.32)], e.Strokes[0].Points);
        Assert.Equal((0.1, 0.15, 0.4, 0.35), e.HeadBox);
        Assert.True(store.LoadEdits(Old).IsEmpty);
    }

    /// 每个文件：读进来再写出去，和原来的意思一模一样（键的顺序、空白不算）
    [Theory]
    [InlineData("settings.json")]
    [InlineData("default-chat.json")]
    [InlineData("pets/3F2504E0-4F89-11D3-9A0C-0305E82C3301/profile.json")]
    [InlineData("pets/3F2504E0-4F89-11D3-9A0C-0305E82C3301/stats.json")]
    [InlineData("pets/3F2504E0-4F89-11D3-9A0C-0305E82C3301/chat.json")]
    [InlineData("pets/3F2504E0-4F89-11D3-9A0C-0305E82C3301/lines.json")]
    [InlineData("pets/3F2504E0-4F89-11D3-9A0C-0305E82C3301/edits.json")]
    [InlineData("pets/B1E2D3C4-0000-4000-8000-00000000BEEF/profile.json")]
    public void RoundTripKeepsEveryByteOfMeaning(string file)
    {
        string path = Path.Combine(Fixture.MacData, file);
        var original = JsonNode.Parse(File.ReadAllText(path))!;
        Func<JsonNode, Stored> read = Path.GetFileName(file) switch
        {
            "settings.json" => AppSettings.From,
            "profile.json" => PetProfile.From,
            "stats.json" => PetStats.From,
            "lines.json" => LineBook.From,
            "edits.json" => CutoutEdits.From,
            _ => ChatLog.From,
        };
        var written = JsonNode.Parse(read(original).ToJsonString())!;
        Assert.True(JsonCompare.Same(original, written), $"{file}\n原来：{original.ToJsonString()}\n写出：{written.ToJsonString()}");
    }

    /// 整个文件夹复制一份，Windows 改一改再存：只有改的那几项变了，别的原样
    [Fact]
    public void EditingACopyOnlyChangesWhatWasEdited()
    {
        string dir = TempStore.CopyOf(Fixture.MacData);
        try
        {
            var store = new PetStore(dir);
            var s = store.LoadSettings();
            s.ThemeID = "mint";
            store.SaveSettings(s);
            var p = store.Profile(Adai)!;
            p.Name = "阿呆2";
            store.SaveProfile(p);

            var before = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Fixture.MacData, "settings.json")))!;
            var after = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "settings.json")))!;
            before["themeID"] = "mint";
            Assert.True(JsonCompare.Same(before, after));
            Assert.Equal("阿呆2", store.Profile(Adai)!.Name);
            Assert.Equal(PetPersonality.Tsundere, store.Profile(Adai)!.Personality);   // 别的没丢
            // 写出来的还是 Mac 读得懂的样子：UUID 大写、日期到秒
            string text = File.ReadAllText(Path.Combine(dir, "pets", PetStore.Name(Adai), "profile.json"));
            Assert.Contains("\"2026-11-20T09:15:00Z\"", text);
            Assert.Contains("\"3F2504E0-4F89-11D3-9A0C-0305E82C3301\"", text);
        }
        finally
        {
            if (dir.Contains("TuftyCoreTests-")) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void FixtureHasNoImagesSoAssetsAreMissingButEverythingElseWorks()
    {
        var store = new PetStore(Fixture.MacData);
        Assert.Null(store.LoadAssets(store.Profile(Adai)!));
        Assert.Null(store.SourcePhotoPath(Adai));
    }

    [Fact]
    public void ImagesWrittenByWindowsAreReadBackPixelForPixel()
    {
        using var t = new TempStore();
        using var src = Img.Red(5, 7);
        string path = t.PathOf("x.png");
        PetStore.WritePng(src, path);
        using var back = PetStore.LoadImage(path)!;
        Assert.Equal((5, 7), (back.Width, back.Height));
        using var bmp = SkiaSharp.SKBitmap.FromImage(back);
        Assert.Equal(SkiaSharp.SKColors.Red, bmp.GetPixel(2, 3));
        Assert.Equal("\x89PNG", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path), 0, 4));
    }
}
