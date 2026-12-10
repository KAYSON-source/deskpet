using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Tufty.Core.Tests.Shared;

// 共用测试题（windows/shared-tests）的答题纸格式。Mac 那边的 mac-runner/Sources/MacAnswers/Answer.swift 写法一模一样：
// 两边对同一道题写出来的字必须一个字不差，所以数字、文字、名字怎么写都在这里定死

static class Answer
{
    /// 数字：最短又能原样读回的十进制写法，不用科学计数法（1.0 → 1，0.1 → 0.1，-0 → 0）
    public static string Num(double x)
    {
        if (double.IsNaN(x)) return "nan";
        if (double.IsInfinity(x)) return x > 0 ? "inf" : "-inf";
        if (x == 0) return "0";
        string s = x.ToString("R", CultureInfo.InvariantCulture).ToLowerInvariant();
        bool neg = s.StartsWith('-');
        if (neg) s = s[1..];
        int exp = 0;
        int e = s.IndexOf('e');
        if (e >= 0) { exp = int.Parse(s[(e + 1)..].Replace("+", ""), CultureInfo.InvariantCulture); s = s[..e]; }
        string intPart = s, frac = "";
        int d = s.IndexOf('.');
        if (d >= 0) { intPart = s[..d]; frac = s[(d + 1)..]; }
        string digits = intPart + frac;
        int point = intPart.Length + exp;
        while (digits.StartsWith('0')) { digits = digits[1..]; point--; }
        digits = digits.TrimEnd('0');
        string body = point <= 0 ? "0." + new string('0', -point) + digits
                    : point >= digits.Length ? digits + new string('0', point - digits.Length)
                    : digits[..point] + "." + digits[point..];
        return neg ? "-" + body : body;
    }

    public static string Bool(bool b) => b ? "true" : "false";

    /// 文字：换行、制表这些写成 \n \t，整句还在一行里
    public static string Str(string? s) => s == null ? "nil" :
        s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");

    /// 枚举名：和 Swift 的 case 名一样（首字母小写）
    public static string Name<T>(T v) where T : struct, Enum => Text.KeyOf(v);

    public static string Goal(WalkGoal g) => g switch
    {
        WalkGoal.Wander w => $"wander({Num(w.X)})",
        WalkGoal.Food => "food",
        WalkGoal.Dock => "dock",
        WalkGoal.Snuggle s => $"snuggle({Num(s.X)})",
        _ => throw new ArgumentException(g.ToString()),
    };

    public static string Prop(Prop? p) => p switch
    {
        null => "nil",
        Core.Prop.Fan => "fan",
        Core.Prop.Sign s => $"sign({Str(s.Text)})",
        Core.Prop.File f => $"file({Str(f.Name)},{Str(f.Path)})",
        Core.Prop.Keyboard => "keyboard",
        Core.Prop.Book => "book",
        _ => throw new ArgumentException(p.ToString()),
    };

    public static string Effect(PetEffect e) => e switch
    {
        PetEffect.Say s => $"say|{Str(s.Text)}|{Num(s.Duration)}",
        PetEffect.SayAsIs s => $"asis|{Str(s.Text)}|{Num(s.Duration)}",
        PetEffect.Burst b => $"burst|{b.Emoji}|{b.Count}|{Num(b.Size)}|{Num(b.Rise)}",
        PetEffect.Squash s => $"squash|{Num(s.Amount)}",
        PetEffect.Hop h => $"hop|{Num(h.Speed)}",
        PetEffect.Jump j => $"jump|{Num(j.To.X)}|{Num(j.To.Y)}",
        PetEffect.Undock => "undock",
        PetEffect.ChooseDockSide => "chooseDockSide",
        PetEffect.HideBubble => "hideBubble",
        PetEffect.RevealFile r => $"reveal|{Str(r.Path)}",
        _ => throw new ArgumentException(e.ToString()),
    };

    public static string Happening(Happening h) => h switch
    {
        Core.Happening.BatteryLow b => $"batteryLow({b.Percent})",
        Core.Happening.GameOpened g => $"gameOpened({Str(g.App)})",
        Core.Happening.MeetingStarted m => $"meetingStarted({Str(m.App)})",
        Core.Happening.Copied c => $"copied({Bool(c.Burst)})",
        Core.Happening.Downloaded d => $"downloaded({Str(d.Name)},{Str(d.Path)})",
        Core.Happening.MeetingSoon m => $"meetingSoon({Str(m.Title)},{Str(m.Time)})",
        _ => char.ToLowerInvariant(h.GetType().Name[0]) + h.GetType().Name[1..],
    };

    // MARK: 读题

    public static double D(JsonNode? o, string k, double def = 0) => o?[k] is { } n ? n.GetValue<double>() : def;
    public static int I(JsonNode? o, string k, int def = 0) => o?[k] is { } n ? n.GetValue<int>() : def;
    public static bool B(JsonNode? o, string k) => o?[k] is { } n && n.GetValue<bool>();
    public static string? S(JsonNode? o, string k) => o?[k] is { } n ? n.GetValue<string>() : null;
    public static JsonArray A(JsonNode? o, string k) => o?[k] as JsonArray ?? [];

    public static T Enum<T>(string name) where T : struct, Enum => System.Enum.Parse<T>(name, ignoreCase: true);

    public static Happening ReadHappening(JsonNode h)
    {
        string what = S(h, "what")!;
        return what switch
        {
            "batteryLow" => new Happening.BatteryLow(I(h, "percent")),
            "gameOpened" => new Happening.GameOpened(S(h, "app")!),
            "meetingStarted" => new Happening.MeetingStarted(S(h, "app")!),
            "copied" => new Happening.Copied(B(h, "burst")),
            "downloaded" => new Happening.Downloaded(S(h, "name")!, S(h, "path")!),
            "meetingSoon" => new Happening.MeetingSoon(S(h, "title")!, S(h, "time")!),
            _ => (Happening)Activator.CreateInstance(typeof(Happening).GetNestedType(char.ToUpperInvariant(what[0]) + what[1..])
                                                      ?? throw new ArgumentException(what))!,
        };
    }

    public static Cue ReadCue(JsonNode? c) => new(I(c, "index"), I(c, "seed"), B(c, "quiet"));

    public static LineBook ReadBook(JsonNode lines) =>
        new(lines.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value!.AsArray().Select(x => x!.GetValue<string>()).ToList()),
            Pomodoro.ReferenceDate, "", "");

    public static PetPersona ReadPersona(JsonNode? p) => new()
    {
        Nickname = S(p, "nickname") ?? "",
        Catchphrases = [.. A(p, "catchphrases").Select(x => x!.GetValue<string>())],
        Style = S(p, "style") ?? "",
        Relationship = S(p, "relationship") ?? "",
        Examples = [.. A(p, "examples").Select(x => x!.GetValue<string>())],
    };
}

/// 一本答题纸：每道题一段，「== 题目名」开头
sealed class Sheet
{
    readonly StringBuilder text = new();

    public void Case(string name) => text.Append("== ").Append(name).Append('\n');
    public void Line(string line) => text.Append(line).Append('\n');
    public override string ToString() => text.ToString();

    /// 把答题纸按题目拆开
    public static Dictionary<string, List<string>> Split(string text)
    {
        var output = new Dictionary<string, List<string>>();
        List<string>? current = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("== ", StringComparison.Ordinal)) output[line[3..]] = current = [];
            else if (current != null && line.Length > 0) current.Add(line);
        }
        return output;
    }
}
