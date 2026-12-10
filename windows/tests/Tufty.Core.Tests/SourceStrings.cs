using System.Text;

namespace Tufty.Core.Tests;

/// 从源代码里找出所有写死的字符串（Swift 和 C# 都能读），用来对照两边的文字。
/// 插值（Swift 的 \(…)、C# 的 {…}）一律换成 {}，这样「\(name)你好快」和「{名字}你好快」算同一句。
/// 多行字符串（"""…"""，都是给模型的提示词）不算
static class SourceStrings
{
    public readonly record struct Found(string File, int Index, string Text);

    /// 一个仓库里的根目录（有 Sources/PetCore 的那一层）
    public static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "Sources", "PetCore")) && Directory.Exists(Path.Combine(d.FullName, "windows")))
                return d.FullName;
        throw new DirectoryNotFoundException("找不到仓库根目录（要有 Sources/PetCore 和 windows）");
    }

    /// 把一句台词里的占位符 {名字} 也换成 {}
    public static string Normalize(string s)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '{')
            {
                int j = s.IndexOf('}', i);
                if (j > i) { b.Append("{}"); i = j; continue; }
            }
            b.Append(s[i]);
        }
        return b.ToString();
    }

    public static List<Found> Swift(string path) => Read(path, swift: true);
    public static List<Found> CSharp(string path) => Read(path, swift: false);

    static List<Found> Read(string path, bool swift)
    {
        string src = File.ReadAllText(path);
        string name = Path.GetFileName(path);
        var output = new List<Found>();
        int i = 0;
        while (i < src.Length)
        {
            char c = src[i];
            if (c == '/' && At(src, i + 1, '/')) { i = src.IndexOf('\n', i) is var e and >= 0 ? e : src.Length; continue; }
            if (c == '/' && At(src, i + 1, '*')) { i = src.IndexOf("*/", i + 2, StringComparison.Ordinal) is var e and >= 0 ? e + 2 : src.Length; continue; }
            if (!swift && c == '\'')
            {
                int end = SkipChar(src, i);
                if (end - i == 3) output.Add(new Found(name, output.Count, src[i + 1].ToString()));   // 单个字：'早'
                i = end;
                continue;
            }
            if (swift && c == '#' && At(src, i + 1, '"')) throw new NotSupportedException($"{name}：没处理 Swift 的 #\"…\"# 字符串");
            if (!swift && (c == '$' || c == '@'))
            {
                int k = i;
                bool interp = false, verbatim = false;
                while (k < src.Length && (src[k] == '$' || src[k] == '@')) { interp |= src[k] == '$'; verbatim |= src[k] == '@'; k++; }
                if (At(src, k, '"'))
                {
                    if (IsTriple(src, k)) { i = SkipRaw(src, k); continue; }
                    var (text, end) = Literal(src, k, swift, interp, verbatim, output, name);
                    output.Add(new Found(name, output.Count, text));
                    i = end;
                    continue;
                }
                i = k;
                continue;
            }
            if (c == '"')
            {
                if (IsTriple(src, i)) { i = SkipRaw(src, i); continue; }
                var (text, end) = Literal(src, i, swift, interp: swift, verbatim: false, output, name);
                output.Add(new Found(name, output.Count, text));
                i = end;
                continue;
            }
            i++;
        }
        // 编号重新按出现的顺序排（插值里面的字符串会先加进去）
        return output.Select((f, n) => f with { Index = n }).ToList();
    }

    static bool At(string s, int i, char c) => i < s.Length && s[i] == c;
    static bool IsTriple(string s, int i) => i + 2 < s.Length && s[i] == '"' && s[i + 1] == '"' && s[i + 2] == '"';

    static int SkipRaw(string s, int i)
    {
        int n = 0;
        while (At(s, i + n, '"')) n++;
        string close = new('"', n);
        int e = s.IndexOf(close, i + n, StringComparison.Ordinal);
        return e < 0 ? s.Length : e + n;
    }

    static int SkipChar(string s, int i)
    {
        int k = i + 1;
        if (At(s, k, '\\')) k += 2; else k++;
        while (k < s.Length && s[k] != '\'') k++;
        return k + 1;
    }

    /// 读一个 "…"，返回内容（转义还原、插值换成 {}）和结束的位置。插值里面的字符串也收进 output
    static (string Text, int End) Literal(string s, int start, bool swift, bool interp, bool verbatim, List<Found> output, string file)
    {
        var b = new StringBuilder();
        int i = start + 1;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '"')
            {
                if (verbatim && At(s, i + 1, '"')) { b.Append('"'); i += 2; continue; }
                return (b.ToString(), i + 1);
            }
            if (c == '\n') throw new FormatException($"{file}：字符串没有结束");
            if (c == '\\' && !verbatim)
            {
                char n = s[i + 1];
                if (swift && n == '(') { i = Interp(s, i + 2, swift, output, file); b.Append("{}"); continue; }
                if (n == 'u')
                {
                    if (swift) { int e = s.IndexOf('}', i); b.Append(char.ConvertFromUtf32(Convert.ToInt32(s[(i + 3)..e], 16))); i = e + 1; }
                    else { b.Append((char)Convert.ToInt32(s.Substring(i + 2, 4), 16)); i += 6; }
                    continue;
                }
                b.Append(n switch { 'n' => '\n', 't' => '\t', 'r' => '\r', '0' => '\0', 'v' => '\v', 'f' => '\f', _ => n });
                i += 2;
                continue;
            }
            if (!swift && interp && c == '{')
            {
                if (At(s, i + 1, '{')) { b.Append('{'); i += 2; continue; }
                i = Interp(s, i + 1, swift, output, file);
                b.Append("{}");
                continue;
            }
            if (!swift && interp && c == '}' && At(s, i + 1, '}')) { b.Append('}'); i += 2; continue; }
            b.Append(c);
            i++;
        }
        throw new FormatException($"{file}：字符串没有结束");
    }

    /// 跳过插值里的表达式（里面可能还有括号和字符串），返回右括号后面的位置
    static int Interp(string s, int i, bool swift, List<Found> output, string file)
    {
        int depth = 1;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '"')
            {
                var (text, end) = Literal(s, i, swift, interp: swift, verbatim: false, output, file);
                output.Add(new Found(file, output.Count, text));
                i = end;
                continue;
            }
            if (!swift && c == '\'') { i = SkipChar(s, i); continue; }
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && --depth == 0) return i + 1;
            i++;
        }
        throw new FormatException($"{file}：插值没有结束");
    }

    public static bool HasChinese(string s) => s.Any(c => c >= '一' && c <= '鿿');
}
