using System.Globalization;
using System.Text;

namespace Tufty.Core;

// 读日历订阅链接（.ics，RFC 5545）：只取「会议前举牌提醒」要用的 —— 标题、开始结束时间、是不是全天、取消了没有。
// 不读地点、参会人、备注。重复的会（每天、每周几、每月第几个星期几……）只展开要看的那一小段时间

/// 一份 .ics 读出来的东西
public sealed record IcsCalendar(string? Name, int? Color, IReadOnlyList<IcsEvent> Events)
{
    /// from–to 之间的日程（重复的会展开成一个个）。calendarID：记在每个日程上，设置里按它关掉某个日历
    public List<CalendarEvent> Between(DateTimeOffset from, DateTimeOffset to, string calendarID = "")
    {
        var o = new List<CalendarEvent>();
        // 改过某一次的（RECURRENCE-ID）：按「原来那次的开始时间」替换掉展开出来的那次
        var overrides = Events.Where(e => e.RecurrenceId != null).ToLookup(e => e.Uid);
        foreach (var e in Events.Where(e => e.RecurrenceId == null))
        {
            var changed = overrides[e.Uid].ToDictionary(x => x.RecurrenceId!.Value.ToUnixTimeSeconds());
            foreach (var (start, end) in e.Occurrences(from.AddDays(-2), to))
            {
                if (changed.ContainsKey(start.ToUnixTimeSeconds())) continue;
                if (end > from && start < to) o.Add(e.ToEvent(start, end, calendarID));
            }
        }
        foreach (var x in Events.Where(e => e.RecurrenceId != null))
        {
            var (s, en) = (x.Start, x.End);
            if (en > from && s < to) o.Add(x.ToEvent(s, en, calendarID));
        }
        return o.OrderBy(e => e.Start).ToList();
    }
}

/// .ics 里的一个日程（VEVENT）。时间都已经换算成带时区的绝对时间；重复规则另外记着
public sealed record IcsEvent
{
    public string Uid { get; init; } = "";
    public string Title { get; init; } = "";
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    public bool AllDay { get; init; }
    public bool Canceled { get; init; }
    /// 这是重复会议里改过的某一次：原来那次的开始时间
    public DateTimeOffset? RecurrenceId { get; init; }
    internal IcsRule? Rule { get; init; }
    internal List<DateTimeOffset> ExDates { get; init; } = [];
    internal List<DateTimeOffset> RDates { get; init; } = [];
    /// 开始时间在它自己时区里的「墙上时间」和那个时区（重复的会每次都按墙上时间算：夏令时前后都是 9 点）
    internal DateTime LocalStart { get; init; }
    internal IcsZone Zone { get; init; } = IcsZone.Local;

    internal CalendarEvent ToEvent(DateTimeOffset s, DateTimeOffset e, string cal) => new(Uid, Title, s, e, AllDay, cal, Canceled: Canceled);

    /// 所有发生的时间里，开始在 to 之前、结束在 from 之后的那些（不重复的就是它自己）
    internal IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> Occurrences(DateTimeOffset from, DateTimeOffset to)
    {
        var length = End - Start;
        var ex = ExDates.Select(d => d.ToUnixTimeSeconds()).ToHashSet();
        var seen = new HashSet<long>();
        IEnumerable<DateTimeOffset> starts = Rule is { } r ? r.Expand(LocalStart, Zone, AllDay, to) : [Start];
        foreach (var s in starts.Concat(RDates))
        {
            if (s >= to) continue;
            long k = s.ToUnixTimeSeconds();
            if (ex.Contains(k) || !seen.Add(k)) continue;
            if (s + length > from) yield return (s, s + length);
        }
    }
}

/// 时区：系统认得的（Windows 名字或者 IANA 名字），或者 .ics 自己写的 VTIMEZONE 规则，或者「本机时区」「UTC」
internal abstract class IcsZone
{
    public abstract TimeSpan Offset(DateTime local);
    public DateTimeOffset At(DateTime local) => new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Offset(local));

    public static readonly IcsZone Local = new SystemZone(TimeZoneInfo.Local);
    public static readonly IcsZone Utc = new SystemZone(TimeZoneInfo.Utc);

    sealed class SystemZone(TimeZoneInfo z) : IcsZone
    {
        public override TimeSpan Offset(DateTime local)
        {
            var d = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            // 夏令时跳过去的那一小时：按跳之前的偏移算（结果落在跳之后）
            if (z.IsInvalidTime(d)) return z.GetUtcOffset(d.AddHours(-1));
            return z.GetUtcOffset(d);
        }
    }

    public static IcsZone? System(string id)
    {
        try { return new SystemZone(TimeZoneInfo.FindSystemTimeZoneById(id)); }
        catch (Exception) { }
        // Outlook 有时写成「(UTC+08:00) Beijing, Chongqing, Hong Kong, Urumqi」：按显示名找
        var byName = TimeZoneInfo.GetSystemTimeZones().FirstOrDefault(z => z.DisplayName == id || z.StandardName == id);
        return byName != null ? new SystemZone(byName) : null;
    }

    /// VTIMEZONE 里的标准时间 / 夏令时：每段从哪个本地时间起、偏移多少、每年怎么重复
    internal sealed class Rules(List<(DateTime Start, TimeSpan To, IcsRule? Rule, List<DateTime> RDates)> parts) : IcsZone
    {
        public override TimeSpan Offset(DateTime local)
        {
            DateTime best = DateTime.MinValue;
            TimeSpan? off = null;
            foreach (var (start, to, rule, rdates) in parts)
            {
                foreach (var t in Transitions(start, rule, rdates, local))
                    if (t <= local && t >= best) { best = t; off = to; }
            }
            // 比所有规则都早：用最早那段
            return off ?? parts.OrderBy(p => p.Start).Select(p => p.To).FirstOrDefault();
        }

        static IEnumerable<DateTime> Transitions(DateTime start, IcsRule? rule, List<DateTime> rdates, DateTime upTo)
        {
            yield return start;
            foreach (var r in rdates) yield return r;
            if (rule == null) yield break;
            // 每年一次的切换：只要算到 upTo 那一年（和前一年）
            foreach (var t in rule.ExpandLocal(start, upTo.AddDays(1)).SkipWhile(t => t.Year < upTo.Year - 1)) yield return t;
        }
    }
}

/// 重复规则（RRULE）。只管日期这一层：每天 / 每周 / 每月 / 每年，间隔、次数、截止，BYDAY / BYMONTHDAY / BYMONTH / BYSETPOS；
/// 时刻用第一次的时刻（BYHOUR 这类日历软件基本不用）
internal sealed class IcsRule
{
    public enum Freq { Daily, Weekly, Monthly, Yearly }
    public Freq F;
    public int Interval = 1;
    public int? Count;
    /// 截止（绝对时间；全天的、没写时区的按本地时间）
    public DateTimeOffset? Until;
    public DateTime? UntilLocal;
    public List<(int N, DayOfWeek Day)> ByDay = [];
    public List<int> ByMonthDay = [], ByMonth = [], BySetPos = [];
    public DayOfWeek WeekStart = DayOfWeek.Monday;

    /// 展开成绝对时间，到 to 为止（Count 从第一次数起，所以要从头算）
    public IEnumerable<DateTimeOffset> Expand(DateTime localStart, IcsZone zone, bool allDay, DateTimeOffset to)
    {
        foreach (var local in ExpandLocal(localStart, null))
        {
            var t = zone.At(local);
            if (Until is { } u && t > u) yield break;
            if (t >= to) yield break;
            yield return t;
        }
    }

    /// 按墙上时间展开（不管时区）；upTo 给了就到那为止
    public IEnumerable<DateTime> ExpandLocal(DateTime start, DateTime? upTo)
    {
        int n = 0;
        var tod = start.TimeOfDay;
        // 一个个「周期」往后走：日 / 周 / 月 / 年；每个周期里按 BY 规则挑出日期
        for (int period = 0; period < 200_000; period++)
        {
            var anchor = F switch
            {
                Freq.Daily => start.Date.AddDays((long)period * Interval),
                Freq.Weekly => WeekOf(start.Date).AddDays(7L * period * Interval),
                Freq.Monthly => new DateTime(start.Year, start.Month, 1).AddMonths(period * Interval),
                _ => new DateTime(start.Year, 1, 1).AddYears(period * Interval),
            };
            if (upTo is { } lim && anchor > lim) yield break;
            if (UntilLocal is { } ul && anchor > ul) yield break;
            if (anchor.Year > 2200) yield break;
            var days = DaysIn(anchor, start).Distinct().Order().ToList();
            if (BySetPos.Count > 0)
                days = BySetPos.Select(p => p > 0 ? days.ElementAtOrDefault(p - 1) : days.ElementAtOrDefault(days.Count + p))
                    .Where(d => d != default).Distinct().Order().ToList();
            foreach (var d in days)
            {
                var t = d + tod;
                if (t < start) continue;
                if (UntilLocal is { } u && t > u) yield break;
                if (upTo is { } lim2 && t > lim2) yield break;
                yield return t;
                if (Count is { } c && ++n >= c) yield break;
            }
        }
    }

    DateTime WeekOf(DateTime d) => d.AddDays(-(((int)d.DayOfWeek - (int)WeekStart + 7) % 7));

    IEnumerable<DateTime> DaysIn(DateTime anchor, DateTime start)
    {
        switch (F)
        {
            case Freq.Daily:
                if (ByMonth.Count > 0 && !ByMonth.Contains(anchor.Month)) yield break;
                if (ByMonthDay.Count > 0 && !ByMonthDay.Any(m => MonthDay(anchor.Year, anchor.Month, m) == anchor)) yield break;
                if (ByDay.Count == 0 || ByDay.Any(b => b.Day == anchor.DayOfWeek)) yield return anchor;
                break;
            case Freq.Weekly:
                if (ByDay.Count == 0) { yield return anchor.AddDays(((int)start.DayOfWeek - (int)WeekStart + 7) % 7); break; }
                foreach (var b in ByDay)
                {
                    var d = anchor.AddDays(((int)b.Day - (int)WeekStart + 7) % 7);
                    if (ByMonth.Count == 0 || ByMonth.Contains(d.Month)) yield return d;
                }
                break;
            case Freq.Monthly:
                if (ByMonth.Count > 0 && !ByMonth.Contains(anchor.Month)) yield break;
                foreach (var d in MonthDays(anchor.Year, anchor.Month, start)) yield return d;
                break;
            default:
                var months = ByMonth.Count > 0 ? ByMonth : [start.Month];
                if (ByMonth.Count == 0 && ByMonthDay.Count == 0 && ByDay.Count > 0)
                {
                    // 每年第几个星期几（不分月）
                    foreach (var b in ByDay) foreach (var d in Nth(new DateTime(anchor.Year, 1, 1), new DateTime(anchor.Year, 12, 31), b)) yield return d;
                    break;
                }
                foreach (var m in months) foreach (var d in MonthDays(anchor.Year, m, start)) yield return d;
                break;
        }
    }

    /// 某年某月里按 BYMONTHDAY / BYDAY 挑出来的日子；都没写就是第一次的那个「几号」
    IEnumerable<DateTime> MonthDays(int y, int m, DateTime start)
    {
        if (ByMonthDay.Count == 0 && ByDay.Count == 0)
        {
            if (start.Day <= DateTime.DaysInMonth(y, m)) yield return new DateTime(y, m, start.Day);   // 31 号的会：没有 31 号的月份跳过
            yield break;
        }
        var first = new DateTime(y, m, 1);
        var last = new DateTime(y, m, DateTime.DaysInMonth(y, m));
        var byDay = ByDay.SelectMany(b => Nth(first, last, b)).ToHashSet();
        var byMonthDay = ByMonthDay.Select(md => MonthDay(y, m, md)).Where(d => d != null).Select(d => d!.Value).ToHashSet();
        IEnumerable<DateTime> days = ByMonthDay.Count == 0 ? byDay : ByDay.Count == 0 ? byMonthDay : byDay.Intersect(byMonthDay);
        foreach (var d in days) yield return d;
    }

    static DateTime? MonthDay(int y, int m, int md)
    {
        int dim = DateTime.DaysInMonth(y, m);
        int day = md > 0 ? md : dim + md + 1;
        return day >= 1 && day <= dim ? new DateTime(y, m, day) : null;
    }

    /// first–last 之间第 N 个星期几（N = 0：全部；负数：倒数第几个）
    static IEnumerable<DateTime> Nth(DateTime first, DateTime last, (int N, DayOfWeek Day) b)
    {
        var all = new List<DateTime>();
        for (var d = first.AddDays(((int)b.Day - (int)first.DayOfWeek + 7) % 7); d <= last; d = d.AddDays(7)) all.Add(d);
        if (b.N == 0) return all;
        int i = b.N > 0 ? b.N - 1 : all.Count + b.N;
        return i >= 0 && i < all.Count ? [all[i]] : [];
    }

    static readonly Dictionary<string, DayOfWeek> Days = new()
    {
        ["SU"] = DayOfWeek.Sunday, ["MO"] = DayOfWeek.Monday, ["TU"] = DayOfWeek.Tuesday, ["WE"] = DayOfWeek.Wednesday,
        ["TH"] = DayOfWeek.Thursday, ["FR"] = DayOfWeek.Friday, ["SA"] = DayOfWeek.Saturday,
    };

    /// 「FREQ=WEEKLY;BYDAY=MO,WE;UNTIL=20260401T000000Z」。认不出来的（比如 FREQ=HOURLY）返回 null：这个日程只算第一次
    public static IcsRule? Parse(string value, IcsZone zone)
    {
        var r = new IcsRule();
        bool hasFreq = false;
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) continue;
            string k = part[..eq].Trim().ToUpperInvariant(), v = part[(eq + 1)..].Trim();
            switch (k)
            {
                case "FREQ":
                    switch (v.ToUpperInvariant())
                    {
                        case "DAILY": r.F = Freq.Daily; break;
                        case "WEEKLY": r.F = Freq.Weekly; break;
                        case "MONTHLY": r.F = Freq.Monthly; break;
                        case "YEARLY": r.F = Freq.Yearly; break;
                        default: return null;
                    }
                    hasFreq = true;
                    break;
                case "INTERVAL": if (int.TryParse(v, out int iv) && iv > 0) r.Interval = iv; break;
                case "COUNT": if (int.TryParse(v, out int c) && c > 0) r.Count = c; break;
                case "UNTIL":
                    if (Ics.ParseTime(v, null, zone) is { } u)
                    {
                        r.Until = u.AllDay ? u.Zone.At(u.Local.Date.AddDays(1).AddTicks(-1)) : u.Zone.At(u.Local);
                        if (u.AllDay || !v.EndsWith('Z')) r.UntilLocal = u.AllDay ? u.Local.Date.AddDays(1).AddTicks(-1) : u.Local;
                    }
                    break;
                case "BYDAY":
                    foreach (var d in v.Split(','))
                    {
                        var t = d.Trim().ToUpperInvariant();
                        if (t.Length < 2 || !Days.TryGetValue(t[^2..], out var day)) continue;
                        int n = t.Length > 2 && int.TryParse(t[..^2], out int x) ? x : 0;
                        r.ByDay.Add((n, day));
                    }
                    break;
                case "BYMONTHDAY": r.ByMonthDay = Ints(v); break;
                case "BYMONTH": r.ByMonth = Ints(v); break;
                case "BYSETPOS": r.BySetPos = Ints(v); break;
                case "WKST": if (Days.TryGetValue(v.ToUpperInvariant(), out var ws)) r.WeekStart = ws; break;
            }
        }
        return hasFreq ? r : null;
    }

    static List<int> Ints(string v) => v.Split(',').Select(x => int.TryParse(x.Trim(), out int i) ? i : 0).Where(i => i != 0).ToList();
}

public static class Ics
{
    /// 一行：名字、参数、值（已经展开折行、还没去转义）
    internal readonly record struct Line(string Name, Dictionary<string, string> Params, string Value)
    {
        public string? Param(string k) => Params.TryGetValue(k, out var v) ? v : null;
    }

    /// 读一份 .ics 文本。读不懂的部分跳过，不抛错（订阅链接给的东西五花八门）
    public static IcsCalendar Parse(string text)
    {
        var lines = Lines(text).ToList();
        string? name = null;
        int? color = null;
        // 先读时区（日程里引用它们）
        var zones = new Dictionary<string, IcsZone>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++)
        {
            if (!Is(lines[i], "BEGIN", "VTIMEZONE")) continue;
            int end = FindEnd(lines, i, "VTIMEZONE");
            if (ParseZone(lines, i + 1, end) is var (id, z) && id.Length > 0) zones[id] = z;
            i = end;
        }
        var events = new List<IcsEvent>();
        int depth = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (Is(l, "BEGIN", "VEVENT"))
            {
                int end = FindEnd(lines, i, "VEVENT");
                if (ParseEvent(lines, i + 1, end, zones) is { } e) events.Add(e);
                i = end;
                continue;
            }
            if (l.Name == "BEGIN") depth++;
            else if (l.Name == "END") depth--;
            else if (depth == 1 && l.Name == "X-WR-CALNAME") name = Unescape(l.Value).Trim();
            else if (depth == 1 && l.Name is "X-APPLE-CALENDAR-COLOR" or "X-OUTLOOK-COLOR" && ParseColor(l.Value) is { } c) color = c;
        }
        return new IcsCalendar(string.IsNullOrWhiteSpace(name) ? null : name, color, events);
    }

    static bool Is(Line l, string name, string value) => l.Name == name && l.Value.Trim().Equals(value, StringComparison.OrdinalIgnoreCase);

    static int FindEnd(List<Line> lines, int begin, string what)
    {
        for (int j = begin + 1; j < lines.Count; j++) if (Is(lines[j], "END", what)) return j;
        return lines.Count - 1;
    }

    static int? ParseColor(string v)
    {
        var s = v.Trim().TrimStart('#');
        if (s.Length >= 6 && int.TryParse(s[..6], NumberStyles.HexNumber, null, out int c)) return c;
        return null;
    }

    static IcsEvent? ParseEvent(List<Line> lines, int from, int to, Dictionary<string, IcsZone> zones)
    {
        string uid = "", title = "";
        (DateTime Local, IcsZone Zone, bool AllDay)? start = null, end = null, recurrence = null;
        TimeSpan? duration = null;
        bool canceled = false;
        string? rrule = null;
        var ex = new List<DateTimeOffset>();
        var rdates = new List<DateTimeOffset>();
        int depth = 0;
        for (int i = from; i < to; i++)
        {
            var l = lines[i];
            if (l.Name == "BEGIN") { depth++; continue; }      // VALARM 这些里面的不看
            if (l.Name == "END") { depth--; continue; }
            if (depth > 0) continue;
            switch (l.Name)
            {
                case "UID": uid = l.Value.Trim(); break;
                case "SUMMARY": title = Unescape(l.Value); break;
                case "DTSTART": start = Time(l, zones); break;
                case "DTEND": end = Time(l, zones); break;
                case "DURATION": duration = ParseDuration(l.Value); break;
                case "STATUS": canceled = l.Value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                case "RRULE": rrule = l.Value; break;
                case "RECURRENCE-ID": recurrence = Time(l, zones); break;
                case "EXDATE":
                case "RDATE":
                    foreach (var v in l.Value.Split(','))
                        if (ParseTime(v, l.Param("VALUE"), ZoneFor(l, zones)) is { } t)
                            (l.Name == "EXDATE" ? ex : rdates).Add(t.Zone.At(t.AllDay ? t.Local.Date : t.Local));
                    break;
            }
        }
        if (start is not { } s) return null;
        var startAt = s.Zone.At(s.Local);
        DateTimeOffset endAt;
        if (end is { } e) endAt = e.Zone.At(e.Local);
        else if (duration is { } d) endAt = s.AllDay ? s.Zone.At(s.Local.Add(d)) : startAt + d;
        else endAt = s.AllDay ? s.Zone.At(s.Local.AddDays(1)) : startAt;
        if (endAt < startAt) endAt = startAt;
        return new IcsEvent
        {
            Uid = uid, Title = title, Start = startAt, End = endAt, AllDay = s.AllDay, Canceled = canceled,
            RecurrenceId = recurrence is { } r ? r.Zone.At(r.Local) : null,
            Rule = recurrence == null && rrule != null ? IcsRule.Parse(rrule, s.Zone) : null,
            ExDates = ex, RDates = rdates, LocalStart = s.Local, Zone = s.Zone,
        };
    }

    static IcsZone ZoneFor(Line l, Dictionary<string, IcsZone> zones)
    {
        if (l.Param("TZID") is not { } id) return IcsZone.Local;
        id = id.Trim('"', ' ');
        // 系统认得的优先（Windows 名字、IANA 名字都行）；不认得再用 .ics 自己写的规则
        return IcsZone.System(id) ?? (zones.TryGetValue(id, out var z) ? z : IcsZone.Local);
    }

    static (DateTime Local, IcsZone Zone, bool AllDay)? Time(Line l, Dictionary<string, IcsZone> zones) =>
        ParseTime(l.Value, l.Param("VALUE"), ZoneFor(l, zones));

    /// 「20260302T090000Z」（UTC）「20260302T090000」（按 zone）「20260302」（全天）
    internal static (DateTime Local, IcsZone Zone, bool AllDay)? ParseTime(string v, string? valueType, IcsZone zone)
    {
        v = v.Trim();
        if (v.Length == 8 || (valueType?.Equals("DATE", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            // 全天的：按本机的那一天（在哪都是那一天）
            return DateTime.TryParseExact(v[..Math.Min(8, v.Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? (d, IcsZone.Local, true) : null;
        }
        bool utc = v.EndsWith('Z');
        var core = utc ? v[..^1] : v;
        if (!DateTime.TryParseExact(core, ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return null;
        return (t, utc ? IcsZone.Utc : zone, false);
    }

    /// 「PT1H30M」「P1D」「-PT15M」
    internal static TimeSpan? ParseDuration(string v)
    {
        v = v.Trim().ToUpperInvariant();
        int sign = 1;
        if (v.StartsWith('-')) { sign = -1; v = v[1..]; } else if (v.StartsWith('+')) v = v[1..];
        if (!v.StartsWith('P')) return null;
        double total = 0, num = 0;
        bool time = false, any = false;
        foreach (char ch in v[1..])
        {
            if (char.IsDigit(ch)) { num = num * 10 + (ch - '0'); continue; }
            switch (ch)
            {
                case 'T': time = true; continue;
                case 'W': total += num * 7 * 86400; break;
                case 'D': total += num * 86400; break;
                case 'H' when time: total += num * 3600; break;
                case 'M' when time: total += num * 60; break;
                case 'S' when time: total += num; break;
                default: return null;
            }
            num = 0; any = true;
        }
        return any ? TimeSpan.FromSeconds(sign * total) : null;
    }

    static (string Id, IcsZone Zone)? ParseZone(List<Line> lines, int from, int to)
    {
        string id = "";
        var parts = new List<(DateTime, TimeSpan, IcsRule?, List<DateTime>)>();
        for (int i = from; i < to; i++)
        {
            var l = lines[i];
            if (l.Name == "TZID") id = l.Value.Trim().Trim('"');
            if (l.Name != "BEGIN" || !(Is(l, "BEGIN", "STANDARD") || Is(l, "BEGIN", "DAYLIGHT"))) continue;
            string kind = l.Value.Trim().ToUpperInvariant();
            int end = FindEnd(lines, i, kind);
            DateTime? start = null;
            TimeSpan? offTo = null;
            string? rule = null;
            var rd = new List<DateTime>();
            for (int j = i + 1; j < end; j++)
            {
                var x = lines[j];
                switch (x.Name)
                {
                    case "DTSTART": if (ParseTime(x.Value, null, IcsZone.Utc) is { } t) start = t.Local; break;
                    case "TZOFFSETTO": offTo = ParseOffset(x.Value); break;
                    case "RRULE": rule = x.Value; break;
                    case "RDATE":
                        foreach (var v in x.Value.Split(',')) if (ParseTime(v, null, IcsZone.Utc) is { } r) rd.Add(r.Local);
                        break;
                }
            }
            var rr = rule != null ? IcsRule.Parse(rule, IcsZone.Utc) : null;
            // 时区规则的截止（以前的夏令时规则）：差几个小时没关系（一年才切一次），按墙上时间比
            if (rr is { Until: { } ru, UntilLocal: null }) rr.UntilLocal = ru.UtcDateTime;
            if (start is { } st && offTo is { } ot) parts.Add((st, ot, rr, rd));
            i = end;
        }
        return parts.Count == 0 ? null : (id, new IcsZone.Rules(parts));
    }

    static TimeSpan? ParseOffset(string v)
    {
        v = v.Trim();
        if (v.Length < 5) return null;
        int sign = v[0] == '-' ? -1 : 1;
        if (!int.TryParse(v.AsSpan(1, 2), out int h) || !int.TryParse(v.AsSpan(3, 2), out int m)) return null;
        int s = v.Length >= 7 && int.TryParse(v.AsSpan(5, 2), out int ss) ? ss : 0;
        return TimeSpan.FromSeconds(sign * (h * 3600 + m * 60 + s));
    }

    /// 文字里的转义：\n \, \; \\
    internal static string Unescape(string v)
    {
        var sb = new StringBuilder(v.Length);
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] == '\\' && i + 1 < v.Length)
            {
                char n = v[++i];
                sb.Append(n is 'n' or 'N' ? '\n' : n);
            }
            else sb.Append(v[i]);
        }
        return sb.ToString();
    }

    /// 展开折行（下一行以空格或 Tab 开头 = 接着上一行），拆成「名字;参数:值」
    internal static IEnumerable<Line> Lines(string text)
    {
        var raw = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var cur = new StringBuilder();
        foreach (var r in raw)
        {
            if (r.Length > 0 && (r[0] == ' ' || r[0] == '\t')) { cur.Append(r, 1, r.Length - 1); continue; }
            if (cur.Length > 0 && Split(cur.ToString()) is { } l) yield return l;
            cur.Clear().Append(r);
        }
        if (cur.Length > 0 && Split(cur.ToString()) is { } last) yield return last;
    }

    static Line? Split(string s)
    {
        // 名字和参数里冒号要在引号外面才算分隔
        bool quoted = false;
        int colon = -1;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '"') quoted = !quoted;
            else if (s[i] == ':' && !quoted) { colon = i; break; }
        }
        if (colon <= 0) return null;
        var head = s[..colon];
        var ps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bits = SplitOutsideQuotes(head, ';');
        foreach (var b in bits.Skip(1))
        {
            int eq = b.IndexOf('=');
            if (eq > 0) ps[b[..eq].Trim()] = b[(eq + 1)..].Trim().Trim('"');
        }
        return new Line(bits[0].Trim().ToUpperInvariant(), ps, s[(colon + 1)..]);
    }

    static List<string> SplitOutsideQuotes(string s, char sep)
    {
        var o = new List<string>();
        bool q = false;
        int last = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '"') q = !q;
            else if (s[i] == sep && !q) { o.Add(s[last..i]); last = i + 1; }
        }
        o.Add(s[last..]);
        return o;
    }
}
