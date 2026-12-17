import AppKit
import PetCore
import PetStudio
import PetStage
import PetSensors
import PetUI
import PetRender
import PetVoice

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    var statusItem: NSStatusItem?
    // 隔离自测用普通按钮，避免更改 macOS 按应用记住的菜单栏可见性。
    private lazy var testButton = NSButton()
    var statusButton: NSButton? { PetStore.offscreenTest ? testButton : statusItem?.button }
    private var backgroundLaunch = false

    static func isBackgroundLaunch(_ event: NSAppleEventDescriptor?) -> Bool {
        guard let event else { return false }
        let source = event.paramDescriptor(forKeyword: AEKeyword(keyAEPropData))?.enumCodeValue
        return [AEKeyword(keyAELaunchedAsLogInItem), AEKeyword(keyAELaunchedAsServiceItem)].contains {
            source == $0 || event.paramDescriptor(forKeyword: $0) != nil
        }
    }

    static func restoresHiddenPets(event: NSAppleEventDescriptor?, background: Bool) -> Bool {
        !background && !isBackgroundLaunch(event)
            && (event == nil || event?.eventID == AEEventID(kAEOpenApplication))
    }

    func applicationWillFinishLaunching(_ notification: Notification) {
        backgroundLaunch = Self.isBackgroundLaunch(NSAppleEventManager.shared().currentAppleEvent)
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        let event = NSAppleEventManager.shared().currentAppleEvent
        guard launched, !Self.isBackgroundLaunch(event) else { return false }
        restoreFromAppIcon()
        return false
    }

    func restoreFromAppIcon() {
        if let item = statusItem, !item.isVisible { item.isVisible = true }
        if stage.isConcealed { setPetsHidden(false) }
        if stage.allHidden { stage.setAllDocked(false) }
        let screens = NSScreen.screens.map(\.visibleFrame)
        if stage.deskActors.contains(where: { !Stage.isVisible($0.windowFrame, on: screens) }) {
            stage.screensDidChange()
        }
        updateStatusIcon()
        showPanel()
    }

    /// 番茄钟每秒走一下（没在走时是 nil）
    var pomodoroTimer: Timer?
    /// 右键菜单栏图标弹出的完整菜单（老样子，什么都能找到）
    /// 右键菜单栏 🐾 弹出来的菜单（自测直接读里面的项）
    let classicMenu = NSMenu()
    /// 左键弹出的玻璃面板
    var panelModel: DPMenuModel!
    var panelWindow: DPMenuPanelWindow!
    private var panelRefresh: Timer?
    /// 「我的桌宠」窗口
    var petsModel: DPPetsModel!
    var petsWindow: DPPetsWindow!
    var petsRefresh: Timer?
    /// 新手介绍（首次启动时打开；看完、跳过就关掉）
    var onboardingWindow: DPOnboardingWindow?
    /// 新建向导 / 修图窗口（同时只开一个）
    var createWindow: DPCreateWindow?
    /// 收起来的桌宠的头像（面板开着时每半秒要一次，不能每次都从硬盘读 PNG）。换了素材、删除时清掉
    private var headCache: [UUID: CGImage] = [:]
    /// 详情页的全身照，按「id + 造型」缓存
    private var portraitCache: [String: CGImage] = [:]
    /// 导入确认卡片对应的桌宠包（第 5 阶段）
    var pendingPacks: [UUID: PetPack] = [:]
    /// 启动完了（之前双击打开的桌宠包先记在 pendingOpen）
    var launched = false
    var pendingOpen: URL?
    var pendingPackWarning = false
    /// 收起来的桌宠现算的表情图（全身照戴眼镜要用眼睛位置）
    private var faceCache: [UUID: (FaceFrames?, FaceFrames?)] = [:]
    let store = PetStore(root: PetStore.defaultRoot())
    var settings = AppSettings()
    let bus = EventBus()
    var sensors: SensorHub!
    /// 电脑联动的感官（电脑热、电量、开会、复制、截图……）
    var linkHub: LinkHub!
    /// 正在等系统权限弹框的联动
    var askingLinks: Set<PetLink> = []
    var stage: Stage!
    private var autosave: Timer?
    /// 隐藏 / 显示全部桌宠的全局快捷键（没开、注册失败、测试副本时是 nil）
    var hideKey: GlobalHotKey?
    /// 设置页
    var settingsModel: DPSettingsModel!
    var settingsWindow: DPSettingsWindow!
    /// 快捷键想开但注册不上（被别的 App 占用了）
    var hotKeyTaken = false
    /// 正在设置页里录新快捷键：旧的先放开
    var hotKeyPaused = false
    /// 刚才换快捷键的结果（设置页里显示）
    var hotKeyNote: String?
    /// 用数据副本跑（DESKPET_DATA_DIR 或 DESKPET_SUPPORT_DIR）：开窗口不抢焦点、不注册全局快捷键，删除不进废纸篓
    let isTestCopy = PetStore.isTestCopy
    /// 会说话：Claude 的 Key 存在哪（测试副本放内存里，不碰你的钥匙串）
    lazy var voiceKeys: KeyStore = isTestCopy ? MemoryKeyStore() : KeychainKeyStore()
    /// 「试一试」正在等回答 / 结果 / 「看看会发什么」开着 / 刚才存 Key 的结果
    var voiceTrying = false
    var voiceTry: DPVoiceTry?
    var voicePreviewShown = false
    var voiceKeyNote: String?
    var voiceTask: Task<Void, Never>?
    /// 测试副本里本来要打开的网页、系统设置（不真的打开，自测拿来对）
    var lastOpenedURL: URL?
    /// 聊天：输入框、在跟哪只聊、跟着它动的定时器、正在等的回答
    var chatWindow: DPChatWindow?
    weak var chatPet: PetController?
    var chatFollow: Timer?
    var chatTasks: [UUID: Task<Void, Never>] = [:]
    var voiceReservations: [UUID: Double] = [:]
    var rematchTokens: [UUID: UUID] = [:]
    /// 今天的小事有新的次数还没存
    var tallyDirty = false
    /// 自测用：假模型报这个错（nil = 正常回答）；上一次聊天发给模型的聊天记录
    var voiceFakeFailure: VoiceError?
    /// 自测用：假装你多久没碰电脑了（nil = 用真的）
    var chatIdleOverride: Double?
    var lastChatTurns: [VoiceTurn] = []
    /// 台词本：读进来的（按桌宠）、正在给谁写、没写成的原因、要马上重写的、定时检查
    var books: [String: LineBook] = [:]
    var bookWriting: String?
    var bookFailed: [String: (at: Date, why: String)] = [:]
    var bookForce: Set<String> = []
    var bookTask: Task<Void, Never>?
    var bookTimer: Timer?
    var bookPending = false
    /// 自己去写台词本（自测关掉，免得后台记账打乱别的检查）
    var booksAuto = true
    /// 7.5：运行记录（数据文件夹里的 logs/tufty.log）、这次打开时发现的上次崩溃、刚才导出的诊断报告（自测用）
    lazy var diagLog = DiagLog(dir: store.root.appendingPathComponent("logs", isDirectory: true))
    var lastCrashNotice: CrashReport?
    var lastDiagnosticsExport: URL?

    func applicationDidFinishLaunching(_ notification: Notification) {
        do { try store.migrateLegacyIfNeeded() } catch { logDiag("迁移旧数据失败：\(error)") }
        settings = store.loadSettings()
        DPThemeStore.shared.load(settings.themeID)
        Bubble.style = ThemeBubble.style(DP.theme)
        DPThemeStore.shared.onChange = { [weak self] t in self?.themeChanged(t) }

        stage = Stage(bus: bus)
        stage.autoHide = settings.autoHide
        stage.windowPlay = settings.windowPlay
        stage.petScale = settings.petScale
        stage.tagalongSize = settings.tagalongSize
        stage.reminders = settings.reminders
        stage.menuProvider = { [weak self] a in self?.petMenu(for: a) ?? NSMenu() }
        stage.chatOpener = { [weak self] a in self?.openChat(a) }
        stage.onTally = { [weak self] k, n in
            self?.settings.today.bump(k, by: n, now: Date())
            self?.tallyDirty = true
        }
        stage.faceMaker = { FaceRig.frames(for: $0) }
        // 开机、文件导入和隔离测试沿用上次的状态。主动打开隐藏中的应用时，在初始化完成后恢复。
        let event = NSAppleEventManager.shared().currentAppleEvent
        let restoreHidden = settings.petsHidden && !isTestCopy
            && Self.restoresHiddenPets(event: event, background: backgroundLaunch)
        if settings.petsHidden { stage.setConcealed(true) }

        // 上次在桌面上的那几只；一只都没有就放第一只；还没上传过照片就放默认团子
        let pets = store.listPets()
        var onDesk = settings.activePetIDs.compactMap { id in pets.first { $0.id == id } }
        if onDesk.isEmpty, let first = pets.first { onDesk = [first] }
        for p in onDesk { put(p) }
        if stage.actors.isEmpty { putDefault() }
        // 自测：跟班用编好的指针路线（从一开始就换，重启后恢复的那只也不会跟着你的真鼠标跑）
        if CommandLine.arguments.contains("--self-test-follow") {
            let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            let p = ScriptedPointer(at: CGPoint(x: vf.midX, y: vf.midY + 100))
            stage.tagalongPointer = { p }
        }
        // 上次的鼠标跟班：还是它（它不在桌面上了就算了）
        if settings.tagalongOn, let a = stage.actor(id: settings.tagalongID) { stage.setFollower(a) }
        saveDesk()

        if !PetStore.offscreenTest {
            let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
            statusItem = item
            if !isTestCopy && !item.isVisible { item.isVisible = true }
        }
        updateStatusIcon()
        classicMenu.delegate = self
        classicMenu.autoenablesItems = false     // 做不了的项自己灰掉（不让它消失），见 menuNeedsUpdate
        statusItem?.button?.target = self
        statusItem?.button?.action = #selector(statusClicked)
        statusItem?.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
        panelModel = DPMenuModel(hideKeys: nil) { [weak self] in self?.perform($0) }
        panelWindow = DPMenuPanelWindow(model: panelModel)
        panelWindow.onClose = { [weak self] in
            self?.panelRefresh?.invalidate()
            self?.panelRefresh = nil
            self?.panelModel.draft = nil
        }
        petsModel = DPPetsModel(hideKeys: panelModel.hideKeys, perform: { [weak self] in self?.perform($0) },
                                portrait: { [weak self] id, style in self?.portrait(id, style: style) })
        petsModel.packFile = { [weak self] id, note, persona in self?.packFile(id, note: note, persona: persona) }
        petsWindow = DPPetsWindow(model: petsModel)
        petsWindow.onClose = { [weak self] in self?.petsRefresh?.invalidate(); self?.petsRefresh = nil }
        settingsModel = DPSettingsModel { [weak self] in self?.performSetting($0) }
        settingsWindow = DPSettingsWindow(model: settingsModel)
        // 用数据副本调试时（DESKPET_DATA_DIR / DESKPET_SUPPORT_DIR）不注册全局快捷键，免得抢走正在用的那个 Tufty 的快捷键
        applyHotKey()
        NSApp.mainMenu = MainMenu.make()

        stage.start()
        // Mac 要睡了：先存一次属性（睡着时可能没电关机）
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.willSleepNotification, object: nil,
                                                          queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.saveAllStats() }
        }
        // 属性每 30 秒存一次（退出、收起时也会存）
        let t = Timer(timeInterval: 30, repeats: true) { _ in MainActor.assumeIsolated { self.saveAllStats() } }
        RunLoop.main.add(t, forMode: .common)
        autosave = t
        startBooks()
        sensors = SensorHub.standard(bus: bus)
        sensors.setReminders(settings.reminders)
        sensors.start(disabled: settings.disabledSensors)
        setUpLinks()
        setUpPomodoro()

        // 第一次用：打开新手介绍。老用户升级上来（已经有桌宠）就直接记成看过了
        let firstRun = AppSettings.needsOnboarding(settings, petCount: store.listPets().count)
        if !firstRun && !settings.onboarded {
            settings.onboarded = true
            saveSettings()
        }
        // 刚从 DeskPet 改名搬家过来：第一只说一句（只说这一次：下次打开新文件夹已经在了）
        var moveNews = PetStore.movedFromOldName
        for a in stage.actors {
            if let id = a.petID, let p = store.profile(id) {
                if !rematchIfOutdated(p) && !stage.isConcealed {
                    if moveNews { a.sayImportant(Tr.s("app.say.launch.moved"), duration: 6) } else { a.say(Tr.s("app.say.launch.back")) }
                    moveNews = false
                }
            } else if firstRun {
                a.say(Tr.s("app.say.launch.first_run"), duration: 4)
            } else {
                a.say(Tr.s("app.say.launch.no_pets"), duration: 7)
            }
        }
        if firstRun { showOnboarding() }
        checkDiagnosticsAtLaunch()
        // 自测用：Tufty --crash-for-test（只在测试副本里）：1 秒后故意崩一次，看下次打开能不能发现、导出
        if CommandLine.arguments.contains("--crash-for-test") { crashForTest() }
        // 开发用：启动时直接打开界面样板（Tufty --open-ui-sample [light|dark] [frosted]）
        let args = CommandLine.arguments
        // 开发用：Tufty --style-preview <主题> [light|dark]：只开一张风格卡片
        if let i = args.firstIndex(of: "--style-preview"), i + 1 < args.count {
            DPThemeStore.shared.load(args[i + 1])   // 只是预览，不保存
            DesignSampleWindow.showStylePreview(pets: petInfos(),
                                                appearance: args.contains("dark") ? .dark : args.contains("light") ? .light : .system)
        }
        // 开发用：Tufty --switch-theme <主题>：3 秒后换风格（和在菜单里选一样，会保存）
        if let i = args.firstIndex(of: "--switch-theme"), i + 1 < args.count {
            let id = args[i + 1]
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { DPThemeStore.shared.select(id) }
        }
        // 开发用：Tufty --open-menu-panel [light|dark] [主题]：1 秒后弹出菜单栏面板（截图检查用，不保存）
        if let i = args.firstIndex(of: "--open-menu-panel") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args[(i + 1)...].first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { self.showPanel() }
        }
        // 开发用：Tufty --open-pets [light|dark] [主题] [detail|stored]：1 秒后打开「我的桌宠」（detail = 第一只的详情，stored = 第一只收起来的），
        // 准备好后打印 READY <窗口号>
        if let i = args.firstIndex(of: "--open-pets") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args[(i + 1)...].first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                let pets = self.petInfos()
                self.showPets(open: args.contains("stored") ? pets.first { $0.status == .stored }?.id
                                  : args.contains("detail") ? pets.first?.id : nil)
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) {
                    print("READY \(self.petsWindow.nsWindow.windowNumber)")
                    fflush(stdout)
                }
            }
        }
        // 开发用：Tufty --self-test-pets：在数据副本上自动走一遍「我的桌宠」的各种操作，打印结果后退出
        if args.contains("--self-test-pets") {
            PetsSelfTest(app: self, shotsDir: args.firstIndex(of: "--shots").flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil }).start()
        }
        // 开发用：Tufty --self-test-create --photo <照片> [--shots <目录>]：在数据副本上走一遍新建向导、修图、取消、换性格
        func value(_ flag: String) -> String? { args.firstIndex(of: flag).flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil } }
        if args.contains("--self-test-create") {
            guard let photo = value("--photo") else {
                print("--self-test-create 要带 --photo <照片>（参数要分开传）"); exit(2)
            }
            CreateSelfTest(app: self, photo: URL(fileURLWithPath: photo), shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --open-create <照片> [light|dark] [主题] [photo|touchUp|head|outfit|identity] [min]：打开向导走到某一步（截图检查用）。
        // min = 窗口缩到最小尺寸（不记住）
        if let photo = value("--open-create") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args.first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            let target = DPCreateStep.allCases.first { s in args.contains("\(s)") } ?? .touchUp
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                self.showCreate(photo: target == .photo ? nil : URL(fileURLWithPath: photo))
                guard target != .photo, let m = self.createWindow?.model else { return }
                Task { @MainActor in
                    while m.editor == nil { try? await Task.sleep(for: .milliseconds(100)) }
                    while m.step != target && m.canAdvance { m.next(); try? await Task.sleep(for: .milliseconds(100)) }
                    if target == .identity { m.personality = .lively }
                    if args.contains("min"), let w = self.createWindow?.nsWindow { w.setFrame(NSRect(origin: w.frame.origin, size: NSSize(width: 800, height: 600)), display: true) }
                    try? await Task.sleep(for: .milliseconds(1500))
                    print("READY \(self.createWindow?.nsWindow.windowNumber ?? 0)")
                    fflush(stdout)
                }
            }
        }
        // 开发用：Tufty --open-settings [light|dark] [主题] [appearance|behavior|links|hotKey|general] [record] [scale=1.3]：
        // 打开设置页滚到某一块（截图检查用，不保存）。record = 停在「录新快捷键」的状态
        if args.contains("--open-settings") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args.first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            let section = DPSettingsSection.allCases.first { args.contains($0.rawValue) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                self.showSettings(section)
                if let sc = args.first(where: { $0.hasPrefix("scale=") }).flatMap({ Double($0.dropFirst(6)) }) {
                    self.settingsModel.state.petScale = PetSize.clamp(sc)
                }
                if args.contains("record") { self.settingsModel.startRecording() }
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) {
                    print("READY \(self.settingsWindow.nsWindow.windowNumber)")
                    fflush(stdout)
                }
            }
        }
        // 开发用：Tufty --open-onboarding [light|dark] [主题] [page=1|2|3]：打开新手介绍翻到某一页（截图检查用，不保存）
        if args.contains("--open-onboarding") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args.first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            let page = args.first { $0.hasPrefix("page=") }.flatMap { Int($0.dropFirst(5)) } ?? 1
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                self.showOnboarding()
                self.onboardingWindow?.model.go(page - 1)
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.4) {
                    print("READY \(self.onboardingWindow?.nsWindow.windowNumber ?? 0)")
                    fflush(stdout)
                }
            }
        }
        // 开发用：Tufty --self-test-onboarding [--shots <目录>]：在空的数据副本上走一遍新手介绍
        if args.contains("--self-test-onboarding") {
            OnboardingSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-settings [--shots <目录>]：在数据副本上把设置页的每一项都改一遍，逐项检查
        if args.contains("--self-test-settings") {
            SettingsSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-actions [--shots <目录>]：开一个假窗口，检查站上去、跟着走、走下去、跳上去、窗口关掉
        if args.contains("--self-test-actions") {
            ActionsSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-lines [--shots <目录>]：用假模型写台词本、事件时用上（不联网、不花钱）
        if args.contains("--self-test-lines") {
            LinesSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-chat [--shots <目录>]：用假模型跟桌宠聊一遍（不联网、不花钱）
        if args.contains("--self-test-chat") {
            ChatSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        if args.contains("--open-ui-sample") {
            DesignSampleWindow.show(pets: petInfos(),
                                    appearance: args.contains("light") ? .light : args.contains("dark") ? .dark : .system,
                                    frosted: args.contains("frosted"))
        }
        // 开发用：Tufty --self-test-share [--shots <目录>]：导出、导入桌宠包（坏文件、查重、要同意）
        if args.contains("--self-test-share") {
            ShareSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-follow [--phase 2] [--shots <目录>]：鼠标跟班的开关和入口（第 2 步是重启以后）
        if args.contains("--self-test-follow") {
            FollowSelfTest(app: self, phase: value("--phase") == "2" ? 2 : 1, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-tagalong [--shots <目录>]：鼠标跟班（假指针路线，不动真鼠标）
        if args.contains("--self-test-tagalong") {
            TagalongSelfTest(app: self, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-release [--phase 2] [--shots <目录>]：发布前整理（App 包、加固运行时、改名搬家、关于、桌宠包）
        if args.contains("--self-test-release") {
            ReleaseSelfTest(app: self, phase: value("--phase") == "2" ? 2 : 1, shotsDir: value("--shots")).start()
        }
        // 开发用：Tufty --self-test-diagnostics --phase 1|2|3：出问题时（7.5），中间由脚本跑一次 --crash-for-test
        if args.contains("--self-test-diagnostics") {
            DiagnosticsSelfTest(app: self, phase: Int(value("--phase") ?? "1") ?? 1, shotsDir: value("--shots")).start()
        }
        // 双击桌宠包启动的：现在打开
        launched = true
        if pendingPackWarning {
            pendingPackWarning = false
            showPackWarning()
        } else if let u = pendingOpen {
            pendingOpen = nil
            NSApp.activate()
            openPack(u)
        } else if restoreHidden && !firstRun {
            restoreFromAppIcon()
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        saveAllStats()
        logDiag("退出")
    }

    // MARK: 桌面上有哪几只

    @discardableResult
    private func put(_ p: PetProfile, dropIn: Bool = false) -> PetController {
        let assets = store.loadAssets(p) ?? DefaultPet.make()
        let a = stage.add(id: p.id, name: p.name, assets: assets, style: p.style, dropIn: dropIn)
        a.personality = p.temper
        a.persona = p.voice
        a.setOutfit(p.wearing)
        // 读回属性，补算不在桌面上的这段时间
        a.stats = (store.loadStats(p.id) ?? PetStats()).caughtUp(to: Date())
        scheduleBooks()
        return a
    }

    /// 从桌面拿走（先存属性）
    private func takeOff(_ a: PetController) {
        saveStats(a)
        stage.remove(a)
    }

    private func saveStats(_ a: PetController) {
        guard let id = a.petID else { return }
        var s = a.stats
        // 隐藏着的时候属性是冻住的：按离线补算到现在再存，下次启动接着算
        if a.isConcealed { s = s.caughtUp(to: Date()) } else { s.updatedAt = Date() }
        do { try store.saveStats(id, s) } catch { logDiag("保存属性失败：\(error)") }
    }

    private func saveAllStats() {
        for a in stage.actors { saveStats(a) }
        if tallyDirty { tallyDirty = false; saveSettings() }
    }

    private func putDefault() {
        stage.add(id: nil, name: Tr.s("app.default_pet.name"), assets: DefaultPet.make(), style: settings.defaultPetStyle.template.id)
    }

    private struct DeskState: Equatable {
        let members: Set<UUID>
        let follower: UUID?
        let hidden: Bool
    }

    private var currentDesk: DeskState {
        DeskState(members: Set(stage.actors.map { $0.petID ?? Self.defaultPetID }),
                  follower: stage.follower.map { $0.petID ?? Self.defaultPetID }, hidden: stage.isConcealed)
    }
    private var previousDesk: DeskState?
    private var undoDeadline = ContinuousClock.now
    private var expiry: Task<Void, Never>?

    private func clearDeskUndo() {
        expiry?.cancel()
        expiry = nil
        previousDesk = nil
        if panelModel?.canUndoDesk == true { panelModel.canUndoDesk = false }
        if petsModel?.canUndoDesk == true { petsModel.canUndoDesk = false }
    }

    private func changeDesk(_ edit: () -> Void) {
        let before = currentDesk
        edit()
        guard currentDesk != before else { return }
        clearDeskUndo()
        previousDesk = before
        undoDeadline = .now + .seconds(5)
        panelModel.canUndoDesk = true
        petsModel.canUndoDesk = true
        expiry = Task { [weak self] in
            do { try await Task.sleep(for: .seconds(5)) } catch { return }
            self?.clearDeskUndo()
        }
    }

    /// 先核对所有档案。相同成员保留原窗口和动作，隐藏组合恢复时不闪出其他宠物。
    private func applyDesk(_ state: DeskState) {
        let old = currentDesk
        guard !state.members.isEmpty, old != state else { return }
        let missing = state.members.subtracting(old.members)
        let profiles = store.listPets().filter { missing.contains($0.id) }
        guard profiles.count == missing.count else { return }
        if state.hidden { setPetsHidden(true) }
        for profile in profiles {
            put(profile, dropIn: true)
            _ = rematchIfOutdated(profile)
        }
        for a in stage.actors where !state.members.contains(a.petID ?? Self.defaultPetID) {
            takeOff(a)
        }
        stage.setFollower(state.follower.flatMap { actor(for: $0) })
        saveDesk()
        setPetsHidden(state.hidden)
    }

    private func saveDesk() {
        clearDeskUndo()
        settings.activePetIDs = stage.actors.compactMap(\.petID)
        // 跟班的那只被收起、删掉、团子让位了：跟班也就没了
        settings.tagalongOn = stage.follower != nil
        settings.tagalongID = stage.follower?.petID
        saveSettings()
    }

    /// 让某只当鼠标跟班（nil = 不要跟班，原来那只掉回桌面）。全部隐藏着的时候先显示出来，不然看不见跟班
    func setFollower(_ a: PetController?) {
        guard a !== stage.follower else { return }
        if let a, !stage.actors.contains(where: { $0 === a }) { return }
        if stage.isConcealed, let a {
            let id = a.petID ?? Self.defaultPetID
            changeDesk { applyDesk(DeskState(members: [id], follower: id, hidden: false)) }
        } else {
            stage.setFollower(a)
            saveDesk()
        }
        a?.sayImportant(Tr.list("app.say.follow.start").randomElement()!, duration: 3.5, flavored: true)
        refreshUI()
    }

    @objc private func pickFollower(_ sender: NSMenuItem) { setFollower(sender.representedObject as? PetController) }
    @objc private func stopFollowing() { setFollower(nil) }

    @objc private func pickTagalongSize(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let s = TagalongSize(rawValue: raw), s != settings.tagalongSize else { return }
        settings.tagalongSize = s
        stage.tagalongSize = s
        saveSettings()
        refreshUI()
    }

    /// 菜单栏的「鼠标跟班」子菜单：不要跟班 / 桌面上的每一只（现在是谁就打勾），再加大小三档
    private func followerItem() -> NSMenuItem {
        let sub = NSMenu()
        sub.autoenablesItems = false
        sub.addItem(item(Tr.s("menu.status.follower.none"), #selector(pickFollower(_:)), on: stage.follower == nil))
        sub.addItem(.separator())
        for a in stage.actors {
            let i = item(a.name, #selector(pickFollower(_:)), on: a === stage.follower)
            i.representedObject = a
            sub.addItem(i)
        }
        sub.addItem(.separator())
        let head = NSMenuItem(title: Tr.s("menu.status.follower.size"), action: nil, keyEquivalent: "")
        head.isEnabled = false
        sub.addItem(head)
        for s in TagalongSize.allCases {
            let i = item(s == .medium ? Tr.s("menu.status.follower.size.medium", ["大小": s.title]) : s.title,
                         #selector(pickTagalongSize(_:)), on: settings.tagalongSize == s)
            i.representedObject = s.rawValue
            sub.addItem(i)
        }
        let top = NSMenuItem(title: Tr.s("menu.status.follower.title", ["名字": stage.follower?.name ?? Tr.s("menu.status.follower.title.none")]),
                             action: nil, keyEquivalent: "")
        top.submenu = sub
        top.toolTip = Tr.s("menu.status.follower.tip")
        return top
    }

    /// 桌面空了：放剩下的第一只，或者默认团子
    private func refillIfEmpty() {
        guard stage.actors.isEmpty else { return }
        if let p = store.listPets().first { put(p, dropIn: true).say(Tr.s("app.say.refill", ["名字": p.name])) } else { putDefault() }
    }

    // MARK: 菜单栏 🐾（管全部）

    //
    // 成对的状态（显示 / 隐藏、出来玩 / 躲到边上）两项都摆出来，现在是哪个就打勾——不靠换字表示状态；
    // 隐藏着的时候做不了的项灰掉，不消失（菜单不会一会儿长一会儿短）

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        for a in stage.actors { menu.addItem(infoItem(a)) }
        menu.addItem(.separator())
        for i in hideItems() { menu.addItem(i) }
        menu.addItem(.separator())

        menu.addItem(item(Tr.s("menu.status.my_pets"), #selector(showPetsItem)))
        menu.addItem(item(Tr.s("menu.common.new_pet"), #selector(uploadPhoto)))
        let pets = store.listPets()
        if !pets.isEmpty {
            let sub = NSMenu()
            sub.autoenablesItems = false
            for p in pets {
                let onDesk = stage.actor(id: p.id) != nil
                let i = item(p.name, #selector(toggleOnDesk(_:)), on: onDesk)
                i.representedObject = p.id
                if onDesk && stage.actors.count == 1 {      // 至少留一只在桌面上
                    i.isEnabled = false
                    i.toolTip = Tr.s("menu.common.keep_one")
                }
                sub.addItem(i)
            }
            let desk = NSMenuItem(title: Tr.s("menu.status.on_desk"), action: nil, keyEquivalent: "")
            desk.submenu = sub
            menu.addItem(desk)
        }
        menu.addItem(followerItem())
        menu.addItem(.separator())

        let many = stage.actors.count > 1
        let shown = !stage.isConcealed
        let feed = item(Tr.s("menu.common.feed"), #selector(feedAny))
        feed.isEnabled = shown
        menu.addItem(feed)
        // 出来玩 / 躲到边上：两项都在，全部一样时打勾（有的躲着有的没躲：都不打勾，两项都能点）
        let docked = stage.actors.filter(\.isHidden).count
        let out = item(many ? Tr.s("menu.status.undock_all") : Tr.s("menu.common.undock"), #selector(undockAll), on: docked == 0)
        let side = item(many ? Tr.s("menu.status.dock_all") : Tr.s("menu.common.dock"), #selector(dockAll), on: docked == stage.actors.count && docked > 0)
        out.isEnabled = shown
        side.isEnabled = shown
        menu.addItem(out)
        menu.addItem(side)
        let recall = item(many ? Tr.s("menu.status.recall_all") : Tr.s("menu.common.recall"), #selector(recallAll))
        recall.isEnabled = shown
        menu.addItem(recall)
        if !shown {
            let why = NSMenuItem(title: Tr.s("menu.status.hidden_note"), action: nil, keyEquivalent: "")
            why.isEnabled = false
            menu.addItem(why)
        }
        menu.addItem(.separator())
        menu.addItem(item(Tr.s("menu.status.auto_hide"), #selector(toggleAutoHide), on: stage.autoHide))
        menu.addItem(item(Tr.s("menu.status.window_play"), #selector(toggleWindowPlay), on: stage.windowPlay))
        let login = item(LoginItem.needsApproval ? Tr.s("menu.status.login_item.needs_approval") : Tr.s("menu.status.login_item"),
                         #selector(toggleLoginItem), on: LoginItem.isOn)
        menu.addItem(login)
        menu.addItem(.separator())

        if let p = pomodoroMenuItem() { menu.addItem(p) }
        menu.addItem(linksItem())
        menu.addItem(DPThemeStore.shared.menuItem(target: self, action: #selector(pickTheme(_:))))
        menu.addItem(item(Tr.s("menu.status.onboarding"), #selector(showOnboardingItem)))
        menu.addItem(item(Tr.s("menu.status.about"), #selector(showAboutItem)))
        menu.addItem(item(Tr.s("menu.status.export_diagnostics"), #selector(exportDiagnosticsItem)))
        menu.addItem(.separator())
        let prefs = item(Tr.s("menu.common.settings"), #selector(showSettingsItem))
        prefs.keyEquivalent = ","
        menu.addItem(prefs)
        menu.addItem(item(Tr.s("menu.status.quit"), #selector(quit)))
    }

    // MARK: 右键某一只（管它自己）

    func petMenu(for a: PetController) -> NSMenu {
        let m = NSMenu()
        m.autoenablesItems = false
        @discardableResult
        func mine(_ title: String, _ sel: Selector, on: Bool = false) -> NSMenuItem {
            let i = item(title, sel, on: on)
            i.representedObject = a
            m.addItem(i)
            return i
        }
        m.addItem(infoItem(a))
        mine(Tr.s("menu.pet.chat"), #selector(chatItem(_:)))
        mine(Tr.s("menu.pet.detail"), #selector(showPetDetail(_:)))
        m.addItem(.separator())
        let styles = NSMenu()
        for t in BodyCatalog.all {
            let i = item(t.name, #selector(pickStyle(_:)), on: a.style == t.id)
            i.representedObject = (a, t.id)
            styles.addItem(i)
        }
        let si = NSMenuItem(title: Tr.s("menu.pet.style", ["造型": a.style.template.name]), action: nil, keyEquivalent: "")
        si.submenu = styles
        m.addItem(si)
        if let id = a.petID {
            let sub = NSMenu()
            for t in PetPersonality.allCases {
                let i = item(t.title, #selector(pickPersonality(_:)), on: a.personality == t)
                i.representedObject = (id, t)
                sub.addItem(i)
            }
            let ti = NSMenuItem(title: Tr.s("menu.pet.personality", ["性格": a.personality.title]), action: nil, keyEquivalent: "")
            ti.submenu = sub
            m.addItem(ti)
            m.addItem(outfitMenu(id, a.outfit, glasses: canWearGlasses(id)))
            if store.sourcePhotoURL(id) != nil { mine(Tr.s("menu.pet.edit_cutout"), #selector(editCutoutItem(_:))) }
        }
        m.addItem(.separator())
        if let p = pomodoroMenuItem() { m.addItem(p) }
        mine(Tr.s("menu.common.feed"), #selector(feedOne(_:)))
        // 醒着 / 睡觉、出来玩 / 躲到边上：两项都在，现在是哪个就打勾（点打勾的那项什么都不做）
        let sleeping = a.mode == .sleeping
        mine(Tr.s("menu.pet.awake"), sleeping ? #selector(toggleSleep(_:)) : #selector(noop), on: !sleeping)
        mine(Tr.s("menu.pet.sleep"), sleeping ? #selector(noop) : #selector(toggleSleep(_:)), on: sleeping)
        mine(Tr.s("menu.common.undock"), a.isHidden ? #selector(toggleHide(_:)) : #selector(noop), on: !a.isHidden)
        mine(Tr.s("menu.common.dock"), a.isHidden ? #selector(noop) : #selector(toggleHide(_:)), on: a.isHidden)
        mine(Tr.s("menu.common.recall"), #selector(recallOne(_:)))
        m.addItem(.separator())
        // 跟班自己点不到（右键菜单只会出现在桌面上的这些身上），所以这里顺便能让现在的跟班回来
        let follow = mine(Tr.s("menu.pet.follow"), #selector(followItem(_:)))
        follow.toolTip = Tr.s("menu.pet.follow.tip")
        if let f = stage.follower {
            let back = item(Tr.s("menu.pet.follow.back", ["名字": f.name]), #selector(stopFollowing))
            back.toolTip = Tr.s("menu.pet.follow.back.tip", ["名字": f.name])
            m.addItem(back)
        }
        m.addItem(.separator())
        for i in hideItems() { m.addItem(i) }
        if a.petID != nil {
            m.addItem(.separator())
            mine(Tr.s("menu.pet.share"), #selector(shareItem(_:)))
            if stage.actors.count > 1 {
                mine(Tr.s("panel.visibility.only"), #selector(keepOnly(_:)))
            }
            let away = mine(Tr.s("menu.pet.put_away"), #selector(putAway(_:)))
            away.isEnabled = stage.actors.count > 1
            if !away.isEnabled { away.toolTip = Tr.s("menu.common.keep_one") }
            mine(Tr.s("menu.pet.delete", ["名字": a.name]), #selector(deletePetItem(_:)))
        }
        m.addItem(.separator())
        m.addItem(item(Tr.s("menu.common.new_pet"), #selector(uploadPhoto)))
        return m
    }

    /// 「装扮」子菜单：帽子 / 眼镜 / 脖子上的各一层，第一项是「不戴」
    private func outfitMenu(_ id: UUID, _ o: Outfit, glasses: Bool) -> NSMenuItem {
        let menu = NSMenu()
        menu.autoenablesItems = false
        func slot<T: Equatable>(_ title: String, _ all: [T], _ cur: T?, _ name: (T) -> String,
                                enabled: Bool = true, _ set: (inout Outfit, T?) -> Void) {
            let sub = NSMenu()
            for k in [nil] + all.map(Optional.some) {
                let i = item(k.map(name) ?? Tr.s("menu.outfit.none"), #selector(pickOutfit(_:)), on: k == cur)
                var n = o
                set(&n, k)
                i.representedObject = (id, n)
                sub.addItem(i)
            }
            let si = NSMenuItem(title: Tr.s("menu.outfit.slot", ["部位": title, "装扮": cur.map(name) ?? Tr.s("menu.outfit.none")]),
                                action: nil, keyEquivalent: "")
            si.submenu = sub
            si.isEnabled = enabled
            if !enabled { si.toolTip = Tr.s("menu.outfit.glasses.no_eyes") }
            menu.addItem(si)
        }
        slot(Tr.s("menu.outfit.hat"), HatKind.allCases, o.hat, \.name) { $0.hat = $1 }
        slot(Tr.s("menu.outfit.glasses"), GlassesKind.allCases, o.glasses, \.name, enabled: glasses) { $0.glasses = $1 }
        slot(Tr.s("menu.outfit.neck"), NeckKind.allCases, o.neck, \.name) { $0.neck = $1 }
        if !o.isEmpty {
            menu.addItem(.separator())
            let i = item(Tr.s("menu.outfit.take_off_all"), #selector(pickOutfit(_:)))
            i.representedObject = (id, Outfit())
            menu.addItem(i)
        }
        let top = NSMenuItem(title: Tr.s("menu.outfit.title", ["装扮": o.summary]), action: nil, keyEquivalent: "")
        top.submenu = menu
        return top
    }

    private func item(_ title: String, _ sel: Selector, on: Bool = false) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: sel, keyEquivalent: "")
        i.target = self
        i.state = on ? .on : .off
        return i
    }

    private func infoItem(_ a: PetController) -> NSMenuItem {
        let mood = a.isConcealed ? Tr.s("menu.info.mood.hidden") : a.isFollowing ? Tr.s("menu.info.mood.following")
            : a.isHidden ? Tr.s("menu.info.mood.docked")
            : (a.mode == .sleeping ? Tr.s("menu.info.mood.sleeping") : (a.hunger < 25 ? Tr.s("menu.info.mood.hungry") : Tr.s("menu.info.mood.happy")))
        let love = a.petID == nil ? "" : Tr.s("menu.info.affection", ["亲密度": "\(Int(a.stats.affection))"])
        let i = NSMenuItem(title: Tr.s("menu.info.line", ["名字": a.name, "饱食度": "\(Int(a.hunger))", "亲密度": love, "心情": mood]),
                           action: nil, keyEquivalent: "")
        i.isEnabled = false
        return i
    }

    // MARK: 上传 / 重新抠图

    @objc private func uploadPhoto() { showCreate() }

    /// 打开新建向导（已经开着就拿到前面）
    func showCreate(photo: URL? = nil) {
        if let w = createWindow, w.isShown {
            w.show(focus: !isTestCopy)
            if let photo, !w.model.isEditing, w.model.editor == nil { w.model.load(photo) }
            return
        }
        let m = DPCreateModel(mode: .create, defaultName: PetStore.nextDefaultName(taken: store.listPets().map(\.name)),
                              analyze: { url in try await Self.analyze(url, edits: CutoutEdits()) },
                              portrait: { a, s in await Portrait.preview(a, style: s) })
        m.onCreate = { [weak self] new in self?.createPet(new) }
        openCreateWindow(m)
        if let photo { m.load(photo) }
    }

    /// 重新修图（本机要留着原图）
    func showEditCutout(_ id: UUID) {
        guard let p = store.profile(id), let src = store.sourcePhotoURL(id) else { return }
        if let w = createWindow, w.isShown {
            // 已经开着一个：是同一只就拿到前面，不是就先不开（免得丢掉那边的修改）
            w.show(focus: !isTestCopy)
            return
        }
        let edits = store.loadEdits(id)
        let m = DPCreateModel(mode: .edit(id: id, name: p.name),
                              analyze: { url in try await Self.analyze(url, edits: edits) },
                              portrait: { a, s in await Portrait.preview(a, style: s) })
        m.style = p.style
        m.onSave = { [weak self] id, edits, assets in self?.saveCutout(id, edits: edits, assets: assets) }
        openCreateWindow(m)
        m.load(src)
    }

    private func openCreateWindow(_ m: DPCreateModel) {
        let w = DPCreateWindow(model: m)
        w.onClosed = { [weak self, weak w] in
            if let self, self.createWindow === w { self.createWindow = nil }
        }
        createWindow = w
        w.show(focus: !isTestCopy)
    }

    /// 在后台读图、找人找脸，回到主线程做成编辑器
    private static func analyze(_ url: URL, edits: CutoutEdits) async throws -> any CutoutEditing {
        let draft = try await analyzeDraft(url)
        try Task.checkCancellation()
        return CutoutEditor(draft: draft, edits: edits)
    }

    private nonisolated static func analyzeDraft(_ url: URL) async throws -> CutoutDraft {
        try Task.checkCancellation()
        return try Matting.analyze(url: url)
    }

    /// 向导走完：存档、放上桌面
    private func createPet(_ n: DPNewPet) {
        let p: PetProfile
        do {
            p = try store.createPet(name: n.name, style: n.style, assets: n.assets, algo: Matting.version, sourcePhoto: n.photo,
                                    personality: n.personality, edits: n.edits)
        } catch {
            createWindow?.model.failed(Tr.s("app.create.save_failed", ["原因": error.localizedDescription]))
            return
        }
        createWindow?.close()
        let new = welcome(p)
        new.celebrate()
        new.say(n.personality == .easygoing ? Tr.s("app.say.created") : n.personality.sample, duration: 3.5)
        if petsWindow.isShown { petsModel.open(p.id) }
        refreshUI()
    }

    /// 全隐藏期间新建或导入，只让新成员出现。
    private func welcome(_ p: PetProfile) -> PetController {
        if let tuanzi = stage.actor(id: nil) { stage.remove(tuanzi) }
        let new = put(p, dropIn: true)
        if stage.isConcealed { keepOnlyOnDesk(new) } else { saveDesk() }
        return new
    }

    /// 导入的那只到桌面上：和新建的一样，团子让位、从屏幕上方掉下来、打个招呼
    @discardableResult
    func welcomeImported(_ p: PetProfile) -> PetController {
        let new = welcome(p)
        new.celebrate()
        new.say(Tr.s("app.say.imported", ["名字": p.name]), duration: 4)
        return new
    }

    /// 修图保存：换素材、记下修改，桌面上那只马上换
    private func saveCutout(_ id: UUID, edits: CutoutEdits, assets: PetAssets) {
        do {
            try store.updateAssets(id, assets: assets, algo: Matting.version, edits: edits)
            rematchTokens[id] = nil
        } catch {
            createWindow?.model.failed(Tr.s("app.create.save_failed", ["原因": error.localizedDescription]))
            return
        }
        createWindow?.close()
        forgetImages(id)
        if let a = stage.actor(id: id) {
            a.setAssets(assets)
            if !stage.isConcealed { a.say(Tr.s("app.say.cutout_saved")) }
        }
        refreshUI()
    }

    /// 换性格：存档，桌面上的马上生效
    private func setPersonality(_ id: UUID, _ t: PetPersonality) {
        guard var p = store.profile(id), p.temper != t else { return }
        p.personality = t
        do { try store.saveProfile(p) } catch { alert(Tr.s("app.alert.personality_failed"), error.localizedDescription); return }
        if let a = stage.actor(id: id) {
            a.personality = t
            if !stage.isConcealed { a.say(t.sample) }
        }
        scheduleBooks()
    }

    /// 改人设：整理一下（去空白、截长度）再存档，桌面上的马上生效
    func setPersona(_ id: UUID, _ raw: PetPersona) {
        let persona = raw.cleaned()
        guard var p = store.profile(id), p.voice != persona else { return }
        p.persona = persona.isEmpty ? nil : persona
        do { try store.saveProfile(p) } catch { alert(Tr.s("app.alert.persona_failed"), error.localizedDescription); return }
        stage.actor(id: id)?.persona = persona
        scheduleBooks()
        refreshUI()
    }

    /// 试听：桌面上的它按人设说一句（一定带上称呼或口头禅）
    func tryPersona(_ id: UUID) {
        guard let a = stage.actor(id: id), !stage.isConcealed else { return }
        a.say(PersonaFlavor.sample(a.persona, personality: a.personality), duration: 3.5, flavored: false)
    }

    /// 抠图算法升级了而本机存有原图：后台重新抠。返回是否开始了重抠
    @discardableResult
    private func rematchIfOutdated(_ p: PetProfile) -> Bool {
        guard (p.algo ?? 0) < Matting.version, let src = store.sourcePhotoURL(p.id) else { return false }
        let speaker = stage.actor(id: p.id)
        speaker?.say(Tr.s("app.say.rematch.started"), duration: 30)
        let token = UUID()
        rematchTokens[p.id] = token
        runMatting(src, edits: store.loadEdits(p.id), speaker: speaker) { [weak self] a in
            guard let self, self.rematchTokens[p.id] == token else { return }
            self.rematchTokens[p.id] = nil
            try self.store.updateAssets(p.id, assets: a, algo: Matting.version)
            self.forgetImages(p.id)
            if let actor = self.stage.actor(id: p.id) {
                actor.setAssets(a)
                actor.say(Tr.s("app.say.rematch.done"))
            }
        }
        return true
    }

    /// 重新抠图（带上以前手动修过的地方）
    private func runMatting(_ url: URL, edits: CutoutEdits, speaker: PetController?,
                            then onSuccess: @escaping @MainActor (PetAssets) throws -> Void) {
        Task.detached(priority: .userInitiated) {
            let result = Result { try Matting.render(Matting.analyze(url: url), edits: edits) }
            await MainActor.run {
                switch result {
                case .success(let a):
                    do { try onSuccess(a) } catch { speaker?.say(Tr.s("app.say.rematch.save_failed", ["原因": error.localizedDescription]), duration: 4) }
                case .failure(let e):
                    speaker?.say(Tr.s("app.say.rematch.failed", ["原因": e.localizedDescription]), duration: 4)
                }
            }
        }
    }

    // MARK: 桌面上放哪几只 / 删除

    @objc private func toggleOnDesk(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? UUID, let p = store.profile(id) else { return }
        perform(stage.actor(id: id) == nil ? .putOnDesk(p.id) : .putAway(id))
    }

    /// 先确认目标，再收起其他成员。全隐藏时最后才解除遮蔽，避免其他宠物闪现。
    private func showOnly(_ id: UUID) {
        let target: PetController
        if let current = actor(for: id) {
            target = current
        } else if let profile = store.profile(id) {
            target = put(profile, dropIn: true)
            _ = rematchIfOutdated(profile)
        } else { return }
        keepOnlyOnDesk(target)
    }

    private func keepOnlyOnDesk(_ target: PetController) {
        guard stage.actors.contains(where: { $0 === target }) else { return }
        for other in stage.actors where other !== target { takeOff(other) }
        saveDesk()
        setPetsHidden(false)
        refreshUI()
    }

    /// 把一只收起来的放到桌面上（从屏幕上方掉下来）
    func putOnDesk(_ p: PetProfile) {
        guard stage.actor(id: p.id) == nil else { return }
        if stage.isConcealed { showOnly(p.id); return }
        let a = put(p, dropIn: true)
        if !rematchIfOutdated(p) { a.say(Tr.s("app.say.put_on_desk", ["名字": p.name])) }
        saveDesk()
    }

    @objc private func keepOnly(_ sender: NSMenuItem) {
        guard let a = actor(sender), let id = a.petID, stage.actor(id: id) === a else { return }
        perform(.showOnly(id))
    }

    @objc private func putAway(_ sender: NSMenuItem) {
        guard let a = actor(sender), stage.actors.count > 1 else { return }
        perform(.putAway(a.petID ?? Self.defaultPetID))
    }

    @objc private func shareItem(_ sender: NSMenuItem) {
        guard let id = actor(sender)?.petID else { return }
        performShare(.share(id))
    }

    @objc private func deletePetItem(_ sender: NSMenuItem) {
        guard let a = actor(sender), let id = a.petID else { return }
        deletePet(id)
    }

    /// 删除一只（桌面上的、收起来的都行）：先问一句，照片和素材移到废纸篓
    func deletePet(_ id: UUID, ask: Bool = true) {
        guard let p = store.profile(id) else { return }
        let a = stage.actor(id: id)
        if ask {
            NSApp.activate()
            let alert = NSAlert()
            alert.messageText = Tr.s("app.delete.title", ["名字": p.name])
            alert.informativeText = Tr.s("app.delete.text")
            alert.addButton(withTitle: Tr.s("app.delete.confirm"))
            alert.addButton(withTitle: Tr.s("app.delete.cancel"))
            guard alert.runModal() == .alertFirstButtonReturn else { return }
        }
        do {
            try store.deletePet(id, toTrash: !isTestCopy)   // 测试副本的数据直接删，不往用户的废纸篓里塞
        } catch {
            (a ?? stage.actors.first)?.say(Tr.s("app.say.delete_failed", ["原因": error.localizedDescription]), duration: 4)
            return
        }
        rematchTokens[id] = nil
        chatTasks.removeValue(forKey: id)?.cancel()
        if let a { stage.remove(a) }
        forgetImages(id)
        refillIfEmpty()
        saveDesk()
        refreshUI()
    }

    // MARK: 单只的操作

    private func actor(_ sender: NSMenuItem) -> PetController? { sender.representedObject as? PetController }

    private func setStyle(_ a: PetController, _ s: PetStyle) {
        guard let id = a.petID else {
            a.setStyle(s)
            settings.defaultPetStyle = s
            if chatPet === a { chatWindow?.model.head = a.headImage }
            saveSettings()
            return
        }
        if persistStyle(id, s) { a.setStyle(s) }
    }

    private func persistStyle(_ id: UUID, _ s: PetStyle) -> Bool {
        do {
            guard var p = store.profile(id) else { throw CocoaError(.fileReadCorruptFile) }
            if p.style == s { return true }
            p.style = s
            try store.saveProfile(p)
            return true
        } catch {
            alert(Tr.s("app.alert.outfit_failed"), error.localizedDescription)
            return false
        }
    }

    private func setStyle(_ id: UUID, _ s: PetStyle) {
        if let a = actor(for: id) { setStyle(a, s); return }
        _ = persistStyle(id, s)
    }

    @objc private func pickPersonality(_ sender: NSMenuItem) {
        guard let (id, t) = sender.representedObject as? (UUID, PetPersonality) else { return }
        setPersonality(id, t)
        refreshUI()
    }

    @objc private func pickOutfit(_ sender: NSMenuItem) {
        guard let (id, o) = sender.representedObject as? (UUID, Outfit) else { return }
        setOutfit(id, o)
        refreshUI()
    }

    /// 换装扮：存档，桌面上的马上戴上；第一次戴还会说句话
    func setOutfit(_ id: UUID, _ o: Outfit) {
        guard var p = store.profile(id), p.wearing != o else { return }
        let old = p.wearing
        p.outfit = o
        do { try store.saveProfile(p) } catch { alert(Tr.s("app.alert.outfit_failed"), error.localizedDescription); return }
        portraitCache = portraitCache.filter { !$0.key.hasPrefix(id.uuidString) }
        if let a = stage.actor(id: id) {
            a.setOutfit(o)
            if !stage.isConcealed, !o.isEmpty, o != old { a.say(Tr.list("app.say.outfit_changed").randomElement()!) }
        }
    }

    /// 戴不戴得上眼镜：在桌面上的看算没算出眼睛位置；收起来的看照片上有没有找到脸
    private func canWearGlasses(_ id: UUID) -> Bool {
        if let a = stage.actor(id: id), a.currentAssets.face != nil || a.currentAssets.bodyFace != nil {
            return a.currentAssets.face?.anchors != nil || a.currentAssets.bodyFace?.anchors != nil
        }
        return store.profile(id)?.hasFace ?? false
    }

    @objc private func editCutoutItem(_ sender: NSMenuItem) {
        if let id = actor(sender)?.petID { showEditCutout(id) }
    }

    @objc private func pickStyle(_ sender: NSMenuItem) {
        guard let (a, s) = sender.representedObject as? (PetController, PetStyle) else { return }
        setStyle(a, s)
        refreshUI()
    }
    @objc private func feedOne(_ sender: NSMenuItem) { stage.spawnFood(near: actor(sender)) }
    @objc private func followItem(_ sender: NSMenuItem) { setFollower(actor(sender)) }
    @objc private func toggleSleep(_ sender: NSMenuItem) { actor(sender)?.toggleSleep() }
    @objc private func toggleHide(_ sender: NSMenuItem) { actor(sender)?.toggleHide() }
    private func recall(_ a: PetController?, at target: RecallTarget, source: CGDirectDisplayID?) {
        guard let a, !a.isFollowing, !a.isConcealed else { return }
        let screens = NSScreen.screens.compactMap { screen in
            screen.tuftyDisplayID.map { (id: $0, frame: screen.frame, work: screen.visibleFrame) }
        }
        guard let point = target.point(in: screens, source: source, pointer: NSEvent.mouseLocation, scale: a.scale) else { return }
        panelWindow.close()
        a.recall(to: point)
    }

    @objc private func recallOne(_ sender: NSMenuItem) {
        recall(actor(sender), at: .current, source: nil)
    }

    // MARK: 全体的操作

    @objc private func feedAny() { stage.spawnFood() }
    @objc private func dockAll() { stage.setAllDocked(true) }
    @objc private func undockAll() { stage.setAllDocked(false) }
    @objc private func recallAll() { stage.recallAll() }

    // MARK: 隐藏（整个从桌面上消失，只剩菜单栏图标）

    /// 「显示全部桌宠」「隐藏全部桌宠」两项都在，现在是哪个就打勾；快捷键标在能切过去的那一项上
    private func hideItems() -> [NSMenuItem] {
        let many = stage.actors.count > 1
        let hidden = stage.isConcealed
        let show = item(many ? Tr.s("menu.hide.show_all") : Tr.s("menu.hide.show_one"), hidden ? #selector(revealPets) : #selector(noop), on: !hidden)
        let hide = item(many ? Tr.s("menu.hide.hide_all") : Tr.s("menu.hide.hide_one"), hidden ? #selector(noop) : #selector(concealPets), on: hidden)
        if let k = hideKey {
            let target = hidden ? show : hide
            target.keyEquivalent = k.keyEquivalent
            target.keyEquivalentModifierMask = k.modifierMask
        }
        hide.toolTip = Tr.s("menu.hide.tip")
        return [show, hide]
    }

    @objc private func revealPets() { setPetsHidden(false) }
    @objc private func concealPets() { setPetsHidden(true) }
    /// 菜单里打勾的那一项（已经是这个状态了）：点了什么都不做
    @objc private func noop() {}

    @objc func togglePetsHidden() { setPetsHidden(!stage.isConcealed) }

    func setPetsHidden(_ on: Bool) {
        guard on != stage.isConcealed else { return }
        clearDeskUndo()
        if on { saveAllStats() }
        stage.setConcealed(on)
        settings.petsHidden = on
        saveSettings()
        updateStatusIcon()
        refreshUI()
        if !on {
            stage.actors.randomElement()?.say(Tr.list("app.say.revealed").randomElement()!)
            scheduleBooks()          // 藏着的时候没写的台词本，现在补上
        }
    }

    /// 菜单栏图标：系统的爪印符号，做成模板图，深色 / 浅色菜单栏都由系统上色（🐾 表情是深色的，深色菜单栏上看不清）
    static func statusImage(hidden: Bool) -> NSImage? {
        let img = NSImage(systemSymbolName: hidden ? "eye.slash.fill" : "pawprint.fill", accessibilityDescription: "Tufty")?
            .withSymbolConfiguration(.init(pointSize: 14, weight: .semibold))
        img?.isTemplate = true
        return img
    }

    /// 隐藏时换成清晰的闭眼标记，仍可点击。
    func updateStatusIcon() {
        guard let b = statusButton else { return }
        b.image = Self.statusImage(hidden: stage.isConcealed)
        b.imagePosition = b.title.isEmpty ? .imageOnly : .imageLeading
        let k = hideKey?.spec.display
        b.toolTip = stage.isConcealed ? k.map { Tr.s("menu.status.tooltip.hidden.key", ["快捷键": $0]) } ?? Tr.s("menu.status.tooltip.hidden")
                                      : k.map { Tr.s("menu.status.tooltip.key", ["快捷键": $0]) } ?? "Tufty"
        b.setAccessibilityLabel(stage.isConcealed ? "Tufty · " + Tr.s("menu.info.mood.hidden") : "Tufty")
    }

    @objc private func toggleAutoHide() { setAutoHide(!stage.autoHide) }

    func setAutoHide(_ on: Bool) {
        guard on != stage.autoHide else { return }
        stage.autoHide = on
        settings.autoHide = on
        saveSettings()
        for a in stage.actors { a.noteInteraction() }
        stage.actors.first?.say(stage.autoHide ? Tr.s("app.say.auto_hide.on") : Tr.s("app.say.auto_hide.off"))
    }

    @objc private func toggleWindowPlay() { setWindowPlay(!stage.windowPlay) }

    func setWindowPlay(_ on: Bool) {
        guard on != stage.windowPlay else { return }
        stage.windowPlay = on
        settings.windowPlay = on
        saveSettings()
        if !stage.isConcealed, let p = stage.actors.first(where: { !$0.isHidden }) {
            p.say(on ? Tr.s("app.say.window_play.on") : Tr.s("app.say.window_play.off"))
        }
    }

    @objc private func toggleLoginItem() { setLoginItem(!(LoginItem.isOn || LoginItem.needsApproval)) }

    func setLoginItem(_ on: Bool) {
        defer { refreshSettings() }
        guard LoginItem.available else {
            alert(Tr.s("app.alert.login_item.not_app.title"), Tr.s("app.alert.login_item.not_app.text"))
            return
        }
        if on && LoginItem.needsApproval { LoginItem.openSystemSettings(); return }
        do {
            try LoginItem.set(on)
            if LoginItem.needsApproval { LoginItem.openSystemSettings() }
        } catch {
            alert(Tr.s("app.alert.login_item.failed"), error.localizedDescription)
        }
    }

    func alert(_ title: String, _ text: String) {
        if isTestCopy { print("Tufty test alert: " + title); return }
        NSApp.activate()
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        a.runModal()
    }

    @objc private func toggleSensor(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String else { return }
        setSensor(id, !sensors.isEnabled(id))
    }

    func setSensor(_ id: String, _ on: Bool) {
        guard sensors.sensors.contains(where: { $0.id == id }) else { return }
        sensors.setEnabled(id, on)
        settings.disabledSensors.removeAll { $0 == id }
        if !on { settings.disabledSensors.append(id) }
        saveSettings()
    }

    func saveSettings() {
        do { try store.saveSettings(settings) } catch { logDiag("保存设置失败：\(error)") }
        refreshSettings()
    }

    @objc private func quit() { NSApp.terminate(nil) }

    // MARK: 新界面

    @objc private func pickTheme(_ sender: NSMenuItem) {
        if let id = sender.representedObject as? String { DPThemeStore.shared.select(id) }
    }

    /// 换了风格（菜单里或者样板页里）：记住，气泡换样子，让一只桌宠用新气泡说一句
    private func themeChanged(_ t: DPTheme) {
        settings.themeID = t.id
        saveSettings()
        Bubble.style = ThemeBubble.style(t)
        if !stage.isConcealed, let a = stage.actors.first(where: { !$0.isHidden }) ?? stage.actors.first {
            a.say(Tr.s("app.say.theme_changed", ["风格": t.name]))
        }
    }


    /// 默认团子（没上传照片时那只）在界面里的 id：固定的，面板刷新时选中状态不会丢
    static let defaultPetID = UUID(uuidString: "00000000-0000-0000-0000-00000000D0D0")!

    func actor(for id: UUID) -> PetController? {
        stage.actor(id: id == Self.defaultPetID ? nil : id)
    }

    /// 给界面用的桌宠列表：桌面上的在前，收起来的在后
    func petInfos() -> [DPPetInfo] {
        let profiles = store.listPets()
        var out = stage.actors.map { a in
            let s = a.stats
            return DPPetInfo(id: a.petID ?? Self.defaultPetID, name: a.name, head: a.headImage, hunger: a.hunger,
                             affection: s.affection,
                             status: stage.isConcealed ? .hidden : a.isFollowing ? .following : a.mode == .sleeping ? .sleeping : a.isHidden ? .docked : .onDesk,
                             isDefault: a.petID == nil, style: a.style,
                             timesPetted: s.timesPetted, foodsEaten: s.foodsEaten, filesEaten: s.filesEaten,
                             createdAt: profiles.first { $0.id == a.petID }?.createdAt,
                             personality: a.personality,
                             canEditCutout: a.petID.map { store.sourcePhotoURL($0) != nil } ?? false,
                             outfit: a.outfit, canWearGlasses: a.petID.map(canWearGlasses) ?? false,
                             persona: a.persona)
        }
        for p in profiles where stage.actor(id: p.id) == nil {
            let s = (store.loadStats(p.id) ?? PetStats()).caughtUp(to: Date())
            out.append(DPPetInfo(id: p.id, name: p.name, head: head(p), hunger: s.hunger,
                                 affection: s.affection, status: .stored, style: p.style,
                                 timesPetted: s.timesPetted, foodsEaten: s.foodsEaten, filesEaten: s.filesEaten,
                                 createdAt: p.createdAt, personality: p.temper,
                                 canEditCutout: store.sourcePhotoURL(p.id) != nil,
                                 outfit: p.wearing, canWearGlasses: p.hasFace, persona: p.voice))
        }
        return out
    }

    /// 收起来的那只的头像（读一次就记住）
    private func head(_ p: PetProfile) -> CGImage? {
        if let h = headCache[p.id] { return h }
        let h = store.loadAssets(p)?.head
        headCache[p.id] = h
        return h
    }

    /// 详情页的全身照（某种造型站着的样子）。渲染一次就记住
    func portrait(_ id: UUID, style: PetStyle) -> CGImage? {
        let profile = id == Self.defaultPetID ? nil : store.profile(id)
        let outfit = profile?.wearing ?? Outfit()
        let key = "\(id.uuidString)-\(style.rawValue)-\(outfit.hat?.rawValue ?? "")-\(outfit.glasses?.rawValue ?? "")-\(outfit.neck?.rawValue ?? "")"
        if let img = portraitCache[key] { return img }
        var assets: PetAssets?
        if id == Self.defaultPetID {
            assets = DefaultPet.make()
        } else if let a = stage.actor(id: id), a.currentAssets.face != nil || a.currentAssets.bodyFace != nil || !a.currentAssets.hasFace {
            assets = a.currentAssets          // 桌面上那只已经算好了脸部定位点
        } else {
            assets = profile.flatMap { store.loadAssets($0) }
            // 戴眼镜要知道眼睛在哪：收起来的那只现算一次（只在戴了东西时）
            if var a = assets, a.hasFace, !outfit.isEmpty {
                if let f = faceCache[id] { (a.face, a.bodyFace) = f } else {
                    a.face = FaceRig.frames(for: a.head)
                    a.bodyFace = FaceRig.frames(for: a.body)
                    faceCache[id] = (a.face, a.bodyFace)
                }
                assets = a
            }
        }
        guard let assets, let img = Portrait.render(assets, style: style, outfit: outfit) else { return nil }
        portraitCache[key] = img
        return img
    }

    /// 素材换了 / 删掉了：缓存的头像和全身照作废
    private func forgetImages(_ id: UUID) {
        headCache[id] = nil
        faceCache[id] = nil
        portraitCache = portraitCache.filter { !$0.key.hasPrefix(id.uuidString) }
    }

    // MARK: 菜单栏面板

    /// 左键：开 / 关面板；右键（或按住 ⌃ 点）：完整菜单
    @objc private func statusClicked() {
        let e = NSApp.currentEvent
        if e?.type == .rightMouseUp || e?.modifierFlags.contains(.control) == true {
            panelWindow.close()
            statusItem?.menu = classicMenu      // 临时挂上菜单再点一下，菜单关掉后拿下来（不然左键也会弹菜单）
            statusItem?.button?.performClick(nil)
            return
        }
        if panelWindow.isShown { panelWindow.close() } else if !panelWindow.justAutoClosed { showPanel() }
    }

    func menuDidClose(_ menu: NSMenu) {
        if menu === classicMenu { statusItem?.menu = nil }
    }

    func showPanel() {
        refreshPanel()
        panelWindow.show(below: statusItem?.button, focus: !isTestCopy)
        // 开着的时候每半秒刷新一次（属性条、睡没睡、躲没躲）
        panelRefresh?.invalidate()
        let t = Timer(timeInterval: 0.5, repeats: true) { _ in MainActor.assumeIsolated { self.refreshPanel() } }
        RunLoop.main.add(t, forMode: .common)
        panelRefresh = t
    }

    private func refreshPanel() {
        var pets = petInfos()
        let screens = NSScreen.screens
        for i in pets.indices where pets[i].status == .onDesk {
            guard let a = actor(for: pets[i].id),
                  let screen = screens.first(where: { $0.frame.contains(a.feet) }) else { continue }
            pets[i].panelLocation = DPMenuModel.position(fraction: (a.feet.x - screen.frame.minX) / screen.frame.width,
                                                     primary: screen == screens.first, walking: a.mode == .walking)
        }
        panelModel.update(pets: pets, concealed: stage.isConcealed, keepOrder: panelWindow.isShown)
        panelModel.pomodoro = pomodoroInfo()
    }

    /// 面板上点了什么。会让人去看桌面的（投喂、叫回来……）做完就收起面板；哄睡、换造型这类留着看结果
    func perform(_ action: DPPetAction) {
        switch action {
        case .feed(let id):
            guard let target = actor(for: id), !target.isConcealed else { return }
            panelWindow.close()
            stage.spawnFood(near: target)
        case .chat(let id):
            guard let a = actor(for: id), !a.isConcealed else { return }
            panelWindow.close()
            openChat(a)
        case .toggleSleep(let id):
            actor(for: id)?.toggleSleep()
        case .recall(let id):
            let display = panelWindow.isShown ? panelWindow.displayID : petsWindow.nsWindow.screen?.tuftyDisplayID
            recall(actor(for: id), at: .current, source: display)
        case .recallAt(let id, let target):
            recall(actor(for: id), at: target, source: panelWindow.displayID)
        case .detailRecall(let id, let target):
            recall(actor(for: id), at: target, source: petsWindow.nsWindow.screen?.tuftyDisplayID)
        case .applyDesk(let ids):
            changeDesk {
                if ids.isEmpty { setPetsHidden(true) }
                else {
                    let follower = currentDesk.follower.flatMap { ids.contains($0) ? $0 : nil }
                    applyDesk(DeskState(members: ids, follower: follower, hidden: false))
                }
            }
        case .undoDesk:
            guard let previousDesk, ContinuousClock.now < undoDeadline else { clearDeskUndo(); return }
            clearDeskUndo()
            applyDesk(previousDesk)
        case .setVisibilityPaused(let paused):
            changeDesk { setPetsHidden(paused) }
        case .showOnly(let id):
            changeDesk { showOnly(id) }
        case .putOnDesk(let id):
            if let p = store.profile(id) { changeDesk { putOnDesk(p) } }
        case .putAway(let id):
            if let a = actor(for: id), stage.actors.count > 1 {
                changeDesk { takeOff(a); saveDesk() }
            }
        case .setFollower(let id):
            if let id, actor(for: id) == nil { return }
            panelWindow.close()          // 收起面板，看它跑过来 / 掉回桌面
            setFollower(id.flatMap { actor(for: $0) })
        case .setStyle(let id, let s):
            setStyle(id, s)
        case .rename(let id, let name):
            rename(id, to: name)
        case .showPets(let id):
            panelWindow.close()
            showPets(open: id)
        case .delete(let id):
            panelWindow.close()
            deletePet(id)
        case .toggleConcealed:
            panelWindow.close()
            changeDesk { togglePetsHidden() }
        case .pomodoro(let c):
            pomodoro(c)
        case .newPet:
            panelWindow.close()
            showCreate()
        case .setPersonality(let id, let t):
            setPersonality(id, t)
        case .setOutfit(let id, let o):
            setOutfit(id, o)
        case .setPersona(let id, let p):
            setPersona(id, p)
        case .tryPersona(let id):
            tryPersona(id)
        case .editCutout(let id):
            panelWindow.close()
            showEditCutout(id)
        case .settings:
            panelWindow.close()
            showSettings()
        case .share, .savePack, .importPack, .importFile, .confirmImport, .revealFile:
            panelWindow.close()
            performShare(action)
        }
        refreshUI()
    }

    // MARK: 我的桌宠

    @objc private func showPetsItem() { showPets(open: nil) }
    @objc private func showPetDetail(_ sender: NSMenuItem) {
        guard let a = actor(sender) else { return }
        showPets(open: a.petID ?? Self.defaultPetID)
    }

    func showPets(open id: UUID?) {
        refreshPets()
        petsWindow.show(open: id, focus: !isTestCopy)
        // 开着的时候每秒刷新一次（属性条、睡没睡）
        guard petsRefresh == nil else { return }
        let t = Timer(timeInterval: 1, repeats: true) { _ in MainActor.assumeIsolated { self.refreshPets() } }
        RunLoop.main.add(t, forMode: .common)
        petsRefresh = t
    }

    private func refreshPets() {
        petsModel.update(pets: petInfos(), concealed: stage.isConcealed)
    }

    /// 桌宠有变化：开着的面板、我的桌宠窗口都刷新
    func refreshUI() {
        if panelWindow?.isShown == true { refreshPanel() }
        if petsWindow?.isShown == true { refreshPets() }
    }

    /// 改名：存档案，桌面上的那只用新名字说一句
    private func rename(_ id: UUID, to name: String) {
        guard var p = store.profile(id), p.name != name else { return }
        p.name = name
        do { try store.saveProfile(p) } catch {
            alert(Tr.s("app.alert.rename_failed"), error.localizedDescription)
            return
        }
        if let a = stage.actor(id: id) {
            a.name = name
            if !stage.isConcealed { a.say(Tr.s("app.say.renamed", ["名字": name])) }
        }
        scheduleBooks()
    }

    private func linksItem() -> NSMenuItem {
        let links = NSMenu()
        for s in sensors.sensors {
            let i = item(s.title, #selector(toggleSensor(_:)), on: sensors.isEnabled(s.id))
            i.representedObject = s.id
            if let why = s.permission { i.toolTip = why }
            links.addItem(i)
        }
        let linksItem = NSMenuItem(title: Tr.s("menu.status.links"), action: nil, keyEquivalent: "")
        linksItem.submenu = links
        return linksItem
    }
}
