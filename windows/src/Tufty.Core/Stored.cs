using System.Text.Json.Nodes;
using Tufty.Core.Json;

namespace Tufty.Core;

/// 存进文件的东西：能写成 JSON。两份「一样」= 写出来的 JSON 一样（和存档里看到的一致）
public abstract class Stored
{
    public abstract JsonNode ToJson();

    public string ToJsonString() => SwiftJson.Write(ToJson());

    public override bool Equals(object? obj) => obj is Stored s && s.GetType() == GetType() && s.ToJsonString() == ToJsonString();
    public override int GetHashCode() => ToJsonString().GetHashCode();
    public override string ToString() => ToJsonString();
}

/// Mac 版 Swift 字符串的几个操作（按「字」算，一个表情符号算一个字）
public static class SwiftText
{
    /// 去掉首尾空白和换行（Swift 的 trimmingCharacters(in: .whitespacesAndNewlines)）
    public static string Trim(string s) => s.Trim();

    /// 有几个字
    public static int Count(string s) => new System.Globalization.StringInfo(s).LengthInTextElements;

    /// 前 n 个字
    public static string Prefix(string s, int n)
    {
        var si = new System.Globalization.StringInfo(s);
        return si.LengthInTextElements <= n ? s : si.SubstringByTextElements(0, n);
    }

    /// 只去掉首尾空格、制表符（Swift 的 trimmingCharacters(in: .whitespaces)：不去换行）
    public static string TrimSpaces(string s)
    {
        static bool Space(char c) => c == '\t' || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.SpaceSeparator;
        int a = 0, b = s.Length;
        while (a < b && Space(s[a])) a++;
        while (b > a && Space(s[b - 1])) b--;
        return s[a..b];
    }

    /// 去掉成对的引号（「」、“”、""），按这个顺序各试一次（和 Mac 版一样）。trimInside = 去掉后再去首尾空格
    public static string StripQuotes(string s, bool trimInside)
    {
        foreach (var (a, b) in new[] { ("「", "」"), ("“", "”"), ("\"", "\"") })
        {
            if (s.StartsWith(a, StringComparison.Ordinal) && s.EndsWith(b, StringComparison.Ordinal) && Count(s) > 2)
            {
                s = s[a.Length..^b.Length];
                if (trimInside) s = TrimSpaces(s);
            }
        }
        return s;
    }
}
