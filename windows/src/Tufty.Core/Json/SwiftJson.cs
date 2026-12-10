using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tufty.Core.Json;

/// 读写和 Mac 版一模一样的 JSON。
///
/// Mac 版用 Swift 的 JSONEncoder / JSONDecoder（日期按 ISO 8601、键按字母排、缩进），这里照着它的规矩：
/// - 日期：「2026-12-10T08:00:00Z」，只精确到秒（Mac 读不了带小数秒的）
/// - UUID：大写
/// - CGPoint 写成 [x, y]，CGRect 写成 [[x, y], [宽, 高]]
/// - 可选的值没有就不写这个键
/// - 读的时候分两种：Mac 版写 `try c.decodeIfPresent`（类型不对整个读不出来）的用 Strict；
///   写 `try? c.decodeIfPresent`（类型不对就用默认值）的用 Loose。两边坏文件的结果一样
public static class SwiftJson
{
    // MARK: 写

    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // 中文原样写（Mac 也是原样写 UTF-8），不写成 \uXXXX
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// 写成文字：键按字母排（和 Mac 的 .sortedKeys 一样）
    public static string Write(JsonNode node) => Sorted(node)!.ToJsonString(WriteOptions);

    public static byte[] WriteBytes(JsonNode node) => System.Text.Encoding.UTF8.GetBytes(Write(node));

    static readonly JsonSerializerOptions CompactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// 写成一行（桌宠包用：Mac 那边只按字母排、不缩进）
    public static string WriteCompact(JsonNode node) => Sorted(node)!.ToJsonString(CompactOptions);

    static JsonNode? Sorted(JsonNode? n) => n switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray a => new JsonArray(a.Select(Sorted).ToArray()),
        null => null,
        _ => n.DeepClone(),
    };

    public static JsonNode Date(DateTimeOffset d) =>
        JsonValue.Create(d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

    public static JsonNode Uuid(Guid g) => JsonValue.Create(g.ToString("D").ToUpperInvariant());

    public static JsonNode Point(double x, double y) => new JsonArray(x, y);

    public static JsonNode Rect(double x, double y, double w, double h) => new JsonArray(Point(x, y), Point(w, h));

    public static JsonArray Array<T>(IEnumerable<T> items, Func<T, JsonNode?> f) => new(items.Select(f).ToArray());

    /// 日期取整到秒（存进去再读出来完全一样）
    public static DateTimeOffset Seconds(DateTimeOffset d) =>
        DateTimeOffset.FromUnixTimeSeconds((long)Math.Floor(d.ToUnixTimeMilliseconds() / 1000.0));

    // MARK: 读

    /// 读不出来（格式不对、少了必须有的键、类型不对）
    public sealed class DecodeException(string message) : Exception(message);

    public static JsonNode? Parse(string text)
    {
        try { return JsonNode.Parse(text); } catch (JsonException) { return null; }
    }

    public static JsonNode? Parse(byte[] data)
    {
        try { return JsonNode.Parse(data); } catch (JsonException) { return null; }
    }

    /// 读一个对象；不是对象就读不出来
    public static Obj Object(JsonNode? n) => n is JsonObject o ? new Obj(o) : throw new DecodeException("不是对象");

    /// 一个 JSON 对象，按 Mac 版的规矩取值
    public readonly struct Obj(JsonObject o)
    {
        public JsonObject Raw => o;

        public bool Has(string key) => o.TryGetPropertyValue(key, out var v) && v != null;

        /// 必须有（Swift 的 decode）：没有或类型不对 → 读不出来
        public T Required<T>(string key, Func<JsonNode, T> conv) =>
            o.TryGetPropertyValue(key, out var v) && v != null ? Convert(key, v, conv) : throw new DecodeException($"少了 {key}");

        /// 可以没有（Swift 的 try decodeIfPresent）：没有 → null；有但类型不对 → 读不出来
        public T? Strict<T>(string key, Func<JsonNode, T> conv) where T : struct =>
            o.TryGetPropertyValue(key, out var v) && v != null ? Convert(key, v, conv) : null;

        public T? StrictRef<T>(string key, Func<JsonNode, T> conv) where T : class =>
            o.TryGetPropertyValue(key, out var v) && v != null ? Convert(key, v, conv) : null;

        /// 怎样都行（Swift 的 try? decodeIfPresent）：没有、类型不对 → null
        public T? Loose<T>(string key, Func<JsonNode, T> conv) where T : struct
        {
            try { return Strict(key, conv); } catch (DecodeException) { return null; }
        }

        public T? LooseRef<T>(string key, Func<JsonNode, T> conv) where T : class
        {
            try { return StrictRef(key, conv); } catch (DecodeException) { return null; }
        }

        static T Convert<T>(string key, JsonNode v, Func<JsonNode, T> conv)
        {
            try { return conv(v); }
            catch (DecodeException) { throw; }
            catch (Exception e) when (e is InvalidOperationException or FormatException or OverflowException or JsonException)
            {
                throw new DecodeException($"{key} 类型不对");
            }
        }
    }

    // MARK: 各种值（类型不对就抛 DecodeException）

    public static bool Bool(JsonNode n) =>
        n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : throw new DecodeException("不是 true/false");

    public static double Double(JsonNode n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : throw new DecodeException("不是数");

    public static int Int(JsonNode n)
    {
        double d = Double(n);
        if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) throw new DecodeException("不是整数");
        return (int)d;
    }

    public static string String(JsonNode n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : throw new DecodeException("不是文字");

    public static Guid Uuid(JsonNode n) =>
        Guid.TryParseExact(String(n), "D", out var g) ? g : throw new DecodeException("不是 UUID");

    /// ISO 8601：「2026-12-10T08:00:00Z」或者带时区「+09:00」（Mac 写的都是 Z）
    public static DateTimeOffset Date(JsonNode n)
    {
        string s = String(n);
        string[] formats = ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];
        return DateTimeOffset.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d.ToUniversalTime()
            : throw new DecodeException("不是日期");
    }

    public static List<T> List<T>(JsonNode n, Func<JsonNode, T> each) =>
        n is JsonArray a ? a.Select(x => x == null ? throw new DecodeException("列表里有空的") : each(x)).ToList() : throw new DecodeException("不是列表");

    public static Dictionary<string, T> Dict<T>(JsonNode n, Func<JsonNode, T> each) =>
        n is JsonObject o
            ? o.ToDictionary(p => p.Key, p => p.Value == null ? throw new DecodeException("字典里有空的") : each(p.Value))
            : throw new DecodeException("不是字典");

    /// CGPoint：[x, y]
    public static (double X, double Y) Point(JsonNode n)
    {
        var l = List(n, Double);
        return l.Count == 2 ? (l[0], l[1]) : throw new DecodeException("不是点");
    }

    /// CGRect：[[x, y], [宽, 高]]
    public static (double X, double Y, double W, double H) Rect(JsonNode n)
    {
        var l = List(n, Point);
        return l.Count == 2 ? (l[0].X, l[0].Y, l[1].X, l[1].Y) : throw new DecodeException("不是框");
    }
}
