using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tufty.Core;

// 会说话的「嘴」：给它人设（system）和聊天记录，它一个字一个字地吐回答。
// Claude（用你的 API Key 联网）、本机模型（只有 Copilot+ 电脑上有）、假模型（自测、数据副本用，不花钱）。
// 对应 Mac 版 PetVoice/VoiceEngine.swift

/// 吐出来的东西：一小段字，或者这次用了多少 token
public abstract record VoiceEvent
{
    public sealed record Text(string Value) : VoiceEvent;
    public sealed record Usage(VoiceUsage Value) : VoiceEvent;
}

public enum VoiceErrorKind { NoKey, BadKey, NoCredit, RateLimited, Overloaded, Refused, Offline, Timeout, Unavailable, Server }

/// 出错了（一律退回内置台词，设置页「试一试」时把原因告诉你）
public sealed class VoiceError : Exception
{
    public VoiceErrorKind Kind { get; }
    public int Code { get; }
    /// Unavailable 的原因 / Server 的说明
    public string Detail { get; }

    public VoiceError(VoiceErrorKind kind, int code = 0, string detail = "") : base(kind.ToString())
    {
        Kind = kind; Code = code; Detail = detail;
    }

    public static VoiceError Server(int code, string detail) => new(VoiceErrorKind.Server, code, detail);
    public static VoiceError Unavailable(string why) => new(VoiceErrorKind.Unavailable, 0, why);

    /// 给你看的原因
    public string Why => Kind switch
    {
        VoiceErrorKind.NoKey => Core.Text.One("engine.error.no_key"),
        VoiceErrorKind.BadKey => Core.Text.One("engine.error.bad_key"),
        VoiceErrorKind.NoCredit => Core.Text.One("engine.error.no_credit"),
        VoiceErrorKind.RateLimited => Core.Text.One("engine.error.rate_limited"),
        VoiceErrorKind.Overloaded => Core.Text.One("engine.error.overloaded"),
        VoiceErrorKind.Refused => Core.Text.One("engine.error.refused"),
        VoiceErrorKind.Offline => Core.Text.One("engine.error.offline"),
        VoiceErrorKind.Timeout => Core.Text.One("engine.error.timeout"),
        VoiceErrorKind.Unavailable => Detail,
        _ => Detail.Length == 0 ? Core.Text.One("engine.error.server", ("代码", Code.ToString()))
                                : Core.Text.One("engine.error.server.detail", ("代码", Code.ToString()), ("原因", Detail)),
    };

    public bool Same(VoiceError o) => Kind == o.Kind && Code == o.Code && Detail == o.Detail;
}

/// 一张嘴
public interface IVoiceEngine
{
    /// system = 人设和说话规则（VoicePrompt.System）；turns = 聊天记录，最后一句是你说的（VoicePrompt.Chat）
    IAsyncEnumerable<VoiceEvent> Reply(string system, IReadOnlyList<VoiceTurn> turns, CancellationToken ct = default);

    /// 写一段东西（台词本）：一次给全。schema = 要的 JSON 格式（Claude 用结构化输出保证格式）
    Task<(string Text, VoiceUsage Usage)> Write(string system, string prompt, string? schema, CancellationToken ct = default);
}

public static class VoiceEngineExt
{
    /// 等它说完：整句话 + 用了多少
    public static async Task<(string Text, VoiceUsage Usage)> Complete(this IVoiceEngine e, string system, IReadOnlyList<VoiceTurn> turns,
                                                                       CancellationToken ct = default)
    {
        var text = new System.Text.StringBuilder();
        var usage = new VoiceUsage();
        await foreach (var ev in e.Reply(system, turns, ct))
        {
            switch (ev)
            {
                case VoiceEvent.Text t: text.Append(t.Value); break;
                case VoiceEvent.Usage u: usage += u.Value; break;
            }
        }
        return (text.ToString(), usage);
    }
}

/// 假模型（自测、数据副本用）：不联网、不花钱，回答固定，一个字一个字地吐
public sealed class FakeVoiceEngine(double delay = 0.03, VoiceUsage? usage = null, VoiceError? failWith = null) : IVoiceEngine
{
    public double Delay { get; } = delay;
    public VoiceUsage UsageEach { get; } = usage ?? new VoiceUsage(1200, 60);
    public VoiceError? FailWith { get; } = failWith;

    /// 它会怎么回答（自测拿来对）
    public static string Answer(IReadOnlyList<VoiceTurn> turns)
    {
        var last = turns.Count == 0 ? "" : turns[^1].Text;
        var parts = last.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var said = parts.Length == 0 ? "" : parts[^1];
        return "（假模型）收到：" + string.Concat(Graphemes(said).Take(12));
    }

    /// 一个一个「字」（表情、带声调的字母算一个）
    public static IEnumerable<string> Graphemes(string s)
    {
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) yield return e.GetTextElement();
    }

    /// 假台词本：每种事几句，有几句带占位符，还混了一句不合格的（自测检查会被丢掉）
    public static string Book()
    {
        var obj = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var k in Enum.GetValues<LineKey>())
        {
            var raw = Json.Raw.Of(k);
            obj[raw] = [$"（假台词本）{raw} 一", $"（假台词本）{raw} 二"];
        }
        obj["batteryLow"] = ["（假台词本）只剩 {电量} 了", "（假台词本）{密码}"];
        obj["meetingSoon"] = ["（假台词本）{时间} 开「{会议}」", "（假台词本）{时间} 有会"];
        obj["downloaded"] = ["（假台词本）{文件名} 到了"];
        obj["gameOpened"] = ["（假台词本）在玩 {App} 呀", "（假台词本）玩游戏呢"];
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public async Task<(string Text, VoiceUsage Usage)> Write(string system, string prompt, string? schema, CancellationToken ct = default)
    {
        if (FailWith is { } f) throw f;
        if (Delay > 0) await Task.Delay(TimeSpan.FromSeconds(Delay * 10), ct);
        return (Book(), new VoiceUsage(1500, 1800));
    }

    public async IAsyncEnumerable<VoiceEvent> Reply(string system, IReadOnlyList<VoiceTurn> turns,
                                                    [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (FailWith is { } f) throw f;
        foreach (var r in Graphemes(Answer(turns)))
        {
            if (Delay > 0) await Task.Delay(TimeSpan.FromSeconds(Delay), ct);
            ct.ThrowIfCancellationRequested();
            yield return new VoiceEvent.Text(r);
        }
        yield return new VoiceEvent.Usage(UsageEach);
    }
}

// API Key 存在哪：Windows 凭据管理器（只存在这台电脑上这个用户名下，不写进设置文件）。
// 自测、数据副本用内存里的（不碰你的凭据）

public interface IKeyStore
{
    string? Read();
    bool Save(string key);
    void Delete();
    /// 设置页显示用：「sk-ant-…1a2b」；null = 没存
    string? Masked() => Read() is { } k ? KeyMask.Mask(k) : null;
}

public static class KeyMask
{
    public static string Mask(string key)
    {
        var k = key.Trim();
        if (k.Length <= 12) return Core.Text.One("engine.key.saved");
        var head = k.StartsWith("sk-ant-", StringComparison.Ordinal) ? "sk-ant-" : k[..4];
        return head + "…" + k[^4..];
    }

    /// 粘贴进来的 Key 整理一下：去空白、换行；看起来不像 Key 就是 null
    public static string? Clean(string raw)
    {
        var k = new string(raw.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (k.Length < 20 || k.Length > 300 || k.Any(c => c > 127)) return null;
        return k;
    }
}

/// 内存里的（自测、数据副本）
public sealed class MemoryKeyStore(string? key = null) : IKeyStore
{
    string? key = key;
    public string? Read() => key;
    public bool Save(string k) { key = k; return true; }
    public void Delete() => key = null;
}
