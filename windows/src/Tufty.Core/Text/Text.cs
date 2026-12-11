using System.Text.Json.Nodes;

namespace Tufty.Core;

/// 共用文字：仓库根目录的 text/zh-Hans/*.json（Mac 和 Windows 读同一份，打包在程序里）。
/// 桌宠说的话、性格说明、联动项说明、界面文字……代码里只写键，句子都在文字表里，改一句话不用动代码。
/// 「键@windows」是 Windows 上的说法（回收站、托盘……），盖过不带后缀的那句；「键@mac」是 Mac 的，这里不用
public static class Text
{
    /// 这一份读的平台说法
    public const string Platform = "windows";

    static readonly Dictionary<string, string[]> table = Load();

    static Dictionary<string, string[]> Load()
    {
        var asm = typeof(Text).Assembly;
        const string prefix = "Tufty.text.zh-Hans.";
        var names = asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix) && n.EndsWith(".json"))
            .Order(StringComparer.Ordinal).ToList();
        if (names.Count == 0) throw new InvalidOperationException("程序里少了文字表（text/zh-Hans/*.json）");
        var output = new Dictionary<string, string[]>();
        var overrides = new Dictionary<string, string[]>();
        foreach (var name in names)
        {
            using var s = asm.GetManifestResourceStream(name)!;
            var root = JsonNode.Parse(s) as JsonObject ?? throw new InvalidOperationException($"{name} 不是一个 JSON 对象");
            foreach (var (key, value) in root)
            {
                if (key is "说明" or "version" || key.StartsWith('_')) continue;
                string[] lines = value switch
                {
                    JsonArray a => a.Select(x => x!.GetValue<string>()).ToArray(),
                    JsonValue v => [v.GetValue<string>()],
                    _ => throw new InvalidOperationException($"{name} 里「{key}」不是一句话也不是一组"),
                };
                int at = key.IndexOf('@');
                if (at >= 0)
                {
                    if (key[(at + 1)..] == Platform) overrides[key[..at]] = lines;
                    continue;
                }
                if (!output.TryAdd(key, lines)) throw new InvalidOperationException($"文字表里「{key}」出现了两次");
            }
        }
        foreach (var (key, lines) in overrides)
        {
            if (!output.ContainsKey(key)) throw new InvalidOperationException($"「{key}@{Platform}」没有对应的「{key}」");
            output[key] = lines;
        }
        return output;
    }

    /// 所有的键（测试用）
    public static IReadOnlyCollection<string> Keys => table.Keys;

    /// 程序问过哪些键（测试用）
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Asked = new();

    /// 一组台词。fill = 占位符填什么，比如 ("名字", "阿呆") 把 {名字} 换掉
    public static string[] Lines(string key, params (string Name, string Value)[] fill)
    {
        Asked.TryAdd(key, 0);
        var lines = table.TryGetValue(key, out var a) ? a : throw new KeyNotFoundException($"文字表里没有「{key}」");
        return fill.Length == 0 ? lines : lines.Select(l => Fill(l, fill)).ToArray();
    }

    /// 一句话
    public static string One(string key, params (string Name, string Value)[] fill)
    {
        var lines = Lines(key, fill);
        return lines.Length == 1 ? lines[0] : throw new InvalidOperationException($"文字表里「{key}」是一组，不是一句");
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
