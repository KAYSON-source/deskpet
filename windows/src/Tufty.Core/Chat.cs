using System.Text.Json.Nodes;
using Tufty.Core.Json;
using static Tufty.Core.Json.SwiftJson;

namespace Tufty.Core;

// 照着 Mac 版 Chat.swift（聊天记录）、LineBook.swift（台词本）翻的存档部分。挑台词、读模型回答的规则 W1.3 再翻

/// 聊天里谁说的
public enum ChatWho { You, Pet }

/// 聊天里的一句（带时间）
public sealed record ChatLine(ChatWho Who, string Text, DateTimeOffset At)
{
    public JsonNode ToJson() => new JsonObject { ["who"] = Raw.Node(Who), ["text"] = Text, ["at"] = SwiftJson.Date(At) };

    public static ChatLine From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new(o.Required("who", Raw.Strict<ChatWho>), o.Required("text", SwiftJson.String), o.Required("at", SwiftJson.Date));
    }
}

/// 一只桌宠的聊天记录（存在它自己的文件夹里，只在本机）
public sealed class ChatLog : Stored
{
    public List<ChatLine> Lines { get; private set; } = [];

    /// 最多留多少句
    public const int Keep = 200;
    /// 你一句最多多少字
    public const int MaxMessage = 200;

    public int Count => Lines.Count;
    public bool IsEmpty => Lines.Count == 0;

    public void Add(ChatWho who, string text, DateTimeOffset at)
    {
        string t = SwiftText.Trim(text);
        if (t.Length == 0) return;
        Lines.Add(new ChatLine(who, t, SwiftJson.Seconds(at)));
        if (Lines.Count > Keep) Lines.RemoveRange(0, Lines.Count - Keep);
    }

    /// 隔了这么久再聊算新的一次：之前的不再带给模型（免得它接着几天前的话说）
    public static readonly TimeSpan FreshAfter = TimeSpan.FromHours(6);

    /// 带给模型的最近几句：只要这一次聊天的（中间隔了很久的不算），最多 limit 句
    public List<VoiceTurn> Recent(DateTimeOffset now, int limit = VoicePrompt.HistoryLimit)
    {
        var output = new List<ChatLine>();
        var later = now;
        for (int i = Lines.Count - 1; i >= 0; i--)
        {
            var l = Lines[i];
            if (later - l.At > FreshAfter || output.Count >= limit) break;
            output.Add(l);
            later = l.At;
        }
        output.Reverse();
        return output.Select(l => new VoiceTurn(l.Who, l.Text)).ToList();
    }

    /// 你打的字整理一下：去首尾空白，太长截短；空的是 null
    public static string? Clean(string raw)
    {
        string t = SwiftText.Trim(raw);
        if (t.Length == 0) return null;
        return SwiftText.Count(t) > MaxMessage ? SwiftText.Prefix(t, MaxMessage) : t;
    }

    public override JsonNode ToJson() => new JsonObject { ["lines"] = SwiftJson.Array(Lines, l => l.ToJson()) };

    public static ChatLog From(JsonNode n) =>
        new() { Lines = SwiftJson.Object(n).Required("lines", x => SwiftJson.List(x, ChatLine.From)) };
}

/// 事件台词本：模型按人设给每只写的台词（每种事几句）
public sealed class LineBook : Stored
{
    /// 事 → 几句台词
    public Dictionary<string, List<string>> Lines = [];
    public DateTimeOffset CreatedAt;
    /// 按什么人设写的
    public string Fingerprint = "";
    /// 谁写的
    public string Author = "";

    public int Count => Lines.Values.Sum(l => l.Count);

    /// 每种事最多留几句、一句最长多少字（气泡放得下）
    public const int MaxPerKey = 6;
    public static int MaxLength => MaxLengthFor(Text.Language);
    /// 一句最长多少字，按语言分（英语字母多：中 30 / 韩 40 / 英 80，和 Mac 一样）
    public static int MaxLengthFor(string language) => language == "en" ? 80 : language == "ko" ? 40 : 30;
    /// 用哪种语言写的（null = 中文，多语言之前写的都是中文）。和现在的语言不一样就不用，换语言后重写
    public string? Language;
    /// 写好多久以后该重写（3 天一本；人设变了马上重写）
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(3);
    /// 多久以后就不用了（重写一直失败时退回内置台词）
    public static readonly TimeSpan ExpireAfter = TimeSpan.FromDays(7);
    /// 至少要有几种事有台词才算写成了
    public const int MinKeys = 8;

    public LineBook() { }

    /// language 不给 = 现在的语言（中文记成 null，和以前的存档一样）
    public LineBook(Dictionary<string, List<string>> lines, DateTimeOffset createdAt, string fingerprint, string author,
                    string? language = "")
    {
        Lines = lines; CreatedAt = createdAt; Fingerprint = fingerprint; Author = author;
        Language = language == "" ? (Text.Language == Text.Base ? null : Text.Language) : language;
    }

    public bool NeedsRefresh(DateTimeOffset now, string fingerprint) =>
        fingerprint != Fingerprint || now - CreatedAt > RefreshAfter || now < CreatedAt;

    /// 能不能用：是这种语言写的（language 是 null = 现在的语言）、没过期
    public bool IsUsable(DateTimeOffset now, string? language = null) =>
        (Language ?? Text.Base) == (language ?? Text.Language)
        && now - CreatedAt < ExpireAfter && now >= CreatedAt.AddSeconds(-60);

    /// 发生这件事时挑一句、填好占位符。没有能用的（没写这种事、要的值没有、不让带具体内容）就是 null → 用内置台词。
    /// 同一次派出去的几只按 cue 错开；avoid = 上次说的那句，尽量不重样
    public string? Pick(LineKey key, Cue cue, IReadOnlyDictionary<LinePlaceholder, string> values, bool details, string? avoid = null)
    {
        var usable = (Lines.GetValueOrDefault(Raw.Of(key)) ?? [])
            .Where(line => PlaceholdersIn(line).All(p => values.ContainsKey(p) && (details || !p.IsDetail()))).ToList();
        if (usable.Count == 0) return null;
        int i = (cue.Seed + cue.Index) % usable.Count;
        if (usable.Count > 1 && Fill(usable[i], values) == avoid) i = (i + 1) % usable.Count;
        return Fill(usable[i], values);
    }

    public static string Fill(string line, IReadOnlyDictionary<LinePlaceholder, string> values)
    {
        foreach (var p in Enum.GetValues<LinePlaceholder>())
            if (values.TryGetValue(p, out var v)) line = line.Replace(p.Token(), v);
        return line;
    }

    public static List<LinePlaceholder> PlaceholdersIn(string line) =>
        Enum.GetValues<LinePlaceholder>().Where(p => line.Contains(p.Token(), StringComparison.Ordinal)).ToList();

    // MARK: 读模型写的

    /// 读模型的回答（JSON：事 → 一组台词）。前后有别的字也能找出来；不合格的句子丢掉。写成的种类太少就是 null
    public static Dictionary<string, List<string>>? Parse(string text, bool details)
    {
        int start = text.IndexOf('{'), end = text.LastIndexOf('}');
        if (start < 0 || end < 0 || start >= end) return null;
        JsonObject obj;
        try
        {
            if (JsonNode.Parse(text[start..(end + 1)]) is not JsonObject o) return null;
            obj = o;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException or InvalidOperationException) { return null; }
        var output = new Dictionary<string, List<string>>();
        foreach (var key in Enum.GetValues<LineKey>())
        {
            if (obj[Raw.Of(key)] is not JsonArray raw) continue;
            var seen = new HashSet<string>();
            var good = raw
                .Select(x => x is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.String ? Clean(v.GetValue<string>(), key, details) : null)
                .OfType<string>().Where(seen.Add).Take(MaxPerKey).ToList();
            if (good.Count > 0) output[Raw.Of(key)] = good;
        }
        return output.Count >= MinKeys ? output : null;
    }

    /// 一句台词合不合格：去引号空白；一行、不太长不太短；只用这件事允许的占位符（具体内容的要设置里打开）；
    /// 不能有别的 {…}、Markdown
    public static string? Clean(string raw, LineKey key, bool details)
    {
        string s = SwiftText.StripQuotes(SwiftText.Trim(raw), trimInside: true);
        int n = SwiftText.Count(s);
        if (n < 2 || n > MaxLength || s.Contains('\n')) return null;
        if (s.Contains("**") || s.StartsWith('-') || s.StartsWith('#')) return null;
        string rest = s;
        foreach (var p in PlaceholdersIn(s))
        {
            if (!key.Placeholders().Contains(p) || !(details || !p.IsDetail())) return null;
            rest = rest.Replace(p.Token(), "");
        }
        if (rest.Contains('{') || rest.Contains('}')) return null;
        return s;
    }

    /// 人设的「指纹」：这些变了就该重写（FNV-1a，和 Mac 版算出来的一样）
    public static string MakeFingerprint(string name, PetPersonality personality, PetPersona persona, bool details)
    {
        var p = persona.Cleaned();
        string text = string.Join("\u001F", name, Raw.Of(personality), p.Nickname, string.Join("|", p.Catchphrases), p.Style,
                                  p.Relationship, string.Join("|", p.Examples), details ? "1" : "0")
                      + (Text.Language == Text.Base ? "" : "\u001F" + Text.Language);   // 换了语言要重写（中文的和以前一样）
        ulong h = 0xcbf29ce484222325;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text)) h = unchecked((h ^ b) * 0x100000001b3);
        return h.ToString("x");
    }

    public override JsonNode ToJson()
    {
        var o = new JsonObject
        {
            ["lines"] = new JsonObject(Lines.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)SwiftJson.Array(p.Value, s => JsonValue.Create(s))))),
            ["createdAt"] = SwiftJson.Date(CreatedAt),
            ["fingerprint"] = Fingerprint,
            ["author"] = Author,
        };
        if (Language is { } l) o["language"] = l;
        return o;
    }

    public static LineBook From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new LineBook
        {
            Lines = o.Required("lines", x => SwiftJson.Dict(x, y => SwiftJson.List(y, SwiftJson.String))),
            CreatedAt = o.Required("createdAt", SwiftJson.Date),
            Fingerprint = o.Required("fingerprint", SwiftJson.String),
            Author = o.Required("author", SwiftJson.String),
            Language = o.StrictRef("language", SwiftJson.String),
        };
    }
}
