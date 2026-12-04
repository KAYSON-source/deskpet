import AppKit
import PetCore
import PetStudio
import PetStage

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var statusItem: NSStatusItem!
    private var pet: PetController!

    func applicationDidFinishLaunching(_ notification: Notification) {
        let saved = Storage.loadAssets()
        pet = PetController(assets: saved ?? DefaultPet.make(), style: Storage.loadConfig().style)
        pet.menuProvider = { [weak self] in self?.makeMenu() ?? NSMenu() }
        pet.autoHide = Storage.loadConfig().autoHide ?? true

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.title = "🐾"
        let m = NSMenu()
        m.delegate = self
        statusItem.menu = m

        pet.start()
        if saved == nil {
            pet.say("嗨! 点菜单栏的 🐾\n上传朋友的照片吧", duration: 7)
        } else if Storage.loadConfig().algo != Matting.version,
                  FileManager.default.fileExists(atPath: Storage.sourceURL.path) {
            pet.say("抠图算法升级了，正在重新抠…", duration: 30)
            runMatting(Storage.sourceURL)
        } else {
            pet.say("我回来啦~")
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
        let info = NSMenuItem(title: "饱食度 \(Int(pet.hunger))%  ·  \(mood)", action: nil, keyEquivalent: "")
        info.isEnabled = false
        m.addItem(info)
        m.addItem(.separator())
        m.addItem(item("上传朋友照片…", #selector(uploadPhoto)))
        m.addItem(item("恢复默认形象", #selector(resetDefault)))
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
        m.addItem(item("退出", #selector(quit)))
    }

    @objc private func uploadPhoto() {
        NSApp.activate()
        let p = NSOpenPanel()
        p.allowedContentTypes = [.image]
        p.allowsMultipleSelection = false
        p.message = "选一张朋友的照片（人物清晰、脸朝前效果最好）"
        guard p.runModal() == .OK, let url = p.url else { return }
        pet.say("正在抠图…", duration: 30)
        Storage.saveSource(url)
        runMatting(Storage.sourceURL)
    }

    private func runMatting(_ url: URL) {
        Task.detached(priority: .userInitiated) {
            let result = Result { try Matting.process(url: url) }
            await MainActor.run { self.finishUpload(result) }
        }
    }

    private func finishUpload(_ result: Result<PetAssets, Error>) {
        switch result {
        case .success(let a):
            Storage.saveAssets(a, algo: Matting.version)
            pet.setAssets(a)
            pet.celebrate()
            pet.say(a.hasFace ? "我来啦!" : "没找到脸，先用整个人啦", duration: 3.5)
        case .failure(let e):
            pet.say("抠图失败: \(e.localizedDescription)", duration: 4)
        }
    }

    @objc private func resetDefault() {
        Storage.clearAssets()
        pet.setAssets(DefaultPet.make())
        pet.say("变回团子啦")
    }

    @objc private func styleChibi() { pet.setStyle(.chibi) }
    @objc private func stylePaper() { pet.setStyle(.paper) }
    @objc private func feed() { pet.spawnFood() }
    @objc private func toggleSleep() { pet.toggleSleep() }
    @objc private func recall() { pet.recall() }
    @objc private func toggleHide() { pet.toggleHide() }
    @objc private func toggleAutoHide() {
        pet.autoHide.toggle()
        var c = Storage.loadConfig(); c.autoHide = pet.autoHide; Storage.saveConfig(c)
        pet.noteInteraction()
        pet.say(pet.autoHide ? "好~ 不理我我就去边上待着" : "那我就一直陪着你")
    }
    @objc private func quit() { NSApp.terminate(nil) }
}
