using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tufty.Core.Tests.Shared;

/// 对账单：Mac 版 Tests/PetCoreTests 里的每一个测试，Windows 这边都要有着落——
/// 要么有一个同名的测试（Mac 的 pomodoroSkip ↔ Windows 的 Skip 也算），要么在下面写清楚为什么还没有、哪一步做。
/// Mac 加了新测试、这边没跟上，这里就报错
public partial class MacTestLedgerTests
{
    /// 还没翻、或者不用翻的 Mac 测试：测试名 → 原因
    static readonly Dictionary<string, string> NotHere = new()
    {
        ["bodyColorFallsBackOnNeutralShirts"] = "W2 外表：身体颜色从照片里取",
        ["hsvRoundTrips"] = "W2 外表：颜色换算",
        ["faceAnchorGeometry"] = "W4 抠图和表情：五官位置",
        ["crashReportParse"] = "W7 出问题时：诊断报告（Windows 的崩溃信息和 Mac 不一样，要另做）",
        ["crashReportFind"] = "W7 出问题时：诊断报告",
        ["crashReportOnlyFromSamePlace"] = "W7 出问题时：诊断报告",
        ["diagLogRotates"] = "W7 出问题时：运行记录",
        ["diagReportHasNoPrivateBits"] = "W7 出问题时：诊断报告里没有名字",
        ["seenCrashAtRoundTrips"] = "W7 出问题时：诊断报告",
        ["migrationTurnsLegacyPetIntoFirstPet"] = "只在 Mac 上：从很早的单只桌宠版本升级（Windows 版没有旧版本）",
        ["migrationWithOnlyConfigKeepsSettings"] = "只在 Mac 上：从很早的单只桌宠版本升级",
        ["migrationDoesNotOverrideExistingSettings"] = "只在 Mac 上：从很早的单只桌宠版本升级",
        ["migrationWithoutLegacyFilesIsNoop"] = "只在 Mac 上：从很早的单只桌宠版本升级",
        ["moveFromOldNameCopiesEverything"] = "只在 Mac 上：从旧名字 DeskPet 的文件夹搬过来",
        ["moveFromOldNameNothingToMove"] = "只在 Mac 上：从旧名字 DeskPet 的文件夹搬过来",
        ["moveFromOldNameFailureLeavesNothingHalfDone"] = "只在 Mac 上：从旧名字 DeskPet 的文件夹搬过来",
        ["zhHansLoadsCleanly"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["noEmptyLines"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["everyKeyInCodeExists"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["everyKeyPatternMatchesSomething"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["everyKeyIsUsed"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["noUserFacingChineseInCode"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["fillAndMissing"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["platformOverrideAndDuplicates"] = "只在 Mac 上：查 Mac 代码怎么用共用文字表（TrTests）；Windows 这边的在 TextTests、MacTextTests",
        ["otherLanguagesLoadCleanly"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["noKeysThatChineseDoesNotHave"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["everyLanguageIsComplete"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["samePlaceholders"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["englishHasNoChineseOrKorean"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["languageNamesAreTheSameEverywhere"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["englishChatKeywords"] = "多语言 L2：英语聊天认关键词（Chat.cs 的 ChatFallback 要按 Mac 的 Chat.swift 补英语分支）——Windows 切英语之前补上",
        ["englishNicknameAndCatchphrase"] = "多语言 L2：英语台词喊称呼、口头禅长度（Persona 规则按 Mac 的 Persona.swift 补）——Windows 切英语之前补上",
        ["koreanHasNoChinese"] = "共用文字表本身的检查（同一份数据），Mac 的 LanguageTests 查过",
        ["koreanChatKeywords"] = "多语言 L3：韩语聊天认关键词（Chat.cs 按 Mac 的 Chat.swift 补韩语分支）——Windows 切韩语之前补上",
        ["koreanNickname"] = "多语言 L3：韩语台词句首叫称呼（Persona 规则按 Mac 的 Persona.swift 补）——Windows 切韩语之前补上",
        ["promptsFollowLanguage"] = "多语言：提示词按语言（Voice.cs 按 Mac 的 Voice.swift、LineBook.swift 补）——Windows 切语言之前补上",
        ["lineBookOnlyInItsLanguage"] = "多语言：台词本记下语言、换语言后不用（存档字段 language；Windows 读写台词本时补上）",
        ["sitePagesAreBuilt"] = "多语言 L5：下载页（site/）三种语言是按文字表最新生成的；网页 Mac、Windows 共用，只在 Mac 这边查一次",
        ["chinesePromptsUnchanged"] = "多语言 L4：Mac 的提示词搬进文字表（prompt.json）时中文一字不差的快照；Windows 的提示词还在 Voice.cs，切到文字表时照这个做",
    };

    /// Windows 这边名字不一样的：Mac 测试名 → Windows 测试名
    static readonly Dictionary<string, string> Renamed = new()
    {
        ["lineBookPrompt"] = "LineBookPromptText",
        ["everyEnumValueHasItsText"] = "KeysMatchCode",
        ["filledLinesLookTheSame"] = "FilledLinesReadRight",
    };

    [GeneratedRegex(@"@Test(?:\([^)]*\))?\s+func\s+(\w+)")]
    private static partial Regex MacTest();

    [GeneratedRegex(@"\[(?:Fact|Theory)[^\]]*\](?:\s*\[[^\]]*\])*\s*public\s+(?:async\s+Task|void)\s+(\w+)\s*\(")]
    private static partial Regex WindowsTest();

    [Fact]
    public void EveryMacRuleTestIsAccountedFor()
    {
        string root = SourceStrings.RepoRoot();
        var mac = Directory.GetFiles(Path.Combine(root, "Tests", "PetCoreTests"), "*.swift")
            .SelectMany(f => MacTest().Matches(File.ReadAllText(f)).Select(m => (Name: m.Groups[1].Value, File: Path.GetFileName(f))))
            .ToList();
        var windows = Directory.GetFiles(Path.Combine(root, "windows", "tests", "Tufty.Core.Tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => WindowsTest().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.True(mac.Count >= 150, $"Mac 测试只找到 {mac.Count} 个，路径不对？");

        bool Found(string name, string file)
        {
            if (Renamed.TryGetValue(name, out var w)) return windows.Contains(w);
            if (windows.Contains(name)) return true;
            // PomodoroTests.swift 里的 pomodoroSkip ↔ Windows 的 PomodoroTests.Skip
            string prefix = file.Replace("Tests.swift", "");
            return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && windows.Contains(name[prefix.Length..]);
        }

        var missing = mac.Where(t => !NotHere.ContainsKey(t.Name) && !Found(t.Name, t.File)).Select(t => $"{t.File} {t.Name}").ToList();
        Assert.True(missing.Count == 0, "这些 Mac 测试 Windows 还没有（翻过来，或者在 NotHere 里写原因）：\n" + string.Join("\n", missing));

        // 对账单里写着「还没有」的，Mac 那边要真的有（Mac 删了、改名了，这里也要跟着删）
        var macNames = mac.Select(t => t.Name).ToHashSet();
        var stale = NotHere.Keys.Concat(Renamed.Keys).Where(n => !macNames.Contains(n)).ToList();
        Assert.True(stale.Count == 0, "对账单里这些 Mac 测试已经不存在了：" + string.Join("、", stale));
        // 写着「还没有」的，Windows 真的有了就该从单子上划掉
        var done = NotHere.Keys.Where(n => windows.Contains(n)).ToList();
        Assert.True(done.Count == 0, "这些已经翻过来了，从 NotHere 里删掉：" + string.Join("、", done));
    }

    // MARK: - 顺手翻过来的几个（Mac 的 BodyCatalogTests、ChatTests）

    /// 每种造型的 id 不重复，第一个是卫衣（认不出的造型按它处理），有名字、有介绍。（「哪些造型用到头」在 W2 外表里测）
    [Fact]
    public void CatalogIsWellFormed()
    {
        var ids = BodyCatalog.All.Select(t => t.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(PetStyle.Hoodie, ids[0]);
        Assert.All(BodyCatalog.All, t =>
        {
            Assert.NotEmpty(t.Name);
            Assert.True(SwiftText.Count(t.Name) <= 4, t.Name);
            Assert.NotEmpty(BodyCatalog.Blurb(t.Id));
        });
        Assert.Contains(PetStyle.Paper, ids);
    }

    /// 旧存档里的 "chibi" / "paper" 原样读回来；新版本存的、这一版不认识的造型当卫衣显示，但存档不被改掉
    [Fact]
    public void LegacyAndUnknownStylesDecode()
    {
        PetStyle Decode(string raw)
        {
            var json = new PetProfile { Name = "咪" }.ToJson();
            json["style"] = raw;
            return PetProfile.From(json).Style;
        }
        Assert.Equal(PetStyle.Hoodie, Decode("chibi"));
        Assert.Equal(PetStyle.Paper, Decode("paper"));
        var future = Decode("dragon");
        Assert.Equal("dragon", future.RawValue);
        Assert.Equal(PetStyle.Hoodie, BodyCatalog.Known(future));
        Assert.Equal("dragon", PetProfile.From(new PetProfile { Name = "咪", Style = future }.ToJson()).Style.RawValue);
        Assert.Equal("cat", new PetProfile { Style = PetStyle.Cat }.ToJson()["style"]!.GetValue<string>());
    }

    /// 档案里存的造型能来回读写
    [Fact]
    public void ProfileKeepsStyle()
    {
        var p = new PetProfile { Name = "咪", Style = PetStyle.Cat };
        var back = PetProfile.From(JsonNode.Parse(p.ToJson().ToJsonString())!);
        Assert.Equal(PetStyle.Cat, back.Style);
    }

    /// 你打的字：去首尾空白，太长截短；空的是 null
    [Fact]
    public void ChatMessageClean()
    {
        Assert.Equal("在吗", ChatLog.Clean("  在吗 \n"));
        Assert.Null(ChatLog.Clean(" \n "));
        Assert.Equal(ChatLog.MaxMessage, SwiftText.Count(ChatLog.Clean(new string('啊', 500))!));
    }
}
