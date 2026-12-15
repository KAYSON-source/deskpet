using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tufty.Core;

namespace Tufty.App;

// W7.4「出问题时」（Mac 版 DeskPetApp/Diagnostics.swift）：App 这边——运行记录写到哪、崩的那一刻记一份、
// 打开时看看上次有没有崩、导出诊断报告。规则（读崩溃记录、拼报告、去掉名字）在 Tufty.Core/Diagnostics.cs

sealed partial class TuftyApp
{
    /// 运行记录、崩溃记录放的地方：<数据文件夹>/logs
    public static string LogDir(PetStore store) => Path.Combine(store.Root, "logs");

    /// 崩溃记录放的地方（自测可以换成别的文件夹，和 Mac 一样用 DESKPET_CRASH_DIR）
    public static string CrashDir(PetStore store) =>
        Environment.GetEnvironmentVariable("DESKPET_CRASH_DIR") is { Length: > 0 } d ? d : LogDir(store);

    DiagLog? diagLog;
    public DiagLog DiagLog => diagLog ??= new DiagLog(LogDir(Store));

    /// 记一行运行记录。不要写名字、聊天、文件名
    public void LogDiag(string line)
    {
        Console.Error.WriteLine($"Tufty: {line}");
        DiagLog.Write(line);
    }

    /// 上次打开后崩过：最近的那一次（自测看）
    public CrashReport? LastCrashNotice { get; private set; }
    /// 最近导出的诊断报告（测试副本上不弹存文件的窗口，直接存进数据文件夹）
    public string? LastDiagnosticsExport { get; private set; }

    /// 「Windows 11 10.0.26200.7462（25H2）」
    public static string OsText
    {
        get
        {
            var v = Environment.OSVersion.Version;
            string ubr = "", display = "";
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (k?.GetValue("UBR") is int u) ubr = $".{u}";
                display = k?.GetValue("DisplayVersion") as string ?? "";
            }
            catch (Exception) { }
            // 注册表里的产品名在 11 上也写着「Windows 10」，按构建号分
            string name = $"Windows {(v.Build >= 22000 ? "11" : "10")} {v.Major}.{v.Minor}.{v.Build}{ubr}";
            return display.Length > 0 ? Text.One("about.diagnostics.os", ("系统", name), ("构建号", display)) : name;
        }
    }

    /// 电脑型号（主板厂商写的，比如「LENOVO 21AH」）
    static string MachineModel()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            var s = $"{k?.GetValue("SystemManufacturer")} {k?.GetValue("SystemProductName")}".Trim();
            return s.Length > 0 ? s : "?";
        }
        catch (Exception) { return "?"; }
    }

    /// 崩的那一刻：记下来（开头就装上，后面哪里崩都记得到）
    public static void WatchForCrashes(PetStore store)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is not Exception x) return;
            new DiagLog(LogDir(store)).Write($"出错退出：{x.GetType().FullName}");
            CrashReport.Record(CrashDir(store), x, AppVersion, OsText, Environment.ProcessPath ?? "");
        };
        // 后台任务里没人接的错：不会让 App 退出，记一笔就好
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            new DiagLog(LogDir(store)).Write($"后台任务出错（没有退出）：{e.Exception.InnerException?.GetType().FullName ?? e.Exception.GetType().FullName}");
            e.SetObserved();
        };
    }

    /// 打开时：记一笔版本；看看上次之后有没有新的崩溃记录，有就让桌宠提一句
    public void CheckDiagnosticsAtLaunch()
    {
        LastCrashNotice = null;
        LogDiag($"启动 Tufty {AppVersion}，{OsText}{(PetStore.IsTestCopy ? "（测试副本）" : "")}");
        if (Settings.SeenCrashAt is not { } seen)
        {
            // 第一次有这项（新装、刚升级）：从现在开始算，以前的不提
            Settings.SeenCrashAt = DateTimeOffset.Now;
            SaveSettings();
            return;
        }
        var fresh = CrashReport.Find(CrashDir(Store), since: seen, executable: Environment.ProcessPath);
        if (fresh.Count == 0) return;
        var newest = fresh[0];
        LastCrashNotice = newest;
        LogDiag($"上次打开后崩了 {fresh.Count} 次，最近一次 {newest.Exception}");
        Settings.SeenCrashAt = newest.Time;
        SaveSettings();
        if (!Stage.IsConcealed && (Stage.Actors.FirstOrDefault(a => !a.IsHidden) ?? Stage.Actors.FirstOrDefault()) is { } a)
            a.SayImportant(Text.One("about.diagnostics.crash_notice"), 7);
    }

    /// 报告全文
    public string DiagnosticsText(DateTimeOffset? now = null)
    {
        var screens = Desk.Screens.Select(s => $"{s.Frame.Width:0}×{s.Frame.Height:0} @{s.Scale * 100:0}%").ToList();
        // 语言只留语言和文字（zh-Hans），不带地区
        var c = CultureInfo.CurrentUICulture;
        string language = c.IsNeutralCulture || c.Parent == CultureInfo.InvariantCulture ? c.Name : c.Parent.Name;
        var machine = new DiagReport.Machine(AppVersion.Length > 0 ? AppVersion : Text.One("diag.crash.devVersion"), OsText, MachineModel(), screens, language);
        var pets = Store.ListPets();
        var names = pets.SelectMany(p => new[] { p.Name, p.Persona?.Nickname ?? "" })
            .Append(Text.One("app.default_pet.name")).Append(Environment.MachineName).ToList();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return DiagReport.Build(machine, DiagReport.SettingsLines(Settings, pets.Count, IsEnabled, Enum.GetValues<PetLink>()),
            DiagLog.Tail(300), CrashReport.Find(CrashDir(Store), limit: 3, executable: Environment.ProcessPath),
            now ?? DateTimeOffset.Now, home, Environment.UserName, names);
    }

    void WriteDiagnostics(string path)
    {
        File.WriteAllText(path, DiagnosticsText(), new System.Text.UTF8Encoding(true));   // 带 BOM：记事本一定按 UTF-8 打开
        LogDiag("导出了诊断报告");
    }

    /// 「导出诊断报告…」：存成一个文本文件，存完在资源管理器里选中它。测试副本直接存进数据文件夹，不弹窗口
    public void ExportDiagnostics()
    {
        string name = DiagReport.FileName(DateTimeOffset.Now);
        if (PetStore.IsTestCopy)
        {
            string path = Path.Combine(Store.Root, name);
            try { WriteDiagnostics(path); LastDiagnosticsExport = path; }
            catch (Exception e) { LogDiag($"诊断报告存不下来：{e.GetType().Name}"); }
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = Text.One("about.diagnostics.save.title"),
            FileName = name,
            DefaultExt = ".txt",
            Filter = "*.txt|*.txt",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            WriteDiagnostics(dlg.FileName);
            LastDiagnosticsExport = dlg.FileName;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{dlg.FileName}\"") { UseShellExecute = true });
        }
        catch (Exception e) { Alert(Text.One("about.diagnostics.save.failed"), e.Message); }
    }

    [LibraryImport("kernel32.dll")] private static partial uint SetErrorMode(uint mode);

    /// 自测用：在测试副本里故意崩一次（Tufty --crash-for-test）。不弹系统的「已停止工作」窗口（不抢焦点）
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void CrashForTest(PetStore store)
    {
        SetErrorMode(0x0001 | 0x0002);   // SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX
        new DiagLog(LogDir(store)).Write("自测：马上故意崩一次");
        throw new InvalidOperationException("自测：故意崩一次（只在测试副本里）");
    }
}
