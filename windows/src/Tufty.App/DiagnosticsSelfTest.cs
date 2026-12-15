using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

// W7.4「出问题时」的自测（照着 Mac 版 SelfTestDiagnostics.swift）：
// 这一次打开不提崩溃 → 导出报告（没有名字）→ 在同一份测试数据上真的崩一次（另开一个 Tufty --crash-for-test）→
// 「再打开」时发现、桌宠提一句 → 再打开不再提 → 报告里有这次崩溃的种类、原因、出事的地方 → 菜单、设置页的入口
partial class ActionsSelfTest
{
    const string DiagNickname = "糯米团团";

    IEnumerable<Pause> DiagnosticsSection()
    {
        r.Section("出问题时");
        var first = stage.Actors.FirstOrDefault(a => !a.IsHidden);
        r.Check("这一次打开：从现在开始算（以前的崩溃不提）", app.Settings.SeenCrashAt is { } seen && (DateTimeOffset.Now - seen).TotalHours < 2,
            app.Settings.SeenCrashAt?.ToString() ?? "没有");
        r.Check("没提崩溃", app.LastCrashNotice == null && first?.LastSaid.Contains("摔了") != true, first?.LastSaid ?? "");
        r.Check("记了运行记录（启动、版本）", app.DiagLog.Tail(200).Any(l => l.Contains("启动 Tufty") && l.Contains("Windows")));
        // 给第一只设个昵称、往运行记录里混进名字：导出时都要去掉
        if (app.Store.ListPets().FirstOrDefault() is { } p)
        {
            p.Persona ??= new PetPersona();
            p.Persona.Nickname = DiagNickname;
            app.Store.SaveProfile(p);
            app.LogDiag($"自测：故意混进名字 {p.Name} 和昵称 {DiagNickname}");
        }
        DiagReportChecks(expectCrash: false);

        // 真的崩一次：同一份测试数据上另开一个 Tufty，让它自己崩（不弹系统的窗口，不抢焦点）
        if (Environment.ProcessPath is not { } exe) { r.Check("找得到自己", false); yield break; }
        int before = CrashReport.Find(TuftyApp.CrashDir(app.Store), limit: 100).Count;
        var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--crash-for-test")
            { UseShellExecute = false, CreateNoWindow = true });
        yield return Until(30, () => child is { HasExited: true });
        r.Check("另开的那个真的崩了（不是正常退出）", ok && child!.ExitCode != 0, child is { HasExited: true } ? $"退出码 0x{child.ExitCode:X}" : "还没退出");
        var all = CrashReport.Find(TuftyApp.CrashDir(app.Store), limit: 100);
        r.Check("崩的那一刻记下来了", all.Count == before + 1, $"{before} → {all.Count}");

        // 「再打开」
        app.CheckDiagnosticsAtLaunch();
        var c = app.LastCrashNotice;
        r.Check("发现了上次的崩溃", c != null);
        r.Check("有出错的种类和原因（比 Mac 多一句为什么）", c is { Exception: "System.InvalidOperationException" } && c.Reason.Contains("自测：故意崩一次"),
            $"{c?.Exception} {c?.Reason}");
        r.Check("出事的地方找得到", c?.Frames.Any(f => f.Contains("CrashForTest")) == true, string.Join(" | ", c?.Frames.Take(4) ?? []));
        r.Check("是这个 Tufty 崩的", c != null && c.IsFrom(exe) && c.AppVersion == TuftyApp.AppVersion, $"{c?.Exe} {c?.AppVersion}");
        r.Check("桌宠提了一句", first?.LastSaid == Text.One("about.diagnostics.crash_notice"), first?.LastSaid ?? "没有桌宠");
        yield return Sleep(0.6);
        r.Check("气泡里真的是这句", first?.BubbleText == Text.One("about.diagnostics.crash_notice"), first?.BubbleText ?? "没有气泡");
        if (first != null) Shot("出问题时-桌宠提一句", [first]);
        r.Check("记成看过了", c != null && app.Settings.SeenCrashAt == c.Time);
        r.Check("运行记录里也记了", app.DiagLog.Tail(50).Any(l => l.Contains("上次打开后崩了 1 次")));
        r.Check("崩之前记了一笔", app.DiagLog.Tail(50).Any(l => l.Contains("出错退出：System.InvalidOperationException")));
        yield return Sleep(0.5);

        app.CheckDiagnosticsAtLaunch();
        r.Check("再打开：不再提", app.LastCrashNotice == null);
        DiagReportChecks(expectCrash: true);

        r.Section("出问题时：入口");
        r.Check("托盘菜单里有「导出诊断报告…」", app.TrayMenu().Any(i => i.Id == (int)TuftyApp.Cmd.ExportDiagnostics && i.Text == "导出诊断报告…"));
        string? last = app.LastDiagnosticsExport;
        app.SettingsModel.Send(new SettingsAction.ExportDiagnostics());
        r.Check("设置页的「导出…」也能导出", app.LastDiagnosticsExport != null && File.Exists(app.LastDiagnosticsExport));
        SettingsBottomShot("出问题时-设置", 760);
        yield return Sleep(0.1);
    }

    void DiagReportChecks(bool expectCrash)
    {
        r.Section(expectCrash ? "导出诊断报告（崩过以后）" : "导出诊断报告");
        app.ExportDiagnostics();
        if (app.LastDiagnosticsExport is not { } path || !File.Exists(path)) { r.Check("存下来了", false); return; }
        string text = File.ReadAllText(path);
        r.Check($"存下来了：{Path.GetFileName(path)}", path.EndsWith(".txt") && Path.GetDirectoryName(path) == app.Store.Root);
        r.Check("开头说清楚有什么、没有什么", text.Contains("没有：照片、桌宠名字、聊天内容"));
        r.Check("有版本号、系统", text.Contains($"Tufty {(TuftyApp.AppVersion.Length > 0 ? TuftyApp.AppVersion : "开发版")}") && text.Contains("系统 Windows"));
        r.Check("有屏幕、机型、语言", text.Contains("屏幕 ") && text.Contains("@") && text.Contains("机型 ") && text.Contains("语言 "));
        r.Check("有设置开关", text.Contains("电脑联动：") && text.Contains("鼠标跟班") && text.Contains("会说话"));
        r.Check("有运行记录", text.Contains("启动 Tufty"));
        if (expectCrash)
        {
            r.Check("有这次崩溃的异常种类", text.Contains("异常：System.InvalidOperationException"));
            r.Check("有原因", text.Contains("原因：自测：故意崩一次"));
            r.Check("运行记录里有崩之前的最后一句", text.Contains("自测：马上故意崩一次"));
            r.Check("有出事的地方", text.Contains("CrashForTest"));
        }
        else r.Check("还没崩过：写着没有", text.Contains("【最近的崩溃】\r\n没有"));
        var names = app.Store.ListPets().Select(p => p.Name).Append(DiagNickname)
            .Append(Environment.UserName).Append(Environment.MachineName)
            .Append(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var leaked = names.Where(n => n.Length >= 2 && text.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList();
        r.Check("没有桌宠名字、昵称、用户名、电脑名、家目录", leaked.Count == 0, string.Join("、", leaked));
        r.Check("混进运行记录的名字也换掉了", text.Contains("故意混进名字 （桌宠名） 和昵称 （桌宠名）"),
            text.Split('\n').FirstOrDefault(l => l.Contains("故意混进")) ?? "没找到那行");
        var api = new[] { "sk-ant", "x-api-key", "Bearer" }.Where(text.Contains).ToList();
        r.Check("没有 API Key 之类", api.Count == 0, string.Join("、", api));
        SaveText(expectCrash ? "诊断报告-崩过.txt" : "诊断报告.txt", text);
    }

    void SaveText(string name, string text)
    {
        try { File.WriteAllText(Path.Combine(outDir, name), text); } catch (Exception) { }
    }

    /// 整个设置页画好，只留最底下一段（「通用」那块）
    void SettingsBottomShot(string name, double heightDip)
    {
        var page = new SettingsPage(app.SettingsModel);
        var v = page.View;
        v.Width = 640;
        v.Measure(new System.Windows.Size(640, double.PositiveInfinity));
        if (v is System.Windows.Controls.Panel p && p.Children[0] is System.Windows.Controls.ScrollViewer sv && sv.Content is System.Windows.FrameworkElement content)
        {
            content.Measure(new System.Windows.Size(640, double.PositiveInfinity));
            v.Height = content.DesiredSize.Height;
        }
        v.Measure(new System.Windows.Size(640, v.Height));
        v.Arrange(new System.Windows.Rect(0, 0, 640, v.Height));
        v.UpdateLayout();
        if (SettingsWindow.RenderView(v) is not { } whole) return;
        int h = Math.Min(whole.PixelHeight, (int)(heightDip * whole.PixelWidth / 640));
        SavePng(new System.Windows.Media.Imaging.CroppedBitmap(whole, new System.Windows.Int32Rect(0, whole.PixelHeight - h, whole.PixelWidth, h)), name);
    }
}
