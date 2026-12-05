import AppKit
import PetCore
import PetStudio
import PetStage
import PetSensors
import PetUI
import PetRender

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var statusItem: NSStatusItem!
    /// 右键菜单栏图标弹出的完整菜单（老样子，什么都能找到）
    private let classicMenu = NSMenu()
    /// 左键弹出的玻璃面板
    var panelModel: DPMenuModel!
    var panelWindow: DPMenuPanelWindow!
    private var panelRefresh: Timer?
    /// 「我的桌宠」窗口
    var petsModel: DPPetsModel!
    var petsWindow: DPPetsWindow!
    var petsRefresh: Timer?
    /// 收起来的桌宠的头像（面板开着时每半秒要一次，不能每次都从硬盘读 PNG）。换了素材、删除时清掉
    private var headCache: [UUID: CGImage] = [:]
    /// 详情页的全身照，按「id + 造型」缓存
    private var portraitCache: [String: CGImage] = [:]
    let store = PetStore(root: PetStore.defaultRoot())
    var settings = AppSettings()
    private let bus = EventBus()
    private var sensors: SensorHub!
    var stage: Stage!
    private var autosave: Timer?
    private var hideKey: GlobalHotKey?
    /// 用数据副本跑（DESKPET_DATA_DIR）：开窗口不抢焦点、不注册全局快捷键，删除不进废纸篓
    let isTestCopy = ProcessInfo.processInfo.environment["DESKPET_DATA_DIR"] != nil

    func applicationDidFinishLaunching(_ notification: Notification) {
        do { try store.migrateLegacyIfNeeded() } catch { NSLog("DeskPet 迁移旧数据失败: \(error)") }
        settings = store.loadSettings()
        DPThemeStore.shared.load(settings.themeID)
        Bubble.style = ThemeBubble.style(DP.theme)
        DPThemeStore.shared.onChange = { [weak self] t in self?.themeChanged(t) }

        stage = Stage(bus: bus)
        stage.autoHide = settings.autoHide
        stage.menuProvider = { [weak self] a in self?.petMenu(for: a) ?? NSMenu() }
        if settings.petsHidden { stage.setConcealed(true) }   // 上次是隐藏着退出的：继续藏着

        // 上次在桌面上的那几只；一只都没有就放第一只；还没上传过照片就放默认团子
        let pets = store.listPets()
        var onDesk = settings.activePetIDs.compactMap { id in pets.first { $0.id == id } }
        if onDesk.isEmpty, let first = pets.first { onDesk = [first] }
        for p in onDesk { put(p) }
        if stage.actors.isEmpty { putDefault() }
        saveDesk()

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.title = "🐾"
        classicMenu.delegate = self
        statusItem.button?.target = self
        statusItem.button?.action = #selector(statusClicked)
        statusItem.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
        // 用数据副本调试时（DESKPET_DATA_DIR）不注册全局快捷键，免得抢走正在用的那个 DeskPet 的 ⌃⌥P
        if !isTestCopy {
            hideKey = GlobalHotKey.hidePets { [weak self] in self?.togglePetsHidden() }
        }
        updateStatusIcon()
        panelModel = DPMenuModel(hideKeys: hideKey == nil ? nil : ["⌃", "⌥", "P"]) { [weak self] in self?.perform($0) }
        panelWindow = DPMenuPanelWindow(model: panelModel)
        panelWindow.onClose = { [weak self] in self?.panelRefresh?.invalidate(); self?.panelRefresh = nil }
        petsModel = DPPetsModel(hideKeys: panelModel.hideKeys, perform: { [weak self] in self?.perform($0) },
                                portrait: { [weak self] id, chibi in self?.portrait(id, chibi: chibi) })
        petsWindow = DPPetsWindow(model: petsModel)
        petsWindow.onClose = { [weak self] in self?.petsRefresh?.invalidate(); self?.petsRefresh = nil }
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
        sensors = SensorHub.standard(bus: bus)
        sensors.start(disabled: settings.disabledSensors)

        for a in stage.actors {
            if let id = a.petID, let p = store.profile(id) {
                if !rematchIfOutdated(p) && !stage.isConcealed { a.say("我回来啦~") }
            } else {
                a.say("嗨! 点菜单栏的 🐾\n上传朋友的照片吧", duration: 7)
            }
        }
        // 开发用：启动时直接打开界面样板（DeskPet --open-ui-sample [light|dark] [frosted]）
        let args = CommandLine.arguments
        // 开发用：DeskPet --style-preview <主题> [light|dark]：只开一张风格卡片
        if let i = args.firstIndex(of: "--style-preview"), i + 1 < args.count {
            DPThemeStore.shared.load(args[i + 1])   // 只是预览，不保存
            DesignSampleWindow.showStylePreview(pets: petInfos(),
                                                appearance: args.contains("dark") ? .dark : args.contains("light") ? .light : .system)
        }
        // 开发用：DeskPet --switch-theme <主题>：3 秒后换风格（和在菜单里选一样，会保存）
        if let i = args.firstIndex(of: "--switch-theme"), i + 1 < args.count {
            let id = args[i + 1]
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { DPThemeStore.shared.select(id) }
        }
        // 开发用：DeskPet --open-menu-panel [light|dark] [主题]：1 秒后弹出菜单栏面板（截图检查用，不保存）
        if let i = args.firstIndex(of: "--open-menu-panel") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args[(i + 1)...].first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { self.showPanel() }
        }
        // 开发用：DeskPet --open-pets [light|dark] [主题] [detail|stored]：1 秒后打开「我的桌宠」（detail = 第一只的详情，stored = 第一只收起来的）
        if let i = args.firstIndex(of: "--open-pets") {
            if args.contains("light") { NSApp.appearance = NSAppearance(named: .aqua) }
            if args.contains("dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
            if let t = args[(i + 1)...].first(where: { DPTheme.named($0) != nil }) { DPThemeStore.shared.load(t) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                let pets = self.petInfos()
                self.showPets(open: args.contains("stored") ? pets.first { $0.status == .stored }?.id
                                  : args.contains("detail") ? pets.first?.id : nil)
            }
        }
        // 开发用：DeskPet --self-test-pets：在数据副本上自动走一遍「我的桌宠」的各种操作，打印结果后退出
        if args.contains("--self-test-pets") {
            PetsSelfTest(app: self, shotsDir: args.firstIndex(of: "--shots").flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil }).start()
        }
        if args.contains("--open-ui-sample") {
            DesignSampleWindow.show(pets: petInfos(),
                                    appearance: args.contains("light") ? .light : args.contains("dark") ? .dark : .system,
                                    frosted: args.contains("frosted"))
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        saveAllStats()
    }

    // MARK: 桌面上有哪几只

    @discardableResult
    private func put(_ p: PetProfile, dropIn: Bool = false) -> PetController {
        let assets = store.loadAssets(p) ?? DefaultPet.make()
        let a = stage.add(id: p.id, name: p.name, assets: assets, style: p.style, dropIn: dropIn)
        // 读回属性，补算不在桌面上的这段时间
        a.stats = (store.loadStats(p.id) ?? PetStats()).caughtUp(to: Date())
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
        do { try store.saveStats(id, s) } catch { NSLog("DeskPet 保存属性失败: \(error)") }
    }

    private func saveAllStats() {
        for a in stage.actors { saveStats(a) }
    }

    private func putDefault() {
        stage.add(id: nil, name: "团子", assets: DefaultPet.make(), style: .chibi)
    }

    private func saveDesk() {
        settings.activePetIDs = stage.actors.compactMap(\.petID)
        saveSettings()
    }

    /// 桌面空了：放剩下的第一只，或者默认团子
    private func refillIfEmpty() {
        guard stage.actors.isEmpty else { return }
        if let p = store.listPets().first { put(p, dropIn: true).say("换\(p.name)上场啦!") } else { putDefault() }
    }

    // MARK: 菜单栏 🐾（管全部）

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        for a in stage.actors { menu.addItem(infoItem(a)) }
        menu.addItem(.separator())
        menu.addItem(hideItem())
        menu.addItem(.separator())

        menu.addItem(item("我的桌宠…", #selector(showPetsItem)))
        menu.addItem(item("上传朋友照片…（新建一只）", #selector(uploadPhoto)))
        let pets = store.listPets()
        if !pets.isEmpty {
            let sub = NSMenu()
            sub.autoenablesItems = false
            for p in pets {
                let onDesk = stage.actor(id: p.id) != nil
                let i = item(p.name, #selector(toggleOnDesk(_:)), on: onDesk)
                i.representedObject = p.id
                i.isEnabled = !(onDesk && stage.actors.count == 1)   // 至少留一只在桌面上
                sub.addItem(i)
            }
            let desk = NSMenuItem(title: "桌面上的桌宠", action: nil, keyEquivalent: "")
            desk.submenu = sub
            menu.addItem(desk)
        }
        menu.addItem(.separator())

        let many = stage.actors.count > 1
        if !stage.isConcealed {   // 隐藏着的时候这几项没意义
            menu.addItem(item("投喂 🍙", #selector(feedAny)))
            menu.addItem(item(stage.allHidden ? (many ? "全部出来玩" : "出来玩") : (many ? "全部躲到边上" : "躲到边上"),
                              #selector(toggleHideAll)))
        }
        menu.addItem(item("不用时自动躲到侧边", #selector(toggleAutoHide), on: stage.autoHide))
        let login = item(LoginItem.needsApproval ? "开机自动启动（需要在系统设置里允许）" : "开机自动启动",
                         #selector(toggleLoginItem), on: LoginItem.isOn)
        menu.addItem(login)
        if !stage.isConcealed { menu.addItem(item(many ? "全部回到屏幕中间" : "回到屏幕中间", #selector(recallAll))) }
        menu.addItem(.separator())

        menu.addItem(linksItem())
        menu.addItem(DPThemeStore.shared.menuItem(target: self, action: #selector(pickTheme(_:))))
        menu.addItem(item("界面样板…（新界面预览）", #selector(showDesignSample)))
        menu.addItem(.separator())
        menu.addItem(item("退出", #selector(quit)))
    }

    // MARK: 右键某一只（管它自己）

    private func petMenu(for a: PetController) -> NSMenu {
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
        mine("详情…", #selector(showPetDetail(_:)))
        m.addItem(.separator())
        mine("A · 大头Q版", #selector(styleChibi(_:)), on: a.style == .chibi)
        mine("B · 纸片人", #selector(stylePaper(_:)), on: a.style == .paper)
        m.addItem(.separator())
        mine("投喂 🍙", #selector(feedOne(_:)))
        mine(a.mode == .sleeping ? "叫醒它" : "哄它睡觉", #selector(toggleSleep(_:)))
        mine(a.isHidden ? "出来玩" : "躲到边上", #selector(toggleHide(_:)))
        mine("回到屏幕中间", #selector(recallOne(_:)))
        m.addItem(hideItem())
        if a.petID != nil {
            m.addItem(.separator())
            mine("收起（从桌面拿走）", #selector(putAway(_:))).isEnabled = stage.actors.count > 1
            mine("删除「\(a.name)」…", #selector(deletePetItem(_:)))
        }
        m.addItem(.separator())
        m.addItem(item("上传朋友照片…（新建一只）", #selector(uploadPhoto)))
        return m
    }

    private func item(_ title: String, _ sel: Selector, on: Bool = false) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: sel, keyEquivalent: "")
        i.target = self
        i.state = on ? .on : .off
        return i
    }

    private func infoItem(_ a: PetController) -> NSMenuItem {
        let mood = a.isConcealed ? "藏起来了" : a.isHidden ? "躲在边上" : (a.mode == .sleeping ? "睡觉中" : (a.hunger < 25 ? "饿了" : "开心"))
        let love = a.petID == nil ? "" : " · 亲密度 \(Int(a.stats.affection))"
        let i = NSMenuItem(title: "\(a.name) · 饱食度 \(Int(a.hunger))%\(love) · \(mood)", action: nil, keyEquivalent: "")
        i.isEnabled = false
        return i
    }

    // MARK: 上传 / 重新抠图

    @objc private func uploadPhoto() {
        NSApp.activate()
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.message = "选一张朋友的照片（人物清晰、脸朝前效果最好）"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        setPetsHidden(false)   // 要看新来的那只，先全部叫出来
        let speaker = stage.actors.last
        speaker?.say("正在抠图…", duration: 30)
        runMatting(url, speaker: speaker) { [weak self] a in
            guard let self else { return }
            let p = try self.store.createPet(name: PetStore.nextDefaultName(taken: self.store.listPets().map(\.name)),
                                             style: speaker?.style ?? .chibi,
                                             assets: a, algo: Matting.version, sourcePhoto: url)
            speaker?.say("新朋友来啦!", duration: 2)
            if let tuanzi = self.stage.actor(id: nil) { self.stage.remove(tuanzi) }   // 有了真的就不要默认团子了
            let new = self.put(p, dropIn: true)
            self.saveDesk()
            new.celebrate()
            new.say(a.hasFace ? "我来啦!" : "没找到脸，先用整个人啦", duration: 3.5)
            self.refreshUI()
        }
    }

    /// 抠图算法升级了而本机存有原图：后台重新抠。返回是否开始了重抠
    @discardableResult
    private func rematchIfOutdated(_ p: PetProfile) -> Bool {
        guard p.algo != Matting.version, let src = store.sourcePhotoURL(p.id) else { return false }
        let speaker = stage.actor(id: p.id)
        speaker?.say("抠图算法升级了，正在重新抠…", duration: 30)
        runMatting(src, speaker: speaker) { [weak self] a in
            guard let self else { return }
            try self.store.updateAssets(p.id, assets: a, algo: Matting.version)
            self.forgetImages(p.id)
            if let actor = self.stage.actor(id: p.id) {
                actor.setAssets(a)
                actor.say("换好新造型啦!")
            }
        }
        return true
    }

    private func runMatting(_ url: URL, speaker: PetController?,
                            then onSuccess: @escaping @MainActor (PetAssets) throws -> Void) {
        Task.detached(priority: .userInitiated) {
            let result = Result { try Matting.process(url: url) }
            await MainActor.run {
                switch result {
                case .success(let a):
                    do { try onSuccess(a) } catch { speaker?.say("保存失败: \(error.localizedDescription)", duration: 4) }
                case .failure(let e):
                    speaker?.say("抠图失败: \(e.localizedDescription)", duration: 4)
                }
            }
        }
    }

    // MARK: 桌面上放哪几只 / 删除

    @objc private func toggleOnDesk(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? UUID, let p = store.profile(id) else { return }
        if let a = stage.actor(id: id) {
            guard stage.actors.count > 1 else { return }
            takeOff(a)
        } else {
            putOnDesk(p)
            return
        }
        saveDesk()
    }

    /// 把一只收起来的放到桌面上（从屏幕上方掉下来）
    private func putOnDesk(_ p: PetProfile) {
        guard stage.actor(id: p.id) == nil else { return }
        setPetsHidden(false)
        let a = put(p, dropIn: true)
        if !rematchIfOutdated(p) { a.say("\(p.name)来啦!") }
        saveDesk()
    }

    @objc private func putAway(_ sender: NSMenuItem) {
        guard let a = actor(sender), stage.actors.count > 1 else { return }
        takeOff(a)
        saveDesk()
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
            alert.messageText = "删除「\(p.name)」？"
            alert.informativeText = "它的照片和素材会移到废纸篓，需要的话可以从废纸篓找回。"
            alert.addButton(withTitle: "删除")
            alert.addButton(withTitle: "取消")
            guard alert.runModal() == .alertFirstButtonReturn else { return }
        }
        do {
            try store.deletePet(id, toTrash: !isTestCopy)   // 测试副本的数据直接删，不往用户的废纸篓里塞
        } catch {
            (a ?? stage.actors.first)?.say("删除失败: \(error.localizedDescription)", duration: 4)
            return
        }
        if let a { stage.remove(a) }
        forgetImages(id)
        refillIfEmpty()
        saveDesk()
        refreshUI()
    }

    // MARK: 单只的操作

    private func actor(_ sender: NSMenuItem) -> PetController? { sender.representedObject as? PetController }

    private func setStyle(_ a: PetController, _ s: PetStyle) {
        a.setStyle(s)
        guard let id = a.petID, var p = store.profile(id) else { return }
        p.style = s
        try? store.saveProfile(p)
    }

    /// 换造型：桌面上的马上换；收起来的只改档案，下次放上桌面就是新造型
    private func setStyle(_ id: UUID, _ s: PetStyle) {
        if let a = actor(for: id) { setStyle(a, s); return }
        guard var p = store.profile(id), p.style != s else { return }
        p.style = s
        try? store.saveProfile(p)
    }

    @objc private func styleChibi(_ sender: NSMenuItem) { if let a = actor(sender) { setStyle(a, .chibi) } }
    @objc private func stylePaper(_ sender: NSMenuItem) { if let a = actor(sender) { setStyle(a, .paper) } }
    @objc private func feedOne(_ sender: NSMenuItem) { stage.spawnFood(near: actor(sender)) }
    @objc private func toggleSleep(_ sender: NSMenuItem) { actor(sender)?.toggleSleep() }
    @objc private func toggleHide(_ sender: NSMenuItem) { actor(sender)?.toggleHide() }
    @objc private func recallOne(_ sender: NSMenuItem) {
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        actor(sender)?.recall(to: CGPoint(x: vf.midX, y: vf.maxY - 220))
    }

    // MARK: 全体的操作

    @objc private func feedAny() { stage.spawnFood() }
    @objc private func toggleHideAll() { stage.toggleHideAll() }
    @objc private func recallAll() { stage.recallAll() }

    // MARK: 隐藏（整个从桌面上消失，只剩菜单栏图标）

    /// 「隐藏桌宠 / 显示桌宠」菜单项，带上全局快捷键的提示
    private func hideItem() -> NSMenuItem {
        let many = stage.actors.count > 1
        let title = stage.isConcealed ? (many ? "显示全部桌宠" : "显示桌宠") : (many ? "隐藏全部桌宠" : "隐藏桌宠")
        let i = item(title, #selector(togglePetsHidden))
        if let k = hideKey {
            i.keyEquivalent = k.keyEquivalent
            i.keyEquivalentModifierMask = k.modifierMask
        }
        return i
    }

    @objc private func togglePetsHidden() { setPetsHidden(!stage.isConcealed) }

    private func setPetsHidden(_ on: Bool) {
        guard on != stage.isConcealed else { return }
        if on { saveAllStats() }
        stage.setConcealed(on)
        settings.petsHidden = on
        saveSettings()
        updateStatusIcon()
        refreshUI()
        if !on { stage.actors.randomElement()?.say(["我在这儿~", "躲猫猫结束!", "想我了吗"].randomElement()!) }
    }

    /// 隐藏时菜单栏图标变淡，提示「桌宠在这里，点开能叫出来」
    private func updateStatusIcon() {
        guard let b = statusItem?.button else { return }
        b.appearsDisabled = stage.isConcealed
        let key = hideKey == nil ? "" : "（⌃⌥P）"
        b.toolTip = stage.isConcealed ? "桌宠藏起来了，点这里可以叫出来\(key)" : "DeskPet\(key.isEmpty ? "" : " · ⌃⌥P 隐藏桌宠")"
    }

    @objc private func toggleAutoHide() {
        stage.autoHide.toggle()
        settings.autoHide = stage.autoHide
        saveSettings()
        for a in stage.actors { a.noteInteraction() }
        stage.actors.first?.say(stage.autoHide ? "好~ 不理我我就去边上待着" : "那我就一直陪着你")
    }

    @objc private func toggleLoginItem() {
        guard LoginItem.available else {
            alert("现在不是从 DeskPet.app 启动的", "请先运行 ./build_app.sh，再打开 build/DeskPet.app，然后再开这个选项。")
            return
        }
        if LoginItem.needsApproval { LoginItem.openSystemSettings(); return }
        do {
            try LoginItem.set(!LoginItem.isOn)
            if LoginItem.needsApproval { LoginItem.openSystemSettings() }
        } catch {
            alert("没能修改开机启动", error.localizedDescription)
        }
    }

    private func alert(_ title: String, _ text: String) {
        NSApp.activate()
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        a.runModal()
    }

    @objc private func toggleSensor(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String else { return }
        let on = !sensors.isEnabled(id)
        sensors.setEnabled(id, on)
        settings.disabledSensors.removeAll { $0 == id }
        if !on { settings.disabledSensors.append(id) }
        saveSettings()
    }

    private func saveSettings() {
        do { try store.saveSettings(settings) } catch { NSLog("DeskPet 保存设置失败: \(error)") }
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
            a.say("换成「\(t.name)」风格啦~")
        }
    }

    @objc private func showDesignSample() { DesignSampleWindow.show(pets: petInfos()) }

    /// 默认团子（没上传照片时那只）在界面里的 id：固定的，面板刷新时选中状态不会丢
    static let defaultPetID = UUID(uuidString: "00000000-0000-0000-0000-00000000D0D0")!

    private func actor(for id: UUID) -> PetController? {
        stage.actor(id: id == Self.defaultPetID ? nil : id)
    }

    /// 给界面用的桌宠列表：桌面上的在前，收起来的在后
    func petInfos() -> [DPPetInfo] {
        let profiles = store.listPets()
        var out = stage.actors.map { a in
            let s = a.stats
            return DPPetInfo(id: a.petID ?? Self.defaultPetID, name: a.name, head: a.headImage, hunger: a.hunger,
                             affection: s.affection,
                             status: stage.isConcealed ? .hidden : a.mode == .sleeping ? .sleeping : a.isHidden ? .docked : .onDesk,
                             isDefault: a.petID == nil, isChibi: a.style == .chibi,
                             timesPetted: s.timesPetted, foodsEaten: s.foodsEaten, filesEaten: s.filesEaten,
                             createdAt: profiles.first { $0.id == a.petID }?.createdAt)
        }
        for p in profiles where stage.actor(id: p.id) == nil {
            let s = (store.loadStats(p.id) ?? PetStats()).caughtUp(to: Date())
            out.append(DPPetInfo(id: p.id, name: p.name, head: head(p), hunger: s.hunger,
                                 affection: s.affection, status: .stored, isChibi: p.style == .chibi,
                                 timesPetted: s.timesPetted, foodsEaten: s.foodsEaten, filesEaten: s.filesEaten,
                                 createdAt: p.createdAt))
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
    func portrait(_ id: UUID, chibi: Bool) -> CGImage? {
        let key = "\(id.uuidString)-\(chibi ? "A" : "B")"
        if let img = portraitCache[key] { return img }
        let assets: PetAssets?
        if id == Self.defaultPetID { assets = DefaultPet.make() } else { assets = store.profile(id).flatMap { store.loadAssets($0) } }
        guard let assets, let img = Portrait.render(assets, style: chibi ? .chibi : .paper) else { return nil }
        portraitCache[key] = img
        return img
    }

    /// 素材换了 / 删掉了：缓存的头像和全身照作废
    private func forgetImages(_ id: UUID) {
        headCache[id] = nil
        portraitCache = portraitCache.filter { !$0.key.hasPrefix(id.uuidString) }
    }

    // MARK: 菜单栏面板

    /// 左键：开 / 关面板；右键（或按住 ⌃ 点）：完整菜单
    @objc private func statusClicked() {
        let e = NSApp.currentEvent
        if e?.type == .rightMouseUp || e?.modifierFlags.contains(.control) == true {
            panelWindow.close()
            statusItem.menu = classicMenu      // 临时挂上菜单再点一下，菜单关掉后拿下来（不然左键也会弹菜单）
            statusItem.button?.performClick(nil)
            return
        }
        if panelWindow.isShown { panelWindow.close() } else if !panelWindow.justAutoClosed { showPanel() }
    }

    func menuDidClose(_ menu: NSMenu) {
        if menu === classicMenu { statusItem.menu = nil }
    }

    func showPanel() {
        guard let b = statusItem.button else { return }
        refreshPanel()
        panelWindow.show(below: b, focus: !isTestCopy)
        // 开着的时候每半秒刷新一次（属性条、睡没睡、躲没躲）
        panelRefresh?.invalidate()
        let t = Timer(timeInterval: 0.5, repeats: true) { _ in MainActor.assumeIsolated { self.refreshPanel() } }
        RunLoop.main.add(t, forMode: .common)
        panelRefresh = t
    }

    private func refreshPanel() {
        panelModel.update(pets: petInfos(), concealed: stage.isConcealed)
    }

    /// 面板上点了什么。会让人去看桌面的（投喂、叫回来、放上桌面……）做完就收起面板；哄睡、换造型这类留着看结果
    func perform(_ action: DPPetAction) {
        switch action {
        case .feed(let id):
            panelWindow.close()
            stage.spawnFood(near: actor(for: id))
        case .toggleSleep(let id):
            actor(for: id)?.toggleSleep()
        case .recall(let id):
            panelWindow.close()
            let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            actor(for: id)?.recall(to: CGPoint(x: vf.midX, y: vf.maxY - 220))
        case .putOnDesk(let id):
            panelWindow.close()
            if let p = store.profile(id) { putOnDesk(p) }
        case .putAway(let id):
            if let a = actor(for: id), stage.actors.count > 1 { takeOff(a); saveDesk() }
        case .setChibi(let id, let chibi):
            setStyle(id, chibi ? .chibi : .paper)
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
            togglePetsHidden()
        case .newPet:
            panelWindow.close()
            uploadPhoto()
        case .settings:
            settingsMenu().popUp(positioning: nil, at: NSEvent.mouseLocation, in: nil)
        }
        refreshUI()
    }

    // MARK: 我的桌宠

    @objc private func showPetsItem() { showPets(open: nil) }
    @objc private func showPetDetail(_ sender: NSMenuItem) {
        guard let a = actor(sender) else { return }
        showPets(open: a.petID ?? Self.defaultPetID)
    }

    private func showPets(open id: UUID?) {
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
    private func refreshUI() {
        if panelWindow?.isShown == true { refreshPanel() }
        if petsWindow?.isShown == true { refreshPets() }
    }

    /// 改名：存档案，桌面上的那只用新名字说一句
    private func rename(_ id: UUID, to name: String) {
        guard var p = store.profile(id), p.name != name else { return }
        p.name = name
        do { try store.saveProfile(p) } catch {
            alert("没能改名", error.localizedDescription)
            return
        }
        if let a = stage.actor(id: id) {
            a.name = name
            if !stage.isConcealed { a.say("以后叫我「\(name)」啦~") }
        }
    }

    /// 齿轮弹出的菜单：不常用的设置（1.4 做设置页后挪过去）
    private func settingsMenu() -> NSMenu {
        let m = NSMenu()
        m.addItem(DPThemeStore.shared.menuItem(target: self, action: #selector(pickTheme(_:))))
        m.addItem(linksItem())
        m.addItem(.separator())
        m.addItem(item("不用时自动躲到侧边", #selector(toggleAutoHide), on: stage.autoHide))
        m.addItem(item(LoginItem.needsApproval ? "开机自动启动（需要在系统设置里允许）" : "开机自动启动",
                       #selector(toggleLoginItem), on: LoginItem.isOn))
        m.addItem(.separator())
        m.addItem(item("界面样板…", #selector(showDesignSample)))
        m.addItem(.separator())
        m.addItem(item("退出 DeskPet", #selector(quit)))
        return m
    }

    private func linksItem() -> NSMenuItem {
        let links = NSMenu()
        for s in sensors.sensors {
            let i = item(s.title, #selector(toggleSensor(_:)), on: sensors.isEnabled(s.id))
            i.representedObject = s.id
            if let why = s.permission { i.toolTip = why }
            links.addItem(i)
        }
        let linksItem = NSMenuItem(title: "电脑联动", action: nil, keyEquivalent: "")
        linksItem.submenu = links
        return linksItem
    }
}
