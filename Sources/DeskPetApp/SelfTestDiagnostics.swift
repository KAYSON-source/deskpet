import AppKit
import PetCore

/// `Tufty --self-test-diagnostics --phase 1|2|3`：出问题时（7.5）。只能在数据副本上跑。
///
/// 1. 第一次打开：从现在开始算（以前的崩溃不提）、记了运行记录；导出的报告里没有名字、昵称、用户名
/// （中间由脚本跑一次 `Tufty --crash-for-test`：在测试副本里故意崩一次，系统写下崩溃记录）
/// 2. 崩过以后打开：发现了、桌宠提了一句、记成看过了；导出的报告里有这次崩溃的原因和出事的地方，还是没有名字
/// 3. 再打开：不再提
@MainActor final class DiagnosticsSelfTest {
    private let app: AppDelegate
    private let phase: Int
    private var passed = 0, failed = 0
    static let nickname = "小明同学"

    private let shotsDir: String?

    init(app: AppDelegate, phase: Int, shotsDir: String? = nil) {
        self.app = app
        self.phase = phase
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测只能在数据副本上跑：DESKPET_DATA_DIR=<副本> Tufty --self-test-diagnostics --phase 1")
            exit(2)
        }
        SelfTestWatchdog.arm("diagnostics", seconds: 60)
        Task { @MainActor in
            try? await Task.sleep(for: .milliseconds(1200))
            run()
            await settingsShot()
            print("\n自测结束（第 \(phase) 步）：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }

    private func run() {
        let pets = app.store.listPets()
        let first = app.stage.actors.first { !$0.isHidden }
        switch phase {
        case 1:
            section("第一次打开")
            check("从现在开始算（以前的崩溃记录不提）", app.settings.seenCrashAt.map { abs($0.timeIntervalSinceNow) < 30 } ?? false)
            check("没提崩溃", app.lastCrashNotice == nil && first?.lastSaid.contains("摔了") != true, first?.lastSaid ?? "")
            check("记了运行记录（启动、版本）", app.diagLog.tail(20).contains { $0.contains("启动 Tufty") })
            // 给第一只设个昵称、往运行记录里混进名字：导出时都要去掉
            if var p = pets.first {
                var persona = p.persona ?? PetPersona()
                persona.nickname = Self.nickname
                p.persona = persona
                try? app.store.saveProfile(p)
                app.logDiag("自测：故意混进名字 \(p.name) 和昵称 \(Self.nickname)")
            }
            report(expectCrash: false)
        case 2:
            section("崩过以后打开")
            let c = app.lastCrashNotice
            check("发现了上次的崩溃", c != nil)
            // 系统的崩溃记录里没有 fatalError 的那句话，只有异常种类和出事的地方；那句话靠我们自己的运行记录
            check("是一次真的崩溃（有异常种类）", c?.exception.isEmpty == false, c?.exception ?? "")
            check("出事的地方找得到", c?.frames.contains { $0.contains("crashForTest") } == true, c?.frames.prefix(6).joined(separator: " | ") ?? "")
            check("桌宠提了一句", first?.lastSaid.contains("摔了一跤") == true, first?.lastSaid ?? "没有桌宠")
            check("记成看过了", c.map { app.settings.seenCrashAt == $0.time } ?? false)
            check("运行记录里也记了", app.diagLog.tail(30).contains { $0.contains("崩了") })
            report(expectCrash: true)
        default:
            section("再打开")
            check("不再提", app.lastCrashNotice == nil && first?.lastSaid.contains("摔了") != true, first?.lastSaid ?? "")
        }

        section("入口")
        app.menuNeedsUpdate(app.classicMenu)
        check("菜单栏菜单里有「导出诊断报告…」", app.classicMenu.items.contains { $0.title == "导出诊断报告…" })
    }

    /// 设置页最底下「通用」里的那一行：打开设置、在代码里滚到底（不模拟鼠标），只截设置窗口
    private func settingsShot() async {
        guard let dir = shotsDir else { return }
        section("设置页")
        app.showSettings()
        try? await Task.sleep(for: .milliseconds(900))
        let w = app.settingsWindow.nsWindow
        func scrolls(_ v: NSView) -> [NSScrollView] { (v as? NSScrollView).map { [$0] } ?? v.subviews.flatMap(scrolls) }
        for sv in scrolls(w.contentView ?? NSView()) {
            if let doc = sv.documentView {
                sv.contentView.scroll(to: NSPoint(x: 0, y: doc.isFlipped ? max(0, doc.frame.height - sv.contentView.bounds.height) : 0))
                sv.reflectScrolledClipView(sv.contentView)
            }
        }
        try? await Task.sleep(for: .milliseconds(700))
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(w.windowNumber)", "\(dir)/settings-bottom.png"]
        try? p.run()
        p.waitUntilExit()
        check("截了设置页底部", FileManager.default.fileExists(atPath: "\(dir)/settings-bottom.png"))
        check("没抢焦点", !w.isKeyWindow && !NSApp.isActive)
    }

    private func report(expectCrash: Bool) {
        section("导出诊断报告")
        app.exportDiagnostics()
        guard let url = app.lastDiagnosticsExport, let text = try? String(contentsOf: url, encoding: .utf8) else {
            check("存下来了", false); return
        }
        check("存下来了：\(url.lastPathComponent)", url.pathExtension == "txt")
        check("开头说清楚有什么、没有什么", text.contains("没有：照片、桌宠名字、聊天内容"))
        check("有版本号", text.contains("Tufty \(AppDelegate.versionText)"))
        check("有设置开关", text.contains("电脑联动：") && text.contains("鼠标跟班"))
        check("有运行记录", text.contains("启动 Tufty"))
        if expectCrash {
            check("有这次崩溃的异常种类", text.contains("异常：EXC_"))
            check("运行记录里有崩之前的最后一句", text.contains("自测：马上故意崩一次"))
            check("有出事的地方", text.contains("crashForTest"))
        }
        let names = app.store.listPets().map(\.name)
        let leaked = (names + [Self.nickname, NSUserName(), NSHomeDirectory()]).filter { $0.count >= 2 && text.contains($0) }
        check("没有桌宠名字、昵称、用户名、家目录", leaked.isEmpty, "\(leaked)")
        check("混进运行记录的名字也换掉了", text.contains("故意混进名字 （桌宠名） 和昵称 （桌宠名）"),
              text.components(separatedBy: "\n").first { $0.contains("故意混进") } ?? "没找到那行")
        let api = ["sk-ant", "x-api-key", "Bearer"].filter { text.contains($0) }
        check("没有 API Key 之类", api.isEmpty, "\(api)")
    }
}
