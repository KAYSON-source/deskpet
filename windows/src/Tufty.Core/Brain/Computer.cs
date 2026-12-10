namespace Tufty.Core;

// 电脑联动的纯规则：发生了什么、派谁去、免打扰。照着 Mac 版 Sources/PetCore/Computer.swift 翻

/// 电脑联动的一件事，带上桌宠反应要用的内容（文件名、会议标题……）
public abstract record Happening
{
    // 电脑热 / CPU 忙
    public sealed record Busy : Happening;
    public sealed record Overheated : Happening;
    public sealed record Cooled : Happening;
    // 电量
    public sealed record BatteryLow(int Percent) : Happening;
    public sealed record PluggedIn : Happening;
    // 切换 App
    public sealed record GameOpened(string App) : Happening;
    public sealed record MeetingStarted(string App) : Happening;
    public sealed record MeetingEnded : Happening;
    // 复制、截图
    public sealed record Copied(bool Burst) : Happening;
    public sealed record Screenshot : Happening;
    // 番茄钟
    public sealed record FocusStarted : Happening;
    public sealed record BreakStarted : Happening;
    public sealed record FocusEnded : Happening;
    // 下载、日历
    public sealed record Downloaded(string Name, string Path) : Happening;
    public sealed record MeetingSoon(string Title, string Time) : Happening;
    // 打字
    public sealed record TypingStarted : Happening;
    public sealed record TypingStopped : Happening;
    public sealed record TypedLong : Happening;

    /// 属于哪一项联动（设置里一项一个开关）
    public PetLink Link => this switch
    {
        Busy or Overheated or Cooled => PetLink.Heat,
        BatteryLow or PluggedIn => PetLink.Battery,
        GameOpened or MeetingStarted or MeetingEnded => PetLink.Apps,
        Copied => PetLink.Copy,
        Screenshot => PetLink.Screenshot,
        FocusStarted or BreakStarted or FocusEnded => PetLink.Pomodoro,
        Downloaded => PetLink.Downloads,
        MeetingSoon => PetLink.Calendar,
        _ => PetLink.Typing,
    };

    /// 「状态」类：一个持续状态的开始 / 结束。一定要送到，不受冷却和免打扰影响；免打扰时只是不出声
    public bool IsState => this is Busy or Overheated or Cooled or BatteryLow or PluggedIn or MeetingStarted or MeetingEnded
        or FocusStarted or BreakStarted or FocusEnded or TypingStarted or TypingStopped;

    /// 只有跟班一只的时候，在指针旁边冒的那句。null = 不说
    public string? TagalongLine => this switch
    {
        Downloaded d => $"「{d.Name}」下载好了",
        MeetingSoon m => $"{m.Time} 要开会：{m.Title}",
        BatteryLow b => $"电量只剩 {b.Percent}% 了",
        PluggedIn => "充上电啦",
        Overheated => "电脑好烫…",
        Screenshot => "咔嚓!",
        FocusStarted => "一起专注!",
        BreakStarted => "休息一下!",
        MeetingEnded => "开完会啦?",
        TypedLong => "歇会儿手吧",
        GameOpened g => $"玩{g.App}呀",
        _ => null,
    };

    /// 免打扰时也要提醒（会议马上开始）
    public bool Urgent => this is MeetingSoon;

    /// 派谁去：一只（离你鼠标最近的）/ 大家
    public Audience Audience => this is Busy or Overheated or Cooled or BatteryLow or PluggedIn or MeetingStarted or MeetingEnded
        or FocusStarted or BreakStarted or FocusEnded or TypingStopped ? Audience.Everyone : Audience.One;

    /// 同一类事多久内不重复反应（秒，按「提醒频率：正常」算）；null = 不限
    public (string Key, double Seconds)? Cooldown => this switch
    {
        Copied c => c.Burst ? ("copy-burst", 300) : ("copy", 45),
        Screenshot => ("screenshot", 20),
        GameOpened => ("game", 600),
        TypedLong => ("typedLong", 1800),
        Downloaded => ("download", 8),
        _ => null,
    };

    /// 演示用的一份（设置页「让它演示一下」）
    public static Happening[] Demo(PetLink l) => l switch
    {
        PetLink.Heat => [new Busy()],
        PetLink.Battery => [new BatteryLow(18)],
        PetLink.Apps => [new GameOpened("小游戏")],
        PetLink.Copy => [new Copied(false)],
        PetLink.Screenshot => [new Screenshot()],
        PetLink.Pomodoro => [new FocusStarted()],
        PetLink.Downloads => [new Downloaded("旅行照片.zip", Path.Combine(Path.GetTempPath(), "旅行照片.zip"))],
        PetLink.Calendar => [new MeetingSoon("产品评审", "10:30")],
        _ => [new TypingStarted()],
    };

    /// 演示完多久收尾（状态类的要发一个「结束」）；null = 不用收尾
    public static (double After, Happening End)? DemoEnd(PetLink l) => l switch
    {
        PetLink.Heat => (7, new Cooled()),
        PetLink.Battery => (6, new PluggedIn()),
        PetLink.Pomodoro => (8, new FocusEnded()),
        PetLink.Typing => (7, new TypingStopped()),
        _ => null,
    };
}

/// 派几只去反应
public enum Audience { One, Everyone }

/// 联动项（设置里一项一行）。存档里是 rawValue（heat、battery……）
public enum PetLink { Heat, Battery, Apps, Copy, Screenshot, Pomodoro, Downloads, Calendar, Typing }

public static class PetLinkInfo
{
    public static string Name(this PetLink l) => l switch
    {
        PetLink.Heat => "电脑热了会流汗",
        PetLink.Battery => "快没电时犯困",
        PetLink.Apps => "打开游戏、开会时",
        PetLink.Copy => "复制时飘便签",
        PetLink.Screenshot => "截图时比耶",
        PetLink.Pomodoro => "番茄钟陪你专注",
        PetLink.Downloads => "下载完叼文件来",
        PetLink.Calendar => "会议前举牌提醒",
        _ => "陪你一起打字",
    };

    /// 说明。Windows 上的说法（「访达」→「文件夹」，菜单栏 → 托盘）；意思和 Mac 版一样
    public static string Detail(this PetLink l) => l switch
    {
        PetLink.Heat => "电脑一直很忙、发热时，它冒汗、扇扇子；凉下来了会告诉你",
        PetLink.Battery => "电量低于 20% 又没在充电，它走得慢、打哈欠；插上电源会蹦一下",
        PetLink.Apps => "打开游戏它凑过来看；开视频会议时自己躲到边上不出声",
        PetLink.Copy => "复制一下头顶飘张小便签。只知道「复制了」，不看复制了什么",
        PetLink.Screenshot => "截图时比个耶「拍到我了吗」",
        PetLink.Pomodoro => "专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在托盘菜单或右键菜单里开始",
        PetLink.Downloads => "下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在文件夹里显示",
        PetLink.Calendar => "会议快开始时（默认提前 5 分钟），它走到屏幕中间举牌写着几点、什么会；点它一下表示知道了",
        _ => "你连续打字时它坐下跟着敲小键盘。只数按键次数，不知道按了什么",
    };

    /// 需要什么权限；null = 不需要
    public static string? Permission(this PetLink l) => l switch
    {
        PetLink.Downloads => "「下载」文件夹（只看有没有新文件、叫什么，不打开文件）",
        PetLink.Calendar => "日历（只读，只在本机看）",
        _ => null,
    };

    /// 默认开不开（要权限的、可能嫌吵的默认关）
    public static bool DefaultOn(this PetLink l) => l is not (PetLink.Downloads or PetLink.Calendar or PetLink.Typing);

    /// 电脑联动的冷却时间乘多少
    public static double LinkScale(this ReminderFrequency f) => f switch
    {
        ReminderFrequency.Fewer => 2, ReminderFrequency.Normal => 1, _ => 0.5,
    };
}

// MARK: - 道具

/// 桌宠手里 / 身边的道具
public abstract record Prop
{
    public sealed record Fan : Prop;
    public sealed record Sign(string Text) : Prop;
    public sealed record File(string Name, string Path) : Prop;
    public sealed record Keyboard : Prop;
    public sealed record Book : Prop;

    public PropKind Kind => this switch
    {
        Fan => PropKind.Fan, Sign => PropKind.Sign, File => PropKind.File, Keyboard => PropKind.Keyboard, _ => PropKind.Book,
    };
}

public enum PropKind { Fan, Sign, File, Keyboard, Book }

public static class PropKindInfo
{
    /// 什么姿势下拿得住（睡着、被拎着、躲边、打滚、趴着时先收起来）。书和键盘要坐下才拿出来
    public static bool Shown(this PropKind k, PetMode mode) => mode switch
    {
        PetMode.Sleeping or PetMode.Dragging or PetMode.Falling or PetMode.Docked or PetMode.Rolling or PetMode.Lying => false,
        PetMode.Sitting => true,
        _ => k is PropKind.Fan or PropKind.Sign or PropKind.File,
    };
}

// MARK: - 派谁去

/// 派给一只桌宠的那一份
/// - Index：第几个去的（0 = 第一个），几只一起反应时用来错开台词
/// - Seed：这次大家共用的随机数
/// - Quiet：免打扰中，做动作但不说话
public readonly record struct Cue(int Index = 0, int Seed = 0, bool Quiet = false)
{
    /// 从一组台词里挑一句：同一次派出去的几只不重样
    public string Line(IReadOnlyList<string> lines) => lines[(Seed + Index) % lines.Count];
}

/// 电脑上的事派给谁：冷却、免打扰、只派一只还是大家一起。纯规则
public sealed class Dispatcher
{
    /// 一只桌宠现在的样子。Free：能去反应（在桌面上、没被你拎着）；Awake：醒着
    public readonly record struct Pet(int Id, double X, bool Free = true, bool Awake = true);

    /// 几只一起反应时，一只比一只晚多久（秒）
    public const double Stagger = 0.9;

    readonly Dictionary<string, double> last = [];

    /// 这件事派给谁：返回（哪只, 晚几秒, 给它的 Cue）。空 = 这次不反应
    public List<(int Id, double Delay, Cue Cue)> Plan(Happening h, IReadOnlyList<Pet> pets, double? mouseX, double now, bool quiet,
                                                    ReminderFrequency frequency, int seed = 0)
    {
        if (pets.Count == 0) return [];
        if (!h.IsState)
        {
            if (quiet && !h.Urgent) return [];
            if (h.Cooldown is { } c && last.TryGetValue(c.Key, out double t) && now - t < c.Seconds * frequency.LinkScale()) return [];
        }
        var byDistance = mouseX is { } m ? pets.OrderBy(p => Math.Abs(p.X - m)).ToList() : pets.OrderBy(p => p.Id).ToList();
        List<Pet> chosen;
        if (h.Audience == Audience.Everyone)
        {
            // 状态类大家都要知道（睡着的也记下来）；先派有空的
            chosen = [.. byDistance.Where(p => p.Free), .. byDistance.Where(p => !p.Free)];
        }
        else
        {
            Pet? p = byDistance.Where(x => x.Free && x.Awake).Cast<Pet?>().FirstOrDefault()
                     ?? byDistance.Where(x => x.Free).Cast<Pet?>().FirstOrDefault();
            if (p is not { } one) return [];
            chosen = [one];
        }
        if (h.Cooldown is { } cd) last[cd.Key] = now;
        bool q = quiet && !h.Urgent;
        return chosen.Select((p, i) => (p.Id, i * Stagger, new Cue(i, seed, q))).ToList();
    }

    /// 忘掉冷却（自测、演示用）
    public void Reset() => last.Clear();
}

// MARK: - 免打扰

/// 为什么安静
public enum QuietReason { Fullscreen, Meeting, Focus }

public static class QuietReasonInfo
{
    public static string Title(this QuietReason r) => r switch
    {
        QuietReason.Fullscreen => "全屏中", QuietReason.Meeting => "开会中", _ => "专注中",
    };
}

/// 免打扰的判断（纯规则）：几种原因同时有的时候，按最先开始的显示
public sealed class QuietState
{
    readonly List<QuietReason> reasons = [];

    public IReadOnlyList<QuietReason> Reasons => reasons;
    public bool IsQuiet => reasons.Count > 0;
    public QuietReason? Reason => reasons.Count > 0 ? reasons[0] : null;

    public void Set(QuietReason r, bool on)
    {
        if (on) { if (!reasons.Contains(r)) reasons.Add(r); }
        else reasons.RemoveAll(x => x == r);
    }

    /// 这件事会不会让它进入 / 离开免打扰
    public void Apply(Happening h)
    {
        switch (h)
        {
            case Happening.MeetingStarted: Set(QuietReason.Meeting, true); break;
            case Happening.MeetingEnded: Set(QuietReason.Meeting, false); break;
            case Happening.FocusStarted: Set(QuietReason.Focus, true); break;
            case Happening.BreakStarted or Happening.FocusEnded: Set(QuietReason.Focus, false); break;
        }
    }

    /// 全屏判断：最前面那个程序有一个窗口盖满了整块屏幕（含任务栏）。桌宠自己、桌面这些由外面先去掉
    public static bool IsFullscreen(IEnumerable<RectD> frontWindows, IReadOnlyList<RectD> screens) =>
        frontWindows.Any(w => screens.Any(s =>
            w.MinX <= s.MinX + 1 && w.MinY <= s.MinY + 1 && w.MaxX >= s.MaxX - 1 && w.MaxY >= s.MaxY - 1));
}
