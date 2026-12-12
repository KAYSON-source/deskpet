using System.Text.Json.Nodes;

namespace Tufty.Core;

/// 共用文字：仓库根目录的 text/<语言>/*.json（Mac 和 Windows 读同一份，打包在程序里）。
/// 中文（zh-Hans）是底；别的语言缺了哪句，按 现在的语言 → 英语 → 中文 的顺序找（和 Mac 的 Tr 一样）。
/// 桌宠说的话、性格说明、联动项说明、界面文字……代码里只写键，句子都在文字表里，改一句话不用动代码。
/// 「键@windows」是 Windows 上的说法（回收站、托盘……），盖过不带后缀的那句；「键@mac」是 Mac 的，这里不用
public static class Text
{
    /// 这一份读的平台说法
    public const string Platform = "windows";

    /// 文字表的底
    public const string Base = "zh-Hans";
    /// 能选的语言（程序里真的带了文字表的，见 Available）
    public static readonly string[] All = ["zh-Hans", "ko", "en"];

    /// 现在用的语言。程序一启动按设置调 Use，之后不再变（换语言要重开）
    public static string Language => scoped.Value ?? language;
    static string language = Base;

    /// 测试用：这一段代码（同一个测试里）临时用另一种语言，别的同时在跑的测试不受影响。用完 Dispose
    static readonly AsyncLocal<string?> scoped = new();
    internal static IDisposable Scoped(string language)
    {
        string? before = scoped.Value;
        scoped.Value = language;
        return new Restore(() => scoped.Value = before);
    }
    sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    static Dictionary<string, string[]> table;
    static Dictionary<string, string[]>[] fallbacks;

    static Text() { (table, fallbacks) = Tables(Base); }

    /// 程序里带了文字表的语言
    public static IReadOnlyList<string> Available =>
        All.Where(l => typeof(Text).Assembly.GetManifestResourceNames().Any(n => n.StartsWith($"Tufty.text.{l}."))).ToList();

    /// 设置里选的语言 → 真正用的语言（和 Mac 的 Tr.resolve 一样）：设置里选的 → 系统语言（中文 → 中文，韩语 → 韩语，其余 → 英语）
    public static string Resolve(string? setting, string systemLanguage, IReadOnlyList<string>? available = null)
    {
        var av = available ?? Available;
        if (setting is { Length: > 0 } && av.Contains(setting)) return setting;
        string first = systemLanguage.ToLowerInvariant();
        string sys = first.StartsWith("zh") ? "zh-Hans" : first.StartsWith("ko") ? "ko" : "en";
        if (av.Contains(sys)) return sys;
        return av.Contains("en") ? "en" : Base;
    }

    /// 定下这次用哪种语言
    public static void Use(string language)
    {
        (table, fallbacks) = Tables(language);
        Text.language = language;
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (Dictionary<string, string[]>, Dictionary<string, string[]>[])> cache = new();

    /// 一种语言的表和它缺句时去找的表（这种语言 → 英语 → 中文），读一次就记住
    static (Dictionary<string, string[]> Table, Dictionary<string, string[]>[] Fallbacks) Tables(string language) =>
        cache.GetOrAdd(language, l => (Load(l), l == Base ? [] : l == "en" ? [Load(Base)] : [Load("en"), Load(Base)]));

    internal static Dictionary<string, string[]> Load(string language)
    {
        var asm = typeof(Text).Assembly;
        string prefix = $"Tufty.text.{language}.";
        var names = asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix) && n.EndsWith(".json"))
            .Order(StringComparer.Ordinal).ToList();
        if (names.Count == 0) throw new InvalidOperationException($"程序里少了文字表（text/{language}/*.json）");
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
        if (scoped.Value is { } l) { var (t, f) = Tables(l); return Find(key, t, f, fill); }
        return Find(key, table, fallbacks, fill);
    }

    /// 一句话
    public static string One(string key, params (string Name, string Value)[] fill) => Single(key, Lines(key, fill));

    /// 指定语言的一组（发给模型的提示词按语言拼，和 Mac 的 Tr.list(…, language:) 一样）。language 是 null 就用现在的语言
    public static string[] LinesIn(string? language, string key, params (string Name, string Value)[] fill)
    {
        if (language == null || language == Language) return Lines(key, fill);
        var (t, f) = Tables(language);
        return Find(key, t, f, fill);
    }

    /// 指定语言的一句
    public static string OneIn(string? language, string key, params (string Name, string Value)[] fill) =>
        Single(key, LinesIn(language, key, fill));

    static string[] Find(string key, Dictionary<string, string[]> t, Dictionary<string, string[]>[] f, (string Name, string Value)[] fill)
    {
        Asked.TryAdd(key, 0);
        var lines = t.TryGetValue(key, out var a) ? a
            : f.Select(x => x.GetValueOrDefault(key)).FirstOrDefault(x => x != null)
              ?? throw new KeyNotFoundException($"文字表里没有「{key}」");
        return fill.Length == 0 ? lines : lines.Select(l => Fill(l, fill)).ToArray();
    }

    static string Single(string key, string[] lines) =>
        lines.Length == 1 ? lines[0] : throw new InvalidOperationException($"文字表里「{key}」是一组，不是一句");

    /// 填空。除了 {名字}，还认单复数的写法 {个数|pet|pets}：填进来的数是 1 用前一个，否则用后一个（英语用）
    public static string Fill(string line, params (string Name, string Value)[] fill)
    {
        if (line.Contains('|'))
        {
            foreach (var (name, value) in fill)
            {
                bool one = double.TryParse(value.Replace(",", ""), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d) && d == 1;
                string open = "{" + name + "|";
                int i;
                while ((i = line.IndexOf(open, StringComparison.Ordinal)) >= 0)
                {
                    int close = line.IndexOf('}', i + open.Length);
                    if (close < 0) break;
                    var forms = line[(i + open.Length)..close].Split('|');
                    string pick = forms.Length == 2 ? (one ? forms[0] : forms[1]) : forms[0];
                    line = line[..i] + pick + line[(close + 1)..];
                }
            }
        }
        // 韩语助词 {名字:이/가}：名字 + 按名字选的助词
        if (line.Contains(':'))
        {
            foreach (var (name, value) in fill)
            {
                string open = "{" + name + ":";
                int i;
                while ((i = line.IndexOf(open, StringComparison.Ordinal)) >= 0)
                {
                    int close = line.IndexOf('}', i + open.Length);
                    if (close < 0) break;
                    string pair = line[(i + open.Length)..close];
                    line = line[..i] + value + Josa.Pick(value, pair) + line[(close + 1)..];
                }
            }
        }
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
