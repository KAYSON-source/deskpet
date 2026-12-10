using System.Text.Json.Nodes;

namespace Tufty.Core;

/// 共用文字（Text/text.json，打包在程序里）：桌宠说的话、性格说明、联动项说明这些。
/// 代码里只写键，句子都在 text.json 里，改一句话不用动代码
public static class Text
{
    static readonly Dictionary<string, string[]> table = Load();

    static Dictionary<string, string[]> Load()
    {
        using var s = typeof(Text).Assembly.GetManifestResourceStream("Tufty.text.json")
            ?? throw new InvalidOperationException("程序里少了 text.json");
        var root = JsonNode.Parse(s) as JsonObject ?? throw new InvalidOperationException("text.json 不是一个 JSON 对象");
        var output = new Dictionary<string, string[]>();
        foreach (var (key, value) in root)
        {
            if (key is "说明" or "version") continue;
            output[key] = value switch
            {
                JsonArray a => a.Select(x => x!.GetValue<string>()).ToArray(),
                JsonValue v => [v.GetValue<string>()],
                _ => throw new InvalidOperationException($"text.json 里「{key}」不是一句话也不是一组"),
            };
        }
        return output;
    }

    /// 所有的键（测试用）
    public static IReadOnlyCollection<string> Keys => table.Keys;

    /// 程序问过哪些键（测试用：检查 text.json 里没有用不到的）
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Asked = new();

    /// 一组台词。fill = 占位符填什么，比如 ("名字", "阿呆") 把 {名字} 换掉
    public static string[] Lines(string key, params (string Name, string Value)[] fill)
    {
        Asked.TryAdd(key, 0);
        var lines = table.TryGetValue(key, out var a) ? a : throw new KeyNotFoundException($"text.json 里没有「{key}」");
        return fill.Length == 0 ? lines : lines.Select(l => Fill(l, fill)).ToArray();
    }

    /// 一句话
    public static string One(string key, params (string Name, string Value)[] fill)
    {
        var lines = Lines(key, fill);
        return lines.Length == 1 ? lines[0] : throw new InvalidOperationException($"text.json 里「{key}」是一组，不是一句");
    }

    static string Fill(string line, (string Name, string Value)[] fill)
    {
        foreach (var (name, value) in fill) line = line.Replace("{" + name + "}", value);
        return line;
    }

    /// 枚举值当键用：首字母小写（Easygoing → easygoing、ShortBreak → shortBreak）
    public static string KeyOf<T>(T value) where T : struct, Enum
    {
        string s = value.ToString();
        return char.ToLowerInvariant(s[0]) + s[1..];
    }
}
