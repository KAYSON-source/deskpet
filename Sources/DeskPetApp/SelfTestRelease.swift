import AppKit
import EventKit
import PetCore
import PetUI
import Security
import PetSensors

/// `Tufty --self-test-release [--phase 2] [--shots <目录>]`：发布前整理（第 7.1 步）。
///
/// - App 包（从 Tufty.app 里跑时）：名字、标识、版本号、加固运行时、声明的权限、桌宠包文件类型
/// - 改名搬家（用 DESKPET_SUPPORT_DIR 指一个假的「应用支持」文件夹，里面放旧的 DeskPet 文件夹）：
///   第 1 步刚搬过来，桌宠都在、说了「搬家啦」；第 2 步（重启后）不再搬、不再说
/// - 「关于 Tufty」窗口：版本号、隐私说明；不抢焦点
/// - 桌宠包：存成 .tufty，以前的 .deskpet 照样能读
/// 只能在数据副本上跑；不弹日历权限框（只读现在的授权状态）
@MainActor final class ReleaseSelfTest {
    private let app: AppDelegate
    private let phase: Int
    private let shotsDir: String?
    private var passed = 0, failed = 0

    init(app: AppDelegate, phase: Int, shotsDir: String?) {
        self.app = app
        self.phase = phase
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测只能在数据副本上跑：DESKPET_SUPPORT_DIR=<假的应用支持文件夹> Tufty --self-test-release")
            exit(2)
        }
        SelfTestWatchdog.arm("release", seconds: 60)
        Task { @MainActor in
            await wait(1200)
            await run()
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }
    private func wait(_ ms: Int = 350) async { try? await Task.sleep(for: .milliseconds(ms)) }

    private func run() async {
        if phase == 1 {
            bundle()
            calendar()
        }
        move()
        if phase == 1 {
            if PetStore.offscreenTest { print("离屏自测跳过系统关于窗口") } else { await about() }
            packs()
            if PetStore.offscreenTest { reopen() }
        }
    }

    private func reopen() {
        section("应用图标、登录项与菜单栏")
        func event(_ id: AEEventID) -> NSAppleEventDescriptor {
            NSAppleEventDescriptor(eventClass: AEEventClass(kCoreEventClass), eventID: id,
                                   targetDescriptor: nil, returnID: AEReturnID(kAutoGenerateReturnID),
                                   transactionID: AETransactionID(kAnyTransactionID))
        }
        let open = event(AEEventID(kAEOpenApplication))
        check("主动启动：恢复隐藏的桌宠", AppDelegate.restoresHiddenPets(event: open, background: false))
        check("打开桌宠文件：不弹控制面板", !AppDelegate.restoresHiddenPets(event: event(AEEventID(kAEOpenDocuments)), background: false))
        for key in [AEKeyword(keyAELaunchedAsLogInItem), AEKeyword(keyAELaunchedAsServiceItem)] {
            let launch = event(AEEventID(kAEOpenApplication))
            launch.setParam(NSAppleEventDescriptor(enumCode: key), forKeyword: AEKeyword(keyAEPropData))
            check("登录或服务启动：保留隐藏", !AppDelegate.restoresHiddenPets(event: launch, background: false))
            check("启动通知后事件已清空：保留隐藏", !AppDelegate.restoresHiddenPets(event: nil, background: AppDelegate.isBackgroundLaunch(launch)))
        }
        check("离屏自测不注册系统图标", app.statusItem == nil)
        let hidden = app.stage.isConcealed
        defer {
            app.panelWindow.close()
            app.setPetsHidden(hidden)
        }
        app.setPetsHidden(true)
        let icon = app.statusButton?.image?.tiffRepresentation
        check("隐藏时仍有可点击图标与提示", icon != nil && app.statusButton?.isEnabled == true &&
              app.statusButton?.toolTip?.contains("隐藏") == true)
        for visible in [false, true] {
            _ = app.applicationShouldHandleReopen(NSApp, hasVisibleWindows: visible)
            check("重复打开：显示并记住状态", !app.stage.isConcealed && !app.store.loadSettings().petsHidden)
            check("无菜单栏锚点也能显示面板", app.panelWindow.isShown &&
                  NSScreen.screens.contains { $0.visibleFrame.contains(CGPoint(x: app.panelWindow.frame.midX, y: app.panelWindow.frame.midY)) })
        }
        check("显示时恢复爪印", app.statusButton?.image != nil && app.statusButton?.image?.tiffRepresentation != icon)
        app.stage.setAllDocked(true)
        check("准备全部躲边", app.stage.allHidden)
        _ = app.applicationShouldHandleReopen(NSApp, hasVisibleWindows: true)
        check("重复打开：躲边的宠物也回来", !app.stage.allHidden)

        // 屏外召回会进入下落态，落地前不能躲边，因此放在躲边检查之后。
        let areas = NSScreen.screens.map(\.visibleFrame).filter { !$0.isEmpty }
        if let actor = app.stage.deskActors.first, let edge = areas.min(by: { $0.minX < $1.minX }) {
            // 身体已经移出最左屏，即使窗口还有透明边或尚未跟上，也应立即召回。
            let outside = edge.minX - actor.bodyFrame.maxX + actor.feet.x - 1
            actor.recall(to: CGPoint(x: outside, y: edge.midY))
            check("准备屏外宠物", !areas.contains { $0.intersects(actor.bodyFrame) })
            _ = app.applicationShouldHandleReopen(NSApp, hasVisibleWindows: true)
            check("主动重开按身体找回屏外宠物", areas.contains { $0.contains(actor.feet) })
        }
    }

    // MARK: App 包

    private func bundle() {
        section("App 包")
        let fromApp = Bundle.main.bundleURL.pathExtension == "app"
        check("从 Tufty.app 里跑（不是的话下面这节只查一半）", fromApp, Bundle.main.bundleURL.path)
        guard fromApp else { return }
        let info = Bundle.main.infoDictionary ?? [:]
        func s(_ k: String) -> String { info[k] as? String ?? "" }
        check("名字 Tufty", s("CFBundleName") == "Tufty" && s("CFBundleDisplayName") == "Tufty" && s("CFBundleExecutable") == "Tufty")
        check("App 标识是正式的", Bundle.main.bundleIdentifier == "io.github.kayson-source.tufty", Bundle.main.bundleIdentifier ?? "")
        check("版本号 1.0", s("CFBundleShortVersionString") == "1.0", s("CFBundleShortVersionString"))
        check("内部版本号是数字", Int(s("CFBundleVersion")).map { $0 > 0 } ?? false, s("CFBundleVersion"))
        check("最低系统 macOS 14", s("LSMinimumSystemVersion") == "14.0")
        for k in ["NSCalendarsFullAccessUsageDescription", "NSDownloadsFolderUsageDescription",
                  "NSDesktopFolderUsageDescription", "NSDocumentsFolderUsageDescription"] {
            check("权限说明 \(k)", s(k).count > 10)
        }

        // 文件类型：导出 .tufty，旧的 .deskpet 声明成导入
        let exported = (info["UTExportedTypeDeclarations"] as? [[String: Any]]) ?? []
        let imported = (info["UTImportedTypeDeclarations"] as? [[String: Any]]) ?? []
        func exts(_ d: [String: Any]) -> [String] {
            ((d["UTTypeTagSpecification"] as? [String: Any])?["public.filename-extension"] as? [String]) ?? []
        }
        check("声明了 .tufty 文件", exported.contains { $0["UTTypeIdentifier"] as? String == PetPack.typeIdentifier && exts($0) == ["tufty"] })
        check("旧的 .deskpet 文件还能打开", imported.contains { $0["UTTypeIdentifier"] as? String == PetPack.oldTypeIdentifier && exts($0) == ["deskpet"] })
        let docs = (info["CFBundleDocumentTypes"] as? [[String: Any]])?.first?["LSItemContentTypes"] as? [String] ?? []
        check("双击两种文件都用 Tufty 打开", Set(docs) == [PetPack.typeIdentifier, PetPack.oldTypeIdentifier], "\(docs)")

        // 签名：加固运行时 + 日历权限声明
        var code: SecStaticCode?
        var signing: CFDictionary?
        let ok = SecStaticCodeCreateWithPath(Bundle.main.bundleURL as CFURL, [], &code) == errSecSuccess
            && SecCodeCopySigningInformation(code!, SecCSFlags(rawValue: kSecCSSigningInformation | kSecCSRequirementInformation), &signing) == errSecSuccess
        let sig = (signing as? [String: Any]) ?? [:]
        check("签过名", ok && sig[kSecCodeInfoIdentifier as String] as? String == Bundle.main.bundleIdentifier,
              sig[kSecCodeInfoIdentifier as String] as? String ?? "没签名")
        let flags = (sig[kSecCodeInfoFlags as String] as? NSNumber)?.uint32Value ?? 0
        check("开了加固运行时", flags & SecCodeSignatureFlags.runtime.rawValue != 0, String(format: "flags 0x%x", flags))
        let ents = (sig[kSecCodeInfoEntitlementsDict as String] as? [String: Any]) ?? [:]
        check("声明了日历权限（加固运行时下读日历要它）", ents["com.apple.security.personal-information.calendars"] as? Bool == true, "\(ents.keys)")
        check("没有多余的权限声明", Set(ents.keys) == ["com.apple.security.personal-information.calendars"], "\(ents.keys)")

        // 文字表：从 App 包自己的 Resources/text 读（不是开发时的仓库），读得出、没有问题、界面上的字取得到
        let inApp = Bundle.main.resourceURL?.appendingPathComponent("text").standardizedFileURL.path
        check("文字表从 App 包里读", Tr.folder?.standardizedFileURL.path == inApp, Tr.folder?.path ?? "没找到")
        let t = Tr.load(language: Tr.language)
        check("文字表读得出、没有问题", t.problems.isEmpty && t.duplicates.isEmpty && t.entries.count > 900,
              "\(t.entries.count) 条；\(t.problems + t.duplicates)")
        // 系统弹窗的文字：Info.plist 里的（中文）和文字表一样；按现在的语言取到的和 Tr 一样
        let zh = Tr.load(language: Tr.base).entries
        check("Info.plist 里的权限说明和文字表一样",
              s("NSDesktopFolderUsageDescription") == zh["system.permission.desktop"]?.first
              && s("NSDocumentsFolderUsageDescription") == zh["system.permission.documents"]?.first
              && s("NSDownloadsFolderUsageDescription") == zh["system.permission.downloads"]?.first
              && s("NSCalendarsFullAccessUsageDescription") == zh["system.permission.calendars"]?.first)
        let loc = Bundle.main.localizedInfoDictionary ?? [:]
        let pairs: [(String, String)] = [("NSDesktopFolderUsageDescription", Tr.s("system.permission.desktop")),
                                         ("NSDocumentsFolderUsageDescription", Tr.s("system.permission.documents")),
                                         ("NSDownloadsFolderUsageDescription", Tr.s("system.permission.downloads")),
                                         ("NSCalendarsFullAccessUsageDescription", Tr.s("system.permission.calendars"))]
        check("权限说明是现在的语言（\(Tr.language)，系统给的是 \(Bundle.main.preferredLocalizations.first ?? "?")）",
              pairs.allSatisfy { loc[$0.0] as? String == $0.1 }, "\(loc["NSDesktopFolderUsageDescription"] ?? "没有")")
        for l in Tr.available {
            let f = Bundle.main.resourceURL!.appendingPathComponent("\(l).lproj/InfoPlist.strings")
            let d = NSDictionary(contentsOf: f) as? [String: String] ?? [:]
            check("\(l).lproj 里有文件类型名", d[zh["system.filetype.pet"]?.first ?? ""] != nil && d.count == 7, "\(d.count) 条")
        }
        _ = (Tr.s("system.filetype.pet"), Tr.s("system.filetype.petOld"))   // 文件类型名由系统按语言显示（这里只是让检查知道它们有人用）
        check("取得到界面上的字", Tr.s("settings.title") == "设置" && !Tr.s("menu.status.tooltip.hidden").hasPrefix("⟦"),
              Tr.s("settings.title"))
    }

    private func calendar() {
        section("日历")
        // 只读状态，不弹框（弹框只在你打开「会议前举牌提醒」时出现）
        let st = EKEventStore.authorizationStatus(for: .event)
        check("读得到日历授权状态（不弹框）", [.notDetermined, .fullAccess, .denied, .restricted, .writeOnly].contains(st), "\(st.rawValue)")
        print("   现在的授权：\(st == .fullAccess ? "已允许" : st == .notDetermined ? "还没问过" : "没允许")")
    }

    // MARK: 改名搬家

    private func move() {
        let env = ProcessInfo.processInfo.environment
        guard let base = env["DESKPET_SUPPORT_DIR"] else {
            section("改名搬家（跳过：要用 DESKPET_SUPPORT_DIR 跑）")
            return
        }
        section(phase == 1 ? "改名搬家：第一次打开" : "改名搬家：重启以后")
        let root = app.store.root
        let old = URL(fileURLWithPath: base).appendingPathComponent(PetStore.oldFolderName)
        check("数据在新的 Tufty 文件夹", root.lastPathComponent == "Tufty" && root.deletingLastPathComponent().path == URL(fileURLWithPath: base).path, root.path)
        check("没出错", PetStore.moveError == nil, PetStore.moveError ?? "")
        check("测试迁移只用副本的下载目录", app.downloadsFolder().deletingLastPathComponent().standardizedFileURL.path == root.standardizedFileURL.path)
        check("测试迁移只用假日历", app.calendarSource() is FakeCalendarSource)
        let oldPets = PetStore(root: old).listPets().map(\.id)
        let newPets = app.store.listPets().map(\.id)
        check("旧文件夹还在（当备份）", FileManager.default.fileExists(atPath: old.path))
        check("桌宠一只不少：\(newPets.count) 只", !oldPets.isEmpty && Set(newPets) == Set(oldPets), "旧 \(oldPets.count) 新 \(newPets.count)")
        let first = app.stage.actors.first
        if phase == 1 {
            check("这次是刚搬过来", PetStore.movedFromOldName)
            // 打开 1.2 秒后还是这句（旁边的桌宠睡了、打招呼这些闲话不会把它盖掉）
            check("桌宠说了「搬家啦」，没被闲话盖掉", first?.lastSaid.contains("Tufty") == true, first?.lastSaid ?? "没有桌宠")
            check("桌面上的还是上次那几只", Set(app.stage.actors.compactMap(\.petID)) == Set(app.store.loadSettings().activePetIDs))
        } else {
            check("重启以后不再搬", !PetStore.movedFromOldName)
            check("也不再说「搬家啦」", first?.lastSaid.contains("搬家") != true, first?.lastSaid ?? "")
        }
    }

    // MARK: 关于

    private func texts(_ v: NSView) -> [String] {
        var out: [String] = []
        if let t = v as? NSTextField { out.append(t.stringValue) }
        if let t = v as? NSTextView { out.append(t.string) }
        for s in v.subviews { out += texts(s) }
        return out
    }

    private func about() async {
        section("关于 Tufty")
        let before = Set(NSApp.windows.filter(\.isVisible).map(\.windowNumber))
        app.showAbout()
        await wait(600)
        let w = NSApp.windows.first { $0.isVisible && !before.contains($0.windowNumber) }
        check("打开了关于窗口", w != nil)
        guard let w, let content = w.contentView else { return }
        let all = texts(content).joined(separator: "\n")
        check("写着 Tufty", all.contains("Tufty"), all)
        if Bundle.main.bundleURL.pathExtension == "app" {
            check("写着版本号 1.0", all.contains("1.0"), all)
        }
        for line in AppDelegate.aboutLines {
            check("隐私说明：\(line.prefix(14))…", all.contains(line), all)
        }
        check("没抢焦点", !NSApp.isActive)
        if let dir = shotsDir {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = ["-x", "-o", "-l", "\(w.windowNumber)", "\(dir)/about.png"]
            try? p.run()
            p.waitUntilExit()
        }
        w.close()
    }

    // MARK: 桌宠包

    private func packs() {
        section("桌宠包")
        guard let p = app.store.listPets().first else { check("有一只桌宠可以存", false); return }
        let dir = app.store.root.appendingPathComponent("release-test", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let name = DPShare.fileName(p.name)
        check("存成 .tufty", name.hasSuffix(".tufty"), name)
        let out = dir.appendingPathComponent(name)
        do { try app.writePack(p.id, note: "", persona: false, to: out) } catch { check("存得下来", false, "\(error)") }
        let read = try? PetPack.read(contentsOf: out)
        check("新文件读得回来", read?.name == p.name)
        let old = dir.appendingPathComponent("以前的.deskpet")
        try? FileManager.default.removeItem(at: old)
        try? FileManager.default.copyItem(at: out, to: old)
        check("以前的 .deskpet 文件也认", DPShare.isPackFile(old) && (try? PetPack.read(contentsOf: old))?.name == p.name)
        try? FileManager.default.removeItem(at: dir)
    }
}
