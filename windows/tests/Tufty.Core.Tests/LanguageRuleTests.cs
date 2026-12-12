using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tufty.Core.Tests;

/// 多语言的规则（W1.6）：聊天认关键词、称呼放哪、提示词按语言、台词本记语言。
/// 照 Mac 的 LanguageTests.swift、PromptSnapshotTests.swift 翻过来，名字一样（对账单靠名字对上）
public class LanguageRuleTests
{
    static readonly string[] Kinds = ["chat.goodnight", "chat.morning", "chat.thanks", "chat.tired", "chat.question"];

    /// 规则挑中了哪一组（台词本身是哪种语言不要紧）
    static string Kind(string message, string language)
    {
        string reply = ChatFallback.Reply(message, PetPersonality.Easygoing, PetRandom.AlwaysZero(), language);
        return Kinds.FirstOrDefault(k => Text.Lines(k).Contains(reply)) ?? "personality";
    }

    [Fact]
    public void EnglishChatKeywords()
    {
        string K(string m) => Kind(m, "en");
        Assert.Equal("chat.goodnight", K("Good night!"));
        Assert.Equal("chat.goodnight", K("ok I'm going to bed"));
        Assert.Equal("personality", K("see you tonight"));
        Assert.Equal("chat.morning", K("Morning!"));
        Assert.Equal("chat.morning", K("good morning :)"));
        Assert.Equal("personality", K("I was busy this morning"));
        Assert.Equal("chat.thanks", K("thanks buddy"));
        Assert.Equal("chat.thanks", K("Thank you!!"));
        Assert.Equal("chat.tired", K("so tired today"));
        Assert.Equal("chat.question", K("are you hungry"));
        Assert.Equal("chat.question", K("lunch?"));
        Assert.Equal("personality", K("hi there"));
    }

    [Fact]
    public void EnglishNicknameAndCatchphrase()
    {
        var p = new PetPersona { Nickname = "Sam" };
        string Apply(string line) => PersonaFlavor.Apply(line, p, PetRandom.AlwaysZero(), "en");
        Assert.Equal("Your file’s here, Sam!", Apply("Your file’s here!"));
        Assert.Equal("Missed you, Sam…", Apply("Missed you…"));
        Assert.Equal("Snack time!", Apply("Snack time!"));   // 没说到 you：不喊
        Assert.Equal("hello, Sam", PersonaFlavor.Addressed("hello", "Sam"));
        Assert.True(PersonaFlavor.MaxLengthFor("en") > PersonaFlavor.MaxLengthFor("zh-Hans"));
    }

    [Fact]
    public void KoreanChatKeywords()
    {
        string K(string m) => Kind(m, "ko");
        Assert.Equal("chat.goodnight", K("잘 자~"));
        Assert.Equal("chat.goodnight", K("나 이제 자러 갈게"));
        Assert.Equal("personality", K("잘했어!"));
        Assert.Equal("chat.morning", K("굿모닝ㅎㅎ"));
        Assert.Equal("chat.morning", K("잘 잤어?"));
        Assert.Equal("chat.thanks", K("고마워!!"));
        Assert.Equal("chat.tired", K("오늘 너무 피곤해ㅠㅠ"));
        Assert.Equal("chat.question", K("밥 먹었니"));
        Assert.Equal("chat.question", K("배고파?"));
        Assert.Equal("personality", K("안녕"));
    }

    [Fact]
    public void KoreanNickname()
    {
        var p = new PetPersona { Nickname = "사장님" };
        Assert.Equal("사장님, 너 오늘 피곤해 보여", PersonaFlavor.Apply("너 오늘 피곤해 보여", p, PetRandom.AlwaysZero(), "ko"));
        Assert.Equal("너무 졸려…", PersonaFlavor.Apply("너무 졸려…", p, PetRandom.AlwaysZero(), "ko"));   // 「너무」不是「你」
        Assert.Equal(40, PersonaFlavor.MaxLengthFor("ko"));
    }

    /// 和 Mac 的 LanguageTests.hasHan 一样：汉字、中文标点、全角符号
    static bool HasHan(string s) => s.EnumerateRunes().Any(r => r.Value is >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF
                                                                    or >= 0x3000 and <= 0x303F or >= 0xFF01 and <= 0xFF5E);

    [Fact]
    public void PromptsFollowLanguage()
    {
        string Sys(string l) => VoicePrompt.System("x", PetPersonality.Easygoing, new PetPersona(), l);
        Assert.Contains("中文", Sys("zh-Hans"));
        Assert.Contains("English", Sys("en"));
        Assert.Contains("한국어", Sys("ko"));
        foreach (var l in new[] { "en", "ko" })   // 别的语言的提示词里不能混中文（用户写的名字、人设除外）
        {
            string text = Sys(l) + LineBookPrompt.System("x", PetPersonality.Lazy, new PetPersona(), l) + LineBookPrompt.Request(true, l);
            string stripped = Regex.Replace(text, @"\{[^{}]*\}", "");
            Assert.False(HasHan(stripped), $"{l}：{text}");
            Assert.Contains("Windows", text);   // Windows 上说的是 Windows 桌面
            Assert.DoesNotContain("Mac", text);
        }
        Assert.True(VoicePrompt.ReplyLimitFor("en") > VoicePrompt.ReplyLimitFor("zh-Hans"));
        Assert.Equal(40, LineBook.MaxLengthFor("ko"));
        // 回答长度按语言：中 40 / 韩 50 / 英 120（Mac 的 Voice.swift）
        Assert.Equal((40, 50, 120), (VoicePrompt.ReplyLimitFor("zh-Hans"), VoicePrompt.ReplyLimitFor("ko"), VoicePrompt.ReplyLimitFor("en")));
        Assert.Contains("120", Sys("en"));
        Assert.Contains("50", Sys("ko"));
    }

    [Fact]
    public void LineBookOnlyInItsLanguage()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var zh = new LineBook([], now, "x", "a", language: null);
        var ko = new LineBook([], now, "x", "a", language: "ko");
        Assert.True(zh.IsUsable(now, "zh-Hans") && !zh.IsUsable(now, "ko"));
        Assert.True(ko.IsUsable(now, "ko") && !ko.IsUsable(now, "en"));
        var old = LineBook.From(JsonNode.Parse("""{"lines":{},"createdAt":"2001-01-01T00:00:00Z","fingerprint":"x","author":"a"}""")!);
        Assert.True(old.Language == null && old.IsUsable(new DateTimeOffset(2001, 1, 1, 0, 0, 10, TimeSpan.Zero), "zh-Hans"));
        // 存档：中文的不写 language（和以前一模一样），别的语言写上，读回来一样
        Assert.False(((JsonObject)zh.ToJson()).ContainsKey("language"));
        Assert.Equal("ko", LineBook.From(JsonNode.Parse(ko.ToJson().ToJsonString())!).Language);
    }

    /// 中文提示词和 Mac 的快照（Tests/PetCoreTests/Fixtures/prompt-zh.txt）一字不差，只差「Mac 桌面」→「Windows 桌面」
    [Fact]
    public void ChinesePromptsUnchanged()
    {
        var full = new PetPersona
        {
            Nickname = "老板", Catchphrases = ["绝了", "冲冲冲"], Style = "爱抬杠，但很照顾人",
            Relationship = "大学室友", Examples = ["你又熬夜？", "明天别喊困啊"],
        };
        var output = new List<string>();
        foreach (var (p, persona) in new[] { (PetPersonality.Easygoing, new PetPersona()), (PetPersonality.Tsundere, full) })
        {
            string raw = Json.Raw.Of(p);
            output.Add($"== system {raw}\n" + VoicePrompt.System("团子", p, persona, "zh-Hans"));
            output.Add($"== book system {raw}\n" + LineBookPrompt.System("团子", p, persona, "zh-Hans"));
        }
        output.Add("== book request details\n" + LineBookPrompt.Request(true, "zh-Hans"));
        output.Add("== book request no details\n" + LineBookPrompt.Request(false, "zh-Hans"));
        var turns = VoicePrompt.Chat([new VoiceTurn(ChatWho.You, "在吗"), new VoiceTurn(ChatWho.Pet, "在呀")], "今天好累",
                                     ["现在是星期五 23:10", "今天截了 2 次屏"], "zh-Hans");
        output.Add("== chat\n" + string.Join("\n", turns.Select(t => $"{(t.Who == ChatWho.You ? "you" : "pet")}: {t.Text}")));
        string now = string.Join("\n\n", output) + "\n";

        string mac = File.ReadAllText(Path.Combine(SourceStrings.RepoRoot(), "Tests", "PetCoreTests", "Fixtures", "prompt-zh.txt"))
            .Replace("\r\n", "\n");
        // Mac 的说法：文字表里不带 @windows 的那句（Text.Load 读出来的已经换成 Windows 的了，这里直接读文件）
        var table = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(SourceStrings.RepoRoot(), "text", "zh-Hans", "prompt.json")))!;
        string macIntro = table["prompt.persona.intro"]!.GetValue<string>().Replace("{名字}", "团子");
        Assert.Contains(macIntro, mac);
        string expected = mac.Replace(macIntro, Text.OneIn("zh-Hans", "prompt.persona.intro", ("名字", "团子")));
        Assert.Contains("住在用户的 Windows 桌面上", expected);
        Assert.Equal(expected, now);
    }
}
