using Tufty.Core;

namespace Tufty.UI;

// 设置页（和 Mac 版 DPSettingsModel / DPSettingsState / DPSettingsAction 一样）。
// Windows 现在有的：外观、桌宠行为、电脑联动（先只能演示，真的感知在 W6）、快捷键、通用（语言、开机启动、数据、关于）。
// 会说话、鼠标跟班、出问题时的诊断报告在 W7 加；新手介绍做好后加「再看一遍」

/// 电脑联动的一行（开关 + 演示）
public sealed record LinkInfo(string Id, string Name, string Detail, string Symbol, bool IsOn, bool Ready);
/// 离开时睡觉、深夜催睡这种「感官」（不算电脑联动那九项，但放在同一区）
public sealed record SensorInfo(string Id, string Name, string Detail, string Symbol, bool IsOn);

/// 会议提醒看的一个日历（一个订阅链接）。Status：「读到了，接下来有 3 个会」「读不到……」
public sealed record CalendarRow(string Id, string Name, int Color, bool IsOn, string Status, bool Problem = false);

/// 快捷键现在能不能用
public enum HotKeyState { Active, Off, Unavailable }

/// 开机自动启动（以系统为准）。Windows 上总能设（Mac 那种「要从 Tufty.app 打开」的情况这里没有）
public enum LoginState { Off, On, NeedsApproval, PolicyOn, PolicyOff, Unavailable }

public static class LoginStatus
{
    public static bool Enabled(this LoginState state) => state is LoginState.On or LoginState.PolicyOn;
    public static string Detail(this LoginState state) => Text.One(state switch
    {
        LoginState.NeedsApproval => "win.login.approval",
        LoginState.PolicyOff or LoginState.PolicyOn => "win.login.policy",
        LoginState.Unavailable => "win.login.failed",
        LoginState.On => "settings.general.login.on",
        _ => "settings.general.login.off"
    });
}

/// 一只桌宠的事件台词本（设置页显示）。Failed != null = 刚才没写成（原因）
public sealed record BookInfo(string Id, string Name)
{
    public bool Writing { get; init; }
    public string? Failed { get; init; }
    /// 有几句；0 = 还没有
    public int Count { get; init; }
    /// 「今天 10:32 写好（Claude Opus 5.5）」
    public string? Written { get; init; }
    /// 还能用（没过期）
    public bool Usable { get; init; }
    /// 给你看的几句
    public IReadOnlyList<string> Sample { get; init; } = [];

    public bool Equals(BookInfo? o) => o is not null && Id == o.Id && Name == o.Name && Writing == o.Writing && Failed == o.Failed
        && Count == o.Count && Written == o.Written && Usable == o.Usable && Sample.SequenceEqual(o.Sample);
    public override int GetHashCode() => HashCode.Combine(Id, Count, Writing);

    /// 名字后面那一小段（「12 句 · 今天 10:32 写好（假模型）」）
    public string Status
    {
        get
        {
            if (Count <= 0 || Written == null) return Writing || Failed != null ? "" : Text.One("talk.books.none");
            if (!Usable) return Text.One("talk.books.stale", ("个数", $"{Count}"), ("时间", Written));
            if (Failed != null) return Text.One("talk.books.oldInUse", ("个数", $"{Count}"), ("时间", Written));
            return Text.One("talk.books.count", ("个数", $"{Count}"), ("时间", Written));
        }
    }
}

/// 「试一试」的结果：它说了什么 / 为什么不行；用了多久、多少 token、多少钱
public sealed record VoiceTry(bool Ok, string Text, string Detail = "");

/// 设置页「会说话」一块显示的内容
public sealed record VoiceInfo
{
    public bool On { get; init; }
    public VoiceEngineKind Engine { get; init; } = VoiceEngineKind.Apple;
    public ClaudeModel Model { get; init; } = ClaudeModel.Opus;
    public double? DailyCap { get; init; } = 1.0;
    public bool ShareDetails { get; init; }
    /// 本机模型现在能不能用、为什么
    public bool LocalOK { get; init; }
    public string LocalWhy { get; init; } = "";
    /// 存好的 Key（只露头尾）；null = 还没填
    public string? KeyMasked { get; init; }
    /// 刚才存 Key 的结果（「看起来不像 API Key」）
    public string? KeyNote { get; init; }
    public string SpentToday { get; init; } = "$0";
    public string SpentMonth { get; init; } = "$0";
    public int RequestsToday { get; init; }
    public bool OverCap { get; init; }
    /// 「试一试」正在等回答 / 结果
    public bool Trying { get; init; }
    public VoiceTry? TryResult { get; init; }
    /// 「看看会发什么」：完整的文字；null = 收着
    public string? Preview { get; init; }
    /// 测试副本：用假模型（不联网、不花钱）
    public bool Fake { get; init; }
    /// 聊天记录一共几句（全部桌宠）
    public int ChatCount { get; init; }
    public IReadOnlyList<BookInfo> Books { get; init; } = [];

    public bool Equals(VoiceInfo? o) => o is not null && On == o.On && Engine == o.Engine && Model == o.Model && DailyCap == o.DailyCap
        && ShareDetails == o.ShareDetails && LocalOK == o.LocalOK && LocalWhy == o.LocalWhy && KeyMasked == o.KeyMasked && KeyNote == o.KeyNote
        && SpentToday == o.SpentToday && SpentMonth == o.SpentMonth && RequestsToday == o.RequestsToday && OverCap == o.OverCap
        && Trying == o.Trying && TryResult == o.TryResult && Preview == o.Preview && Fake == o.Fake && ChatCount == o.ChatCount
        && Books.SequenceEqual(o.Books);
    public override int GetHashCode() => HashCode.Combine(On, Engine, Model, KeyMasked, Trying, ChatCount);
}

/// 设置页显示的全部内容。App 每次改完设置都重新拼一份填回来（以真实结果为准，比如快捷键注册失败）
public sealed record SettingsState
{
    public string ThemeID { get; init; } = DPTheme.Default.Id;
    public double PetScale { get; init; } = PetSize.Standard;
    public bool AutoHide { get; init; } = true;
    public bool WindowPlay { get; init; } = true;
    public ReminderFrequency Reminders { get; init; } = ReminderFrequency.Normal;
    /// 鼠标跟班：现在是谁（null = 不要跟班）、能选谁（桌面上的）、多大
    public Guid? TagalongID { get; init; }
    public IReadOnlyList<(Guid Id, string Name)> TagalongOptions { get; init; } = [];
    public TagalongSize TagalongSize { get; init; } = TagalongSize.Medium;
    public IReadOnlyList<LinkInfo> Links { get; init; } = [];
    /// 会说话
    public VoiceInfo Voice { get; init; } = new();
    public IReadOnlyList<SensorInfo> Sensors { get; init; } = [];
    public bool QuietInFullscreen { get; init; } = true;
    /// 会议提醒：提前几分钟、看哪些日历；刚才加链接的结果（「这不像日历链接」）
    public int CalendarLead { get; init; } = 5;
    public IReadOnlyList<CalendarRow> Calendars { get; init; } = [];
    public string? CalendarNote { get; init; }
    /// 现在正安静着的原因（「全屏中」）；null = 没有
    public string? QuietNow { get; init; }
    public HotKeySpec HotKey { get; init; } = WinHotKey.HidePetsDefault;
    public bool HotKeyOn { get; init; } = true;
    public HotKeyState HotKeyState { get; init; } = HotKeyState.Active;
    /// 用不了的原因（被占用、测试副本）
    public string? HotKeyWhy { get; init; }
    /// 刚才改快捷键的结果（「Win+Alt+K 被占用了，还在用 Win+Alt+H」）
    public string? HotKeyNote { get; init; }
    public LoginState Login { get; init; } = LoginState.Off;
    public string DataPath { get; init; } = "";
    public string Version { get; init; } = "";
    /// 界面语言（设置里存的；null = 跟随系统）。换了要重开才生效
    public string? Language { get; init; }
    /// 系统的界面语言（Windows 的显示语言，比如 "zh-CN"）：「跟随系统」时用哪种
    public string SystemLanguage { get; init; } = System.Globalization.CultureInfo.CurrentUICulture.Name;

    /// 能选的语言：跟随系统 + 文字表里有的
    public static IReadOnlyList<string?> LanguageChoices => [null, .. Text.All];
    /// 选的语言和这次运行用的不一样：要重开
    public bool LanguageNeedsRelaunch => Text.Resolve(Language, SystemLanguage) != Text.Language;

    /// 快捷键那一行下面的说明
    public string HotKeyDetail => HotKeyState switch
    {
        HotKeyState.Active => Text.One("settings.hotKey.detail.active", ("快捷键", WinHotKey.Display(HotKey))),
        HotKeyState.Off => Text.One("settings.hotKey.detail.off"),
        _ => HotKeyWhy ?? "",
    };

    // record 自带的相等比较不会比较列表里的内容
    public bool Equals(SettingsState? o) => o is not null && ThemeID == o.ThemeID && PetScale == o.PetScale && AutoHide == o.AutoHide
        && WindowPlay == o.WindowPlay && Reminders == o.Reminders && TagalongID == o.TagalongID && TagalongSize == o.TagalongSize
        && TagalongOptions.SequenceEqual(o.TagalongOptions) && Voice.Equals(o.Voice) && Links.SequenceEqual(o.Links) && Sensors.SequenceEqual(o.Sensors) && QuietInFullscreen == o.QuietInFullscreen
        && CalendarLead == o.CalendarLead && Calendars.SequenceEqual(o.Calendars) && CalendarNote == o.CalendarNote
        && QuietNow == o.QuietNow && HotKey == o.HotKey && HotKeyOn == o.HotKeyOn && HotKeyState == o.HotKeyState && HotKeyWhy == o.HotKeyWhy
        && HotKeyNote == o.HotKeyNote && Login == o.Login && DataPath == o.DataPath && Version == o.Version && Language == o.Language
        && SystemLanguage == o.SystemLanguage;

    public override int GetHashCode() => HashCode.Combine(ThemeID, PetScale, Links.Count, HotKey, Language);

    /// 语言的名字（「跟随系统」「中文」……）
    public static string LanguageName(string? lang) => lang != null ? Text.One($"language.name.{lang}") : Text.One("settings.general.language.system");
}

/// 设置页上的操作。界面只发这些，App 去改真正的设置、存盘，再把新的 SettingsState 填回来
public abstract record SettingsAction
{
    public sealed record SetTheme(string Id) : SettingsAction;
    /// 拖滑块时一直发（Done = false，只改桌面上的桌宠），松手时再发一次 Done = true（存盘）
    public sealed record SetPetScale(double Scale, bool Done) : SettingsAction;
    public sealed record SetAutoHide(bool On) : SettingsAction;
    public sealed record SetWindowPlay(bool On) : SettingsAction;
    public sealed record SetReminders(ReminderFrequency F) : SettingsAction;
    public sealed record SetTagalong(Guid? Id) : SettingsAction;
    public sealed record SetTagalongSize(TagalongSize Size) : SettingsAction;
    public sealed record SetLink(string Id, bool On) : SettingsAction;
    // 会说话
    public sealed record SetVoiceOn(bool On) : SettingsAction;
    public sealed record SetVoiceEngine(VoiceEngineKind Engine) : SettingsAction;
    public sealed record SetVoiceModel(ClaudeModel Model) : SettingsAction;
    /// 每天最多花多少美元；null = 不设上限
    public sealed record SetVoiceCap(double? Cap) : SettingsAction;
    /// 事件台词能不能带具体内容（文件名、会议标题）
    public sealed record SetVoiceShare(bool On) : SettingsAction;
    /// 存 Key（存进凭据管理器，不进设置文件）
    public sealed record SaveVoiceKey(string Key) : SettingsAction;
    public sealed record DeleteVoiceKey : SettingsAction;
    /// 发一句测试：通了没有、花了多少
    public sealed record TryVoice : SettingsAction;
    /// 打开 / 收起「看看会发什么」
    public sealed record ToggleVoicePreview : SettingsAction;
    /// 浏览器打开 Claude 控制台建 Key 的页面
    public sealed record OpenClaudeConsole : SettingsAction;
    /// 清空全部聊天记录
    public sealed record ClearChats : SettingsAction;
    /// 马上给桌面上的每只重写台词本
    public sealed record RewriteBooks : SettingsAction;
    /// 让桌宠演示一下这项联动的反应
    public sealed record DemoLink(string Id) : SettingsAction;
    public sealed record SetQuietInFullscreen(bool On) : SettingsAction;
    public sealed record SetLoginItem(bool On) : SettingsAction;
    public sealed record SetHotKey(HotKeySpec Key) : SettingsAction;
    public sealed record SetHotKeyOn(bool On) : SettingsAction;
    public sealed record ResetHotKey : SettingsAction;
    /// 开始 / 结束录新快捷键：录的时候 App 先放开旧的（不然按到旧组合键会直接把桌宠藏起来）
    public sealed record RecordingHotKey(bool On) : SettingsAction;
    public sealed record RevealData : SettingsAction;
    /// 「出问题时」：导出诊断报告
    public sealed record ExportDiagnostics : SettingsAction;
    public sealed record Quit : SettingsAction;
    /// 换界面语言（null = 跟随系统）
    public sealed record SetLanguage(string? Language) : SettingsAction;
    /// 换了语言后：现在重开
    public sealed record Relaunch : SettingsAction;
    public sealed record SetSensor(string Id, bool On) : SettingsAction;
    public sealed record SetCalendarLead(int Minutes) : SettingsAction;
    public sealed record SetCalendarOn(string Id, bool On) : SettingsAction;
    /// 加一个日历订阅链接（App 检查、去读）
    public sealed record AddCalendar(string Url) : SettingsAction;
    public sealed record RemoveCalendar(string Id) : SettingsAction;
    /// 再看一遍新手介绍
    public sealed record ShowOnboarding : SettingsAction;
    /// 关于 Tufty
    public sealed record ShowAbout : SettingsAction;
}

/// 设置页的状态
public sealed class SettingsModel(SettingsState? state = null)
{
    SettingsState st = state ?? new SettingsState();
    public SettingsState State
    {
        get => st;
        set { if (!value.Equals(st)) { st = value; Notify(); } }
    }
    /// 正在录新的快捷键
    public bool Recording { get; private set; }
    /// 录到的组合键不能用：为什么
    public string? RecordProblem { get; private set; }
    /// 录的时候已经按住的修饰键（显示「Win Alt …」）
    public IReadOnlyList<string> HeldModifiers { get; private set; } = [];
    public Action<SettingsAction> Perform { get; set; } = _ => { };
    /// 内容变了（界面刷新）
    public event Action? Changed;

    void Notify() => Changed?.Invoke();

    /// 先在界面上改（不用等 App），再交给 App
    public void Send(SettingsAction a)
    {
        switch (a)
        {
            case SettingsAction.SetTheme t: st = st with { ThemeID = t.Id }; break;
            case SettingsAction.SetPetScale s: st = st with { PetScale = PetSize.Clamp(s.Scale) }; break;
            case SettingsAction.SetAutoHide h: st = st with { AutoHide = h.On }; break;
            case SettingsAction.SetWindowPlay w: st = st with { WindowPlay = w.On }; break;
            case SettingsAction.SetReminders r: st = st with { Reminders = r.F }; break;
            case SettingsAction.SetLink l: st = st with { Links = st.Links.Select(x => x.Id == l.Id ? x with { IsOn = l.On } : x).ToList() }; break;
            case SettingsAction.SetCalendarLead cl: st = st with { CalendarLead = cl.Minutes }; break;
            case SettingsAction.SetCalendarOn co: st = st with { Calendars = st.Calendars.Select(x => x.Id == co.Id ? x with { IsOn = co.On } : x).ToList() }; break;
            case SettingsAction.RemoveCalendar rc: st = st with { Calendars = st.Calendars.Where(x => x.Id != rc.Id).ToList(), CalendarNote = null }; break;
            case SettingsAction.SetSensor se: st = st with { Sensors = st.Sensors.Select(x => x.Id == se.Id ? x with { IsOn = se.On } : x).ToList() }; break;
            case SettingsAction.SetQuietInFullscreen q: st = st with { QuietInFullscreen = q.On }; break;
            case SettingsAction.SetHotKey k: st = st with { HotKey = k.Key, HotKeyNote = null }; break;
            case SettingsAction.SetHotKeyOn o:
                st = st with { HotKeyOn = o.On, HotKeyNote = null };
                if (Recording) CancelRecording();
                break;
            case SettingsAction.ResetHotKey: st = st with { HotKey = WinHotKey.HidePetsDefault, HotKeyNote = null }; break;
            case SettingsAction.SetLanguage l: st = st with { Language = l.Language }; break;
            case SettingsAction.SetVoiceOn v: st = st with { Voice = st.Voice with { On = v.On } }; break;
            case SettingsAction.SetVoiceEngine v: st = st with { Voice = st.Voice with { Engine = v.Engine, TryResult = null } }; break;
            case SettingsAction.SetVoiceModel v: st = st with { Voice = st.Voice with { Model = v.Model, TryResult = null } }; break;
            case SettingsAction.SetVoiceCap v: st = st with { Voice = st.Voice with { DailyCap = v.Cap } }; break;
            case SettingsAction.SetVoiceShare v: st = st with { Voice = st.Voice with { ShareDetails = v.On } }; break;
            case SettingsAction.TryVoice: st = st with { Voice = st.Voice with { Trying = true, TryResult = null } }; break;
            case SettingsAction.ClearChats: st = st with { Voice = st.Voice with { ChatCount = 0 } }; break;
        }
        Notify();
        Perform(a);
    }

    // MARK: 录快捷键（按键由窗口转进来：只在我们自己的窗口里，不是全局监听）

    public void StartRecording()
    {
        if (Recording) return;
        Recording = true;
        RecordProblem = null;
        HeldModifiers = [];
        st = st with { HotKeyNote = null };
        Perform(new SettingsAction.RecordingHotKey(true));
        Notify();
    }

    public void CancelRecording()
    {
        if (!Recording) return;
        Recording = false;
        RecordProblem = null;
        HeldModifiers = [];
        Perform(new SettingsAction.RecordingHotKey(false));
        Notify();
    }

    /// 录的时候按住的修饰键变了（只用来显示）
    public void Hold(bool ctrl, bool alt, bool shift, bool win)
    {
        if (!Recording) return;
        var h = new List<string>();
        if (win) h.Add("Win");
        if (ctrl) h.Add("Ctrl");
        if (alt) h.Add("Alt");
        if (shift) h.Add("Shift");
        if (h.SequenceEqual(HeldModifiers)) return;
        HeldModifiers = h;
        Notify();
    }

    /// 录的时候按下了一个键（键帽文字，比如 "K"、"F5"、"空格"；认不出的键是 null）。Esc 不带修饰键 = 算了。
    /// 能用就换上（返回 true）；不能用就说明原因、继续等下一个
    public bool Press(string? key, bool ctrl, bool alt, bool shift, bool win)
    {
        if (!Recording) return false;
        if (key == "Esc" && !(ctrl || alt || shift || win)) { CancelRecording(); return false; }
        var spec = key == null ? null : WinHotKey.Spec(key, ctrl, alt, shift, win);
        if (spec == null)
        {
            RecordProblem = Text.One("win.hotKey.problem.key");
            Notify();
            return false;
        }
        return Record(spec);
    }

    /// 录到一个组合键。能用就换上；不能用就说明原因、继续等
    public bool Record(HotKeySpec k)
    {
        if (!Recording) return false;
        if (WinHotKey.Problem(k) is { } p)
        {
            RecordProblem = p;
            Notify();
            return false;
        }
        Recording = false;
        RecordProblem = null;
        HeldModifiers = [];
        Perform(new SettingsAction.RecordingHotKey(false));
        if (k != st.HotKey || st.HotKeyState != HotKeyState.Active) Send(new SettingsAction.SetHotKey(k));
        else Notify();
        return true;
    }
}
