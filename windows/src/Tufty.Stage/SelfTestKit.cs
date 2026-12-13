using System.Diagnostics;
namespace Tufty.Stage.SelfTest;

/// 自测的结果：每一项过没过，写进 report.txt
public sealed class Report(string title)
{
    readonly List<(bool ok, string name, string detail)> items = [];
    readonly List<string> notes = [];

    public void Check(string name, bool ok, string detail = "")
    {
        items.Add((ok, name, detail));
        Console.WriteLine($"{(ok ? "✓" : "✗")} {name}{(detail == "" ? "" : "  " + detail)}");
    }

    public void Note(string s) { notes.Add(s); Console.WriteLine("  · " + s); }

    /// 一节的标题（只出现在屏幕输出和报告里，不算一项）
    public void Section(string s)
    {
        items.Add((true, "\n【" + s + "】", "section"));
        Console.WriteLine("\n【" + s + "】");
    }

    public int Failed => items.Count(i => !i.ok);

    public int Finish(string dir)
    {
        int bad = items.Count(i => !i.ok);
        int total = items.Count(i => i.detail != "section");
        var lines = new List<string> { $"# {title}", $"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}", "" };
        lines.AddRange(items.Select(i => i.detail == "section" ? i.name : $"{(i.ok ? "✓" : "✗")} {i.name}{(i.detail == "" ? "" : "  " + i.detail)}"));
        lines.Add("");
        lines.AddRange(notes.Select(n => "· " + n));
        lines.Add("");
        lines.Add(bad == 0 ? $"全部通过（{total} 项）" : $"没过 {bad} 项（共 {total} 项）");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "report.txt"), lines);
        Console.WriteLine(lines[^1]);
        Console.WriteLine($"报告和图片在：{dir}");
        return bad == 0 ? 0 : 1;
    }
}

/// 自测脚本里的「等」：等到某个条件成立（超时算没过），或者等几秒
public sealed class Wait
{
    public required string Label;
    public required Func<double, bool> Done;
    public double Timeout = 10;
    public double Start;
    public bool TimedOut;

    public static Wait Until(string label, Func<bool> cond, double timeout) => new() { Label = label, Done = _ => cond(), Timeout = timeout };
    public static Wait For(double s) => new() { Label = $"等 {s} 秒", Done = el => el >= s, Timeout = s + 1 };
    /// 等到下一帧
    public static Wait Frame() => new() { Label = "下一帧", Done = _ => true, Timeout = 1 };
}

/// 量这个程序用了多少处理器时间（自测量耗电用）
public static class Cpu
{
    /// 这个程序一共用了多少 CPU 时间（秒）。
    /// 系统自带的计时（TotalProcessorTime）按 15 毫秒一下的时钟抽样，团子这种「忙一下、睡一下」的程序会被算少；
    /// 所以用处理器自己数的周期数，除以处理器的标称频率（睿频时偏高一点，算是往多里说）
    public static double Seconds()
    {
        using var p = Process.GetCurrentProcess();
        ulong cycles;
        unsafe { if (QueryProcessCycleTime(p.Handle, &cycles) == 0) return p.TotalProcessorTime.TotalSeconds; }
        return cycles / (NominalMHz * 1e6);
    }

    public static readonly double NominalMHz =
        Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", null) is int mhz && mhz > 0 ? mhz : 3000;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern unsafe int QueryProcessCycleTime(nint process, ulong* cycles);
}
