using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json.Nodes;

namespace Tufty.Core.Tests.Shared;

/// 共用测试题：windows/shared-tests/questions 里的题，Windows 版算出来的必须和 answers 里 Mac 版算出来的一字不差。
/// 答案由 Mac 版的代码算（GitHub 上的 macOS 电脑跑 mac-runner），见 windows/shared-tests/README.md
public class SharedQuestionTests
{
    /// 每一类题，三种语言各做一遍（W1.6：Mac 用 TUFTY_LANG 各算一套答案，放在 answers/<语言>/）
    public static TheoryData<string, string> Areas
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var language in Text.All)
                foreach (var area in new[] { "brain", "dispatch", "pomodoro", "text" }) data.Add(area, language);
            return data;
        }
    }

    static string Folder => Path.Combine(SourceStrings.RepoRoot(), "windows", "shared-tests");

    [Theory]
    [MemberData(nameof(Areas))]
    public void SameAnswersAsMac(string area, string language)
    {
        var questions = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, "questions", area + ".json")))!;
        var cases = questions["cases"]!.AsArray();
        string mine;
        using (Text.Scoped(language)) mine = Runners.Run(area, cases);

        // Windows 算出来的放一份在测试输出里，对不上时好比较
        string outDir = Path.Combine(AppContext.BaseDirectory, "shared-answers", language);
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, area + ".txt"), mine, new UTF8Encoding(false));

        string answerFile = Path.Combine(Folder, "answers", language, area + ".txt");
        Assert.True(File.Exists(answerFile), $"还没有 Mac 算的答案：{answerFile}");
        var mac = Sheet.Split(ToWindowsWording(File.ReadAllText(answerFile).Replace("\r\n", "\n"), language));
        var win = Sheet.Split(mine);

        var problems = new List<string>();
        foreach (var c in cases)
        {
            string name = c!["name"]!.GetValue<string>();
            if (!mac.TryGetValue(name, out var expected)) { problems.Add($"「{name}」Mac 答案里没有这道题（题目改了、答案没重新算？）"); continue; }
            var actual = win[name];
            int n = Math.Max(expected.Count, actual.Count);
            for (int i = 0; i < n; i++)
            {
                string? e = i < expected.Count ? expected[i] : null, a = i < actual.Count ? actual[i] : null;
                if (e == a) continue;
                var before = i > 0 ? actual[Math.Max(0, i - 3)..Math.Min(i, actual.Count)] : [];
                problems.Add($"「{name}」第 {i + 1} 行不一样\n    前面：{string.Join("\n          ", before)}\n" +
                             $"    Mac：    {e ?? "（没有了）"}\n    Windows：{a ?? "（没有了）"}");
                break;
            }
        }
        foreach (var extra in mac.Keys.Except(cases.Select(c => c!["name"]!.GetValue<string>())))
            problems.Add($"「{extra}」只在 Mac 答案里有（题目删了、答案没重新算？）");

        Assert.True(problems.Count == 0, $"{area}：{problems.Count} 道题和 Mac 不一样\n\n" + string.Join("\n\n", problems.Take(8)));
    }

    /// Mac 的答案先换成 Windows 的叫法（文字表里「键@windows」那几句：废纸篓 → 回收站、Mac 桌面 → Windows 桌面……），
    /// 其余一个字都不许差。按句子里占位符隔开的一段段换，只换真的不一样的段
    static string ToWindowsWording(string macAnswers, string language = Text.Base)
    {
        foreach (var (mac, win) in PlatformPairs(language))
        {
            var w = Regex.Split(win, @"\{[^{}]*\}");
            var m = Regex.Split(mac, @"\{[^{}]*\}");
            Assert.Equal(w.Length, m.Length);
            for (int i = 0; i < w.Length; i++)
                if (w[i] != m[i] && m[i].Length > 0) macAnswers = macAnswers.Replace(Answer.Str(m[i]), Answer.Str(w[i]));
        }
        return macAnswers;
    }

    /// 一种语言的文字表里所有 (Mac 的说法, Windows 的说法)。直接读 text/<语言>/*.json（程序读出来的已经换成 Windows 的了）
    static List<(string Mac, string Windows)> PlatformPairs(string language)
    {
        var all = new Dictionary<string, string>();
        foreach (var f in Directory.GetFiles(Path.Combine(SourceStrings.RepoRoot(), "text", language), "*.json"))
            foreach (var (k, v) in (JsonObject)JsonNode.Parse(File.ReadAllText(f))!)
                if (v is JsonValue) all[k] = v.GetValue<string>();
        return all.Where(kv => kv.Key.EndsWith("@windows"))
            .Select(kv => (all[kv.Key[..^"@windows".Length]], kv.Value)).ToList();
    }

    [Fact]
    public void WindowsWordingOnlyChangesThoseWords()
    {
        Assert.Equal("say|嗝~ 吃掉了 3 个文件\\n(回收站里还能找回)|4", ToWindowsWording("say|嗝~ 吃掉了 3 个文件\\n(废纸篓里还能找回)|4"));
        Assert.Equal("say|下载好了!|2.8", ToWindowsWording("say|下载好了!|2.8"));
        Assert.Equal("say|Burp~ I ate 1 file\\n(It’s still in the Recycle Bin)|4",
                     ToWindowsWording("say|Burp~ I ate 1 file\\n(It’s still in the Trash)|4", "en"));
        Assert.Equal("x|你是桌面宠物「团子」，住在用户的 Windows 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。",
                     ToWindowsWording("x|你是桌面宠物「团子」，住在用户的 Mac 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。"));
        Assert.Equal("x|I'm on a Mac desktop", ToWindowsWording("x|I'm on a Mac desktop", "en"));   // 只换整段，不乱换单个词
    }

    /// 题目要真的考到东西：每一类都有不少题，大脑的题里各种操作、各种模式、各种台词都出现过
    [Fact]
    public void QuestionsCoverEnough()
    {
        string Read(string area) => File.ReadAllText(Path.Combine(Folder, "questions", area + ".json"));
        int Count(string area) => JsonNode.Parse(Read(area))!["cases"]!.AsArray().Count;
        Assert.True(Count("brain") >= 80);
        Assert.True(Count("dispatch") >= 20);
        Assert.True(Count("pomodoro") >= 20);
        Assert.True(Count("text") >= 10);

        string brain = Runners.Run("brain", JsonNode.Parse(Read("brain"))!["cases"]!.AsArray());
        foreach (var mode in Enum.GetValues<PetMode>())
            Assert.Matches($"[ =]{Answer.Name(mode)} ", brain);
        foreach (var effect in new[] { "say|", "asis|", "burst|", "squash|", "hop|", "jump|", "undock", "chooseDockSide", "hideBubble", "reveal|" })
            Assert.Contains(effect, brain);
        foreach (var prop in new[] { "prop=fan", "prop=sign(", "prop=file(", "prop=keyboard", "prop=book" })
            Assert.Contains(prop, brain);
        Assert.Contains("snuggling=true", brain);
        Assert.Contains("listening=true", brain);
        Assert.Contains("fetching=true", brain);
        Assert.Matches(@"nap=\d", brain);
    }

    [Fact]
    public void NumbersAreWrittenTheSameWay()
    {
        Assert.Equal("0", Answer.Num(0));
        Assert.Equal("0", Answer.Num(-0.0));
        Assert.Equal("1", Answer.Num(1));
        Assert.Equal("-2.5", Answer.Num(-2.5));
        Assert.Equal("0.1", Answer.Num(0.1));
        Assert.Equal("0.016666666666666666", Answer.Num(1.0 / 60));
        Assert.Equal("0.00001", Answer.Num(1e-5));
        Assert.Equal("0.000000123", Answer.Num(1.23e-7));
        Assert.Equal("100000000000000000000", Answer.Num(1e20));
        Assert.Equal("1800000000", Answer.Num(1_800_000_000));
        Assert.Equal("123.456", Answer.Num(123.456));
        Assert.Equal("a\\nb\\\\c\\t", Answer.Str("a\nb\\c\t"));
    }
}
