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

    public override JsonNode ToJson() => new JsonObject
    {
        ["lines"] = new JsonObject(Lines.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)SwiftJson.Array(p.Value, s => JsonValue.Create(s))))),
        ["createdAt"] = SwiftJson.Date(CreatedAt),
        ["fingerprint"] = Fingerprint,
        ["author"] = Author,
    };

    public static LineBook From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new LineBook
        {
            Lines = o.Required("lines", x => SwiftJson.Dict(x, y => SwiftJson.List(y, SwiftJson.String))),
            CreatedAt = o.Required("createdAt", SwiftJson.Date),
            Fingerprint = o.Required("fingerprint", SwiftJson.String),
            Author = o.Required("author", SwiftJson.String),
        };
    }
}
