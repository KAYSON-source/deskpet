using System.Text.Json.Nodes;

namespace Tufty.Core.Tests;

/// 多语言（L2 起）在 Windows 这边：别的语言的文字表打包进程序了、单复数、选语言的规则、设置里存语言。
/// 文字表内容本身（键对得上、占位符一样、英语里没有中文）是同一份数据，Mac 的 LanguageTests 查过
public class LanguageTests
{
    [Fact]
    public void EnglishExists()
    {
        Assert.Contains("en", Text.Available);
        var en = Text.Load("en");
        var zh = Text.Load(Text.Base);
        Assert.Empty(zh.Keys.Except(en.Keys));
    }

    [Fact]
    public void PluralFill()
    {
        Assert.Equal("1 pet", Text.Fill("{个数} {个数|pet|pets}", ("个数", "1")));
        Assert.Equal("3 pets", Text.Fill("{个数} {个数|pet|pets}", ("个数", "3")));
        Assert.Equal("0 pets", Text.Fill("{个数} {个数|pet|pets}", ("个数", "0")));
        Assert.Equal("is 1 — Dango", Text.Fill("{个数|is|are} {个数} — {名字}", ("个数", "1"), ("名字", "Dango")));
        Assert.Equal("1只", Text.Fill("{个数}只", ("个数", "1")));
    }

    [Fact]
    public void ResolveLanguage()
    {
        string[] all = ["zh-Hans", "ko", "en"];
        Assert.Equal("zh-Hans", Text.Resolve(null, "zh-Hans-KR", all));
        Assert.Equal("zh-Hans", Text.Resolve(null, "zh-Hant-TW", all));
        Assert.Equal("ko", Text.Resolve(null, "ko-KR", all));
        Assert.Equal("en", Text.Resolve(null, "ja-JP", all));
        Assert.Equal("en", Text.Resolve(null, "en-US", all));
        Assert.Equal("en", Text.Resolve(null, "ko-KR", ["zh-Hans", "en"]));
        Assert.Equal("en", Text.Resolve("en", "zh-Hans", all));
        Assert.Equal("zh-Hans", Text.Resolve("fr", "zh-Hans", all));
    }

    [Fact]
    public void SettingsKeepLanguage()
    {
        var s = new AppSettings();
        Assert.Null(s.Language);
        s.Language = "en";
        Assert.Equal("en", AppSettings.From(JsonNode.Parse(s.ToJson().ToJsonString())!).Language);
        Assert.Null(AppSettings.From(JsonNode.Parse("{}")!).Language);
    }

    [Fact]
    public void HangulNames()
    {
        Assert.Equal("모찌가 배고파", Text.Fill("{名字:이/가} 배고파", ("名字", "모찌")));
        Assert.Equal("사장님이 배고파", Text.Fill("{名字:이/가} 배고파", ("名字", "사장님")));
        Assert.Equal("모찌는", Text.Fill("{名字:은/는}", ("名字", "모찌")));
        Assert.Equal("곰을", Text.Fill("{名字:을/를}", ("名字", "곰")));
        Assert.Equal("모찌와", Text.Fill("{名字:과/와}", ("名字", "모찌")));
        Assert.Equal("민준아", Text.Fill("{名字:아/야}", ("名字", "민준")));
        Assert.Equal("지우야", Text.Fill("{名字:아/야}", ("名字", "지우")));
        Assert.Equal("모찌예요", Text.Fill("{名字:이에요/예요}", ("名字", "모찌")));
    }

    [Fact]
    public void RieulAndEuro()
    {
        Assert.Equal("로", Josa.Pick("서울", "으로/로"));
        Assert.Equal("으로", Josa.Pick("집", "으로/로"));
        Assert.Equal("로", Josa.Pick("모찌", "으로/로"));
        Assert.Equal("이", Josa.Pick("서울", "이/가"));
    }

    [Fact]
    public void OtherNames()
    {
        Assert.Equal("이", Josa.Pick("Sam", "이/가"));
        Assert.Equal("가", Josa.Pick("Mike", "이/가"));
        Assert.Equal("로", Josa.Pick("Bill", "으로/로"));
        Assert.Equal("은", Josa.Pick("ytl", "은/는"));
        Assert.Equal("는", Josa.Pick("Dango", "은/는"));
        Assert.Equal("가", Josa.Pick("桌宠 2", "이/가"));
        Assert.Equal("이", Josa.Pick("No.3", "이/가"));
        Assert.Equal("가", Josa.Pick("모찌!", "이/가"));
        Assert.Equal("이(가)", Josa.Pick("我的桌宠", "이/가"));
        Assert.Equal("(으)로", Josa.Pick("阿呆", "으로/로"));
        Assert.Equal("을(를)", Josa.Pick("", "을/를"));
    }

    [Fact]
    public void PluralAndJosaTogether()
    {
        Assert.Equal("모찌가 3개", Text.Fill("{名字:이/가} {个数}개", ("名字", "모찌"), ("个数", "3")));
        Assert.Equal("곰 곰이", Text.Fill("{名字} {名字:이/가}", ("名字", "곰")));
    }
}
