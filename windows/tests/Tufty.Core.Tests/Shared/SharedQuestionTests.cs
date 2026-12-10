using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json.Nodes;

namespace Tufty.Core.Tests.Shared;

/// 共用测试题：windows/shared-tests/questions 里的题，Windows 版算出来的必须和 answers 里 Mac 版算出来的一字不差。
/// 答案由 Mac 版的代码算（GitHub 上的 macOS 电脑跑 mac-runner），见 windows/shared-tests/README.md
public class SharedQuestionTests
{
    public static TheoryData<string> Areas => ["brain", "dispatch", "pomodoro", "text"];

    static string Folder => Path.Combine(SourceStrings.RepoRoot(), "windows", "shared-tests");

    [Theory]
    [MemberData(nameof(Areas))]
    public void SameAnswersAsMac(string area)
    {
        var questions = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, "questions", area + ".json")))!;
        var cases = questions["cases"]!.AsArray();
        string mine = Runners.Run(area, cases);

        // Windows 算出来的放一份在测试输出里，对不上时好比较
        string outDir = Path.Combine(AppContext.BaseDirectory, "shared-answers");
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, area + ".txt"), mine, new UTF8Encoding(false));

        string answerFile = Path.Combine(Folder, "answers", area + ".txt");
        Assert.True(File.Exists(answerFile), $"还没有 Mac 算的答案：{answerFile}");
        var mac = Sheet.Split(ToWindowsWording(File.ReadAllText(answerFile).Replace("\r\n", "\n")));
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

    /// Mac 的答案先换成 Windows 的叫法（废纸篓 → 回收站这几处，见 MacTextTests.WindowsWording），其余一个字都不许差
    static string ToWindowsWording(string macAnswers)
    {
        foreach (var (win, mac) in MacTextTests.WindowsWording)
        {
            var w = Regex.Split(win, @"\{[^{}]*\}");
            var m = Regex.Split(mac, @"\{[^{}]*\}");
            Assert.Equal(w.Length, m.Length);
            for (int i = 0; i < w.Length; i++)
                if (w[i] != m[i] && m[i].Length > 0) macAnswers = macAnswers.Replace(Answer.Str(m[i]), Answer.Str(w[i]));
        }
        return macAnswers;
    }

    [Fact]
    public void WindowsWordingOnlyChangesThoseWords()
    {
        Assert.Equal("say|嗝~ 吃掉了 3 个文件\\n(回收站里还能找回)|4", ToWindowsWording("say|嗝~ 吃掉了 3 个文件\\n(废纸篓里还能找回)|4"));
        Assert.Equal("say|下载好了!|2.8", ToWindowsWording("say|下载好了!|2.8"));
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
