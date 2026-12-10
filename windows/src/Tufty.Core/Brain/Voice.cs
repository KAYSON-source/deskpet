using System.Text;
using System.Text.Json.Nodes;

namespace Tufty.Core;

// 「会说话」和聊天的纯规则：多少钱、花了多少、发出去的文字长什么样、没有模型时怎么回、人设怎么混进台词。
// 照着 Mac 版 Voice.swift、Chat.swift、Persona.swift 翻的；真正发请求的部分 W7 再做

/// 「哪一天」「哪个月」：2026-12-9 这样，月、日不补零（和 Mac 版一样）。zone = 按哪个时区算，默认本机
public static class DayKey
{
    static DateTimeOffset In(DateTimeOffset d, TimeZoneInfo? zone) => TimeZoneInfo.ConvertTime(d, zone ?? TimeZoneInfo.Local);

    public static string Day(DateTimeOffset d, TimeZoneInfo? zone = null)
    {
        var x = In(d, zone);
        return $"{x.Year}-{x.Month}-{x.Day}";
    }

    public static string Month(DateTimeOffset d, TimeZoneInfo? zone = null)
    {
        var x = In(d, zone);
        return $"{x.Year}-{x.Month}";
    }
}

// MARK: - 模型和价格

public static class VoiceEngineInfo
{
    public static string Title(this VoiceEngineKind k) => k == VoiceEngineKind.Apple ? "本机模型" : "Claude";
}

/// 一次请求用了多少 token
public readonly record struct VoiceUsage(int Input = 0, int Output = 0, int CacheRead = 0, int CacheWrite = 0)
{
    public static VoiceUsage operator +(VoiceUsage a, VoiceUsage b) =>
        new(a.Input + b.Input, a.Output + b.Output, a.CacheRead + b.CacheRead, a.CacheWrite + b.CacheWrite);
}

/// 每百万 token 多少美元
public readonly record struct VoicePrice(double Input, double Output, double CacheRead, double CacheWrite)
{
    /// 这次花了多少美元
    public double Cost(VoiceUsage u) =>
        (u.Input * Input + u.Output * Output + u.CacheRead * CacheRead + u.CacheWrite * CacheWrite) / 1_000_000;
}

public static class ClaudeModelPricing
{
    public static string Blurb(this ClaudeModel m) => m switch
    {
        ClaudeModel.Opus => "效果最好", ClaudeModel.Sonnet => "居中", _ => "最便宜，语气平一些",
    };

    /// 每百万 token 的美元价格（Anthropic 官方 API，2026-11）。缓存写入按 5 分钟那档
    public static VoicePrice Price(this ClaudeModel m) => m switch
    {
        ClaudeModel.Opus => new(4, 20, 0.20, 5),
        ClaudeModel.Sonnet => new(2, 10, 0.10, 2.5),
        _ => new(0.10, 0.50, 0.01, 0.125),
    };

    /// 被安全规则拒绝时服务器能不能自动换一个模型接着答（Haiku 没有这个）
    public static bool HasServerFallback(this ClaudeModel m) => m != ClaudeModel.Haiku;
}

// MARK: - 发出去的文字

/// 聊天里的一句（发给模型用，不带时间）
public readonly record struct VoiceTurn(ChatWho Who, string Text);

/// 拼出发给模型的文字：人设放在最前面、不变；今天的小事、你说的话放在后面。只有文字
public static class VoicePrompt
{
    /// 一次最多带几句聊天记录
    public const int HistoryLimit = 20;
    /// 回答最长多少字（气泡放得下）
    public const int ReplyLimit = 40;

    /// 聊天用：人设 + 说话规则
    public static string System(string name, PetPersonality personality, PetPersona persona) =>
        Persona(name, personality, persona) + $"""

        说话规则：
        - 用中文口语，像朋友发微信：一般一两句，不超过 {ReplyLimit} 个字。
        - 只说话本身：不用 Markdown、列表、引号，不写动作说明。
        - 你是以朋友为原型的桌宠，不假装是朋友本人，不替朋友做承诺，不编朋友的私事。
        - 不知道的事就说不知道；不给医疗、法律、投资建议，只陪聊。
        - 用户心情不好时温和地陪着。
        """.Replace("\r\n", "\n");

    /// 人设部分（聊天和写台词本共用）：名字、性格、关系、风格、口头禅、称呼、例句。
    /// 和 Mac 版只差一个词：「Mac 桌面」→「Windows 桌面」
    public static string Persona(string name, PetPersonality personality, PetPersona persona)
    {
        var p = persona.Cleaned();
        var s = new StringBuilder();
        s.Append($"你是桌面宠物「{name}」，住在用户的 Windows 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。\n");
        s.Append($"性格：{personality.Title()}（{personality.Blurb()}）。");
        if (p.Relationship.Length > 0) s.Append($"\n你们的关系：{p.Relationship}。");
        if (p.Style.Length > 0) s.Append($"\n说话风格：{p.Style}");
        if (p.Catchphrases.Count > 0)
            s.Append("\n口头禅：" + string.Join("、", p.Catchphrases.Select(c => $"「{c}」")) + "（偶尔用，不要每句都用）。");
        s.Append(p.Nickname.Length == 0 ? "\n称呼用户为「你」。" : $"\n称呼用户为「{p.Nickname}」。");
        if (p.Examples.Count > 0)
            s.Append("\n这位朋友平时会这样说话（学语气，不要照抄）：\n" + string.Join("\n", p.Examples.Select(e => $"- {e}")));
        return s.ToString();
    }

    /// 聊天：最近的聊天记录 + 你这句（今天的小事放在你这句前面，只有次数）
    public static List<VoiceTurn> Chat(IReadOnlyList<VoiceTurn> history, string message, IReadOnlyList<string> today)
    {
        // 一问一答交替：连着几句同一个人说的合成一句
        var turns = new List<VoiceTurn>();
        foreach (var t in history.Skip(Math.Max(0, history.Count - HistoryLimit)))
        {
            if (turns.Count > 0 && turns[^1].Who == t.Who) turns[^1] = turns[^1] with { Text = turns[^1].Text + "\n" + t.Text };
            else turns.Add(t);
        }
        // 第一句要是你说的：开头是它说的就去掉
        while (turns.Count > 0 && turns[0].Who == ChatWho.Pet) turns.RemoveAt(0);
        string text = message;
        // 上一句也是你说的（它没来得及回）：合成一句
        if (turns.Count > 0 && turns[^1].Who == ChatWho.You)
        {
            text = turns[^1].Text + "\n" + text;
            turns.RemoveAt(turns.Count - 1);
        }
        if (today.Count > 0) text = "（今天的小事：" + string.Join("；", today) + "）\n" + text;
        turns.Add(new VoiceTurn(ChatWho.You, text));
        return turns;
    }

    /// 回答太长就截短（模型偶尔不听话），去掉首尾的引号、空白
    public static string Tidy(string reply)
    {
        string s = SwiftText.Trim(reply);
        s = SwiftText.StripQuotes(s, trimInside: false);
        s = s.Replace("\n", " ");
        if (SwiftText.Count(s) > ReplyLimit * 2) s = SwiftText.Prefix(s, ReplyLimit * 2) + "…";
        return s;
    }
}

// MARK: - 没有模型时

/// 没开「会说话」、没网、出错、到上限时它怎么回你：内置的几句（按性格）
public static class ChatFallback
{
    public static string Reply(string message, PetPersonality personality, PetRandom rng)
    {
        string m = message;
        if (m.Contains("晚安") || m.Contains("睡了") || m.Contains("去睡") || m.Contains("早点睡") || m.Contains("睡觉"))
            return Pick(["晚安~ 早点睡", "晚安，做个好梦", "嗯嗯 晚安"], rng);
        if (m.Contains("早上好") || m.Contains("早安") || (m.StartsWith('早') && SwiftText.Count(m) <= 4 && !m.Contains("早点")))
            return Pick(["早呀~", "早！今天也加油", "早上好~"], rng);
        if (m.Contains('谢')) return Pick(["不客气~", "嘿嘿 小事", "应该的"], rng);
        if (m.Contains('累') || m.Contains('烦') || m.Contains("难受"))
            return Pick(["辛苦啦，歇会儿吧", "抱抱你", "我陪着你呢"], rng);
        if (m.EndsWith('吗') || m.EndsWith("吗？") || m.EndsWith("吗?") || m.EndsWith('？') || m.EndsWith('?'))
            return Pick(["嗯…让我想想", "这个我也不知道诶", "你猜~"], rng);
        return Pick(Lines(personality), rng);
    }

    public static string[] Lines(PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["哇真的吗！", "然后然后？", "哈哈哈哈", "好耶~"],
        PetPersonality.Lazy => ["嗯…", "(打了个哈欠) 你说~", "好哒…", "听着呢…"],
        PetPersonality.Clingy => ["我在呢~", "多跟我说说嘛", "嘿嘿 最喜欢听你说话", "然后呢然后呢"],
        PetPersonality.Tsundere => ["哼，知道了", "才、才没有在听呢", "嗯…还行吧", "所以呢？"],
        _ => ["嗯嗯，我在听", "这样啊~", "然后呢？", "(点点头)"],
    };

    static string Pick(string[] a, PetRandom rng) => a[(int)(rng.Next() % (ulong)a.Length)];
}

// MARK: - 人设混进台词

/// 把人设混进现有台词（纯规则）：
/// - 称呼：台词里有「你」时，有时把第一个「你」换成称呼（「你的文件到啦」→「老板的文件到啦」）
/// - 口头禅：有时在句尾加一句口头禅（「凉快了~ 绝了」）
/// 动作描写「(发呆)」、打呼噜、太长的句子不动
public static class PersonaFlavor
{
    public const double NicknameChance = 0.4;
    public const double CatchphraseChance = 0.2;
    /// 加上口头禅后最多多长（气泡别太宽）
    public const int MaxLength = 30;

    public static string Apply(string line, PetPersona p, PetRandom rng)
    {
        if ((p.Nickname.Length == 0 && p.Catchphrases.Count == 0) || !CanFlavor(line)) return line;
        string output = line;
        if (p.Nickname.Length > 0)
        {
            int r = output.IndexOf('你');
            if (r >= 0 && !output.Contains(p.Nickname, StringComparison.Ordinal) && !output.AsSpan(r + 1).StartsWith("们")
                && rng.NextDouble() < NicknameChance)
                output = output[..r] + p.Nickname + output[(r + 1)..];
        }
        if (p.Catchphrases.Count > 0)
        {
            string c = rng.Pick(p.Catchphrases)!;
            if (!output.Contains(c, StringComparison.Ordinal) && rng.NextDouble() < CatchphraseChance
                && SwiftText.Count(output) + 1 + SwiftText.Count(c) <= MaxLength)
                output += " " + c;
        }
        return output;
    }

    /// 试听用的一句：一定带上称呼和口头禅（有的话）
    public static string Sample(PetPersona p, PetPersonality personality)
    {
        string s = personality.Sample();
        if (p.Nickname.Length > 0) s = $"{p.Nickname}，" + s;
        if (p.Catchphrases.Count > 0) s += " " + p.Catchphrases[0];
        return s;
    }

    /// 能不能加料：动作描写、打呼噜、只有一两个字的不动
    public static bool CanFlavor(string line)
    {
        string s = SwiftText.TrimSpaces(line);
        if (SwiftText.Count(s) < 2) return false;
        if (s[0] is '(' or '（' or '…') return false;
        if (s.ToLowerInvariant().Contains("zz")) return false;
        return true;
    }
}

// MARK: - 台词本：哪些事

/// 台词本里的一种事（对应大脑里会说话的那些电脑联动）。存档里是 rawValue（busy、batteryLow……）
public enum LineKey
{
    Busy, Overheated, Cooled,
    BatteryLow, PluggedIn,
    GameOpened, MeetingEnded,
    CopiedBurst, Screenshot,
    FocusStarted, BreakStarted,
    Downloaded, MeetingSoon,
    TypedLong,
}

/// 台词里的占位符：在本机填进去，不发给模型
public enum LinePlaceholder { Time, Battery, App, File, Meeting }

public static class LineKeyInfo
{
    /// 告诉模型这是什么事
    public static string What(this LineKey k) => k switch
    {
        LineKey.Busy => "电脑一直很忙，开始发热",
        LineKey.Overheated => "电脑热得厉害，你热得趴下了",
        LineKey.Cooled => "电脑凉快下来了",
        LineKey.BatteryLow => "笔记本快没电了",
        LineKey.PluggedIn => "快没电时用户插上了电源",
        LineKey.GameOpened => "用户打开了一个游戏",
        LineKey.MeetingEnded => "用户开完视频会议",
        LineKey.CopiedBurst => "用户短时间里复制了很多次东西",
        LineKey.Screenshot => "用户截了一张屏幕截图",
        LineKey.FocusStarted => "番茄钟开始，你陪用户一起专注（你在旁边看书）",
        LineKey.BreakStarted => "番茄钟专注结束，该休息了",
        LineKey.Downloaded => "用户下载好了一个文件，你帮忙取过来",
        LineKey.MeetingSoon => "几分钟后用户有个会，你举牌提醒",
        _ => "用户一口气打字打了很久",
    };

    /// 这件事的台词能用哪些占位符
    public static LinePlaceholder[] Placeholders(this LineKey k) => k switch
    {
        LineKey.BatteryLow => [LinePlaceholder.Battery],
        LineKey.GameOpened => [LinePlaceholder.App],
        LineKey.Downloaded => [LinePlaceholder.File],
        LineKey.MeetingSoon => [LinePlaceholder.Time, LinePlaceholder.Meeting],
        _ => [],
    };

    /// 占位符的样子：「{时间}」
    public static string Token(this LinePlaceholder p) => p switch
    {
        LinePlaceholder.Time => "{时间}", LinePlaceholder.Battery => "{电量}", LinePlaceholder.App => "{App}",
        LinePlaceholder.File => "{文件名}", _ => "{会议}",
    };

    /// 算「具体内容」：设置里打开「台词里带具体内容」才能用
    public static bool IsDetail(this LinePlaceholder p) => p is LinePlaceholder.App or LinePlaceholder.File or LinePlaceholder.Meeting;

    public static string Hint(this LinePlaceholder p) => p switch
    {
        LinePlaceholder.Time => "几点开会，比如 10:30",
        LinePlaceholder.Battery => "剩多少电，比如 20%",
        LinePlaceholder.App => "游戏的名字",
        LinePlaceholder.File => "文件名",
        _ => "会议的标题",
    };
}

// MARK: - 让模型写台词本

public static class LineBookPrompt
{
    /// 写台词本用的 system：人设 + 写台词的规则
    public static string System(string name, PetPersonality personality, PetPersona persona) =>
        VoicePrompt.Persona(name, personality, persona) + $"""

        这次不是聊天：是给你自己写一本台词，电脑上发生某件事时，你会从里面挑一句说出来。
        写台词的规则：
        - 每句都是你会说的一句话：中文口语，像朋友随口说的，不超过 {LineBook.MaxLength} 个字，不写动作说明。
        - 你是以朋友为原型的桌宠，不假装是朋友本人，不编朋友的私事。
        - 按要求只回答 JSON，JSON 前后不写别的。
        """.Replace("\r\n", "\n");

    /// 请模型写台词本的那句话（只描述事的类型，没有任何具体文件名、会议名）
    public static string Request(bool details)
    {
        var s = new StringBuilder();
        s.Append($"请按你的人设，给下面每一种事写 4 到 5 句你会说的话。像朋友随口说的，口语，每句不超过 {LineBook.MaxLength} 个字，不要编号、不要引号、不要动作说明。\n");
        s.Append("同一种事的几句要有变化；口头禅偶尔用，不要每句都用。\n\n");
        foreach (var k in Enum.GetValues<LineKey>())
        {
            s.Append($"- {Json.Raw.Of(k)}：{k.What()}");
            var ps = k.Placeholders().Where(p => details || !p.IsDetail()).ToList();
            if (ps.Count > 0)
                s.Append("（可以用 " + string.Join("，", ps.Select(p => $"{p.Token()} 代表{p.Hint()}")) + "，程序会填进去；也可以不用）");
            s.Append('\n');
        }
        s.Append("\n只用上面写出来的占位符，不要自己编别的花括号。");
        s.Append("\n用 JSON 回答：键是上面的英文名，值是台词数组。");
        return s.ToString();
    }

    /// Claude 结构化输出用的 JSON Schema（每种事一个字符串数组）
    public static string Schema
    {
        get
        {
            var keys = Enum.GetValues<LineKey>().Select(k => Json.Raw.Of(k)).ToList();
            var props = keys.Select(k => $"\"{k}\":{{\"type\":\"array\",\"items\":{{\"type\":\"string\"}}}}");
            var req = keys.Select(k => $"\"{k}\"");
            return $"{{\"type\":\"object\",\"properties\":{{{string.Join(",", props)}}},\"required\":[{string.Join(",", req)}],\"additionalProperties\":false}}";
        }
    }
}
