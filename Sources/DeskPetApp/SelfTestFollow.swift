import AppKit
import ImageIO
import PetCore
import PetStage
import PetUI

/// `Tufty --self-test-follow [--phase 2] [--shots <目录>]`：鼠标跟班的开关和入口（6.3）。
///
/// 第 1 步：右键「当鼠标跟班」打开 → 从桌面上的位置跑到指针旁 → 气泡、投喂、联动、全屏、开会、隐藏全部、
/// 换造型、大小、面板和详情页 → 右键别的桌宠换人 → 面板上换回来，开着跟班退出。
/// 第 2 步（重新启动以后）：还是它当跟班 → 菜单栏「不要跟班」关掉，落回桌面 → 收起跟班的那只，跟班也没了。
///
/// 菜单项都是读出来直接调它的动作，不模拟点击；指针是编好的路线（App 一启动就换上，不会跟着你的真鼠标跑）。
/// 只能在数据副本上跑
@MainActor final class FollowSelfTest {
    private let app: AppDelegate
    private let phase: Int
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0

    init(app: AppDelegate, phase: Int, shotsDir: String?) {
        self.app = app
        self.phase = phase
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-follow")
            exit(2)
        }
        // 全屏由下面的脚本控制，避免真实前台窗口干扰联动及重启检查。
        app.stage.testFullscreen = false
        app.stage.checkFullscreenNow()
        SelfTestWatchdog.arm("follow", seconds: 200)
        Task { @MainActor in
            await wait(1800)
            if phase == 1 { await runFirst() } else { await runAfterRestart() }
            print("\n自测结束（第 \(phase) 步）：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    // MARK: 工具

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }
    private func wait(_ ms: Int) async { try? await Task.sleep(for: .milliseconds(ms)) }
    private var now: Double { CACurrentMediaTime() }
    private var stage: Stage { app.stage }
    private var ptr: ScriptedPointer? { stage.tagalongPointer?() as? ScriptedPointer }

    private func window(_ n: Int) -> NSWindow? { NSApp.windows.first { $0.windowNumber == n } }
    private func deskVisible(_ a: PetController) -> Bool { window(a.windowNumber)?.isVisible ?? false }

    /// 菜单里按标题找一项（子菜单里也找）
    private func find(_ m: NSMenu, _ title: String, prefix: Bool = false) -> (NSMenu, Int)? {
        for (i, it) in m.items.enumerated() {
            if prefix ? it.title.hasPrefix(title) : it.title == title { return (m, i) }
            if let sub = it.submenu, let r = find(sub, title, prefix: prefix) { return r }
        }
        return nil
    }

    /// 直接调菜单项的动作（不模拟点击）
    @discardableResult
    private func pick(_ m: NSMenu, _ title: String) -> Bool {
        guard let (menu, i) = find(m, title), menu.items[i].isEnabled else { return false }
        menu.performActionForItem(at: i)
        return true
    }

    private var statusMenu: NSMenu {
        app.menuNeedsUpdate(app.classicMenu)
        return app.classicMenu
    }

    private func notStealing(_ what: String) {
        let t = stage.tagalong
        check("\(what)：没抢焦点", !NSApp.isActive && t.map { $0.clickThrough && !$0.isKeyWindow } != false)
    }

    /// 只截跟班那一个窗口，裁出跟班（和气泡）那一块
    private func shot(_ name: String) {
        guard let dir = shotsDir, let t = stage.tagalong else { return }
        shotIndex += 1
        let path = "\(dir)/f\(phase)-\(String(format: "%02d", shotIndex))-\(name).png"
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(t.windowNumber)", path]
        try? p.run()
        p.waitUntilExit()
        let url = URL(fileURLWithPath: path)
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil),
              let img = CGImageSourceCreateImageAtIndex(src, 0, nil) else { return }
        let k = CGFloat(img.width) / t.windowFrame.width
        let r = t.contentRectInWindow.insetBy(dx: -30, dy: -12).intersection(CGRect(origin: .zero, size: t.windowFrame.size))
        let crop = CGRect(x: r.minX * k, y: (t.windowFrame.height - r.maxY) * k, width: r.width * k, height: r.height * k).integral
        guard let out = img.cropping(to: crop),
              let dst = CGImageDestinationCreateWithURL(url as CFURL, "public.png" as CFString, 1, nil) else { return }
        CGImageDestinationAddImage(dst, out, nil)
        CGImageDestinationFinalize(dst)
    }

    private func viewShot(_ v: NSView?, _ name: String) {
        guard let dir = shotsDir, let v, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return }
        v.cacheDisplay(in: v.bounds, to: rep)
        shotIndex += 1
        try? rep.representation(using: .png, properties: [:])?
            .write(to: URL(fileURLWithPath: "\(dir)/f\(phase)-\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    private func panelShot(_ name: String, select id: UUID?) async {
        app.showPanel()
        if let id { app.panelModel.select(id) }
        await wait(700)
        defer { app.panelWindow.close() }
        guard let dir = shotsDir else { return }
        shotIndex += 1
        try? app.panelWindow.render()?.representation(using: .png, properties: [:])?
            .write(to: URL(fileURLWithPath: "\(dir)/f\(phase)-\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    /// 箭头（指针图形）占的那块：尖在左上角
    private func arrow(_ tip: CGPoint) -> CGRect { CGRect(x: tip.x, y: tip.y - 24, width: 17, height: 24) }

    private func bubbleClear(_ tip: CGPoint, _ what: String) {
        guard let t = stage.tagalong, let b = t.bubbleFrame else { check("\(what)：冒了气泡", false); return }
        let area = NSScreen.screens.map(\.visibleFrame).first { $0.contains(t.feet) } ?? .null
        check("\(what)：气泡没挡住箭头", !b.intersects(arrow(tip)), "bubble=\(b) tip=\(tip)")
        check("\(what)：气泡在屏幕里", area.insetBy(dx: -1, dy: -1).contains(b), "bubble=\(b) area=\(area)")
    }

    private func waitLanded(_ a: PetController) async {
        for _ in 0..<50 where a.mode == .falling { await wait(100) }
        await wait(300)
    }

    // MARK: 第 1 步

    private func runFirst() async {
        guard let ptr else { check("自测指针已经换上", false); return }
        // 桌面上至少两只（换人、联动不派跟班要用）
        for p in app.store.listPets() where stage.actor(id: p.id) == nil && stage.actors.count < 3 { app.putOnDesk(p) }
        await wait(2500)
        let pets = stage.actors.filter { $0.petID != nil }
        guard pets.count >= 2 else { check("数据副本里至少有两只桌宠", false); return }
        let pet = pets[0]
        var other = pets[1]
        let otherID = other.petID
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        let c = CGPoint(x: vf.midX, y: vf.midY + 100)
        ptr.hold(c)
        check("一开始没有跟班", stage.follower == nil && stage.tagalong == nil && !app.store.loadSettings().tagalongOn)

        section("打开：右键「当鼠标跟班」")
        let menu = app.petMenu(for: pet)
        check("右键菜单里有「当鼠标跟班」", find(menu, "当鼠标跟班") != nil)
        check("还没有跟班：没有「让…回到桌面」", find(menu, "让「", prefix: true) == nil)
        let deskFeet = pet.feet
        pick(menu, "当鼠标跟班")
        guard let t = stage.tagalong else { check("跟班出来了", false); return }
        check("它当跟班了", stage.follower === pet && pet.isFollowing && t.petID == pet.petID)
        check("从桌面上它站的地方出发", hypot(t.feet.x - deskFeet.x, t.feet.y - deskFeet.y) < 1, "\(t.feet) vs \(deskFeet)")
        check("桌面上的它收起来了", !deskVisible(pet))
        check("跟班大小：桌宠的 35%", abs(t.scale - CGFloat(stage.petScale) * 0.35) < 0.001)
        shot("中")
        await wait(200)
        check("跑向指针（不是一下子出现）", t.motion.pose == .run || t.motion.pose == .dash, "\(t.motion.pose)")
        shot("出发")
        await wait(2600)
        check("跑到了：坐在指针旁边", t.motion.pose == .sit && t.feet == t.motion.spot(for: c), "\(t.motion.pose) \(t.feet)")
        check("打了声招呼（气泡在跟班这边）", ["我跟着你!", "出发~", "带上我!", "跟紧啦~"].contains { t.lastSaid.contains($0) },
              t.lastSaid)
        let saved = app.store.loadSettings()
        check("存下来了：开着、是它", saved.tagalongOn && saved.tagalongID == pet.petID)
        let sm = statusMenu
        check("菜单栏：「鼠标跟班：\(pet.name)」", find(sm, "鼠标跟班：\(pet.name)") != nil)
        check("菜单栏第一行：当跟班中", sm.items.contains { $0.title.hasPrefix(pet.name) && $0.title.hasSuffix("当跟班中") })
        check("界面状态：当跟班中", app.petInfos().first { $0.id == pet.petID }?.status == .following)
        notStealing("打开")

        section("气泡")
        pet.say("气泡跟着跟班走", flavored: false)
        await wait(100)
        check("桌面上那只说的话冒在跟班旁边", t.lastSaid == "气泡跟着跟班走")
        bubbleClear(c, "坐着")
        shot("气泡")
        let s0 = now
        ptr.path = { n in CGPoint(x: c.x + CGFloat(n - s0) * 300, y: c.y - CGFloat(n - s0) * 40) }
        let b0 = t.bubbleFrame
        await wait(600)
        check("跑起来气泡跟着走", (t.bubbleFrame?.minX ?? 0) > (b0?.minX ?? 0) + 60, "\(String(describing: b0)) → \(String(describing: t.bubbleFrame))")
        bubbleClear(ptr.path(now), "跑着")
        let edge = CGPoint(x: vf.maxX - 30, y: vf.midY)
        ptr.hold(edge)
        await wait(1800)
        pet.say("靠右边也不出屏幕，也不挡箭头", flavored: false)
        await wait(100)
        check("靠右边：跟班换到左边", t.motion.side.x == -1)
        bubbleClear(edge, "靠右边")
        shot("靠右边的气泡")
        ptr.hold(c)
        await wait(3200)

        section("投喂")
        var st = pet.stats
        st.hunger = 30
        pet.stats = st
        let eaten = pet.stats.foodsEaten, puffs = t.particlesSpawned, said = t.lastSaid
        stage.spawnFood(near: pet)
        await wait(400)
        check("直接喂到嘴里：地上不掉食物", stage.foodCount == 0)
        check("吃到了、饱了一些", pet.stats.foodsEaten == eaten + 1 && pet.hunger > 30, "吃了 \(pet.stats.foodsEaten - eaten) 份，饱食度 \(Int(pet.hunger))")
        check("开心的话和小 emoji 冒在跟班身上", t.lastSaid != said || t.particlesSpawned > puffs, "\(t.lastSaid)")
        shot("投喂")
        await wait(1500)

        section("电脑联动")
        stage.resetLinkCooldowns()
        stage.dispatch(.screenshot, force: true)
        check("桌面上还有别的：派别的去，不派跟班", !stage.lastDispatch.isEmpty && !stage.lastDispatch.contains { $0.0 === pet })
        // 只剩跟班一只：在它旁边说一声
        let others = stage.actors.filter { $0 !== pet }
        let otherProfiles = others.compactMap { $0.petID.flatMap(app.store.profile) }
        for o in others { stage.remove(o) }
        await wait(300)
        stage.resetLinkCooldowns()
        stage.dispatch(.downloaded(name: "报告.pdf", path: "/nonexistent/报告.pdf"), force: true)
        await wait(100)
        check("只剩跟班：在指针旁边说一声", stage.lastDispatch.first?.0 === pet && t.lastSaid == "「报告.pdf」下载好了", t.lastSaid)
        check("没跑去取快递（桌面上看不见它）", !pet.isFetching)
        shot("下载好了")
        stage.resetLinkCooldowns()
        stage.dispatch(.typingStarted, force: true)
        await wait(100)
        check("打字这类不说（太吵）", t.lastSaid == "「报告.pdf」下载好了")
        for p in otherProfiles { app.putOnDesk(p) }
        await wait(2500)
        check("别的放回桌面了", stage.actors.count == others.count + 1)
        // 放回来的是新的一份（PetController 重新建的）
        guard let again = stage.actors.first(where: { $0.petID == otherID }) else { check("找到放回来的那只", false); return }
        other = again

        section("全屏")
        stage.testFullscreen = true
        stage.checkFullscreenNow()
        await wait(200)
        check("全屏：跟班先不跟", !t.shown && !(window(t.windowNumber)?.isVisible ?? false))
        stage.quietInFullscreen = false
        stage.checkFullscreenNow()
        check("「全屏时安静」关着也不跟（跟班挡画面）", !t.shown)
        stage.quietInFullscreen = true
        stage.testFullscreen = false
        stage.checkFullscreenNow()
        await wait(400)
        check("退出全屏：回来", t.shown)
        notStealing("全屏")

        section("开视频会议")
        stage.dispatch(.meetingStarted("Zoom"), force: true)
        await wait(200)
        check("开会：跟班先不跟（可能在共享屏幕）", !t.shown)
        stage.dispatch(.meetingEnded, force: true)
        await wait(300)
        check("开完会：回来", t.shown)

        section("隐藏全部桌宠")
        app.setPetsHidden(true)
        await wait(300)
        check("跟班也藏起来", !t.shown && !(window(t.windowNumber)?.isVisible ?? false))
        app.setPetsHidden(false)
        await wait(500)
        check("显示：跟班回来", t.shown)
        check("显示：当跟班的那只还是不在桌面上", !deskVisible(pet))
        check("显示：别的都在桌面上", stage.actors.filter { $0 !== pet }.allSatisfy(deskVisible))
        notStealing("隐藏又显示")

        section("换造型、大小")
        let style0 = pet.style
        app.perform(.setStyle(pet.petID!, style0 == .cat ? .hoodie : .cat))
        await wait(800)
        check("换造型：跟班跟着换", t.shown && pet.style != style0)
        shot("换造型")
        app.perform(.setStyle(pet.petID!, style0))
        app.performSetting(.setTagalongSize(.small))
        await wait(500)
        check("小：桌宠的 25%", abs(t.scale - CGFloat(stage.petScale) * 0.25) < 0.001 && app.store.loadSettings().tagalongSize == .small)
        shot("小")
        app.performSetting(.setTagalongSize(.large))
        await wait(500)
        check("大：桌宠的一半", abs(t.scale - CGFloat(stage.petScale) * 0.5) < 0.001)
        shot("大")
        app.performSetting(.setTagalongSize(.medium))
        let ss = app.settingsState()
        check("设置页：显示的是它、能选桌面上的每一只", ss.tagalongID == pet.petID && ss.tagalongOptions.count == stage.actors.count
              && ss.tagalongSize == .medium)
        let sizeMenu = statusMenu
        check("菜单栏子菜单：大小打勾在「中」", find(sizeMenu, "中（桌宠的三分之一）").map { $0.0.items[$0.1].state == .on } == true)

        section("面板和详情页")
        await panelShot("面板-跟班中", select: pet.petID)
        check("面板：知道谁在当跟班", app.panelModel.followerName == pet.name)
        await panelShot("面板-别的那只", select: other.petID)
        app.showPets(open: pet.petID)
        await wait(900)
        viewShot(app.petsWindow.nsWindow.contentView, "详情-跟班中")
        check("详情页没抢焦点", !app.petsWindow.nsWindow.isKeyWindow)
        app.petsWindow.close()

        section("右键别的桌宠：换人")
        let menu2 = app.petMenu(for: other)
        check("别的桌宠右键菜单里能让它回来", find(menu2, "让「\(pet.name)」回到桌面") != nil)
        let tagFeet = t.feet
        pick(menu2, "当鼠标跟班")
        await wait(100)
        check("换成别的那只当跟班", stage.follower === other && other.isFollowing && stage.tagalong?.petID == other.petID)
        check("原来那只落回桌面", !pet.isFollowing && deskVisible(pet) && pet.lastSaid.contains("我回来啦"), pet.lastSaid)
        check("从跟班的位置掉下去", abs(pet.feet.x - tagFeet.x) < 2, "\(pet.feet) vs \(tagFeet)")
        check("原来的跟班窗口收起", !t.shown)
        check("存下来的是新的那只", app.store.loadSettings().tagalongID == other.petID)
        await waitLanded(pet)
        check("落到地上了", pet.mode != .falling)
        await wait(2000)

        section("面板上换回来（重启后检查）")
        app.perform(.setFollower(pet.petID))
        await wait(2500)
        check("又是它当跟班", stage.follower === pet && !deskVisible(pet) && deskVisible(other))
        check("存下来了", app.store.loadSettings().tagalongOn && app.store.loadSettings().tagalongID == pet.petID)
        notStealing("第 1 步结束")
    }

    // MARK: 第 2 步（重新启动以后）

    private func runAfterRestart() async {
        let saved = app.store.loadSettings()
        section("重启以后")
        guard let pet = stage.follower, let t = stage.tagalong else { check("重启后还有跟班", false); return }
        check("还是上次那只", saved.tagalongOn && pet.petID == saved.tagalongID && pet.isFollowing)
        check("跟班在、桌面上的它收着", t.shown && !deskVisible(pet))
        check("用的是自测指针（没跟着真鼠标）", ptr != nil)
        await wait(2500)
        check("坐在指针旁边", t.motion.pose == .sit, "\(t.motion.pose)")
        shot("重启后")
        notStealing("重启后")

        section("菜单栏「不要跟班」关掉")
        let tagFeet = t.feet
        check("菜单栏有「不要跟班」", pick(statusMenu, "不要跟班"))
        await wait(100)
        check("没有跟班了", stage.follower == nil && stage.tagalong == nil && !t.shown)
        check("落回桌面，变回原来大小", deskVisible(pet) && !pet.isFollowing && abs(pet.feet.x - tagFeet.x) < 2)
        check("说了「我回来啦」", pet.lastSaid.contains("我回来啦"), pet.lastSaid)
        check("存下来了：关着", !app.store.loadSettings().tagalongOn)
        await waitLanded(pet)
        check("菜单栏显示「鼠标跟班：不要」", find(statusMenu, "鼠标跟班：不要") != nil)

        section("菜单栏选一只，再把它从桌面上收起")
        // 菜单栏里同名的还有「桌面上的桌宠」那一项：按「鼠标跟班」子菜单里的那项选
        if let (m, i) = find(statusMenu, "鼠标跟班：", prefix: true),
           let sub = m.items[i].submenu, let j = sub.items.firstIndex(where: { $0.title == pet.name }) {
            sub.performActionForItem(at: j)
        }
        await wait(300)
        check("它当跟班了", stage.follower === pet)
        let id = pet.petID!
        if let (m, i) = find(statusMenu, "桌面上的桌宠"), let sub = m.items[i].submenu,
           let j = sub.items.firstIndex(where: { $0.title == pet.name }) {
            sub.performActionForItem(at: j)
        }
        await wait(300)
        check("收起它：跟班也没了", stage.follower == nil && stage.tagalong == nil && stage.actor(id: id) == nil)
        check("存下来了：关着", !app.store.loadSettings().tagalongOn)
        if let p = app.store.profile(id) { app.putOnDesk(p) }
        await wait(1500)
        notStealing("第 2 步结束")
    }
}
