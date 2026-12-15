namespace Tufty.Core;

// 电脑联动、离开 / 深夜的判断规则：只吃读数、吐事件，不碰系统，可以直接测试。
// 照着 Mac 版 Sources/PetSensors/LinkRules.swift、UserSensors.swift 翻；读系统的部分在 Tufty.App/Sensors

// MARK: 用户离开 / 回来

/// 超过 AwayAfter 秒没操作 → 离开；之后一有操作 → 回来
public sealed class IdleTracker
{
    public const double AwayAfter = 180;
    public bool Away { get; private set; }

    public PetEvent? Update(double idle)
    {
        if (!Away && idle > AwayAfter) { Away = true; return new PetEvent.UserAway(); }
        if (Away && idle < 0.5) { Away = false; return new PetEvent.UserBack(); }
        return null;
    }
}

// MARK: 深夜催睡觉

/// 凌晨 0–5 点、你正在用电脑（30 秒内有操作）→ 催一次；之后至少隔 Cooldown 秒
public sealed class LateNightRule(double startedAt, double? cooldown = null)
{
    /// 两次催之间至少隔多久（秒）。随时能改，改了马上按新的算
    public double Cooldown = cooldown ?? ReminderFrequency.Normal.LateNightCooldown();
    double? lastFired;

    public bool Check(double now, int hour, double userIdle)
    {
        double allowed = lastFired is { } l ? l + Cooldown : startedAt + 30;
        if (hour >= 5 || userIdle >= 30 || now < allowed) return false;
        lastFired = now;
        return true;
    }
}

// MARK: 电脑热 / CPU 忙

/// 发热等级（Mac 的 ProcessInfo.ThermalState；Windows 不给普通程序读，一直是 Nominal）
public enum Thermal { Nominal, Fair, Serious, Critical }

/// CPU 要「持续」很忙才算热（编译一下、开个网页的尖峰不算）；系统说发热严重就直接算过热。
/// 凉下来也要持续一会儿才算，免得在门槛上来回跳
public sealed class HeatRule
{
    public const double BusyLoad = 0.7, BusyFor = 30, CalmLoad = 0.4, CalmFor = 20;

    public bool Hot { get; private set; }
    public bool Overheated { get; private set; }
    double? highSince, lowSince;

    public List<Happening> Update(double load, Thermal thermal, double now)
    {
        var o = new List<Happening>();
        highSince = load >= BusyLoad ? highSince ?? now : null;
        lowSince = load < CalmLoad ? lowSince ?? now : null;
        if (thermal >= Thermal.Serious)
        {
            if (!Overheated) { Overheated = true; Hot = true; o.Add(new Happening.Overheated()); }
            return o;
        }
        if (!Hot && highSince is { } h && now - h >= BusyFor)
        {
            Hot = true;
            o.Add(new Happening.Busy());
        }
        if (Hot)
        {
            bool calmCPU = lowSince is { } l && now - l >= CalmFor;
            if (calmCPU || (Overheated && highSince == null && thermal <= Thermal.Fair))
            {
                Hot = false; Overheated = false;
                o.Add(new Happening.Cooled());
            }
        }
        return o;
    }
}

// MARK: 电量

/// 电量低于 20% 又没插电提醒一次，10% 再提醒一次；之后插上电源说一声（提醒过才说）
public sealed class BatteryRule
{
    public static readonly int[] Levels = [20, 10];
    readonly HashSet<int> warned = [];
    bool? lastOnAC;

    public List<Happening> Update(int percent, bool onAC)
    {
        try
        {
            if (onAC)
            {
                bool wasWarned = warned.Count > 0;
                warned.Clear();
                return wasWarned && lastOnAC == false ? [new Happening.PluggedIn()] : [];
            }
            // 一次掉过两档（比如合盖睡醒就只剩 8%）只提醒最低那档
            var due = Levels.Where(l => percent <= l && !warned.Contains(l)).ToList();
            if (due.Count == 0) return [];
            int level = due.Min();
            foreach (var l in Levels.Where(l => l >= level)) warned.Add(l);
            return [new Happening.BatteryLow(percent)];
        }
        finally { lastOnAC = onAC; }
    }
}

// MARK: 开视频会议

/// 开会 = 会议程序开着、而且麦克风正在被用（只看麦克风「在不在用」，不听声音）。
/// 连续两次都是才算开始；连续一阵子都不是才算结束（会中静音、切走窗口都不算结束）
public sealed class MeetingRule
{
    public const int StartAfter = 2, EndAfter = 5;
    public string? InMeeting { get; private set; }
    int yes, no;

    /// app：正在跑的会议程序的名字（没有 = null）
    public Happening? Update(string? app, bool micInUse)
    {
        bool now = app != null && micInUse;
        if (now) { yes++; no = 0; } else { no++; yes = 0; }
        if (InMeeting == null && now && yes >= StartAfter)
        {
            InMeeting = app;
            return new Happening.MeetingStarted(app!);
        }
        if (InMeeting != null && no >= EndAfter)
        {
            InMeeting = null;
            return new Happening.MeetingEnded();
        }
        return null;
    }

    /// 哪些算会议程序（Mac：按 bundle id；Mac 的测试照搬）
    public static readonly HashSet<string> MeetingApps =
    [
        "us.zoom.xos", "com.tencent.meeting", "com.tencent.tencentmeeting", "com.apple.FaceTime",
        "com.microsoft.teams", "com.microsoft.teams2", "com.cisco.webexmeetingsapp", "Cisco-Systems.Spark",
        "com.tencent.xinWeChat", "com.alibaba.DingTalkMac", "com.electron.lark", "com.bytedance.lark.Feishu",
        "com.hnc.Discord", "com.tinyspeck.slackmacgap", "com.skype.skype",
    ];

    /// Windows 上：程序文件名（小写）→ 显示的名字。和 Mac 那张表是同一批软件
    public static readonly Dictionary<string, string> WindowsMeetingApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zoom.exe"] = "Zoom",
        ["wemeetapp.exe"] = "腾讯会议", ["wemeet.exe"] = "腾讯会议",
        ["ms-teams.exe"] = "Teams", ["teams.exe"] = "Teams",
        ["ciscocollabhost.exe"] = "Webex", ["webexmta.exe"] = "Webex", ["atmgr.exe"] = "Webex",
        ["wechat.exe"] = "微信", ["weixin.exe"] = "微信",
        ["dingtalk.exe"] = "钉钉",
        ["feishu.exe"] = "飞书", ["lark.exe"] = "Lark",
        ["discord.exe"] = "Discord", ["slack.exe"] = "Slack", ["skype.exe"] = "Skype",
    };
}

// MARK: 游戏

public static class GameRule
{
    /// Mac：程序自己声明的类别是游戏（public.app-category.games，或者 action-games 这些细分）
    public static bool IsGame(string? category)
    {
        var c = category?.ToLowerInvariant();
        return c != null && c.StartsWith("public.app-category.") && c.EndsWith("games");
    }

    /// Windows 没有「类别」：Xbox Game Bar 认出来的游戏（knownGames，完整路径），或者装在游戏平台的游戏文件夹里
    public static bool IsGameExe(string? exePath, ICollection<string> knownGames)
    {
        if (string.IsNullOrEmpty(exePath)) return false;
        if (knownGames.Contains(exePath)) return true;
        var p = exePath.Replace('/', '\\');
        return GameFolders.Any(f => p.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// 各家游戏平台装游戏的文件夹（启动器本身不在里面）
    public static readonly string[] GameFolders =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\Ubisoft Game Launcher\games\",
        @"\EA Games\", @"\Battle.net\", @"\miHoYo\", @"\HoYoPlay\games\",
    ];
}

// MARK: 复制

/// 剪贴板「变了几次」的计数变了 = 复制了一次（不读内容）。一分钟里复制很多次算「搬运」
public sealed class CopyRule
{
    public const int BurstCount = 8;
    public const double BurstWindow = 60;
    long? lastCount;
    List<double> times = [];

    public Happening? Update(long changeCount, double now)
    {
        try
        {
            if (lastCount is not { } last || changeCount == last) return null;   // 第一次读只记下来
            times = [.. times.Where(t => now - t < BurstWindow), now];
            return new Happening.Copied(times.Count >= BurstCount);
        }
        finally { lastCount = changeCount; }
    }
}

// MARK: 截图

/// 新出现的截图文件。启动时已经有的不算，只算刚截的（10 秒内创建的）、每张只算一次
public sealed class ScreenshotRule
{
    public const double FreshWithin = 10;
    HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

    public Happening? Added(string path, DateTimeOffset? created, DateTimeOffset now)
    {
        if (!seen.Add(path)) return null;
        if (seen.Count > 500) seen = new(StringComparer.OrdinalIgnoreCase) { path };
        if (created is not { } c) return null;
        double age = (now - c).TotalSeconds;
        return age < FreshWithin && age > -5 ? new Happening.Screenshot() : null;
    }
}

// MARK: 下载完成

/// 「下载」文件夹里的一项（只看名字、大小、是不是文件夹、有没有「从网上下载的」标记）
/// Quarantined：Mac 是 com.apple.quarantine；Windows 是浏览器加的 Zone.Identifier（网络标记）。你自己拖进来的文件没有
public readonly record struct DownloadItem(string Name, long Size, bool IsDirectory = false, bool Quarantined = true);

/// 判断「下完了」：新出现的、不是下载中的临时文件、旁边没有同名的临时文件、大小 2 秒没变。
/// 启动时已经在的不算；一次下好几个的合成一件事
public sealed class DownloadRule
{
    /// 各家浏览器下载中的临时文件（Chrome / Edge、Safari、Firefox、旧版 Opera、各种下载器）
    public static readonly HashSet<string> PartialExtensions = ["crdownload", "download", "part", "partial", "opdownload", "tmp", "!qb", "aria2"];
    public const double StableFor = 2;

    HashSet<string>? known;
    Dictionary<string, (long Size, double Since)> pending = [];

    /// 已经见过（不是新的）：感官对这些就不用去读网络标记了
    public bool IsKnown(string name) => known?.Contains(name) ?? true;
    /// 有新文件在等「大小不变」：感官要接着每秒看一次
    public bool HasPending => pending.Count > 0;

    static string Ext(string name) { int i = name.LastIndexOf('.'); return i > 0 ? name[(i + 1)..].ToLowerInvariant() : ""; }
    static string Stem(string name) { int i = name.LastIndexOf('.'); return i > 0 ? name[..i] : name; }

    public static bool IsPartial(string name) =>
        PartialExtensions.Contains(Ext(name)) || name.StartsWith('.') || name.StartsWith("Unconfirmed ") || name.StartsWith("~$");

    /// 每次文件夹有变化、或者每秒，喂一份当前的清单；返回这次下完的文件名（按名字排）
    public List<string> Update(IReadOnlyList<DownloadItem> items, double now)
    {
        var names = items.Select(i => i.Name).ToHashSet();
        if (known is not { } seen)
        {
            known = names;          // 第一次：只记下来
            return [];
        }
        // 正在下（有临时文件）的「主名字」：Firefox 先放一个 0 字节的空文件，旁边是 .part
        var busy = items.Where(i => IsPartial(i.Name)).Select(i => Stem(i.Name)).ToHashSet();
        var done = new List<string>();
        foreach (var it in items.Where(i => !seen.Contains(i.Name)))
        {
            if (IsPartial(it.Name) || !it.Quarantined || busy.Contains(it.Name) || !(it.Size > 0 || it.IsDirectory))
            {
                pending.Remove(it.Name);
                continue;
            }
            if (pending.TryGetValue(it.Name, out var p) && p.Size == it.Size)
            {
                if (now - p.Since >= StableFor) done.Add(it.Name);
            }
            else pending[it.Name] = (it.Size, now);
        }
        // 下完的不再看；临时文件也记成见过（改名成正式名字时才算新的）。没有网络标记的不记：万一标记晚一点才加上，之后还能算
        var k = seen.Union(done).Union(items.Where(i => IsPartial(i.Name)).Select(i => i.Name)).ToHashSet();
        pending = pending.Where(kv => names.Contains(kv.Key) && !done.Contains(kv.Key)).ToDictionary();
        // 被删掉的名字忘掉：之后再下一个同名的照样算
        k.IntersectWith(names);
        known = k;
        done.Sort(StringComparer.Ordinal);
        return done;
    }

    /// 一次下好几个：说第一个的名字 + 一共几个
    public static Happening? Happening(IReadOnlyList<string> done, string folder)
    {
        if (done.Count == 0) return null;
        string first = done[0];
        string name = done.Count == 1 ? first
            : Text.One("sensor.downloads.many", ("文件名", first), ("个数", $"{done.Count}"), ("其余", $"{done.Count - 1}"));
        return new Happening.Downloaded(name, Path.Combine(folder, first), done.Count);
    }
}

// MARK: 会议前举牌提醒

/// 一个日程（只有标题、时间、在哪个日历；不读地点、参会人、备注）
public sealed record CalendarEvent(string Id, string Title, DateTimeOffset Start, DateTimeOffset End, bool AllDay = false,
    string CalendarID = "", bool Declined = false, bool Canceled = false);

/// 一个日历（设置里选看哪些）。Color：0xRRGGBB
public sealed record CalendarInfo(string Id, string Name, int Color);

/// 哪些日程提醒、什么时候提醒：有具体时间的（全天的不算、跨一整天的不算、拒绝了 / 取消了的不算），
/// 开始前 lead 秒内提醒一次；已经开始了的不再提醒（电脑刚醒、App 刚开时不补）。同一个日程只提醒一次（改了时间算新的）
public sealed class MeetingReminderRule
{
    public const double Longest = 20 * 3600;
    HashSet<string> reminded = [];

    static string Key(CalendarEvent e) => $"{e.Id}|{e.Start.ToUnixTimeMilliseconds()}";

    /// 现在该提醒的（按开始时间排）；返回的都记成提醒过了
    public List<CalendarEvent> Due(IEnumerable<CalendarEvent> events, DateTimeOffset now, double lead, ICollection<string>? calendarsOff = null)
    {
        var o = events.Where(e =>
        {
            double left = (e.Start - now).TotalSeconds;
            return !e.AllDay && !e.Declined && !e.Canceled && !(calendarsOff?.Contains(e.CalendarID) ?? false)
                && (e.End - e.Start).TotalSeconds < Longest
                && left > 0 && left <= lead && !reminded.Contains(Key(e));
        }).OrderBy(e => e.Start).ToList();
        foreach (var e in o) reminded.Add(Key(e));
        if (reminded.Count > 2000) reminded = o.Select(Key).ToHashSet();
        return o;
    }

    /// 举的牌子上写什么：同一时间好几个会只举一块。时间按 zone（默认本机时区）写「9:05」
    public static Happening? Happening(IReadOnlyList<CalendarEvent> due, TimeZoneInfo? zone = null)
    {
        if (due.Count == 0) return null;
        var first = due[0];
        string title = first.Title.Trim();
        // 按「字」截（不把表情、生僻字切成两半）
        var chars = System.Globalization.StringInfo.GetTextElementEnumerator(title);
        var sb = new System.Text.StringBuilder();
        int n = 0;
        while (n < 24 && chars.MoveNext()) { sb.Append(chars.GetTextElement()); n++; }
        string one = title.Length == 0 ? Text.One("sensor.calendar.untitled") : sb.ToString();
        string name = due.Count > 1 ? Text.One("sensor.calendar.many", ("会议", one), ("个数", $"{due.Count}"), ("其余", $"{due.Count - 1}")) : one;
        var local = TimeZoneInfo.ConvertTime(first.Start, zone ?? TimeZoneInfo.Local);
        return new Happening.MeetingSoon(name, $"{local.Hour}:{local.Minute:00}");
    }
}

// MARK: 打字节奏

/// 按键计数（只有「一共按了几次」，不知道按了哪个键）每秒读一次：
/// - 连着打了一会儿（最近 10 秒里至少 15 下、分布在至少 4 次读数里，不是一下粘贴快捷键）→ 开始打字
/// - 停下来 20 秒没按 → 不打了（想一想再接着打的那种停顿不算）
/// - 一段时间里（中间没歇满 5 分钟）累计打了 40 分钟 → 「歇会儿手吧」，再打 40 分钟再说一次
public sealed class TypingRule
{
    public sealed record Tuning
    {
        public double Window = 10; public int StartKeys = 15, StartReads = 4;
        public double StopAfter = 20, LongAfter = 40 * 60, RestGap = 5 * 60;
        public static readonly Tuning Standard = new();
    }

    public readonly Tuning T;
    public bool Typing { get; private set; }
    uint? lastCount;
    readonly List<(double T, int Keys)> recent = [];
    double lastKeyAt = double.NegativeInfinity, sessionStart, lastStop = double.NegativeInfinity, stretch, remindAt;

    public TypingRule(Tuning? tuning = null)
    {
        T = tuning ?? Tuning.Standard;
        remindAt = T.LongAfter;
    }

    /// count：按键计数现在的读数；now：现在（秒，墙上时钟：电脑睡着也算歇着）
    public List<Happening> Update(uint count, double now)
    {
        try
        {
            if (lastCount is not { } last) return [];               // 第一次只记下来
            int keys = count >= last ? (int)(count - last) : 0;     // 计数器重置了：这次不算
            if (keys > 0) { recent.Add((now, keys)); lastKeyAt = now; }
            recent.RemoveAll(r => now - r.T >= T.Window);
            var o = new List<Happening>();
            if (!Typing)
            {
                int total = recent.Sum(r => r.Keys);
                if (total < T.StartKeys || recent.Count < T.StartReads) return [];
                Typing = true;
                double start = recent.Count > 0 ? recent[0].T : now;
                if (start - lastStop >= T.RestGap) { stretch = 0; remindAt = T.LongAfter; }   // 歇够了：重新算
                sessionStart = start;
                o.Add(new Happening.TypingStarted());
            }
            else if (now - lastKeyAt >= T.StopAfter)
            {
                Typing = false;
                stretch += Math.Max(0, lastKeyAt - sessionStart);
                lastStop = lastKeyAt;
                recent.Clear();
                return [new Happening.TypingStopped()];
            }
            if (stretch + (now - sessionStart) >= remindAt)
            {
                remindAt += T.LongAfter;
                o.Add(new Happening.TypedLong());
            }
            return o;
        }
        finally { lastCount = count; }
    }
}
