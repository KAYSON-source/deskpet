import AppKit
import PetCore
import UniformTypeIdentifiers

// 7.5「出问题时」：App 这边——运行记录写到哪、打开时看看上次有没有崩、导出诊断报告。
// 规则（读崩溃记录、拼报告、去掉名字）在 PetCore/Diagnostics.swift

extension AppDelegate {
    /// 记一行运行记录（同时打到系统日志）。不要写名字、聊天、文件名
    func logDiag(_ line: String) {
        NSLog("Tufty: \(line)")
        diagLog.write(line)
    }

    /// 系统放崩溃记录的地方（自测可以换成别的文件夹）
    var crashDir: URL {
        ProcessInfo.processInfo.environment["DESKPET_CRASH_DIR"].map { URL(fileURLWithPath: $0, isDirectory: true) }
            ?? CrashReport.systemDir
    }

    /// 「macOS 27.2.1（26B131）」
    static var osText: String {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        let raw = ProcessInfo.processInfo.operatingSystemVersionString
        let build = raw.range(of: "Build ").map { String(raw[$0.upperBound...].prefix { $0 != ")" }) }
        let base = "macOS \(v.majorVersion).\(v.minorVersion).\(v.patchVersion)"
        return build.map { Tr.s("about.diagnostics.os", ["系统": base, "构建号": $0]) } ?? base   // tr:keep 填空
    }

    /// 打开时：记一笔版本；看看上次之后有没有新的崩溃记录，有就让桌宠提一句
    func checkDiagnosticsAtLaunch() {
        logDiag("启动 Tufty \(Self.versionText)，\(Self.osText)\(isTestCopy ? "（测试副本）" : "")")
        if PetStore.movedFromOldName { logDiag("从 DeskPet 文件夹搬过来了") }
        if let e = PetStore.moveError { logDiag("从 DeskPet 文件夹搬数据没成功，先用旧文件夹：\(e)") }

        guard let seen = settings.seenCrashAt else {
            // 第一次有这项（新装、刚升级）：从现在开始算，以前的不提
            settings.seenCrashAt = Date()
            saveSettings()
            return
        }
        let fresh = CrashReport.find(in: crashDir, app: "Tufty", since: seen, executable: Bundle.main.executablePath, home: NSHomeDirectory())
        guard let newest = fresh.first else { return }
        lastCrashNotice = newest
        logDiag("上次打开后崩了 \(fresh.count) 次，最近一次 \(newest.exception) \(newest.reason)")
        settings.seenCrashAt = newest.time
        saveSettings()
        if !stage.isConcealed, let a = stage.actors.first(where: { !$0.isHidden }) ?? stage.actors.first {
            a.sayImportant(Tr.s("about.diagnostics.crash_notice"), duration: 7)
        }
    }

    /// 报告全文
    func diagnosticsText(now: Date = Date()) -> String {
        var size = 0
        sysctlbyname("hw.model", nil, &size, nil, 0)
        var model = [CChar](repeating: 0, count: max(size, 1))
        sysctlbyname("hw.model", &model, &size, nil, 0)
        let screens = NSScreen.screens.map {
            "\(Int($0.frame.width))×\(Int($0.frame.height)) @\(Int($0.backingScaleFactor))x"
        }
        // 语言只留语言和文字（zh-Hans），不带地区
        let lang = Locale(identifier: Locale.preferredLanguages.first ?? "")
        let language = [lang.language.languageCode?.identifier, lang.language.script?.identifier].compactMap { $0 }.joined(separator: "-")
        let machine = DiagReport.Machine(appVersion: Self.versionText, os: Self.osText,
                                         model: String(cString: model), screens: screens, language: language)
        let pets = store.listPets()
        let names = pets.flatMap { [$0.name, $0.persona?.nickname ?? ""] } + [Tr.s("app.default_pet.name")]
        return DiagReport.build(machine: machine, settings: DiagReport.settingsLines(settings, petCount: pets.count),
                                log: diagLog.tail(300), crashes: CrashReport.find(in: crashDir, app: "Tufty", limit: 3,
                                                          executable: Bundle.main.executablePath, home: NSHomeDirectory()),
                                now: now, home: NSHomeDirectory(), user: NSUserName(), petNames: names)
    }

    func writeDiagnostics(to url: URL) throws {
        try Data(diagnosticsText().utf8).write(to: url, options: .atomic)
        logDiag("导出了诊断报告")
    }

    @objc func exportDiagnosticsItem() { exportDiagnostics() }

    /// 「导出诊断报告…」：存成一个文本文件，存完在访达里选中它。测试副本直接存进数据文件夹，不弹面板
    func exportDiagnostics() {
        let name = DiagReport.fileName(now: Date())
        if isTestCopy {
            let url = store.root.appendingPathComponent(name)
            do { try writeDiagnostics(to: url); lastDiagnosticsExport = url } catch { logDiag("诊断报告存不下来：\(error)") }
            return
        }
        let panel = NSSavePanel()
        panel.title = Tr.s("about.diagnostics.save.title")
        panel.message = Tr.s("about.diagnostics.save.message")
        panel.nameFieldStringValue = name
        panel.allowedContentTypes = [.plainText]
        panel.directoryURL = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first
        NSApp.activate(ignoringOtherApps: true)
        panel.begin { [weak self] r in
            MainActor.assumeIsolated {
                guard let self, r == .OK, let url = panel.url else { return }
                do {
                    try self.writeDiagnostics(to: url)
                    NSWorkspace.shared.activateFileViewerSelecting([url])
                } catch {
                    self.alert(Tr.s("about.diagnostics.save.failed"), error.localizedDescription)
                }
            }
        }
    }

    /// 自测用：在测试副本里故意崩一次（Tufty --crash-for-test）
    func crashForTest() {
        guard isTestCopy else { print("只能在测试副本里崩"); return }
        logDiag("自测：马上故意崩一次")
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
            fatalError("自测：故意崩一次（只在测试副本里）")
        }
    }
}
