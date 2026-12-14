using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Tufty.Core;

namespace Tufty.App;

// 电脑联动在 Windows 上怎么读（Mac 版 LinkSensors.swift、UserSensors.swift 对应的部分）。
// 都不要任何权限：CPU 占用、电量、前台程序、麦克风「在不在用」、剪贴板「变了几次」、文件夹里有没有新文件。
// 不读剪贴板内容、不打开文件、不记按了什么键

static class WinRead
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

    /// 多久没碰键盘鼠标（秒）
    public static double SecondsSinceInput()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return 0;
        uint now = (uint)GetTickCount64();
        return unchecked(now - li.dwTime) / 1000.0;
    }

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    /// 整机 CPU 时间（开机以来累计）：忙的、总的。两次相减就是这段时间的占用（kernel 里包含 idle）
    public static (long Busy, long Total)? CpuTicks()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return null;
        long total = kernel + user;
        return (total - idle, total);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    /// 电量和是不是插着电；没有电池（台式机）返回 null
    public static (int Percent, bool OnAC)? Battery()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        if ((s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100) return null;
        return (s.BatteryLifePercent, s.ACLineStatus == 1);
    }

    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    /// 剪贴板变过几次（系统的计数，不读内容）
    public static long ClipboardCount() => GetClipboardSequenceNumber();

    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint h, uint flags, char[] buf, ref uint size);

    /// 前台窗口是哪个程序（完整路径）。读不到 = null
    public static string? ForegroundExe()
    {
        var h = GetForegroundWindow();
        if (h == 0 || GetWindowThreadProcessId(h, out uint pid) == 0 || pid == Environment.ProcessId) return null;
        var p = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (p == 0) return null;
        try
        {
            var buf = new char[1024];
            uint n = (uint)buf.Length;
            return QueryFullProcessImageNameW(p, 0, buf, ref n) ? new string(buf, 0, (int)n) : null;
        }
        finally { CloseHandle(p); }
    }

    /// Xbox Game Bar 认出来的游戏（它记在注册表里：每个游戏的 exe 完整路径）
    public static HashSet<string> KnownGames()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            if (k == null) return set;
            foreach (var name in k.GetSubKeyNames())
            {
                using var c = k.OpenSubKey(name);
                if (c?.GetValue("MatchedExeFullPath") is string p && p.Length > 0) set.Add(p);
            }
        }
        catch (Exception) { }
        return set;
    }

    /// 现在有哪个会议程序在用麦克风（Windows 的隐私设置里记着每个程序「正在用」麦克风；只读在不在用，不开麦克风）
    public static string? MeetingAppUsingMic()
    {
        const string root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(root);
            if (k == null) return null;
            static bool InUse(RegistryKey? c) => c?.GetValue("LastUsedTimeStart") is long s && s != 0 && c.GetValue("LastUsedTimeStop") is long e && e == 0;
            // 商店装的（Teams 新版、Skype……）：键名是包名
            foreach (var name in k.GetSubKeyNames().Where(n => n != "NonPackaged"))
            {
                using var c = k.OpenSubKey(name);
                if (InUse(c) && PackagedMeetingApp(name) is { } app) return app;
            }
            // 普通装的：键名是 exe 的完整路径（\ 换成 #）
            using var np = k.OpenSubKey("NonPackaged");
            if (np == null) return null;
            foreach (var name in np.GetSubKeyNames())
            {
                using var c = np.OpenSubKey(name);
                if (!InUse(c)) continue;
                string exe = name[(name.LastIndexOf('#') + 1)..];
                if (MeetingRule.WindowsMeetingApps.TryGetValue(exe, out var app)) return app;
            }
        }
        catch (Exception) { }
        return null;
    }

    static string? PackagedMeetingApp(string package) => package switch
    {
        _ when package.StartsWith("MSTeams", StringComparison.OrdinalIgnoreCase) => "Teams",
        _ when package.StartsWith("Microsoft.SkypeApp", StringComparison.OrdinalIgnoreCase) => "Skype",
        _ when package.StartsWith("Zoom", StringComparison.OrdinalIgnoreCase) => "Zoom",
        _ when package.Contains("WhatsApp", StringComparison.OrdinalIgnoreCase) => "WhatsApp",
        _ => null,
    };

    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    /// 系统的「下载」「屏幕截图」文件夹（跟着你在系统里改的位置走，OneDrive 搬过去的也对）
    public static string? KnownFolder(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, 0, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    public static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");
    public static readonly Guid Screenshots = new("b7bede81-df94-4682-a7d8-57a52620b86f");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetFileAttributesW(string path);
    /// 有「从网上下载的」标记（浏览器给下载的文件加的 Zone.Identifier；你自己拖进来的没有）。只看在不在，不读内容
    public static bool HasWebMark(string path) => GetFileAttributesW(path + ":Zone.Identifier") != 0xFFFFFFFF;
}

// MARK: 电脑热 / CPU 忙

/// Windows 不给普通程序读温度或发热等级：只看 CPU 是不是持续很忙（设置里的说明照实写）
sealed class HeatSensor : ILinkSensor
{
    public PetLink Link => PetLink.Heat;
    HeatRule rule = new();
    readonly Every every = new(2);
    (long Busy, long Total)? last;
    Action<Happening>? publish;

    public void Start(Action<Happening> publish) { this.publish = publish; rule = new(); last = WinRead.CpuTicks(); every.Reset(); }
    public void Stop() { publish = null; rule = new(); }

    public void Tick(double now)
    {
        if (!every.Due(now) || WinRead.CpuTicks() is not { } t || last is not { } l) return;
        last = t;
        long total = t.Total - l.Total;
        if (total <= 0) return;
        double load = (double)(t.Busy - l.Busy) / total;
        foreach (var h in rule.Update(load, Thermal.Nominal, now)) publish?.Invoke(h);
    }
}

// MARK: 电量

sealed class BatterySensor : ILinkSensor
{
    public PetLink Link => PetLink.Battery;
    public bool Available => WinRead.Battery() != null;
    BatteryRule rule = new();
    readonly Every every = new(20);
    Action<Happening>? publish;

    public void Start(Action<Happening> publish) { this.publish = publish; rule = new(); every.Reset(); }
    public void Stop() => publish = null;

    public void Tick(double now)
    {
        if (!every.Due(now) || WinRead.Battery() is not { } b) return;
        foreach (var h in rule.Update(b.Percent, b.OnAC)) publish?.Invoke(h);
    }
}

// MARK: 打开游戏、开会

sealed class AppsSensor : ILinkSensor
{
    public PetLink Link => PetLink.Apps;
    MeetingRule rule = new();
    readonly Every meetingEvery = new(3), frontEvery = new(1), gamesEvery = new(600);
    HashSet<string> games = [];
    string? lastFront;
    Action<Happening>? publish;

    public void Start(Action<Happening> publish)
    {
        this.publish = publish;
        rule = new();
        lastFront = WinRead.ForegroundExe();            // 打开时已经在前台的不算「打开了」
        meetingEvery.Reset(); frontEvery.Reset(); gamesEvery.Reset();
    }

    public void Stop()
    {
        if (rule.InMeeting != null) publish?.Invoke(new Happening.MeetingEnded());   // 关掉时别让它一直躲着
        rule = new();
        publish = null;
    }

    public void Tick(double now)
    {
        if (gamesEvery.Due(now)) games = WinRead.KnownGames();
        if (frontEvery.Due(now))
        {
            var front = WinRead.ForegroundExe();
            if (front != null && !string.Equals(front, lastFront, StringComparison.OrdinalIgnoreCase))
            {
                lastFront = front;
                if (GameRule.IsGameExe(front, games)) publish?.Invoke(new Happening.GameOpened(Path.GetFileNameWithoutExtension(front)));
            }
        }
        if (meetingEvery.Due(now))
        {
            var app = WinRead.MeetingAppUsingMic();
            if (rule.Update(app, app != null) is { } h) publish?.Invoke(h);
        }
    }
}

// MARK: 复制

sealed class CopySensor(Func<long>? counter = null) : ILinkSensor
{
    public PetLink Link => PetLink.Copy;
    readonly Func<long> count = counter ?? WinRead.ClipboardCount;
    CopyRule rule = new();
    readonly Every every = new(0.5);
    Action<Happening>? publish;
    double? startAt;

    public void Start(Action<Happening> publish) { this.publish = publish; rule = new(); startAt = null; every.Reset(); }
    public void Stop() => publish = null;

    public void Tick(double now)
    {
        if (!every.Due(now)) return;
        if (startAt == null) { startAt = now; rule.Update(count(), now); return; }   // 第一次只记下来
        if (rule.Update(count(), now) is { } h) publish?.Invoke(h);
    }
}

// MARK: 截图

/// 看系统的「图片\屏幕截图」文件夹：Win+PrtSc、截图工具（Win+Shift+S、PrtSc）存的截图都在这里。
/// 只看文件名和创建时间，不打开文件。微信、QQ 这类自己的截图只进剪贴板，看不到
sealed class ScreenshotSensor(string folder) : ILinkSensor
{
    public PetLink Link => PetLink.Screenshot;
    public string Folder => folder;
    ScreenshotRule rule = new();
    FileSystemWatcher? watcher;
    readonly ConcurrentQueue<string> added = new();
    Action<Happening>? publish;

    public void Start(Action<Happening> publish)
    {
        this.publish = publish;
        rule = new();
        try
        {
            Directory.CreateDirectory(folder);
            watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName };
            watcher.Created += (_, e) => added.Enqueue(e.FullPath);
            watcher.Renamed += (_, e) => added.Enqueue(e.FullPath);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception) { watcher = null; }
    }

    public void Stop()
    {
        watcher?.Dispose();
        watcher = null;
        added.Clear();
        publish = null;
    }

    public void Tick(double now)
    {
        bool fired = false;
        while (added.TryDequeue(out var path))
        {
            if (!IsImage(path)) continue;
            DateTimeOffset? created = File.Exists(path) ? File.GetCreationTimeUtc(path) : null;
            if (rule.Added(path, created, DateTimeOffset.UtcNow) != null && !fired)
            {
                fired = true;                   // 一下子截了好几张也只比一次耶
                publish?.Invoke(new Happening.Screenshot());
            }
        }
    }

    static bool IsImage(string p) => Path.GetExtension(p).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp";
}

// MARK: 下载完成

/// 看「下载」文件夹：文件夹一有变化就看一眼清单，有新文件在等「大小不变」时每秒看一次。只读文件名、大小、网络标记，不打开文件
sealed class DownloadsSensor(string folder) : ILinkSensor
{
    public PetLink Link => PetLink.Downloads;
    public string Folder => folder;
    DownloadRule rule = new();
    FileSystemWatcher? watcher;
    volatile bool changed;
    double busyUntil;
    readonly Every every = new(1);
    Action<Happening>? publish;
    bool first;

    public void Start(Action<Happening> publish)
    {
        this.publish = publish;
        rule = new();
        first = true;
        try
        {
            Directory.CreateDirectory(folder);
            watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size };
            FileSystemEventHandler on = (_, _) => changed = true;
            watcher.Created += on; watcher.Changed += on; watcher.Deleted += on;
            watcher.Renamed += (_, _) => changed = true;
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception) { watcher = null; }
    }

    public void Stop()
    {
        watcher?.Dispose();
        watcher = null;
        publish = null;
    }

    public void Tick(double now)
    {
        if (first) { first = false; Scan(now); return; }      // 第一次：只记下已经有的
        if (changed) { changed = false; busyUntil = now + 15; Scan(now); return; }
        if ((rule.HasPending || now < busyUntil) && every.Due(now)) Scan(now);
    }

    void Scan(double now)
    {
        List<DownloadItem> items;
        try
        {
            items = new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(f =>
            {
                bool dir = f is DirectoryInfo;
                // 网络标记只对新出现的去读（下载文件夹可能有几千个文件）
                bool q = !rule.IsKnown(f.Name) && WinRead.HasWebMark(f.FullName);
                return new DownloadItem(f.Name, f is FileInfo fi ? fi.Length : 0, dir, q);
            }).ToList();
        }
        catch (Exception) { return; }
        var done = rule.Update(items, now);
        if (DownloadRule.Happening(done, folder) is { } h) publish?.Invoke(h);
    }
}

// MARK: 打字节奏

/// 全局按键计数：只在「陪你一起打字」开着时挂上，关掉马上摘下。
/// 回调里只做一件事：计数 +1。不看是哪个键、不记任何内容（按下才算，松开、自动重复不算）
internal sealed class KeyCounter : IDisposable
{
    delegate nint HookProc(int code, nint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowsHookExW(int id, HookProc fn, nint mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint h, int code, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandleW(string? name);

    const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    const uint LLKHF_UP = 0x80;
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public nint extra; }

    readonly HookProc proc;      // 留着引用，免得被回收
    nint hook;
    uint count;
    uint lastScan = uint.MaxValue;
    public uint Count => count;
    public bool Hooked => hook != 0;

    public KeyCounter()
    {
        proc = Callback;
        hook = SetWindowsHookExW(WH_KEYBOARD_LL, proc, GetModuleHandleW(null), 0);
    }

    nint Callback(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN))
        {
            // 按住不放时系统会一直发「按下」：同一个键连着来的只算一次（只比扫描码，不存）
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if (k.scanCode != lastScan) count++;
            lastScan = k.scanCode;
        }
        else if (code >= 0) lastScan = uint.MaxValue;   // 松开了：下次同一个键再按照样算
        return CallNextHookEx(hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = 0;
    }
}

/// 陪你一起打字（和 Mac TypingSensor 一样每秒读一次计数；自测换成假的计数器，不碰真键盘）
sealed class TypingSensor : ILinkSensor
{
    public PetLink Link => PetLink.Typing;
    /// 自测：换成假的计数器（设了就不挂键盘监听）
    public Func<uint>? FakeCounter;
    public TypingRule.Tuning Tuning = TypingRule.Tuning.Standard;
    KeyCounter? keys;
    TypingRule rule = new();
    readonly Every every = new(1);
    Action<Happening>? publish;

    public bool Listening => keys?.Hooked == true;
    public bool IsTyping => rule.Typing;

    uint Read() => FakeCounter?.Invoke() ?? keys?.Count ?? 0;

    public void Start(Action<Happening> publish)
    {
        this.publish = publish;
        if (FakeCounter == null) keys = new KeyCounter();
        rule = new TypingRule(Tuning);
        rule.Update(Read(), Now());
        every.Reset();
    }

    public void Stop()
    {
        keys?.Dispose();
        keys = null;
        rule = new TypingRule(Tuning);
        publish = null;
    }

    /// 打字规则用墙上时钟（电脑睡着也算歇着）
    static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    public void Tick(double now)
    {
        if (!every.Due(now)) return;
        foreach (var h in rule.Update(Read(), Now())) publish?.Invoke(h);
    }
}

// MARK: 会议前举牌提醒

/// 读日历订阅链接：每个链接 10 分钟读一次（读不到 2 分钟后再试），在后台读，不卡界面。
/// 只拿标题和时间；链接也可以是本机的 .ics 文件（自测、导出的日历）
sealed class CalendarFeedReader : IDisposable
{
    public const double Every = 600, RetryAfter = 120;
    public const long MaxBytes = 8 * 1024 * 1024;

    public sealed class State
    {
        public IcsCalendar? Calendar;
        public bool Loading, Failed, NotCalendar;
        public double NextAt = double.NegativeInfinity;
    }

    readonly Func<IReadOnlyList<CalendarFeed>> feeds;
    readonly Dictionary<string, State> states = [];
    readonly object gate = new();
    readonly HttpClient http;
    /// 读到的东西变了几次（日程清单要不要重算）
    public int Version { get; private set; }
    int pending;

    public CalendarFeedReader(Func<IReadOnlyList<CalendarFeed>> feeds)
    {
        this.feeds = feeds;
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Tufty-Calendar/1.0");
    }

    public State? StateOf(string url) { lock (gate) return states.GetValueOrDefault(url); }

    /// 到点的去读（帧循环里调）
    public void Tick(double now)
    {
        if (Interlocked.Exchange(ref pending, 0) > 0) Version++;
        var list = feeds();
        lock (gate)
        {
            foreach (var gone in states.Keys.Except(list.Select(f => f.Url)).ToList()) states.Remove(gone);
            foreach (var f in list)
            {
                if (!states.TryGetValue(f.Url, out var s)) states[f.Url] = s = new State();
                if (s.Loading || now < s.NextAt) continue;
                s.Loading = true;
                s.NextAt = now + Every;
                var url = f.Url;
                _ = Task.Run(() => Load(url, s, now));
            }
        }
    }

    /// 马上再读一次（刚加的链接）
    public void LoadSoon(string url) { lock (gate) if (states.TryGetValue(url, out var s)) s.NextAt = double.NegativeInfinity; }

    async Task Load(string url, State s, double startedAt)
    {
        string? text = null;
        try
        {
            var u = new Uri(url);
            if (u.IsFile)
            {
                if (new FileInfo(u.LocalPath).Length <= MaxBytes) text = await File.ReadAllTextAsync(u.LocalPath);
            }
            else
            {
                using var resp = await http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead);
                if (resp.IsSuccessStatusCode && (resp.Content.Headers.ContentLength ?? 0) <= MaxBytes)
                {
                    using var stream = await resp.Content.ReadAsStreamAsync();
                    using var limited = new MemoryStream();
                    var buf = new byte[81920];
                    int n;
                    while ((n = await stream.ReadAsync(buf)) > 0)
                    {
                        if (limited.Length + n > MaxBytes) { limited.SetLength(0); break; }
                        limited.Write(buf, 0, n);
                    }
                    if (limited.Length > 0) text = System.Text.Encoding.UTF8.GetString(limited.ToArray());
                }
            }
        }
        catch (Exception) { text = null; }
        IcsCalendar? cal = null;
        bool notCal = false;
        if (text != null)
        {
            if (text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)) cal = Ics.Parse(text);
            else notCal = true;
        }
        lock (gate)
        {
            s.Loading = false;
            s.NotCalendar = notCal;
            s.Failed = cal == null;
            if (cal != null) s.Calendar = cal;           // 读不到时留着上一次读到的
            else s.NextAt = startedAt + RetryAfter;
        }
        Interlocked.Increment(ref pending);
    }

    /// from–to 之间的日程（所有链接的）
    public List<CalendarEvent> Events(DateTimeOffset from, DateTimeOffset to)
    {
        var o = new List<CalendarEvent>();
        foreach (var f in feeds())
        {
            IcsCalendar? cal;
            lock (gate) cal = states.GetValueOrDefault(f.Url)?.Calendar;
            if (cal != null) o.AddRange(cal.Between(from, to, f.Id));
        }
        return o;
    }

    public void Dispose() => http.Dispose();
}

/// 会议前举牌提醒：每秒对照一下手里的日程清单（便宜），清单在读到新的、或者每分钟重算一次
sealed class CalendarSensor(CalendarFeedReader reader, Func<int> leadMinutes, Func<ICollection<string>> calendarsOff) : ILinkSensor
{
    public PetLink Link => PetLink.Calendar;
    public CalendarFeedReader Reader => reader;
    MeetingReminderRule rule = new();
    readonly Every every = new(1);
    List<CalendarEvent> cache = [];
    int cachedVersion = -1;
    DateTimeOffset cachedAt = DateTimeOffset.MinValue;
    Action<Happening>? publish;

    public void Start(Action<Happening> publish) { this.publish = publish; rule = new(); cachedVersion = -1; every.Reset(); }
    public void Stop() { publish = null; cache = []; }

    /// 设置改了（提前几分钟、看哪些日历）：马上重算
    public void Changed() => cachedVersion = -1;

    public void Tick(double now)
    {
        reader.Tick(now);
        if (!every.Due(now)) return;
        var t = DateTimeOffset.Now;
        if (cachedVersion != reader.Version || t - cachedAt > TimeSpan.FromMinutes(1))
        {
            cache = reader.Events(t.AddMinutes(-1), t.AddHours(36));
            cachedVersion = reader.Version;
            cachedAt = t;
        }
        var due = rule.Due(cache, t, leadMinutes() * 60.0, calendarsOff());
        if (MeetingReminderRule.Happening(due) is { } h) publish?.Invoke(h);
    }

    /// 接下来一天半某个日历有几个（设置页那一行写）
    public int CountFor(string calendarID) => cache.Count(e => e.CalendarID == calendarID && !e.Canceled);
}
