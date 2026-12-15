using System.Text.Json.Nodes;
using Tufty.Core;
using Xunit;

namespace Tufty.Core.Tests;

/// 「出问题时」（照着 Mac 版 DiagnosticsTests.swift）。Windows 的崩溃记录是 Tufty 自己在崩的那一刻写的，
/// 和 Mac 系统写的 .ips 不一样，所以读法另测；报告里同样不能有名字
public class DiagnosticsTests
{
    public DiagnosticsTests() => Text.Use("zh-Hans");

    static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "tufty-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    /// 一个真的、带出错位置的异常
    static Exception Boom(string message)
    {
        try { Thrower.Boom(message); }
        catch (Exception e) { return e; }
        throw new InvalidOperationException("没抛出来");
    }

    static class Thrower
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Boom(string message)
        {
            try { throw new FileNotFoundException("里面那个"); }
            catch (Exception inner) { throw new InvalidOperationException(message, inner); }
        }
    }

    /// 崩的那一刻记一份，读回来：种类、原因、出事的地方、版本、系统、是哪个程序
    [Fact]
    public void CrashReportParse()
    {
        var dir = TempDir();
        var t = new DateTimeOffset(2026, 12, 9, 10, 20, 30, TimeSpan.FromHours(9));
        var path = CrashReport.Record(dir, Boom("越界了"), "1.0.0", "Windows 11 10.0.26200", @"C:\Program Files\Tufty\Tufty.exe", t);
        Assert.NotNull(path);
        Assert.StartsWith(CrashReport.Prefix, Path.GetFileName(path));
        var c = CrashReport.Parse(File.ReadAllText(path!), Path.GetFileName(path!));
        Assert.NotNull(c);
        Assert.Equal(t, c!.Time);
        Assert.Equal("1.0.0", c.AppVersion);
        Assert.Equal("Windows 11 10.0.26200", c.Os);
        Assert.Equal("System.InvalidOperationException / System.IO.FileNotFoundException", c.Exception);
        Assert.Equal("越界了；里面那个", c.Reason);
        Assert.Contains(c.Frames, f => f.Contains("Thrower.Boom"));
        Assert.True(c.Frames.Count <= 24);
        Assert.Equal(@"C:\Program Files\Tufty\Tufty.exe", c.Exe);

        // 开发版（没有版本号）、坏掉的文件
        var dev = CrashReport.Parse(new JsonObject { ["time"] = "2026-12-09T01:00:00Z" }.ToJsonString(), "x.json");
        Assert.Equal("开发版", dev!.AppVersion);
        Assert.Empty(dev.Frames);
        Assert.Null(CrashReport.Parse("{坏了", "y.json"));
        Assert.Null(CrashReport.Parse("[]", "z.json"));
    }

    /// 找：只要 crash-*.json，新的在前，since 之后的，最多几份；坏文件跳过
    [Fact]
    public void CrashReportFind()
    {
        var dir = TempDir();
        var t0 = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < 4; i++) CrashReport.Record(dir, Boom($"第 {i} 次"), "1.0.0", "Windows", "", t0.AddHours(i));
        File.WriteAllText(Path.Combine(dir, "crash-broken.json"), "{坏了");
        File.WriteAllText(Path.Combine(dir, "other.json"), new JsonObject { ["time"] = "2026-12-10T00:00:00Z" }.ToJsonString());
        File.WriteAllText(Path.Combine(dir, "tufty.log"), "x");

        var all = CrashReport.Find(dir);
        Assert.Equal(4, all.Count);
        Assert.Equal(["第 3 次", "第 2 次", "第 1 次", "第 0 次"], all.Select(c => c.Reason.Split("；")[0]));
        Assert.Equal(2, CrashReport.Find(dir, limit: 2).Count);
        var fresh = CrashReport.Find(dir, since: t0.AddHours(1));
        Assert.Equal(["第 3 次", "第 2 次"], fresh.Select(c => c.Reason.Split("；")[0]));
        Assert.Empty(CrashReport.Find(dir, since: t0.AddHours(3)));
        Assert.Empty(CrashReport.Find(Path.Combine(dir, "没有这个文件夹")));
    }

    /// 只算同一个地方的 Tufty：装好的不管开发时、自测时别处的那些（大小写不算）；没记位置的算
    [Fact]
    public void CrashReportOnlyFromSamePlace()
    {
        var dir = TempDir();
        var t = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        const string installed = @"C:\Program Files\WindowsApps\Tufty_1.0.0.0_x64\Tufty.exe";
        const string dev = @"C:\Users\kayson\Documents\Tufty\windows\src\Tufty.App\bin\Release\Tufty.exe";
        CrashReport.Record(dir, Boom("a"), "1.0.0", "Windows", installed, t);
        CrashReport.Record(dir, Boom("b"), "", "Windows", dev, t.AddMinutes(1));
        CrashReport.Record(dir, Boom("c"), "", "Windows", "", t.AddMinutes(2));
        Assert.Equal(["c", "a"], CrashReport.Find(dir, executable: installed.ToUpperInvariant()).Select(c => c.Reason.Split("；")[0]));
        Assert.Equal(["c", "b"], CrashReport.Find(dir, executable: dev).Select(c => c.Reason.Split("；")[0]));
        Assert.Equal(3, CrashReport.Find(dir).Count);
    }

    /// 运行记录：一行一条（换行变空格），太大了换新文件、旧的留一份
    [Fact]
    public void DiagLogRotates()
    {
        var log = new DiagLog(TempDir(), maxBytes: 300);
        for (int i = 0; i < 20; i++) log.Write($"第 {i} 行\n换行也只算一行");
        var t = log.Tail(100);
        Assert.EndsWith("第 19 行 换行也只算一行", t[^1]);
        Assert.True(t.Count < 20);   // 最早的已经丢了
        Assert.True(File.Exists(log.Path + ".1"));
        Assert.Equal(2, log.Tail(2).Count);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d  ", t[0]);
        Assert.Empty(new DiagLog(TempDir()).Tail(5));
    }

    /// 报告：名字、用户名、家目录都换掉；设置只写开关
    [Fact]
    public void DiagReportHasNoPrivateBits()
    {
        var s = new AppSettings { ActivePetIDs = [Guid.NewGuid()], CalendarsOff = ["工作日历-张三"], TagalongOn = true };
        s.Voice.On = true;
        s.Voice.Engine = VoiceEngineKind.Claude;
        s.CalendarFeeds.Add(new CalendarFeed("https://calendar.example.com/SECRET/basic.ics", "张三的日历"));
        var crash = CrashReport.Parse(File.ReadAllText(CrashReport.Record(TempDir(),
            Boom(@"阿呆 的文件 C:\Users\kayson\Desktop\x"), "1.0.0", "Windows 11", "")!), "crash-1.json")!;
        var text = DiagReport.Build(
            new DiagReport.Machine("1.0.0", "Windows 11 10.0.26200", "LENOVO 21AH", ["2560×1600 @150%"], "zh-Hans"),
            DiagReport.SettingsLines(s, 3, l => l != PetLink.Typing, Enum.GetValues<PetLink>()),
            ["2026-12-09 10:00:00  启动 Tufty 1.0.0", @"2026-12-09 10:00:01  保存失败 C:\Users\kayson\AppData\Roaming\Tufty\pets\x",
             "2026-12-09 10:00:02  路径 c:/users/KAYSON/AppData/x 和 KAYSON-PC"],
            [crash], DateTimeOffset.Now, @"C:\Users\kayson", "kayson", ["阿呆", "小美", "a", "KAYSON-PC"]);
        Assert.DoesNotContain("阿呆", text);
        Assert.Contains("（桌宠名）", text);
        Assert.DoesNotContain("kayson", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"~\AppData\Roaming\Tufty", text);
        Assert.Contains(@"~\Desktop\x", text);
        Assert.Contains("路径 ~/AppData/x", text);
        Assert.Equal(@"~2\x \Users\USER2", DiagReport.Redact(@"C:\Users\kayson2\x \Users\kayson2", @"C:\Users\kayson", "kayson", []));
        Assert.DoesNotContain("张三", text);
        Assert.DoesNotContain("SECRET", text);
        Assert.Contains("会说话 开（Claude", text);
        Assert.Contains("鼠标跟班 开（", text);
        Assert.Contains("桌宠 3 只，桌面上 1 只", text);
        Assert.Contains("陪你一起打字 关", text);
        Assert.Contains("异常：System.InvalidOperationException", text);
        Assert.Contains("Thrower.Boom", text);
        Assert.Contains("\r\n", text);   // 记事本里换行正常
        Assert.EndsWith(".txt", DiagReport.FileName(DateTimeOffset.Now));
    }

    /// 看过的崩溃时间存得住；旧的设置文件没有这项也能读
    [Fact]
    public void SeenCrashAtRoundTrips()
    {
        var s = new AppSettings();
        Assert.Null(AppSettings.From(s.ToJson()).SeenCrashAt);
        s.SeenCrashAt = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        Assert.Equal(s.SeenCrashAt, AppSettings.From(s.ToJson()).SeenCrashAt);
    }
}
