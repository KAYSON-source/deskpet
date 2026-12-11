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
}
