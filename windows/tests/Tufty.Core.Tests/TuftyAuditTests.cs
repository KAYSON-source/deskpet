using Tufty.Core;
using Xunit;

namespace Tufty.Core.Tests;

/// Mac 审计（fix/tufty-audit，Tests/PetCoreTests/TuftyAuditTests.swift）查出来的存储问题，Windows 这边同名的测试。
/// 都在临时文件夹里做，不碰真的数据
public class TuftyAuditTests
{
    public TuftyAuditTests() => Text.Use("zh-Hans");

    static PetAssets Art() => Img.Assets();

    /// 设置里一项坏了，别的照读
    [Fact]
    public void SettingsRecoverPerField()
    {
        using var t = new TempStore();
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.json"), """{"autoHide":"oops","petsHidden":true,"themeID":"clay"}""");
        var s = t.Store.LoadSettings();
        Assert.True(s.PetsHidden);
        Assert.Equal("clay", s.ThemeID);
        Assert.True(s.AutoHide);   // 坏了的那项用默认值
    }

    /// 原图是个链接：存进来的是真的内容，不是链接
    [Fact]
    public void SourceIsIndependent()
    {
        using var t = new TempStore();
        string source = Path.Combine(t.Store.Root, "test.png");
        PetStore.WritePng(Img.Red(16, 16), source);
        string link = Path.Combine(t.Store.Root, "link.png");
        string from = source;
        try { File.CreateSymbolicLink(link, source); from = link; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // 这台电脑不让建链接：就用原文件
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 3, from);
        string? saved = t.Store.SourcePhotoPath(p.Id);
        Assert.NotNull(saved);
        Assert.False(new FileInfo(saved!).Attributes.HasFlag(FileAttributes.ReparsePoint));
        File.Delete(source);   // 原来的没了，存下来的那份还在
        using var img = PetStore.LoadImage(saved!);
        Assert.NotNull(img);
    }

    /// 换素材时写不进去：报错，档案不变
    [Fact]
    public void UpdateDetectsWriteFailure()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 2, null);
        string f = Path.Combine(t.Store.Root, "pets", PetStore.Name(p.Id), "body.png");
        File.Delete(f);
        Directory.CreateDirectory(f);
        Assert.ThrowsAny<Exception>(() => t.Store.UpdateAssets(p.Id, Art(), 3));
        Assert.Equal(2, t.Store.Profile(p.Id)?.Algo);
    }

    /// 新建到一半出错：什么都不留
    [Fact]
    public void FailedCreationRollsBack()
    {
        using var t = new TempStore();
        string gone = Path.Combine(t.Store.Root, "gone.png");
        Assert.ThrowsAny<Exception>(() => t.Store.CreatePet("A", PetStyle.Paper, Art(), 3, gone));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(t.Store.Root, "pets")));
        Assert.Empty(Directory.GetDirectories(t.Store.Root, ".pending-*"));
    }

    /// 桌面上的名单里重复的 id 只留一个；认不出的跳过
    [Fact]
    public void RepeatedActiveIDs()
    {
        using var t = new TempStore();
        var id = Guid.NewGuid();
        t.Store.SaveSettings(new AppSettings { AutoHide = true, ActivePetIDs = [id, id] });
        Assert.Equal([id], t.Store.LoadSettings().ActivePetIDs);
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.json"), $$"""{"activePetIDs":["{{id}}","不是 id","{{id.ToString().ToUpperInvariant()}}"]}""");
        Assert.Equal([id], t.Store.LoadSettings().ActivePetIDs);
    }

    /// 看过的崩溃时间重开以后不变小（不会把同一次崩溃又当成新的）
    [Fact]
    public void CrashCursorSurvivesRestart()
    {
        using var t = new TempStore();
        var date = DateTimeOffset.UnixEpoch.AddTicks(18_000_000_005_600_000L);   // 1800000000.56 秒
        t.Store.SaveSettings(new AppSettings { SeenCrashAt = date });
        var cursor = t.Store.LoadSettings().SeenCrashAt;
        Assert.NotNull(cursor);
        Assert.True(date <= cursor, $"{date:o} > {cursor:o}");
        // Mac 写的设置（两项都有）：用精确的那项
        var mac = """{"seenCrashAt":"2027-01-15T08:00:00Z","seenCrashSeconds":1800000000.56}""";
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.json"), mac);
        Assert.Equal(1_800_000_000.56, (t.Store.LoadSettings().SeenCrashAt!.Value - DateTimeOffset.UnixEpoch).TotalSeconds, 3);
    }

    /// 测试副本的位置：空的、真的数据、包着真的数据、在真的数据里面、链接指回去，都不行
    [Fact]
    public void RejectUnsafeTestLocations()
    {
        using var t = new TempStore();
        string support = Path.Combine(t.Store.Root, "AppData-Local");
        string real = Path.Combine(support, "Tufty");
        Directory.CreateDirectory(Path.Combine(real, "pets"));
        var bad = new List<string> { "", "  ", real, support, Path.Combine(real, "inner"), real.ToUpperInvariant() + "\\" };
        string alias = Path.Combine(t.Store.Root, "alias");
        try
        {
            Directory.CreateSymbolicLink(alias, real);
            bad.Add(alias);
            bad.Add(Path.Combine(alias, "new"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var invalid in bad)
            Assert.Throws<PetStore.UnsafeTestLocation>(() => PetStore.Resolve(invalid, real));

        // pets 里有链接（指回真的桌宠）的副本
        string sneaky = Path.Combine(t.Store.Root, "sneaky");
        Directory.CreateDirectory(Path.Combine(sneaky, "pets"));
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(sneaky, "pets", Guid.NewGuid().ToString()), real);
            Assert.Throws<PetStore.UnsafeTestLocation>(() => PetStore.Resolve(sneaky, real));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        string copy = Path.Combine(t.Store.Root, "isolated");
        Assert.Equal(Path.GetFullPath(copy), PetStore.Resolve(copy, real));
        Assert.Equal(Path.GetFullPath(real), PetStore.Resolve(null, real));
        // 装成 App 包的数据那一片也不行
        string packages = Path.Combine(support, "Packages");
        Assert.Throws<PetStore.UnsafeTestLocation>(() => PetStore.Resolve(Path.Combine(packages, "Tufty_x", "LocalState"), real, packages));
    }

    /// 设置文件坏了：用上一份好的；坏的那份另外留着
    [Fact]
    public void InvalidSettingsRetainedAndRecovered()
    {
        using var t = new TempStore();
        var prefs = new AppSettings { PetsHidden = true, ThemeID = "clay" };
        t.Store.SaveSettings(prefs);
        t.Store.SaveSettings(new AppSettings());
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.json"), "{");
        var back = t.Store.LoadSettings();
        Assert.True(back.PetsHidden);
        Assert.Equal("clay", back.ThemeID);
        t.Store.SaveSettings(prefs);
        var invalid = Directory.GetFiles(t.Store.Root, "settings.invalid-*.json");
        Assert.Single(invalid);
        Assert.Equal("{", File.ReadAllText(invalid[0]));
        // 两份都坏了：先藏起来
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.json"), "{");
        File.WriteAllText(Path.Combine(t.Store.Root, "settings.previous.json"), "{");
        Assert.True(t.Store.LoadSettings().PetsHidden);
        // 没有设置文件：默认的（不藏）
        using var fresh = new TempStore();
        Assert.False(fresh.Store.LoadSettings().PetsHidden);
    }

    /// 修图记录写不进去：图片、档案都不变
    [Fact]
    public void RollbackIfEditsCannotBeWritten()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("Test", PetStyle.Paper, Art(), 1, null);
        string dir = Path.Combine(t.Store.Root, "pets", PetStore.Name(p.Id));
        byte[] before = File.ReadAllBytes(Path.Combine(dir, "head.png"));
        Directory.CreateDirectory(Path.Combine(dir, "edits.json"));
        var edits = new CutoutEdits { HeadBox = (0, 0, 0.5, 0.5) };
        Assert.ThrowsAny<Exception>(() => t.Store.UpdateAssets(p.Id, Img.Assets(new Rgb(0.9, 0.1, 0.1)), 2, edits));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(dir, "head.png")));
        Assert.Equal(1, t.Store.Profile(p.Id)?.Algo);
        Assert.Empty(Directory.GetDirectories(t.Store.Root, ".pending-*"));
        Assert.Empty(Directory.GetDirectories(t.Store.Root, ".replaced-*"));
    }

    /// 换素材成功：聊天记录、属性这些一起带过去，修图记录换成新的
    [Fact]
    public void UpdateKeepsEverythingElse()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        var log = new ChatLog();
        log.Add(ChatWho.You, "在吗", DateTimeOffset.UtcNow);
        t.Store.SaveChat(p.Id, log);
        var edits = new CutoutEdits { HeadBox = (0.1, 0.1, 0.5, 0.5) };
        t.Store.UpdateAssets(p.Id, Art(), 2, edits);
        Assert.Equal(1, t.Store.LoadChat(p.Id).Count);
        Assert.Equal(2, t.Store.Profile(p.Id)?.Algo);
        Assert.NotNull(t.Store.LoadEdits(p.Id).HeadBox);
        t.Store.UpdateAssets(p.Id, Art(), 3, new CutoutEdits());
        Assert.True(t.Store.LoadEdits(p.Id).IsEmpty);
        Assert.Empty(Directory.GetDirectories(t.Store.Root, ".replaced-*"));
    }

    static string PetDir(TempStore t, Guid id) => t.PathOf("pets", PetStore.Name(id));

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
    }

    /// 换素材换到一半断电：原来的已经挪开、新的还没挪进来。下次启动放回来，聊天记录、原图一样不少
    [Fact]
    public void InterruptedReplaceIsRecovered()
    {
        using var t = new TempStore();
        string photo = t.PathOf("photo.png");
        PetStore.WritePng(Img.Red(16, 16), photo);
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, photo);
        var other = t.Store.CreatePet("B", PetStyle.Paper, Art(), 1, null);
        var log = new ChatLog();
        log.Add(ChatWho.You, "在吗", DateTimeOffset.UtcNow);
        t.Store.SaveChat(p.Id, log);
        t.Store.SaveSettings(new AppSettings { ActivePetIDs = [p.Id] });
        CopyDir(PetDir(t, p.Id), t.PathOf(".pending-test"));
        Directory.Move(PetDir(t, p.Id), t.PathOf(".replaced-test"));

        var reopened = new PetStore(t.Dir);
        Assert.Null(reopened.Profile(p.Id));              // 没找回之前，列表里确实没有它
        Assert.Equal(1, reopened.RecoverReplaced());
        Assert.Equal(2, reopened.ListPets().Count);
        Assert.Equal("A", reopened.Profile(p.Id)?.Name);
        Assert.Equal("B", reopened.Profile(other.Id)?.Name);
        Assert.Equal(1, reopened.LoadChat(p.Id).Count);
        Assert.NotNull(reopened.SourcePhotoPath(p.Id));
        Assert.Equal([p.Id], reopened.LoadSettings().ActivePetIDs);
        Assert.Empty(Directory.GetDirectories(t.Dir, ".replaced-*"));
        Assert.Equal(0, reopened.RecoverReplaced());      // 再调一次什么都不做
        reopened.UpdateAssets(p.Id, Art(), 2);            // 找回来的还能接着换素材
        Assert.Equal(2, reopened.Profile(p.Id)?.Algo);
    }

    /// 新的已经换好、只是旧的没删干净：留新的，清掉旧的
    [Fact]
    public void FinishedReplaceKeepsNewCopy()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        CopyDir(PetDir(t, p.Id), t.PathOf(".replaced-test"));
        t.Store.UpdateAssets(p.Id, Art(), 2);
        Assert.Equal(0, t.Store.RecoverReplaced());
        Assert.Equal(2, t.Store.Profile(p.Id)?.Algo);
        Assert.Empty(Directory.GetDirectories(t.Dir, ".replaced-*"));
    }

    /// 同一只留下好几份：放回最近换下来的那份
    [Fact]
    public void NewestReplacedCopyWins()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        string stale = t.PathOf(".replaced-a"), latest = t.PathOf(".replaced-b");
        CopyDir(PetDir(t, p.Id), stale);
        t.Store.UpdateAssets(p.Id, Art(), 2);
        Directory.Move(PetDir(t, p.Id), latest);
        File.SetLastWriteTimeUtc(Path.Combine(stale, "profile.json"), DateTime.UtcNow.AddDays(-1));
        Assert.Equal(1, t.Store.RecoverReplaced());
        Assert.Equal(2, t.Store.Profile(p.Id)?.Algo);
        Assert.Empty(Directory.GetDirectories(t.Dir, ".replaced-*"));
    }

    /// 读不全的旧的一份：不放回去，也不删；pets 里那份坏了的时候，旧的一份也留着
    [Fact]
    public void DamagedCopiesAreLeftAlone()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        var q = t.Store.CreatePet("B", PetStyle.Paper, Art(), 1, null);
        string noBody = t.PathOf(".replaced-a"), noProfile = t.PathOf(".replaced-b"), good = t.PathOf(".replaced-c");
        Directory.Move(PetDir(t, p.Id), noBody);
        File.WriteAllBytes(Path.Combine(noBody, "body.png"), new byte[64]);
        Directory.CreateDirectory(noProfile);
        CopyDir(PetDir(t, q.Id), good);
        File.Delete(Path.Combine(PetDir(t, q.Id), "head.png"));
        Assert.Equal(0, t.Store.RecoverReplaced());
        Assert.Null(t.Store.Profile(p.Id));
        Assert.True(Directory.Exists(noBody) && Directory.Exists(noProfile) && Directory.Exists(good));
    }

    /// 删掉的桌宠不会因为留着旧的一份又回来；别的桌宠的那份不动
    [Fact]
    public void DeletedPetStaysDeleted()
    {
        using var t = new TempStore();
        var p = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        var q = t.Store.CreatePet("B", PetStyle.Paper, Art(), 1, null);
        CopyDir(PetDir(t, p.Id), t.PathOf(".replaced-a"));
        Directory.Move(PetDir(t, q.Id), t.PathOf(".replaced-b"));
        t.Store.DeletePet(p.Id, toRecycleBin: false);
        Assert.Equal(1, t.Store.RecoverReplaced());
        Assert.Equal([q.Id], t.Store.ListPets().Select(x => x.Id));
    }

    /// 清空聊天记录：删掉的不算失败，删不掉的（是个文件夹）算一处
    [Fact]
    public void DeleteAllChatsCountsFailures()
    {
        using var t = new TempStore();
        var a = t.Store.CreatePet("A", PetStyle.Paper, Art(), 1, null);
        var b = t.Store.CreatePet("B", PetStyle.Paper, Art(), 1, null);
        var log = new ChatLog();
        log.Add(ChatWho.You, "在吗", DateTimeOffset.UtcNow);
        t.Store.SaveChat(null, log);
        t.Store.SaveChat(a.Id, log);
        Directory.CreateDirectory(Path.Combine(t.Store.Root, "pets", PetStore.Name(b.Id), "chat.json"));
        Assert.Equal(1, t.Store.DeleteAllChats());
        Assert.Equal(0, t.Store.LoadChat(null).Count);
        Assert.Equal(0, t.Store.LoadChat(a.Id).Count);
    }
}
