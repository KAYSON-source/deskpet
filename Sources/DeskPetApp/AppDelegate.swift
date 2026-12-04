import AppKit
import PetCore
import PetStudio
import PetStage
import PetSensors

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var statusItem: NSStatusItem!
    private var pet: PetController!
    private let store = PetStore(root: PetStore.defaultRoot())
    private var settings = AppSettings()
    private let bus = EventBus()
    private var sensors: SensorHub!
    /// 当前在桌面上的那只；nil = 还没有上传过照片，显示默认团子
    private var active: PetProfile?

    func applicationDidFinishLaunching(_ notification: Notification) {
        do { try store.migrateLegacyIfNeeded() } catch { NSLog("DeskPet 迁移旧数据失败: \(error)") }
        settings = store.loadSettings()
        let pets = store.listPets()
        active = pets.first { $0.id == settings.activePetID } ?? pets.first
        let assets = active.flatMap { store.loadAssets($0) } ?? DefaultPet.make()

        pet = PetController(assets: assets, style: active?.style ?? .chibi)
        pet.menuProvider = { [weak self] in self?.makeMenu() ?? NSMenu() }
        pet.autoHide = settings.autoHide

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.title = "🐾"
        let m = NSMenu()
        m.delegate = self
        statusItem.menu = m

        pet.start()
        bus.subscribe { [weak self] e in self?.pet.handle(e) }
        sensors = SensorHub.standard(bus: bus)
        sensors.start(disabled: settings.disabledSensors)
        if let p = active {
            if !rematchIfOutdated(p) { pet.say("我回来啦~") }
        } else {
            pet.say("嗨! 点菜单栏的 🐾\n上传朋友的照片吧", duration: 7)
        }
    }

    // MARK: 菜单（菜单栏 🐾 和右键桌宠共用）

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        fill(menu)
    }

    private func makeMenu() -> NSMenu {
        let m = NSMenu()
        fill(m)
        return m
    }

    private func fill(_ m: NSMenu) {
        func item(_ title: String, _ sel: Selector, on: Bool = false) -> NSMenuItem {
            let i = NSMenuItem(title: title, action: sel, keyEquivalent: "")
            i.target = self
            i.state = on ? .on : .off
            return i
        }
        let mood = pet.isHidden ? "躲起来了" : (pet.mode == .sleeping ? "睡觉中" : (pet.hunger < 25 ? "饿了" : "开心"))
        let name = active?.name ?? "团子"
        let info = NSMenuItem(title: "\(name) · 饱食度 \(Int(pet.hunger))% · \(mood)", action: nil, keyEquivalent: "")
        info.isEnabled = false
        m.addItem(info)
        m.addItem(.separator())

        m.addItem(item("上传朋友照片…（新建一只）", #selector(uploadPhoto)))
        let pets = store.listPets()
        if !pets.isEmpty {
            let sub = NSMenu()
            for p in pets {
                let i = item(p.name, #selector(switchPet(_:)), on: p.id == active?.id)
                i.representedObject = p.id
                sub.addItem(i)
            }
            let switcher = NSMenuItem(title: "切换桌宠", action: nil, keyEquivalent: "")
            switcher.submenu = sub
            m.addItem(switcher)
        }
        if let a = active { m.addItem(item("删除「\(a.name)」…", #selector(deleteActive))) }
        m.addItem(.separator())

        m.addItem(item("A · 大头Q版", #selector(styleChibi), on: pet.style == .chibi))
        m.addItem(item("B · 纸片人", #selector(stylePaper), on: pet.style == .paper))
        m.addItem(.separator())
        m.addItem(item("投喂 🍙", #selector(feed)))
        m.addItem(item(pet.mode == .sleeping ? "叫醒它" : "哄它睡觉", #selector(toggleSleep)))
        m.addItem(item(pet.isHidden ? "出来玩" : "躲到边上", #selector(toggleHide)))
        m.addItem(item("不用时自动躲到侧边", #selector(toggleAutoHide), on: pet.autoHide))
        m.addItem(item("回到屏幕中间", #selector(recall)))
        m.addItem(.separator())

        let links = NSMenu()
        for s in sensors.sensors {
            let i = item(s.title, #selector(toggleSensor(_:)), on: sensors.isEnabled(s.id))
            i.representedObject = s.id
            if let why = s.permission { i.toolTip = why }
            links.addItem(i)
        }
        let linksItem = NSMenuItem(title: "电脑联动", action: nil, keyEquivalent: "")
        linksItem.submenu = links
        m.addItem(linksItem)
        m.addItem(.separator())
        m.addItem(item("退出", #selector(quit)))
    }

    // MARK: 上传 / 重新抠图

    @objc private func uploadPhoto() {
        NSApp.activate()
        let p = NSOpenPanel()
        p.allowedContentTypes = [.image]
        p.allowsMultipleSelection = false
        p.message = "选一张朋友的照片（人物清晰、脸朝前效果最好）"
        guard p.runModal() == .OK, let url = p.url else { return }
        pet.say("正在抠图…", duration: 30)
        runMatting(url) { [weak self] a in
            guard let self else { return }
            let p = try self.store.createPet(name: "桌宠 \(self.store.listPets().count + 1)", style: self.pet.style,
                                             assets: a, algo: Matting.version, sourcePhoto: url)
            self.activate(p, assets: a)
            self.pet.celebrate()
            self.pet.say(a.hasFace ? "我来啦!" : "没找到脸，先用整个人啦", duration: 3.5)
        }
    }

    /// 抠图算法升级了而本机存有原图：后台重新抠。返回是否开始了重抠
    @discardableResult
    private func rematchIfOutdated(_ p: PetProfile) -> Bool {
        guard p.algo != Matting.version, let src = store.sourcePhotoURL(p.id) else { return false }
        pet.say("抠图算法升级了，正在重新抠…", duration: 30)
        runMatting(src) { [weak self] a in
            guard let self else { return }
            let updated = try self.store.updateAssets(p.id, assets: a, algo: Matting.version)
            if self.active?.id == p.id {
                self.active = updated
                self.pet.setAssets(a)
                self.pet.say("换好新造型啦!")
            }
        }
        return true
    }

    private func runMatting(_ url: URL, then onSuccess: @escaping @MainActor (PetAssets) throws -> Void) {
        Task.detached(priority: .userInitiated) {
            let result = Result { try Matting.process(url: url) }
            await MainActor.run {
                switch result {
                case .success(let a):
                    do { try onSuccess(a) } catch { self.pet.say("保存失败: \(error.localizedDescription)", duration: 4) }
                case .failure(let e):
                    self.pet.say("抠图失败: \(e.localizedDescription)", duration: 4)
                }
            }
        }
    }

    // MARK: 多桌宠

    private func activate(_ p: PetProfile?, assets: PetAssets? = nil) {
        active = p
        settings.activePetID = p?.id
        saveSettings()
        let a = assets ?? p.flatMap { store.loadAssets($0) } ?? DefaultPet.make()
        pet.setAssets(a)
        pet.setStyle(p?.style ?? .chibi)
    }

    @objc private func switchPet(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? UUID, id != active?.id, let p = store.profile(id) else { return }
        activate(p)
        pet.noteInteraction()
        if !rematchIfOutdated(p) { pet.say("换\(p.name)上场啦!") }
    }

    @objc private func deleteActive() {
        guard let p = active else { return }
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = "删除「\(p.name)」？"
        alert.informativeText = "它的照片和素材会移到废纸篓，需要的话可以从废纸篓找回。"
        alert.addButton(withTitle: "删除")
        alert.addButton(withTitle: "取消")
        guard alert.runModal() == .alertFirstButtonReturn else { return }
        do {
            try store.deletePet(p.id)
        } catch {
            pet.say("删除失败: \(error.localizedDescription)", duration: 4)
            return
        }
        settings = store.loadSettings()
        activate(store.listPets().first)
        pet.say(active == nil ? "变回团子啦" : "换\(active!.name)上场啦")
    }

    // MARK: 其它

    private func setStyle(_ s: PetStyle) {
        pet.setStyle(s)
        guard var p = active else { return }
        p.style = s
        try? store.saveProfile(p)
        active = p
    }

    private func saveSettings() {
        do { try store.saveSettings(settings) } catch { NSLog("DeskPet 保存设置失败: \(error)") }
    }

    @objc private func styleChibi() { setStyle(.chibi) }
    @objc private func stylePaper() { setStyle(.paper) }
    @objc private func feed() { pet.spawnFood() }
    @objc private func toggleSleep() { pet.toggleSleep() }
    @objc private func recall() { pet.recall() }
    @objc private func toggleHide() { pet.toggleHide() }
    @objc private func toggleAutoHide() {
        pet.autoHide.toggle()
        settings.autoHide = pet.autoHide
        saveSettings()
        pet.noteInteraction()
        pet.say(pet.autoHide ? "好~ 不理我我就去边上待着" : "那我就一直陪着你")
    }
    @objc private func toggleSensor(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String else { return }
        let on = !sensors.isEnabled(id)
        sensors.setEnabled(id, on)
        settings.disabledSensors.removeAll { $0 == id }
        if !on { settings.disabledSensors.append(id) }
        saveSettings()
    }
    @objc private func quit() { NSApp.terminate(nil) }
}
