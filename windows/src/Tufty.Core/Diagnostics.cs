using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Tufty.Core;

// W7.4「出问题时」（Mac 版 PetCore/Diagnostics.swift）：不接任何第三方统计、崩溃服务。
// - 崩溃：Mac 是系统记一份 .ips，这里找、读、摘要。Windows 上 Tufty 自己在崩的那一刻把出错的原因和位置记下来
//   （<数据文件夹>/logs/crash-时间.json），比 Mac 多一句「为什么崩」
// - 运行记录：<数据文件夹>/logs/tufty.log 记几行（启动、版本、出错），不记名字、聊天、文件名
// - 诊断报告：用户点「导出诊断报告…」才生成，一个纯文本文件，打开就能看到里面有什么，发不发由用户决定
// 这些都是纯逻辑（读写的文件夹都能换），可以直接测试

/// 运行记录：写在 <dir>/tufty.log，超过 200 KB 换一个新文件（旧的改名成 tufty.log.1，只留一份）
public sealed class DiagLog
{
    public string Path { get; }
    readonly int maxBytes;
    readonly object gate = new();

    public DiagLog(string dir, int maxBytes = 200_000)
    {
        Path = System.IO.Path.Combine(dir, "tufty.log");
        this.maxBytes = maxBytes;
        try { Directory.CreateDirectory(dir); } catch (Exception) { }
    }

    /// 记一行。不要把桌宠名字、聊天内容、文件名写进来（导出时虽然还会再过滤一遍）
    public void Write(string line, DateTimeOffset? now = null)
    {
        var stamp = (now ?? DateTimeOffset.Now).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var text = $"{stamp}  {line.Replace("\r", "").Replace('\n', ' ')}\n";
        lock (gate)
        {
            try
            {
                var fi = new FileInfo(Path);
                if (fi.Exists && fi.Length + Encoding.UTF8.GetByteCount(text) > maxBytes)
                {
                    File.Delete(Path + ".1");
                    File.Move(Path, Path + ".1");
                }
                File.AppendAllText(Path, text, new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }

    /// 最后几行（旧文件接在前面）
    public List<string> Tail(int n)
    {
        lock (gate)
        {
            string Read(string p) { try { return File.Exists(p) ? File.ReadAllText(p) : ""; } catch (Exception) { return ""; } }
            var lines = (Read(Path + ".1") + Read(Path)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
            return lines.Skip(Math.Max(0, lines.Count - n)).ToList();
        }
    }
}

/// 一次崩溃：崩的那一刻 Tufty 自己记下来的（不是系统的）。只有版本、系统、出错的种类和原因、出事的地方
public sealed record CrashReport(string File, DateTimeOffset Time, string AppVersion, string Os, string Exception, string Reason,
                                 string Exe, IReadOnlyList<string> Frames)
{
    public const string Prefix = "crash-";

    /// 出错的地方：最上面 24 层「方法  （模块  文件:行）」
    public static List<string> FramesOf(Exception e)
    {
        var list = new List<string>();
        for (var x = e; x != null && list.Count < 24; x = x.InnerException)
        {
            foreach (var f in new StackTrace(x, true).GetFrames())
            {
                if (list.Count >= 24) break;
                var m = f.GetMethod();
                var sym = m == null ? "?" : $"{m.DeclaringType?.FullName ?? "?"}.{m.Name}";
                var at = m?.Module.Name ?? "?";
                if (f.GetFileName() is { Length: > 0 } src)
                {
                    at += "  " + System.IO.Path.GetFileName(src);
                    if (f.GetFileLineNumber() > 0) at += $":{f.GetFileLineNumber()}";
                }
                list.Add(Text.One("diag.crash.frame", ("符号", sym), ("位置", at)));
            }
        }
        return list;
    }

    /// 崩的那一刻记一份（出错了就算了：已经在崩了）
    public static string? Record(string dir, Exception e, string appVersion, string os, string exe, DateTimeOffset? now = null)
    {
        try
        {
            var t = now ?? DateTimeOffset.Now;
            Directory.CreateDirectory(dir);
            var kinds = new List<string>();
            var reasons = new List<string>();
            for (var x = e; x != null; x = x.InnerException)
            {
                kinds.Add(x.GetType().FullName ?? x.GetType().Name);
                if (x.Message.Length > 0) reasons.Add(x.Message.Length > 300 ? x.Message[..300] : x.Message);
            }
            var o = new JsonObject
            {
                ["time"] = t.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                ["appVersion"] = appVersion,
                ["os"] = os,
                ["exe"] = exe,
                ["exception"] = string.Join(" / ", kinds),
                ["reason"] = string.Join(Text.One("diag.separator"), reasons),
                ["frames"] = new JsonArray(FramesOf(e).Select(f => (JsonNode)JsonValue.Create(f)!).ToArray()),
            };
            var path = System.IO.Path.Combine(dir, $"{Prefix}{t.ToUniversalTime():yyyyMMdd-HHmmss-fff}.json");
            System.IO.File.WriteAllText(path, o.ToJsonString(new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }), new UTF8Encoding(false));
            return path;
        }
        catch (Exception) { return null; }
    }

    public static CrashReport? Parse(string json, string file)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o) return null;
            var time = DateTimeOffset.Parse((string?)o["time"] ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            var v = (string?)o["appVersion"] ?? "";
            return new CrashReport(file, time, v.Length == 0 ? Text.One("diag.crash.devVersion") : v, (string?)o["os"] ?? "",
                (string?)o["exception"] ?? "", (string?)o["reason"] ?? "", (string?)o["exe"] ?? "",
                (o["frames"] as JsonArray)?.Select(f => (string?)f ?? "").Where(f => f.Length > 0).ToList() ?? []);
        }
        catch (Exception) { return null; }
    }

    /// 是不是同一个地方的 Tufty 崩的（装好的那份不管开发时、自测时别处的那些）。没记位置的算
    public bool IsFrom(string executable) => Exe.Length == 0 || string.Equals(Exe, executable, StringComparison.OrdinalIgnoreCase);

    /// 文件夹里的崩溃记录，新的在前；since 之后的才要（null = 都要）；executable 给了就只要这个位置的 Tufty 崩的
    public static List<CrashReport> Find(string dir, DateTimeOffset? since = null, int limit = 5, string? executable = null)
    {
        string[] files;
        try { files = Directory.Exists(dir) ? Directory.GetFiles(dir, Prefix + "*.json") : []; }
        catch (Exception) { return []; }
        return files.Select(f =>
            {
                try { return Parse(System.IO.File.ReadAllText(f), System.IO.Path.GetFileName(f)); }
                catch (Exception) { return null; }
            })
            .OfType<CrashReport>()
            .Where(r => since == null || r.Time > since)
            .Where(r => executable == null || r.IsFrom(executable))
            .OrderByDescending(r => r.Time).Take(limit).ToList();
    }
}

/// 诊断报告
public static class DiagReport
{
    /// 这台电脑和 App 的基本情况
    public sealed record Machine(string AppVersion, string Os, string Model, IReadOnlyList<string> Screens, string Language);

    /// 设置：只写开关、数字、选项，不写名字、日历名字、日历链接、聊天、花了多少钱
    public static List<string> SettingsLines(AppSettings s, int petCount, Func<PetLink, bool> linkOn, IEnumerable<PetLink> links)
    {
        string OnOff(bool on) => Text.One(on ? "diag.on" : "diag.off");
        string OnWith(string detail) => Text.One("diag.onWith", ("详情", detail));
        var linkText = string.Join(Text.One("diag.settings.linkSeparator"),
            links.Select(l => Text.One("diag.settings.link", ("联动", l.Name()), ("开关", OnOff(linkOn(l))))));
        (string, string)[] pets = [("个数", $"{petCount}"), ("桌面上个数", $"{s.ActivePetIDs.Count}")];
        var voice = s.Voice.Engine.Title() + (s.Voice.Engine == VoiceEngineKind.Claude ? " " + s.Voice.Model.Title() : "");
        return
        [
            Text.One(s.PetsHidden ? "diag.settings.pets.hidden" : "diag.settings.pets", pets),
            Text.One("diag.settings.look", ("风格", s.ThemeID), ("大小", s.PetScale.ToString("0.00", CultureInfo.InvariantCulture)), ("提醒", Json.Raw.Of(s.Reminders))),
            Text.One("diag.settings.behavior", ("躲边", OnOff(s.AutoHide)), ("窗口上玩", OnOff(s.WindowPlay)), ("全屏安静", OnOff(s.QuietInFullscreen))),
            Text.One("diag.settings.hotKey", ("快捷键", s.HideHotKeyOn ? WinHotKey.Display(WinHotKey.Effective(s.HideHotKey)) : OnOff(false))),
            Text.One("diag.settings.tagalong", ("跟班", s.TagalongOn ? OnWith(s.TagalongSize.Title()) : OnOff(false))),
            Text.One("diag.settings.voice", ("会说话", s.Voice.On ? OnWith(voice) : OnOff(false))),
            Text.One("diag.settings.links", ("联动", linkText)),
            Text.One("diag.settings.onboarded", ("是否", Text.One(s.Onboarded ? "diag.yes" : "diag.no"))),
        ];
    }

    /// 把不该出去的东西换掉：家目录（C:\Users\名字）、用户名、桌宠名字（两个字以上的，一个字的换了会把别的字也弄坏）
    public static string Redact(string text, string home, string user, IEnumerable<string> names)
    {
        var t = text;
        if (home.Length > 0)
        {
            t = t.Replace(home, "~", StringComparison.OrdinalIgnoreCase);
            t = t.Replace(home.Replace('\\', '/'), "~", StringComparison.OrdinalIgnoreCase);
        }
        if (user.Length >= 2)
        {
            t = t.Replace(@"\Users\" + user, @"\Users\USER", StringComparison.OrdinalIgnoreCase);
            t = t.Replace("/Users/" + user, "/Users/USER", StringComparison.OrdinalIgnoreCase);
        }
        foreach (var n in names.Where(n => n.Length >= 2).Distinct().OrderByDescending(n => n.Length))
            t = t.Replace(n, Text.One("diag.redactedName"));
        return t;
    }

    /// 整份报告（纯文本）
    public static string Build(Machine m, IEnumerable<string> settings, IEnumerable<string> log, IEnumerable<CrashReport> crashes,
                               DateTimeOffset now, string home, string user, IEnumerable<string> petNames)
    {
        static string Stamp(DateTimeOffset d) => d.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var o = new List<string>
        {
            Text.One("diag.report.title"),
            Text.One("diag.report.time", ("时间", Stamp(now))),
            "",
            Text.One("diag.report.includes"),
            Text.One("diag.report.excludes"),
            Text.One("diag.report.yourCall"),
            "",
            Text.One("diag.report.basics"),
            $"Tufty {m.AppVersion}",
            Text.One("diag.report.os", ("系统", m.Os)),
            Text.One("diag.report.model", ("机型", m.Model)),
            Text.One("diag.report.screens", ("屏幕", string.Join(Text.One("diag.separator"), m.Screens))),
            Text.One("diag.report.language", ("语言", m.Language)),
            "",
            Text.One("diag.report.settings"),
        };
        o.AddRange(settings);
        o.Add("");
        o.Add(Text.One("diag.report.crashes"));
        var cs = crashes.ToList();
        if (cs.Count == 0) o.Add(Text.One("diag.report.none"));
        foreach (var c in cs)
        {
            o.Add($"— {Stamp(c.Time)}  Tufty {c.AppVersion}  {c.Os}");
            if (c.Exception.Length > 0) o.Add("  " + Text.One("diag.report.exception", ("异常", c.Exception)));
            if (c.Reason.Length > 0) o.Add("  " + Text.One("diag.report.reason", ("原因", c.Reason)));
            for (int i = 0; i < c.Frames.Count; i++) o.Add($"  {i}  {c.Frames[i]}");
        }
        o.Add("");
        o.Add(Text.One("diag.report.log"));
        var l = log.ToList();
        if (l.Count == 0) o.Add(Text.One("diag.report.none"));
        o.AddRange(l);
        o.Add("");
        return Redact(string.Join("\r\n", o), home, user, petNames);
    }

    /// 默认文件名
    public static string FileName(DateTimeOffset now) =>
        Text.One("diag.report.fileName", ("时间", now.ToLocalTime().ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)));
}
