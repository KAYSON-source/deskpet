using System.Text.Json.Nodes;

namespace Tufty.Core.Json;

/// 枚举在存档里的写法：和 Mac 版 Swift 枚举的 rawValue 一样，是小写开头的英文名
/// （C# 的 ShortBreak ↔ 存档里的 "shortBreak"）
public static class Raw
{
    public static string Of<T>(T value) where T : struct, Enum
    {
        string s = value.ToString();
        return char.ToLowerInvariant(s[0]) + s[1..];
    }

    public static T? Parse<T>(string raw) where T : struct, Enum
    {
        foreach (T v in Enum.GetValues<T>())
            if (Of(v) == raw) return v;
        return null;
    }

    public static JsonNode Node<T>(T value) where T : struct, Enum => JsonValue.Create(Of(value));

    /// 必须认得（Swift 合成的枚举解码）：不认识的值 → 读不出来
    public static T Strict<T>(JsonNode n) where T : struct, Enum =>
        Parse<T>(SwiftJson.String(n)) ?? throw new SwiftJson.DecodeException($"不认识的 {typeof(T).Name}");

    /// 不认识的值按 fallback（Mac 版自己写了 init(from:) 的那几种）；不是文字还是读不出来
    public static T Or<T>(JsonNode n, T fallback) where T : struct, Enum => Parse<T>(SwiftJson.String(n)) ?? fallback;
}
