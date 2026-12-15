namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/PetStoreTests.swift 翻的（旧版迁移、DeskPet 改名搬家是 Mac 才有的，没翻）
public class PetStoreTests
{
    // MARK: 设置

    [Fact]
    public void SettingsDefaultWhenMissing()
    {
        using var t = new TempStore();
        Assert.Equal(new AppSettings(), t.Store.LoadSettings());
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        using var t = new TempStore();
        var s = new AppSettings { AutoHide = false, ActivePetIDs = [Guid.NewGuid(), Guid.NewGuid()], DisabledSensors = ["x"], PetsHidden = true, ThemeID = "sakura" };
        t.Store.SaveSettings(s);
        Assert.Equal(s, t.Store.LoadSettings());
    }

    [Fact]
    public void SettingsToleratesMissingAndUnknownKeys()
    {
        using var t = new TempStore();
        t.Write("settings.json", """{"someFutureKey": 42}""");
        var s = t.Store.LoadSettings();
        Assert.Equal(new AppSettings(), s);
        Assert.False(s.PetsHidden);          // 旧版设置文件里没有这一项：默认不隐藏
        Assert.Equal("mist", s.ThemeID);     // 也没有风格：用默认的雾蓝
    }

    [Fact]
    public void SettingsRecoverPerField()
    {
        using var t = new TempStore();
        t.Write("settings.json", """{"autoHide":"no","themeID":"mint","petsHidden":true}""");
        var s = t.Store.LoadSettings();
        Assert.True(s.AutoHide);
        Assert.True(s.PetsHidden);
        Assert.Equal("mint", s.ThemeID);
        t.Write("settings.json", "这不是 JSON");
        Assert.True(t.Store.LoadSettings().PetsHidden);
    }

    [Fact]
    public void RepeatedActiveIDs()
    {
        using var t = new TempStore();
        var id = Guid.NewGuid();
        t.Store.SaveSettings(new AppSettings { ActivePetIDs = [id, id] });
        Assert.Equal([id], t.Store.LoadSettings().ActivePetIDs);
    }

    [Fact]
    public void CrashCursorSurvivesRestart()
    {
        using var t = new TempStore();
        var when = DateTimeOffset.FromUnixTimeMilliseconds(1800000000560);
        t.Store.SaveSettings(new AppSettings { SeenCrashAt = when });
        Assert.Equal(when.ToUnixTimeMilliseconds(), new PetStore(t.Dir).LoadSettings().SeenCrashAt?.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void InvalidSettingsRetainedAndRecovered()
    {
        using var t = new TempStore();
        var s = new AppSettings { PetsHidden = true, ThemeID = "clay" };
        t.Store.SaveSettings(s);
        t.Store.SaveSettings(new AppSettings());
        t.Write("settings.json", "{");
        Assert.Equal(s, t.Store.LoadSettings());
        t.Store.SaveSettings(s);
        Assert.Equal("{", File.ReadAllText(Assert.Single(Directory.GetFiles(t.Dir, "settings.invalid-*"))));
    }

    [Fact]
    public void RejectUnsafeTestLocations()
    {
        using var t = new TempStore();
        string real = t.PathOf("Tufty");
        Assert.Throws<ArgumentException>(() => PetStore.ResolveRoot(" ", real));
        foreach (string dir in new[] { real, t.Dir, Path.Combine(real, "child") })
            Assert.Throws<IOException>(() => PetStore.ResolveRoot(dir, real));
        Assert.Equal(t.PathOf("copy"), PetStore.ResolveRoot(t.PathOf("copy"), real));
    }

    [Fact]
    public void SourceIsIndependent()
    {
        using var t = new TempStore();
        t.Write("original.jpg", "pixels");
        var p = t.Store.CreatePet("A", PetStyle.Paper, Img.Assets(), 1, t.PathOf("original.jpg"));
        File.Delete(t.PathOf("original.jpg"));
        Assert.Equal("pixels", File.ReadAllText(t.Store.SourcePhotoPath(p.Id)!));
    }

    [Fact]
    public void FailedCreationRollsBack()
    {
        using var t = new TempStore();
        Assert.ThrowsAny<IOException>(() => t.Store.CreatePet("A", PetStyle.Paper, Img.Assets(), 1, t.PathOf("missing.jpg")));
        Assert.Empty(Directory.GetDirectories(t.PathOf("pets")));
    }

    [Fact]
    public void UpdateDetectsWriteFailure()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Img.Assets(), 1, null);
        string path = t.PathOf("pets", PetStore.Name(p.Id), "body.png");
        File.Delete(path);
        Directory.CreateDirectory(path);
        Assert.Throws<IOException>(() => t.Store.UpdateAssets(p.Id, Img.Assets(), 2));
        Assert.Equal(1, t.Store.Profile(p.Id)?.Algo);
    }

    [Fact]
    public void RollbackIfEditsCannotBeWritten()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Img.Assets(), 1, null);
        string folder = t.PathOf("pets", PetStore.Name(p.Id));
        Directory.CreateDirectory(Path.Combine(folder, "edits.json"));
        var edits = new CutoutEdits { HeadBox = (0.1, 0.1, 0.4, 0.3) };
        Assert.Throws<IOException>(() => t.Store.UpdateAssets(p.Id, Img.Assets(), 2, edits));
        Assert.Equal(1, t.Store.Profile(p.Id)?.Algo);
    }

    // MARK: 桌宠

    [Fact]
    public void CreateAndLoadPet()
    {
        using var t = new TempStore();
        string photo = t.PathOf("photo.jpg");
        File.WriteAllText(photo, "fake photo");

        var p = t.Store.CreatePet("小明", PetStyle.Paper, Img.Assets(), algo: 2, sourcePhoto: photo);

        Assert.Equal([p], t.Store.ListPets());
        Assert.Equal(p, t.Store.Profile(p.Id));
        Assert.True(p.Name == "小明" && p.Style == PetStyle.Paper && p.Algo == 2 && p.HasFace);
        var a = t.Store.LoadAssets(p);
        Assert.NotNull(a);
        Assert.Equal((4, 6), (a.Head.Width, a.Head.Height));
        Assert.Equal((8, 10), (a.Body.Width, a.Body.Height));
        Assert.Equal(new Rgb(0.1, 0.2, 0.3), a.Shirt);
        string? src = t.Store.SourcePhotoPath(p.Id);
        Assert.NotNull(src);
        Assert.Equal("fake photo", File.ReadAllText(src));
        // 文件夹名是大写的 UUID（和 Mac 一样）
        Assert.True(Directory.Exists(t.PathOf("pets", p.Id.ToString().ToUpperInvariant())));
    }

    [Fact]
    public void ListPetsIsSortedAndSkipsCorruptProfiles()
    {
        using var t = new TempStore();
        var later = t.Store.CreatePet("B", PetStyle.Hoodie, Img.Assets(), 2, null, createdAt: DateTimeOffset.FromUnixTimeSeconds(2000));
        var earlier = t.Store.CreatePet("A", PetStyle.Hoodie, Img.Assets(), 2, null, createdAt: DateTimeOffset.FromUnixTimeSeconds(1000));
        Directory.CreateDirectory(t.PathOf("pets", "not-a-pet"));
        File.WriteAllText(t.PathOf("pets", "not-a-pet", "profile.json"), "garbage");

        Assert.Equal(["A", "B"], t.Store.ListPets().Select(p => p.Name));
        Assert.Equal([earlier.Id, later.Id], t.Store.ListPets().Select(p => p.Id));
    }

    [Fact]
    public void UpdateAssetsReplacesImagesAndColors()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Hoodie, Img.Assets(), 1, null);
        var newShirt = new Rgb(0.5, 0.5, 0.5);
        var updated = Img.Assets(newShirt);
        updated.Head = Img.Red(20, 30);

        var q = t.Store.UpdateAssets(p.Id, updated, 2);

        Assert.True(q.Algo == 2 && q.Shirt == newShirt && q.Name == "A");
        Assert.Equal(20, t.Store.LoadAssets(q)!.Head.Width);
    }

    [Fact]
    public void DeletePetTakesItOffTheDesk()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Hoodie, Img.Assets(), 2, null);
        var q = t.Store.CreatePet("B", PetStyle.Hoodie, Img.Assets(), 2, null);
        t.Store.SaveSettings(new AppSettings { ActivePetIDs = [p.Id, q.Id] });

        t.Store.DeletePet(p.Id, toRecycleBin: false);   // 测试不往你的回收站里放东西

        Assert.Equal([q], t.Store.ListPets());
        Assert.Equal([q.Id], t.Store.LoadSettings().ActivePetIDs);
    }

    [Fact]
    public void OldSingleActivePetSettingIsUnderstood()
    {
        using var t = new TempStore();
        var id = Guid.NewGuid();
        t.Write("settings.json", $$"""{"autoHide": false, "activePetID": "{{id.ToString().ToUpperInvariant()}}"}""");
        Assert.Equal(new AppSettings { AutoHide = false, ActivePetIDs = [id] }, t.Store.LoadSettings());
    }

    [Fact]
    public void SettingsKeepDisabledSensors()
    {
        using var t = new TempStore();
        t.Store.SaveSettings(new AppSettings { DisabledSensors = ["idle"] });
        Assert.Equal(["idle"], t.Store.LoadSettings().DisabledSensors);
    }

    [Fact]
    public void DefaultNamesNeverCollide()
    {
        Assert.Equal("桌宠 1", PetStore.NextDefaultName([]));
        Assert.Equal("桌宠 2", PetStore.NextDefaultName(["我的桌宠"]));
        // 有过 桌宠 2、桌宠 3，删掉了 桌宠 2：下一只不能又叫 桌宠 3
        Assert.Equal("桌宠 4", PetStore.NextDefaultName(["我的桌宠", "桌宠 3"]));
    }

    // MARK: 性格、修图记录

    [Fact]
    public void PersonalityAndEditsAreSaved()
    {
        using var t = new TempStore();
        var edits = new CutoutEdits
        {
            Strokes = [new CutoutStroke { Erase = true, Radius = 0.03, Points = [(0.2, 0.3)] }],
            HeadBox = (0.1, 0.1, 0.4, 0.3),
        };
        var p = t.Store.CreatePet("小美", PetStyle.Hoodie, Img.Assets(), 2, null, personality: PetPersonality.Tsundere, edits: edits);
        Assert.Equal(PetPersonality.Tsundere, t.Store.Profile(p.Id)?.Personality);
        Assert.Equal(edits, t.Store.LoadEdits(p.Id));
        // 改回没修过：文件删掉，读出来是空的
        t.Store.SaveEdits(p.Id, new CutoutEdits());
        Assert.True(t.Store.LoadEdits(p.Id).IsEmpty);
        Assert.False(File.Exists(t.PathOf("pets", PetStore.Name(p.Id), "edits.json")));
        // 没修过的桌宠也能读（空）
        var q = t.Store.CreatePet("小王", PetStyle.Hoodie, Img.Assets(), 2, null);
        Assert.True(t.Store.LoadEdits(q.Id).IsEmpty);
        Assert.Null(t.Store.Profile(q.Id)?.Personality);
        Assert.Equal(PetPersonality.Easygoing, t.Store.Profile(q.Id)?.Temper);
    }

    /// 旧档案没有性格；以后的新性格旧版本认不出来：都按随和，整只桌宠照样读得出来
    [Fact]
    public void UnknownPersonalityFallsBackToEasygoing()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("小李", PetStyle.Hoodie, Img.Assets(), 2, null, personality: PetPersonality.Lively);
        string u = t.PathOf("pets", PetStore.Name(p.Id), "profile.json");
        File.WriteAllText(u, File.ReadAllText(u).Replace("\"lively\"", "\"grumpy\""));
        Assert.Equal(PetPersonality.Easygoing, t.Store.Profile(p.Id)?.Temper);
        Assert.Single(t.Store.ListPets());
    }

    // MARK: 属性、聊天、台词本

    [Fact]
    public void StatsRoundTripThroughStore()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Hoodie, Img.Assets(), 2, null);
        Assert.Null(t.Store.LoadStats(p.Id));                  // 新建的还没存过
        var s = new PetStats { Hunger = 42.5, Affection = 7, TimesPetted = 3, FoodsEaten = 1, FilesEaten = 9, UpdatedAt = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000) };
        t.Store.SaveStats(p.Id, s);
        Assert.Equal(s, t.Store.LoadStats(p.Id));

        t.Store.DeletePet(p.Id, toRecycleBin: false);
        t.Store.SaveStats(p.Id, s);                            // 删掉以后再存：什么都不做，也不会把文件夹建回来
        Assert.Null(t.Store.LoadStats(p.Id));
        Assert.Empty(t.Store.ListPets());
        Assert.False(Directory.Exists(t.PathOf("pets", PetStore.Name(p.Id))));
    }

    [Fact]
    public void ChatAndLineBookPerPetAndDefault()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Hoodie, Img.Assets(), 2, null);
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var mine = new ChatLog();
        mine.Add(ChatWho.You, "  在吗 ", now);
        mine.Add(ChatWho.Pet, "在呢", now.AddSeconds(2));
        t.Store.SaveChat(p.Id, mine);
        var dflt = new ChatLog();
        dflt.Add(ChatWho.You, "早", now);
        t.Store.SaveChat(null, dflt);

        Assert.Equal(mine, t.Store.LoadChat(p.Id));
        Assert.Equal("在吗", t.Store.LoadChat(p.Id).Lines[0].Text);
        Assert.Equal(dflt, t.Store.LoadChat(null));
        Assert.Equal(3, t.Store.ChatCount());
        t.Store.DeleteAllChats();
        Assert.Equal(0, t.Store.ChatCount());

        var book = new LineBook { Lines = new() { ["busy"] = ["好热"] }, CreatedAt = now, Fingerprint = "fp", Author = "测试" };
        t.Store.SaveBook(p.Id, book);
        Assert.Equal(book, t.Store.LoadBook(p.Id));
        Assert.Null(t.Store.LoadBook(null));
    }

    [Fact]
    public void WritesAreAtomicAndLeaveNoTempFiles()
    {
        using var t = new TempStore();
        for (int i = 0; i < 5; i++) t.Store.SaveSettings(new AppSettings { CalendarLead = i });
        Assert.Equal(4, t.Store.LoadSettings().CalendarLead);
        Assert.Empty(Directory.GetFiles(t.Dir, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void DataDirComesFromTheEnvironment()
    {
        string? old = Environment.GetEnvironmentVariable(PetStore.DataDirVariable);
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "TuftyCoreTests-env");
            Environment.SetEnvironmentVariable(PetStore.DataDirVariable, dir);
            Assert.Equal(dir, PetStore.DefaultRoot());
            Assert.True(PetStore.IsTestCopy);
            Environment.SetEnvironmentVariable(PetStore.DataDirVariable, null);
            Assert.EndsWith(Path.Combine("AppData", "Local", "Tufty"), PetStore.DefaultRoot());
            Assert.False(PetStore.IsTestCopy);
        }
        finally { Environment.SetEnvironmentVariable(PetStore.DataDirVariable, old); }
    }
}
