using Tufty.Core;
using Xunit;

namespace Tufty.Core.Tests;

/// 会说话的「嘴」：假模型、Key 的整理、出错的说法（照着 Mac 版 VoiceEngineTests.swift）。不调用真的 Claude
public class VoiceEngineTests
{
    static readonly List<VoiceTurn> Turns = [new(ChatWho.You, "在吗")];

    /// 假模型：一个字一个字地吐、最后报用了多少；让它出错就报错
    [Fact]
    public async Task FakeEngine()
    {
        var e = new FakeVoiceEngine(delay: 0);
        int pieces = 0;
        var text = "";
        var usage = new VoiceUsage();
        await foreach (var ev in e.Reply("", [new VoiceTurn(ChatWho.You, "今天好累\n在吗")]))
        {
            switch (ev)
            {
                case VoiceEvent.Text t: pieces++; text += t.Value; break;
                case VoiceEvent.Usage u: usage = u.Value; break;
            }
        }
        Assert.Equal("（假模型）收到：在吗", text);
        Assert.Equal(text.Length, pieces);
        Assert.Equal(1200, usage.Input);
        var bad = new FakeVoiceEngine(delay: 0, failWith: new VoiceError(VoiceErrorKind.BadKey));
        var err = await Assert.ThrowsAsync<VoiceError>(() => bad.Complete("", Turns));
        Assert.Equal(VoiceErrorKind.BadKey, err.Kind);
        // 最后一行太长：只取前 12 个字（表情算一个）
        Assert.Equal("（假模型）收到：一二三四五六七八九十😀二", FakeVoiceEngine.Answer([new(ChatWho.You, "一二三四五六七八九十😀二三四")]));
        // 末尾空行不算
        Assert.Equal("（假模型）收到：在吗", FakeVoiceEngine.Answer([new(ChatWho.You, "在吗\n")]));
    }

    /// 等它说完：整句 + 用量加起来
    [Fact]
    public async Task CompleteJoinsTextAndUsage()
    {
        var r = await new FakeVoiceEngine(delay: 0, usage: new VoiceUsage(10, 2, 3, 4)).Complete("", Turns);
        Assert.Equal("（假模型）收到：在吗", r.Text);
        Assert.Equal(new VoiceUsage(10, 2, 3, 4), r.Usage);
    }

    /// 停下：说到一半取消就不再吐字
    [Fact]
    public async Task CancelStops()
    {
        using var cts = new CancellationTokenSource();
        var e = new FakeVoiceEngine(delay: 0.01);
        var got = "";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var ev in e.Reply("", Turns, cts.Token))
                if (ev is VoiceEvent.Text t) { got += t.Value; if (got.Length == 3) cts.Cancel(); }
        });
        Assert.Equal(3, got.Length);
    }

    /// Key：显示时只露头尾；粘贴进来的整理一下，不像 Key 的不收
    [Fact]
    public void KeyMaskAndClean()
    {
        Assert.Equal("sk-ant-…1a2b", KeyMask.Mask("sk-ant-api03-abcdefghijklmnop-1a2b"));
        Assert.Equal("abcd…mnop", KeyMask.Mask("abcdefghijklmnop"));
        Assert.Equal(Text.One("engine.key.saved"), KeyMask.Mask("short"));
        Assert.Equal("sk-ant-api03-abcdefghijklmnop", KeyMask.Clean("  sk-ant-api03-abcdefghij\n klmnop "));
        Assert.Null(KeyMask.Clean("短"));
        Assert.Null(KeyMask.Clean("这不是钥匙这不是钥匙这不是钥匙这不是钥匙"));
        Assert.Null(KeyMask.Clean(new string('a', 301)));
        IKeyStore m = new MemoryKeyStore();
        Assert.Null(m.Read());
        Assert.True(m.Save("sk-ant-api03-abcdefghijklmnop"));
        Assert.Equal("sk-ant-…mnop", m.Masked());
        m.Delete();
        Assert.Null(m.Read());
        Assert.Null(m.Masked());
    }

    /// 出错给你看的原因：从文字表来；服务器的错带代码和原因
    [Fact]
    public void ErrorWording()
    {
        Assert.Equal(Text.One("engine.error.no_key"), new VoiceError(VoiceErrorKind.NoKey).Why);
        Assert.Equal(Text.One("engine.error.offline"), new VoiceError(VoiceErrorKind.Offline).Why);
        Assert.Equal("到上限了", VoiceError.Unavailable("到上限了").Why);
        Assert.Equal(Text.One("engine.error.server", ("代码", "500")), VoiceError.Server(500, "").Why);
        Assert.Contains("坏了", VoiceError.Server(502, "坏了").Why);
        Assert.Contains("502", VoiceError.Server(502, "坏了").Why);
    }

    /// 假台词本：读得出来，不合格的那句被丢掉
    [Fact]
    public async Task FakeBookParses()
    {
        var r = await new FakeVoiceEngine(delay: 0).Write("", "", null);
        var lines = LineBook.Parse(r.Text, details: false);
        Assert.NotNull(lines);
        Assert.Equal(Enum.GetValues<LineKey>().Length - 1, lines!.Count);          // 只有带 {文件名} 的下载那种没有能用的
        Assert.Equal(["（假台词本）只剩 {电量} 了"], lines["batteryLow"]);
        Assert.Equal(["（假台词本）{文件名} 到了"], LineBook.Parse(r.Text, details: true)!["downloaded"]);
    }
}

/// 文字表里 Mac 写法的日期格式
public class SwiftDateTests
{
    static readonly DateTimeOffset Mon = new(2026, 12, 14, 9, 5, 0, TimeSpan.Zero);

    [Fact]
    public void Patterns()
    {
        Assert.Equal("dddd HH:mm", SwiftDate.Pattern("EEEE HH:mm"));
        Assert.Equal("dddd h:mm tt", SwiftDate.Pattern("EEEE h:mm a"));
        Assert.Equal("'today at' h:mm tt", SwiftDate.Pattern("'today at' h:mm a"));
        Assert.Equal("M'월' d'일'", SwiftDate.Pattern("M'월' d'일'"));
        Assert.Equal("%d", SwiftDate.Pattern("d"));
        Assert.Equal("ddd", SwiftDate.Pattern("EEE"));
    }

    [Fact]
    public void Formats()
    {
        Assert.Equal("星期一 09:05", SwiftDate.Format(Mon, "EEEE HH:mm", "zh-CN"));
        Assert.Equal("Monday 9:05 AM", SwiftDate.Format(Mon, "EEEE h:mm a", "en"));
        Assert.Equal("월요일 오전 9:05", SwiftDate.Format(Mon, "EEEE a h:mm", "ko"));
        Assert.Equal("12月14日", SwiftDate.Format(Mon, "M月d日", "zh-Hans"));
        Assert.Equal("today at 9:05 AM", SwiftDate.Format(Mon, "'today at' h:mm a", "en"));
    }
}
