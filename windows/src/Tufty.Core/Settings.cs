using System.Text.Json.Nodes;
using Tufty.Core.Json;
using static Tufty.Core.Json.SwiftJson;

namespace Tufty.Core;

// 照着 Mac 版 Profiles.swift（AppSettings）、Preferences.swift、Pomodoro.swift、Voice.swift、Chat.swift 翻的数据部分。
// 存在 settings.json，写法和 Mac 版一字不差

/// 全局设置
public sealed class AppSettings : Stored
{
    /// 不用时自动躲到侧边
    public bool AutoHide = true;
    /// 在别的 App 的窗口顶上走、坐、跳上去
    public bool WindowPlay = true;
    /// 现在在桌面上的桌宠（按上场顺序）
    public List<Guid> ActivePetIDs = [];
    /// 被用户关掉的电脑联动
    public List<string> DisabledSensors = [];
    /// 桌宠全部隐藏了
    public bool PetsHidden;
    /// 界面风格。认不出的值按默认风格处理
    public string ThemeID = "mist";
    /// 桌宠大小（1 = 标准）
    public double PetScale
    {
        get => petScale;
        set => petScale = PetSize.Clamp(value);
    }
    double petScale = PetSize.Standard;
    /// 提醒频率
    public ReminderFrequency Reminders = ReminderFrequency.Normal;
    /// 隐藏 / 显示全部桌宠的全局快捷键（Mac 的按键编号；Windows 的快捷键 W3 再定）
    public HotKeySpec HideHotKey = HotKeySpec.HidePetsDefault;
    public bool HideHotKeyOn = true;
    /// 看过（或者跳过了）首次启动的介绍
    public bool Onboarded;
    /// 电脑联动各项的开关。没设过的按各项自己的默认
    public Dictionary<string, bool> LinkSwitches = [];
    /// 全屏时桌宠自动安静
    public bool QuietInFullscreen = true;
    /// 番茄钟：App 重开后接着算
    public Pomodoro Pomodoro = new();
    /// 会议提醒：提前几分钟
    public int CalendarLead = 5;
    /// 会议提醒：不看的日历
    public List<string> CalendarsOff = [];
    /// 会议提醒（只有 Windows）：日历订阅链接。Mac 读系统日历，用不着；Mac 读到这一项会忽略
    public List<CalendarFeed> CalendarFeeds = [];
    /// 会说话的设置（API Key 不在这里）
    public VoiceSettings Voice = new();
    /// 会说话花了多少钱
    public VoiceLedger VoiceSpend = new();
    /// 今天的几件小事各几次
    public DayTally Today = new();
    /// 鼠标跟班开着
    public bool TagalongOn;
    /// 哪一只当跟班；null = 默认的团子
    public Guid? TagalongID;
    public TagalongSize TagalongSize = TagalongSize.Medium;
    /// 内置团子上次穿的造型（Mac defaultPetStyle）。原样存回去：认不出的值（以后的新造型）不丢，显示时按卫衣
    public PetStyle DefaultPetStyle = PetStyle.Hoodie;
    /// 看过的最新一次崩溃
    public DateTimeOffset? SeenCrashAt;
    /// 界面语言（多语言 L2）：null = 跟随系统；"zh-Hans" / "ko" / "en"。换了要重开才生效
    public string? Language;

    /// 启动时要不要打开新手介绍：没看过，而且一只桌宠都还没做
    public static bool NeedsOnboarding(AppSettings s, int petCount) => !s.Onboarded && petCount == 0;

    public AppSettings Copy() => From(ToJson());

    public override JsonNode ToJson()
    {
        var o = new JsonObject
        {
            ["autoHide"] = AutoHide,
            ["activePetIDs"] = SwiftJson.Array(ActivePetIDs, SwiftJson.Uuid),
            ["disabledSensors"] = SwiftJson.Array(DisabledSensors, s => JsonValue.Create(s)),
            ["petsHidden"] = PetsHidden,
            ["themeID"] = ThemeID,
            ["petScale"] = PetScale,
            ["reminders"] = Raw.Node(Reminders),
            ["hideHotKey"] = HideHotKey.ToJson(),
            ["hideHotKeyOn"] = HideHotKeyOn,
            ["onboarded"] = Onboarded,
            ["windowPlay"] = WindowPlay,
            ["linkSwitches"] = new JsonObject(LinkSwitches.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
            ["quietInFullscreen"] = QuietInFullscreen,
            ["pomodoro"] = Pomodoro.ToJson(),
            ["calendarLead"] = CalendarLead,
            ["calendarsOff"] = SwiftJson.Array(CalendarsOff, s => JsonValue.Create(s)),
            ["voice"] = Voice.ToJson(),
            ["voiceSpend"] = VoiceSpend.ToJson(),
            ["today"] = Today.ToJson(),
            ["tagalongOn"] = TagalongOn,
            ["tagalongSize"] = Raw.Node(TagalongSize),
            ["defaultPetStyle"] = DefaultPetStyle.RawValue,
        };
        if (TagalongID is { } t) o["tagalongID"] = SwiftJson.Uuid(t);
        if (CalendarFeeds.Count > 0) o["calendarFeeds"] = new JsonArray([.. CalendarFeeds.Select(f => f.ToJson())]);
        if (SeenCrashAt is { } c)
        {
            o["seenCrashAt"] = SwiftJson.Date(c);
            // 精确到小数的那份（Mac 审计修过）：只存到秒的话，重开以后同一次崩溃又算「新的」
            o["seenCrashSeconds"] = (c.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / (double)TimeSpan.TicksPerSecond;
        }
        if (Language is { } l) o["language"] = l;
        return o;
    }

    /// 读的时候缺字段就用默认值；哪一项坏了只影响它自己（和 Mac 版一样，Mac 审计以后前几项也改成了这样）
    public static AppSettings From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        var s = new AppSettings
        {
            AutoHide = o.Loose("autoHide", Bool) ?? true,
            DisabledSensors = o.LooseRef("disabledSensors", x => SwiftJson.List(x, SwiftJson.String)) ?? [],
            // 有这一项但读不懂：宁可先藏起来（和 Mac 一样）
            PetsHidden = o.Loose("petsHidden", Bool) ?? o.Raw.ContainsKey("petsHidden"),
            ThemeID = o.LooseRef("themeID", SwiftJson.String) ?? "mist",
            PetScale = o.Loose("petScale", Double) ?? PetSize.Standard,
            Reminders = o.Loose("reminders", x => Raw.Or(x, ReminderFrequency.Normal)) ?? ReminderFrequency.Normal,
            // 存坏了的快捷键（缺字段、不合规）就用默认的
            HideHotKey = o.LooseRef("hideHotKey", HotKeySpec.From) is { Problem: null } k ? k : HotKeySpec.HidePetsDefault,
            HideHotKeyOn = o.Loose("hideHotKeyOn", Bool) ?? true,
            Onboarded = o.Loose("onboarded", Bool) ?? false,
            WindowPlay = o.Loose("windowPlay", Bool) ?? true,
            LinkSwitches = o.LooseRef("linkSwitches", x => SwiftJson.Dict(x, Bool)) ?? [],
            QuietInFullscreen = o.Loose("quietInFullscreen", Bool) ?? true,
            Pomodoro = o.LooseRef("pomodoro", Pomodoro.From) ?? new Pomodoro(),
            CalendarLead = o.Loose("calendarLead", Int) ?? 5,
            CalendarsOff = o.LooseRef("calendarsOff", x => SwiftJson.List(x, SwiftJson.String)) ?? [],
            Voice = o.LooseRef("voice", VoiceSettings.From) ?? new VoiceSettings(),
            VoiceSpend = o.LooseRef("voiceSpend", VoiceLedger.From) ?? new VoiceLedger(),
            Today = o.LooseRef("today", DayTally.From) ?? new DayTally(),
            TagalongOn = o.Loose("tagalongOn", Bool) ?? false,
            TagalongID = o.Loose("tagalongID", SwiftJson.Uuid),
            TagalongSize = o.Loose("tagalongSize", Raw.Strict<TagalongSize>) ?? TagalongSize.Medium,
            // 缺了、不是字符串、空字符串：卫衣（Mac 一样）
            DefaultPetStyle = o.LooseRef("defaultPetStyle", SwiftJson.String) is { Length: > 0 } ds ? new PetStyle(ds) : PetStyle.Hoodie,
            SeenCrashAt = o.Loose("seenCrashSeconds", x => DateTimeOffset.UnixEpoch.AddTicks((long)Math.Round(Double(x) * TimeSpan.TicksPerSecond)))
                ?? o.Loose("seenCrashAt", SwiftJson.Date),
            Language = o.LooseRef("language", SwiftJson.String),
            CalendarFeeds = o.LooseRef("calendarFeeds", x => SwiftJson.List(x, CalendarFeed.From)) ?? [],
        };
        // 认不出的 id 跳过、重复的只留一个；旧版（只能放一只）存的是 activePetID
        s.ActivePetIDs = o.LooseRef("activePetIDs", x => SwiftJson.List(x, SwiftJson.String)) is { } ids
            ? ids.Select(t => Guid.TryParse(t, out var g) ? g : (Guid?)null).OfType<Guid>().Distinct().ToList()
            : o.Loose("activePetID", SwiftJson.Uuid) is { } one ? [one] : [];
        return s;
    }
}

/// 提醒频率：深夜催睡觉、饿了要吃的，多久说一次。认不出的值按「正常」
public enum ReminderFrequency { Fewer, Normal, More }

public static class ReminderFrequencyInfo
{
    public static string Title(this ReminderFrequency f) => Text.One($"frequency.{Text.KeyOf(f)}.title");

    public static string Detail(this ReminderFrequency f) => Text.One($"frequency.{Text.KeyOf(f)}.detail");

    /// 深夜催睡觉的间隔（秒）
    public static double LateNightCooldown(this ReminderFrequency f) => f switch
    {
        ReminderFrequency.Fewer => 2700, ReminderFrequency.Normal => 900, _ => 480,
    };

    /// 饿了念叨的间隔（秒）
    public static double HungerInterval(this ReminderFrequency f) => f switch
    {
        ReminderFrequency.Fewer => 240, ReminderFrequency.Normal => 90, _ => 45,
    };
}

/// 一个全局快捷键：按键 + 修饰键。存的是 Mac 的按键编号（和 Mac 版格式一样）；Windows 怎么对应 W3 再定
public sealed record HotKeySpec(int KeyCode, string Key, bool Control = false, bool Option = false, bool Shift = false, bool Command = false)
{
    /// 默认：⌃⌥P 隐藏 / 显示全部桌宠
    public static readonly HotKeySpec HidePetsDefault = new(35, "P", Control: true, Option: true);

    /// 键帽：⌃ ⌥ ⇧ ⌘ 的顺序和系统菜单一样，最后是键
    public List<string> Caps
    {
        get
        {
            var c = new List<string>();
            if (Control) c.Add("⌃");
            if (Option) c.Add("⌥");
            if (Shift) c.Add("⇧");
            if (Command) c.Add("⌘");
            c.Add(Key);
            return c;
        }
    }

    public string Display => string.Concat(Caps);

    static readonly HashSet<string> SystemCommandKeys = ["A", "C", "V", "X", "Z", "Q", "W", "S", "N", "O", "P", "F", "H", "M", "T", "R", "⇥", "空格"];

    /// 为什么不能用（null = 能用）。至少要有 ⌃ ⌥ ⌘ 之一，不然平时打字就会触发
    public string? Problem
    {
        get
        {
            if (!(Control || Option || Command))
                return Shift ? "只加 ⇧ 不够，打大写字母时就会触发。再加上 ⌃、⌥ 或 ⌘" : "要加上 ⌃、⌥ 或 ⌘，不然平时打字就会触发";
            if (Command && !Control && !Option)
            {
                string k = Key.ToUpperInvariant();
                if (SystemCommandKeys.Contains(k)) return $"{(Shift ? "⌘⇧" : "⌘")}{Key} 是常用的快捷键，换一个吧（可以加上 ⌃ 或 ⌥）";
                if (Shift && k is "3" or "4" or "5") return $"⌘⇧{Key} 是系统截屏，换一个吧";
            }
            return null;
        }
    }

    public JsonNode ToJson() => new JsonObject
    {
        ["keyCode"] = KeyCode, ["key"] = Key,
        ["control"] = Control, ["option"] = Option, ["shift"] = Shift, ["command"] = Command,
    };

    public static HotKeySpec From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new(o.Required("keyCode", Int), o.Required("key", SwiftJson.String), o.Required("control", Bool),
            o.Required("option", Bool), o.Required("shift", Bool), o.Required("command", Bool));
    }
}

/// 桌宠大小
public static class PetSize
{
    public const double Min = 0.7, Max = 1.5, Standard = 1.0;

    /// 夹在范围里，并且对齐到 0.05
    public static double Clamp(double s)
    {
        if (!double.IsFinite(s)) return Standard;
        return Math.Round(Math.Min(Math.Max(s, Min), Max) * 20, MidpointRounding.AwayFromZero) / 20;
    }

    /// 给人看的：小 / 标准 / 大 + 百分比
    public static string Label(double s)
    {
        int pct = (int)Math.Round(s * 100, MidpointRounding.AwayFromZero);
        string word = Text.One(s < 0.95 ? "pet.size.smaller" : s > 1.05 ? "pet.size.larger" : "pet.size.standard");
        return Text.One("pet.size.label", ("大小", word), ("百分比", $"{pct}"));
    }
}

/// 鼠标跟班多大（相对桌宠大小）
public enum TagalongSize { Small, Medium, Large }

public static class TagalongSizeInfo
{
    public static string Title(this TagalongSize s) => Text.One($"tagalongSize.{Text.KeyOf(s)}");
    public static double Factor(this TagalongSize s) => s switch { TagalongSize.Small => 0.25, TagalongSize.Medium => 0.35, _ => 0.5 };
}

// MARK: - 番茄钟（存档部分；计时规则 W1.3 再翻）

public sealed class Pomodoro : Stored
{
    public enum Phase { Idle, Focus, ShortBreak, LongBreak }

    /// 每段多长（秒）。默认 25 / 5 / 15 分钟
    public sealed record Lengths(double Focus = 25 * 60, double ShortBreak = 5 * 60, double LongBreak = 15 * 60)
    {
        public static readonly Lengths Standard = new();

        public double Of(Phase p) => p switch
        {
            Phase.Focus => Focus, Phase.ShortBreak => ShortBreak, Phase.LongBreak => LongBreak, _ => 0,
        };

        public JsonNode ToJson() => new JsonObject { ["focus"] = Focus, ["shortBreak"] = ShortBreak, ["longBreak"] = LongBreak };

        public static Lengths From(JsonNode n)
        {
            var o = SwiftJson.Object(n);
            return new(o.Required("focus", Double), o.Required("shortBreak", Double), o.Required("longBreak", Double));
        }
    }

    /// Mac 的 Date 内部是「从 2001-01-01 起多少秒」，番茄钟的结束时间就存这个数（不取整到秒）
    public static readonly DateTimeOffset ReferenceDate = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public Lengths Length = Lengths.Standard;
    public Phase CurrentPhase = Phase.Idle;
    /// 在走：这一段几点结束（从 2001-01-01 起的秒数，原样存）
    public double? EndsAtSeconds;
    /// 暂停了：这一段还剩多少秒
    public double? PausedLeft;
    /// 这一轮已经完成了几个
    public int Round;
    /// 今天完成了几个、是哪一天
    public int DoneCount;
    public string DoneDay = "";

    public DateTimeOffset? EndsAt
    {
        get => EndsAtSeconds is { } s ? ReferenceDate.AddTicks((long)Math.Round(s * TimeSpan.TicksPerSecond)) : null;
        set => EndsAtSeconds = value is { } d ? Ref(d) : null;
    }

    // MARK: 计时规则（照 Mac 版 Pomodoro.swift；时间都按「从 2001-01-01 起的秒数」算，和 Mac 的 Date 一样）

    /// 几个番茄之后休息长一点（长休息完这一整轮就结束）
    public const int RoundsPerCycle = 4;
    /// 一段结束时如果已经过了这么久都没人管（电脑睡着了、App 没开），就不接着下一段，直接停
    public const double StaleAfter = 5 * 60.0;

    public Pomodoro() { }
    public Pomodoro(Lengths lengths) { Length = lengths; }

    static double Ref(DateTimeOffset d) => (d - ReferenceDate).Ticks / (double)TimeSpan.TicksPerSecond;

    public bool IsRunning => EndsAtSeconds != null;
    public bool IsPaused => PausedLeft != null;
    public bool IsActive => CurrentPhase != Phase.Idle;

    /// 这一段还剩几秒
    public double Remaining(DateTimeOffset now)
    {
        if (PausedLeft is { } p) return p;
        if (EndsAtSeconds is not { } e) return 0;
        return Math.Max(0, e - Ref(now));
    }

    /// 今天完成了几个（zone = 按哪个时区算「今天」，默认本机）
    public int DoneToday(DateTimeOffset now, TimeZoneInfo? zone = null) => DoneDay == DayKey.Day(now, zone) ? DoneCount : 0;

    /// 开始专注（正在休息时按 = 提前结束休息）
    public List<Happening> Start(DateTimeOffset now)
    {
        if (CurrentPhase == Phase.Focus) return Resume(now);
        if (CurrentPhase == Phase.Idle) Round = 0;
        Begin(Phase.Focus, now);
        return [new Happening.FocusStarted()];
    }

    public List<Happening> Pause(DateTimeOffset now)
    {
        if (EndsAtSeconds is not { } e) return [];
        PausedLeft = Math.Max(0, e - Ref(now));
        EndsAtSeconds = null;
        // 专注暂停：桌宠先放下书（免打扰也解除），继续时再拿起来
        return CurrentPhase == Phase.Focus ? [new Happening.FocusEnded()] : [];
    }

    public List<Happening> Resume(DateTimeOffset now)
    {
        if (PausedLeft is not { } p) return [];
        PausedLeft = null;
        EndsAtSeconds = Ref(now) + p;
        return CurrentPhase == Phase.Focus ? [new Happening.FocusStarted()] : [];
    }

    /// 跳过这一段：专注跳过不算完成，直接去休息；休息跳过直接开始下一个专注
    public List<Happening> Skip(DateTimeOffset now)
    {
        switch (CurrentPhase)
        {
            case Phase.Idle: return [];
            case Phase.Focus:
                bool isLong = Round + 1 >= RoundsPerCycle;
                Round += 1;
                Begin(isLong ? Phase.LongBreak : Phase.ShortBreak, now);
                return [new Happening.BreakStarted()];
            default:
                if (CurrentPhase == Phase.LongBreak) Round = 0;
                Begin(Phase.Focus, now);
                return [new Happening.FocusStarted()];
        }
    }

    public List<Happening> Stop()
    {
        if (CurrentPhase == Phase.Idle) return [];
        bool wasFocus = CurrentPhase == Phase.Focus && !IsPaused;
        Reset();
        return wasFocus ? [new Happening.FocusEnded()] : [];
    }

    /// 每秒（或者 App 刚打开、电脑刚醒）调一次
    public List<Happening> Tick(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (EndsAtSeconds is not { } e || Ref(now) < e) return [];
        bool late = Ref(now) - e > StaleAfter;
        switch (CurrentPhase)
        {
            case Phase.Focus:
            {
                // 专注满了：记一个（算在结束那天）
                string d = DayKey.Day(ReferenceDate.AddTicks((long)Math.Round(e * TimeSpan.TicksPerSecond)), zone);
                if (DoneDay != d) { DoneDay = d; DoneCount = 0; }
                DoneCount += 1;
                Round += 1;
                if (late) { Reset(); return [new Happening.FocusEnded()]; }
                Begin(Round >= RoundsPerCycle ? Phase.LongBreak : Phase.ShortBreak, now);
                return [new Happening.BreakStarted()];
            }
            case Phase.ShortBreak:
                if (late) { Reset(); return []; }
                Begin(Phase.Focus, now);
                return [new Happening.FocusStarted()];
            case Phase.LongBreak:
                // 一整轮完了，停下来（不然人走了它还一直转）
                Reset();
                return [];
            default:
                return [];
        }
    }

    void Begin(Phase p, DateTimeOffset now)
    {
        CurrentPhase = p;
        PausedLeft = null;
        EndsAtSeconds = Ref(now) + Length.Of(p);
    }

    void Reset()
    {
        CurrentPhase = Phase.Idle;
        EndsAtSeconds = null;
        PausedLeft = null;
        Round = 0;
    }

    /// 「12:05」这样的剩余时间
    public static string Clock(double seconds)
    {
        int s = (int)Math.Ceiling(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    public static string Title(Phase p) => Text.One($"pomodoro.{Text.KeyOf(p)}");

    public static bool IsBreak(Phase p) => p is Phase.ShortBreak or Phase.LongBreak;

    public override JsonNode ToJson()
    {
        var o = new JsonObject
        {
            ["lengths"] = Length.ToJson(),
            ["phase"] = Raw.Node(CurrentPhase),
            ["round"] = Round,
            ["doneCount"] = DoneCount,
            ["doneDay"] = DoneDay,
        };
        if (EndsAtSeconds is { } e) o["endsAt"] = e;
        if (PausedLeft is { } p) o["pausedLeft"] = p;
        return o;
    }

    public static Pomodoro From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new Pomodoro
        {
            Length = o.StrictRef("lengths", Lengths.From) ?? Lengths.Standard,
            CurrentPhase = o.Strict("phase", Raw.Strict<Phase>) ?? Phase.Idle,
            EndsAtSeconds = o.Loose("endsAt", Double),
            PausedLeft = o.Strict("pausedLeft", Double),
            Round = o.Strict("round", Int) ?? 0,
            DoneCount = o.Strict("doneCount", Int) ?? 0,
            DoneDay = o.StrictRef("doneDay", SwiftJson.String) ?? "",
        };
    }
}

// MARK: - 会说话（设置和花费；发请求的部分 W7 再翻）

/// 用谁的模型
public enum VoiceEngineKind { Apple, Claude }

/// Claude 用哪一档（存档里是模型名）
public enum ClaudeModel { Opus, Sonnet, Haiku }

public static class ClaudeModelInfo
{
    public static string Id(this ClaudeModel m) => m switch
    {
        ClaudeModel.Opus => "claude-opus-5-5", ClaudeModel.Sonnet => "claude-sonnet-5-5", _ => "claude-haiku-5-5",
    };

    public static ClaudeModel? Parse(string id) => Enum.GetValues<ClaudeModel>().Cast<ClaudeModel?>().FirstOrDefault(m => m!.Value.Id() == id);

    public static string Title(this ClaudeModel m) => m switch
    {
        ClaudeModel.Opus => "Opus 5.5", ClaudeModel.Sonnet => "Sonnet 5.5", _ => "Haiku 5.5",
    };
}

public sealed class VoiceSettings : Stored
{
    /// 总开关（默认关：不打开一个字都不往外发）
    public bool On;
    public VoiceEngineKind Engine = VoiceEngineKind.Apple;
    public ClaudeModel Model = ClaudeModel.Opus;
    /// 每天最多花多少美元；null = 不设上限（存成 -1）
    public double? DailyCap = 1.0;
    /// 事件台词能不能带具体内容；默认不带
    public bool ShareDetails;

    public static readonly double?[] CapChoices = [0.3, 1, 3, null];

    public override JsonNode ToJson() => new JsonObject
    {
        ["on"] = On,
        ["engine"] = Raw.Node(Engine),
        ["model"] = Model.Id(),
        ["dailyCap"] = DailyCap ?? -1,
        ["shareDetails"] = ShareDetails,
    };

    public static VoiceSettings From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        double cap = o.Strict("dailyCap", Double) ?? 1;
        return new VoiceSettings
        {
            On = o.Strict("on", Bool) ?? false,
            Engine = o.Loose("engine", Raw.Strict<VoiceEngineKind>) ?? VoiceEngineKind.Apple,
            Model = o.Loose("model", x => ClaudeModelInfo.Parse(SwiftJson.String(x)) ?? throw new DecodeException("不认识的模型")) ?? ClaudeModel.Opus,
            DailyCap = cap < 0 ? null : cap,
            ShareDetails = o.Strict("shareDetails", Bool) ?? false,
        };
    }
}

/// 花了多少钱（按天、按月记）
public sealed class VoiceLedger : Stored
{
    public string Day = "";
    public double DayUSD;
    public int DayRequests;
    public string Month = "";
    public double MonthUSD;

    public void Add(double usd, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        string d = DayKey.Day(now, zone), m = DayKey.Month(now, zone);
        if (Day != d) { Day = d; DayUSD = 0; DayRequests = 0; }
        if (Month != m) { Month = m; MonthUSD = 0; }
        DayUSD += usd; MonthUSD += usd; DayRequests += 1;
    }

    public double Today(DateTimeOffset now, TimeZoneInfo? zone = null) => Day == DayKey.Day(now, zone) ? DayUSD : 0;

    /// 今天问了几次
    public int RequestsToday(DateTimeOffset now, TimeZoneInfo? zone = null) => Day == DayKey.Day(now, zone) ? DayRequests : 0;

    public double ThisMonth(DateTimeOffset now, TimeZoneInfo? zone = null) => Month == DayKey.Month(now, zone) ? MonthUSD : 0;

    /// 今天花到上限了
    public bool OverCap(double? cap, DateTimeOffset now, TimeZoneInfo? zone = null) => cap is { } c && Today(now, zone) >= c;

    /// 「$0.12」「不到 $0.01」
    public static string Money(double usd)
    {
        if (usd <= 0) return "$0";
        if (usd < 0.01) return Text.One("voice.cost.underCent");
        return "$" + usd.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
    }

    public override JsonNode ToJson() => new JsonObject
    {
        ["day"] = Day, ["dayUSD"] = DayUSD, ["dayRequests"] = DayRequests, ["month"] = Month, ["monthUSD"] = MonthUSD,
    };

    public static VoiceLedger From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new VoiceLedger
        {
            Day = o.Required("day", SwiftJson.String),
            DayUSD = o.Required("dayUSD", Double),
            DayRequests = o.Required("dayRequests", Int),
            Month = o.Required("month", SwiftJson.String),
            MonthUSD = o.Required("monthUSD", Double),
        };
    }
}

/// 今天的几件小事各发生了几次（只有次数，没有内容）
public sealed class DayTally : Stored
{
    public enum Kind { Fed, Petted, Downloaded, Screenshot, Meeting, TypedLong }

    /// 哪一天（「2026-12-10」这样，月、日不补零，和 Mac 一样）
    public string Day = "";
    public Dictionary<string, int> Counts = [];

    public void Bump(Kind k, DateTimeOffset now, int by = 1, TimeZoneInfo? zone = null)
    {
        if (by <= 0) return;
        string d = DayKey.Day(now, zone);
        if (Day != d) { Day = d; Counts = []; }
        string key = Raw.Of(k);
        Counts[key] = Counts.GetValueOrDefault(key) + by;
    }

    public int Count(Kind k, DateTimeOffset now, TimeZoneInfo? zone = null) =>
        Day == DayKey.Day(now, zone) ? Counts.GetValueOrDefault(Raw.Of(k)) : 0;

    /// 今天发生过的（没发生的不说），番茄钟的次数从番茄钟那边拿
    public List<string> Lines(DateTimeOffset now, int pomodoros = 0, TimeZoneInfo? zone = null)
    {
        var output = new List<string>();
        foreach (var k in Enum.GetValues<Kind>())
        {
            int n = Count(k, now, zone);
            if (n > 0) output.Add(Line(k, n));
        }
        if (pomodoros > 0) output.Add(Text.One("today.pomodoros", ("个数", $"{pomodoros}")));
        return output;
    }

    /// 带给模型的一句（从桌宠的角度说）
    static string Line(Kind k, int n) => Text.One($"today.{Text.KeyOf(k)}", ("个数", $"{n}"));

    public override JsonNode ToJson() => new JsonObject
    {
        ["day"] = Day,
        ["counts"] = new JsonObject(Counts.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
    };

    public static DayTally From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new DayTally { Day = o.Required("day", SwiftJson.String), Counts = o.Required("counts", x => SwiftJson.Dict(x, Int)) };
    }
}

/// 一个日历订阅链接（.ics）。Name：读到的日历名字（日历自己写的），没读到过是 null
public sealed record CalendarFeed(string Url, string? Name = null)
{
    /// 在设置里（「不看的日历」）、日程上用的编号：链接的摘要（不把链接本身到处存）
    public string Id => "feed:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Url)))[..12].ToLowerInvariant();

    public JsonNode ToJson()
    {
        var o = new JsonObject { ["url"] = Url };
        if (Name is { } n) o["name"] = n;
        return o;
    }

    public static CalendarFeed From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new(o.Required("url", SwiftJson.String), o.LooseRef("name", SwiftJson.String));
    }

    /// 你粘贴进来的东西整理成能读的链接：webcal:// 换成 https://；本机的 .ics 文件也行。不像链接的返回 null
    public static string? Normalize(string? input)
    {
        var s = input?.Trim().Trim('"', '\'', '<', '>') ?? "";
        if (s.Length == 0) return null;
        if (s.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[9..];
        else if (s.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[10..];
        if (Uri.TryCreate(s, UriKind.Absolute, out var u))
        {
            if ((u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && u.Host.Length > 0) return u.AbsoluteUri;
            if (u.IsFile && u.LocalPath.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)) return u.AbsoluteUri;
        }
        return null;
    }
}
