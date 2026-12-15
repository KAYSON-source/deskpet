using System.Globalization;
using System.Text;

namespace Tufty.Core;

/// 文字表里的日期格式是 Mac（Unicode / DateFormatter）的写法：换成 .NET 的再用。
/// 两边大多一样（yyyy、M、d、HH、h、mm、引号里的字原样）；不一样的：EEEE → dddd（星期几）、a → tt（上午/下午）
public static class SwiftDate
{
    public static string Pattern(string swift)
    {
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < swift.Length; i++)
        {
            char c = swift[i];
            if (c == '\'') { quoted = !quoted; sb.Append(c); continue; }
            if (quoted) { sb.Append(c); continue; }
            if (c == 'E')
            {
                int n = 1;
                while (i + 1 < swift.Length && swift[i + 1] == 'E') { n++; i++; }
                sb.Append(n >= 4 ? "dddd" : "ddd");
            }
            else if (c == 'a') sb.Append("tt");
            else sb.Append(c);
        }
        var p = sb.ToString();
        // 单独一个字母会被 .NET 当成标准格式（「d」= 短日期）：加 %
        return p.Length == 1 ? "%" + p : p;
    }

    public static string Format(DateTimeOffset d, string swiftPattern, string? language = null) =>
        d.ToString(Pattern(swiftPattern), CultureInfo.GetCultureInfo(language ?? Text.Language));
}
