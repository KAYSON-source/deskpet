using System.Globalization;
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
    public static string Title(this VoiceEngineKind k) => k == VoiceEngineKind.Apple ? Text.One("voice.engine.local") : "Claude";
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
    public static string Blurb(this ClaudeModel m) => Text.One($"model.{Text.KeyOf(m)}.blurb");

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
    /// 回答最长多少字（气泡放得下）。英语同样的意思字母多，按语言分开（和 Mac 一样：中 40 / 韩 50 / 英 120）
    public static int ReplyLimit => ReplyLimitFor(Text.Language);
    public static int ReplyLimitFor(string language) => language == "en" ? 120 : language == "ko" ? 50 : 40;

    /// 一组规则拼成列表：每句前面加「- 」
    public static string Bullets(IEnumerable<string> lines) => string.Join("\n", lines.Select(l => "- " + l));

    /// 聊天用：人设 + 说话规则（提示词在文字表 prompt.json 里，每种语言一份）。language 是 null 就用现在的语言
    public static string System(string name, PetPersonality personality, PetPersona persona, string? language = null)
    {
        string l = language ?? Text.Language;
        var rules = Text.LinesIn(l, "prompt.chat.rules", ("字数", ReplyLimitFor(l).ToString(CultureInfo.InvariantCulture)));
        return Persona(name, personality, persona, l) + "\n" + Text.OneIn(l, "prompt.chat.rules.title") + "\n" + Bullets(rules);
    }

    /// 人设部分（聊天和写台词本共用）：名字、性格、关系、风格、口头禅、称呼、例句。
    /// 和 Mac 版只差一个词：「Mac 桌面」→「Windows 桌面」（文字表里的 prompt.persona.intro@windows）
    public static string Persona(string name, PetPersonality personality, PetPersona persona, string? language = null)
    {
        string l = language ?? Text.Language;
        var p = persona.Cleaned();
        string key = Text.KeyOf(personality);
        var s = new StringBuilder();
        s.Append(Text.OneIn(l, "prompt.persona.intro", ("名字", name)) + "\n");
        s.Append(Text.OneIn(l, "prompt.persona.personality", ("性格", Text.OneIn(l, $"personality.{key}.title")),
                            ("说明", Text.OneIn(l, $"personality.{key}.blurb"))));
        if (p.Relationship.Length > 0) s.Append("\n" + Text.OneIn(l, "prompt.persona.relationship", ("关系", p.Relationship)));
        if (p.Style.Length > 0) s.Append("\n" + Text.OneIn(l, "prompt.persona.style", ("风格", p.Style)));
        if (p.Catchphrases.Count > 0)
        {
            string list = string.Join(Text.OneIn(l, "prompt.list.separator"),
                                      p.Catchphrases.Select(c => Text.OneIn(l, "prompt.persona.catchphrase", ("口头禅", c))));
            s.Append("\n" + Text.OneIn(l, "prompt.persona.catchphrases", ("口头禅", list)));
        }
        s.Append("\n" + (p.Nickname.Length == 0 ? Text.OneIn(l, "prompt.persona.nickname.none")
                                                : Text.OneIn(l, "prompt.persona.nickname", ("称呼", p.Nickname))));
        if (p.Examples.Count > 0)
            s.Append("\n" + Text.OneIn(l, "prompt.persona.examples") + "\n" + string.Join("\n", p.Examples.Select(e => $"- {e}")));
        return s.ToString();
    }

    /// 聊天：最近的聊天记录 + 你这句（今天的小事放在你这句前面，只有次数）
    public static List<VoiceTurn> Chat(IReadOnlyList<VoiceTurn> history, string message, IReadOnlyList<string> today,
                                       string? language = null)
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
        if (today.Count > 0)
        {
            string facts = string.Join(Text.OneIn(language, "prompt.chat.today.separator"), today);
            text = Text.OneIn(language, "prompt.chat.today", ("小事", facts)) + "\n" + text;
        }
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
    /// language 是 null 就用现在的语言。中文找关键字；英语按整词认；韩语去掉空格按片段认（和 Mac 的 Chat.swift 一样）
    public static string Reply(string message, PetPersonality personality, PetRandom rng, string? language = null)
    {
        string l = language ?? Text.Language;
        if (l == "ko") return Korean.Reply(message, personality, rng);
        if (l == "en") return English.Reply(message, personality, rng);
        string m = message;
        if (m.Contains("晚安") || m.Contains("睡了") || m.Contains("去睡") || m.Contains("早点睡") || m.Contains("睡觉"))
            return Pick(Text.Lines("chat.goodnight"), rng);
        if (m.Contains("早上好") || m.Contains("早安") || (m.StartsWith('早') && SwiftText.Count(m) <= 4 && !m.Contains("早点")))
            return Pick(Text.Lines("chat.morning"), rng);
        if (m.Contains('谢')) return Pick(Text.Lines("chat.thanks"), rng);
        if (m.Contains('累') || m.Contains('烦') || m.Contains("难受"))
            return Pick(Text.Lines("chat.tired"), rng);
        if (m.EndsWith('吗') || m.EndsWith("吗？") || m.EndsWith("吗?") || m.EndsWith('？') || m.EndsWith('?'))
            return Pick(Text.Lines("chat.question"), rng);
        return Pick(Lines(personality), rng);
    }

    public static string[] Lines(PetPersonality p) => p.ChatLines();

    static string Pick(string[] a, PetRandom rng) => a[(int)(rng.Next() % (ulong)a.Length)];

    /// 英语：按整词认（不分大小写），「tonight」「this morning」不算晚安、早安
    public static class English
    {
        public static readonly string[] Goodnight = ["good night", "goodnight", "night night", "nighty night", "gn", "going to bed", "off to bed",
                                                     "heading to bed", "bedtime", "go to sleep", "going to sleep", "gotta sleep", "time to sleep", "nite"];
        public static readonly string[] Morning = ["good morning", "goodmorning", "g'morning", "gm", "rise and shine"];
        /// 整句只有这几个词时也算早安（「morning!」）；「this morning」不算
        public static readonly string[] MorningAlone = ["morning", "mornin", "morning all", "morning everyone"];
        public static readonly string[] Thanks = ["thank", "thanks", "thank you", "thx", "ty", "tysm", "appreciate it", "cheers"];
        public static readonly string[] Down = ["tired", "exhausted", "worn out", "stressed", "stressful", "annoyed", "frustrated", "fed up",
                                                "sad", "upset", "rough day", "bad day", "long day", "ugh", "feel awful", "feel bad", "feel sick",
                                                "burned out", "burnt out", "sleepy"];
        public static readonly string[] QuestionStarts = ["what", "why", "how", "when", "where", "who", "can", "could", "do", "does", "did",
                                                          "is", "are", "should", "would", "will"];

        /// 小写、标点换成空格、首尾加空格：「Good night!!」→「 good night 」
        public static string Words(string s)
        {
            var cleaned = new StringBuilder();
            foreach (var g in SwiftText.Graphemes(SwiftText.Lower(s)))
                cleaned.Append(SwiftText.IsLetter(g) || SwiftText.IsNumber(g) || g is "'" or "’" ? g : " ");
            return " " + string.Join(" ", cleaned.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
        }

        public static bool Has(string words, IEnumerable<string> list) => list.Any(w => words.Contains($" {w} ", StringComparison.Ordinal));

        internal static string Reply(string message, PetPersonality personality, PetRandom rng)
        {
            string w = Words(message);
            string trimmed = SwiftText.TrimSpaces(w);
            if (Has(w, Goodnight)) return Pick(Text.Lines("chat.goodnight"), rng);
            if (Has(w, Morning) || MorningAlone.Contains(trimmed)) return Pick(Text.Lines("chat.morning"), rng);
            if (Has(w, Thanks)) return Pick(Text.Lines("chat.thanks"), rng);
            if (Has(w, Down)) return Pick(Text.Lines("chat.tired"), rng);
            string first = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (SwiftText.Trim(message).EndsWith('?') || QuestionStarts.Contains(first)) return Pick(Text.Lines("chat.question"), rng);
            return Pick(Lines(personality), rng);
        }
    }

    /// 韩语：去掉空格后按片段认（「잘 자」「잘자」都算）。片段挑得长一点，免得「잘했어」「자료」误认成晚安
    public static class Korean
    {
        public static readonly string[] Goodnight = ["잘자", "자러", "잘게", "잘께", "자야겠", "자야지", "자야돼", "굿나잇", "굿밤", "좋은꿈",
                                                     "안녕히주무", "주무세요", "꿀잠", "이만잘", "먼저잘", "gn"];
        public static readonly string[] Morning = ["좋은아침", "굿모닝", "모닝", "일어났", "기상", "잘잤", "안녕히주무셨"];
        public static readonly string[] Thanks = ["고마", "고맙", "감사", "땡큐", "땡규", "thx", "ㄱㅅ", "ㄳ"];
        public static readonly string[] Down = ["피곤", "힘들", "힘드", "지쳤", "지친", "지쳐", "졸려", "짜증", "빡쳐", "빡치", "열받", "우울",
                                                "속상", "서러", "슬퍼", "슬프", "스트레스", "멘붕", "현타", "아프", "아파", "죽겠", "하기싫",
                                                "ㅠㅠ", "ㅜㅜ", "퇴근하고싶", "야근"];
        public static readonly string[] QuestionEnds = ["까", "니", "냐", "나요", "가요", "까요", "죠", "어때", "뭐야", "뭐지", "왜"];

        /// 空格去掉、末尾的 ~ ㅋ ㅎ . ! … 去掉
        public static string Squeezed(string s)
        {
            var g = SwiftText.Graphemes(SwiftText.Lower(s)).Where(c => !SwiftText.IsWhitespace(c)).ToList();
            while (g.Count > 0 && g[^1] is "~" or "ㅋ" or "ㅎ" or "." or "!" or "…") g.RemoveAt(g.Count - 1);
            return string.Concat(g);
        }

        internal static string Reply(string message, PetPersonality personality, PetRandom rng)
        {
            string m = Squeezed(message);
            bool Any(string[] list) => list.Any(x => m.Contains(x, StringComparison.Ordinal));
            if (Any(Goodnight) && !m.Contains("잘잤", StringComparison.Ordinal)) return Pick(Text.Lines("chat.goodnight"), rng);
            if (Any(Morning)) return Pick(Text.Lines("chat.morning"), rng);
            if (Any(Thanks)) return Pick(Text.Lines("chat.thanks"), rng);
            if (Any(Down)) return Pick(Text.Lines("chat.tired"), rng);
            if (m.EndsWith('?') || m.EndsWith('？') || QuestionEnds.Any(x => m.EndsWith(x, StringComparison.Ordinal)))
                return Pick(Text.Lines("chat.question"), rng);
            return Pick(Lines(personality), rng);
        }
    }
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
    /// 加上口头禅后最多多长（气泡别太宽）。英语同样的意思字母多，放宽一些
    public static int MaxLength => MaxLengthFor(Text.Language);
    public static int MaxLengthFor(string language) => language == "en" ? 60 : language == "ko" ? 40 : 30;

    static readonly string[] EnglishYou = ["you", "your", "you're", "you’re", "you'll", "you’ll"];
    static readonly System.Text.RegularExpressions.Regex KoreanYou = new("너(?!무)|네가|니가|당신");

    /// language 是 null 就用现在的语言
    public static string Apply(string line, PetPersona p, PetRandom rng, string? language = null)
    {
        string l = language ?? Text.Language;
        if ((p.Nickname.Length == 0 && p.Catchphrases.Count == 0) || !CanFlavor(line)) return line;
        string output = line;
        if (l == "en")
        {
            // 英语：句子里说到 you 时，有时在句末喊一声称呼（「Your file’s here!」→「Your file’s here, Sam!」）
            if (p.Nickname.Length > 0 && !output.Contains(p.Nickname, StringComparison.Ordinal)
                && ChatFallback.English.Has(ChatFallback.English.Words(output), EnglishYou) && rng.NextDouble() < NicknameChance)
                output = Addressed(output, p.Nickname);
        }
        else if (l == "ko")
        {
            // 韩语：说到「你」（너、네가、니가、당신）时，有时在句首叫一声（「사장님, 너 오늘 피곤해 보여」）
            if (p.Nickname.Length > 0 && !output.Contains(p.Nickname, StringComparison.Ordinal) && KoreanYou.IsMatch(output)
                && rng.NextDouble() < NicknameChance)
                output = p.Nickname + ", " + output;
        }
        else if (p.Nickname.Length > 0)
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
                && SwiftText.Count(output) + 1 + SwiftText.Count(c) <= MaxLengthFor(l))
                output += " " + c;
        }
        return output;
    }

    /// 英语：句末喊一声称呼，标点留在最后（「See you soon!」→「See you soon, Sam!」）
    public static string Addressed(string line, string name)
    {
        var g = SwiftText.Graphemes(line);
        int end = g.Count;
        while (end > 0 && g[end - 1] is "!" or "?" or "." or "~" or "…") end--;
        return string.Concat(g.Take(end)) + ", " + name + string.Concat(g.Skip(end));
    }

    /// 试听用的一句：一定带上称呼和口头禅（有的话）
    public static string Sample(PetPersona p, PetPersonality personality)
    {
        string s = personality.Sample();
        if (p.Nickname.Length > 0) s = Text.One("pet.persona.sampleWithNickname", ("称呼", p.Nickname), ("台词", s));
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
    /// 告诉模型这是什么事（写进请模型写台词本的那句话里）
    public static string What(this LineKey k, string? language = null) => Text.OneIn(language, $"prompt.lineKey.{Json.Raw.Of(k)}");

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

    /// 占位符代表什么（写进提示词）
    public static string Hint(this LinePlaceholder p, string? language = null) =>
        Text.OneIn(language, $"prompt.linePlaceholder.{Text.KeyOf(p)}");
}

// MARK: - 让模型写台词本

public static class LineBookPrompt
{
    /// 写台词本用的 system：人设 + 写台词的规则（不用聊天的「一两句话、不写列表」）
    public static string System(string name, PetPersonality personality, PetPersona persona, string? language = null)
    {
        string l = language ?? Text.Language;
        var rules = Text.LinesIn(l, "prompt.book.rules", ("字数", LineBook.MaxLengthFor(l).ToString(CultureInfo.InvariantCulture)));
        return VoicePrompt.Persona(name, personality, persona, l) + "\n" + Text.OneIn(l, "prompt.book.intro")
               + "\n" + Text.OneIn(l, "prompt.book.rules.title") + "\n" + VoicePrompt.Bullets(rules);
    }

    /// 请模型写台词本的那句话（只描述事的类型，没有任何具体文件名、会议名）
    public static string Request(bool details, string? language = null)
    {
        string l = language ?? Text.Language;
        var s = new StringBuilder();
        s.Append(Text.OneIn(l, "prompt.book.request", ("字数", LineBook.MaxLengthFor(l).ToString(CultureInfo.InvariantCulture))) + "\n");
        foreach (var k in Enum.GetValues<LineKey>())
        {
            s.Append(Text.OneIn(l, "prompt.book.item", ("键", Json.Raw.Of(k)), ("说明", k.What(l))));
            var ps = k.Placeholders().Where(p => details || !p.IsDetail()).ToList();
            if (ps.Count > 0)
            {
                string list = string.Join(Text.OneIn(l, "prompt.book.placeholder.separator"),
                    ps.Select(p => Text.OneIn(l, "prompt.book.placeholder", ("占位符", p.Token()), ("说明", p.Hint(l)))));
                s.Append(Text.OneIn(l, "prompt.book.placeholders", ("占位符", list)));
            }
            s.Append('\n');
        }
        s.Append("\n" + Text.OneIn(l, "prompt.book.onlyPlaceholders"));
        s.Append("\n" + Text.OneIn(l, "prompt.book.json"));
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
