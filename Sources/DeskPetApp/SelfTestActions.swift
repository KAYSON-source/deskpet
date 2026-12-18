import AppKit
import PetCore
import PetRender
import PetSensors
import PetStage

/// `Tufty --self-test-actions [--shots <目录>]`：2.2 的新动作和「在窗口上玩」。
///
/// 自己开一个假窗口（不抢焦点、点不到，只当一块能站的地方），让第一只桌宠掉上去、坐着晃腿、
/// 跟着窗口挪、走出边掉下来、跳回去、窗口关掉掉下来、关掉设置掉下来。不模拟鼠标键盘，只能在数据副本上跑
@MainActor final class ActionsSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0
    private var fake: NSWindow!

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-actions")
            exit(2)
        }
        // 自测自己发送离开和回来事件。真实键鼠空闲超过三分钟时，
        // 不让系统的离开通知插进专注、打字等场景。只影响当前测试进程。
        app.sensors.setEnabled("idle", false)
        // 从非全屏开始。后面的用例会显式进入和退出全屏，验证两种通知策略。
        stage.testFullscreen = false
        SelfTestWatchdog.arm("actions", seconds: 420)
        Task { @MainActor in
            await run()
            fake?.orderOut(nil)
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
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
    private func wait(_ ms: Int = 300) async { try? await Task.sleep(for: .milliseconds(ms)) }

    /// 等到条件成立（最多 seconds 秒）
    private func waitUntil(_ seconds: Double, _ cond: () -> Bool) async -> Bool {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            if cond() { return true }
            await wait(50)
        }
        return cond()
    }

    private var stage: Stage { app.stage }
    /// 地面高度（Dock 栏大小会变，每次现查）
    // 测试过程中焦点可能切换到另一块屏幕，落地高度必须取脚下那块屏幕。
    private func onFloor(_ a: PetController) -> Bool {
        NSScreen.screens.contains { screen in
            screen.frame.insetBy(dx: 0, dy: -1).contains(a.feet) && abs(a.feet.y - screen.visibleFrame.minY) < 1
        }
    }

    /// 桌宠窗口和假窗口各截一张（只截这两个窗口，不截屏幕上别的东西），按它们在屏幕上的位置拼在一起
    private func shot(_ name: String, _ a: PetController) async {
        guard let dir = shotsDir else { return }
        await wait(500)
        shotIndex += 1
        func capture(_ win: Int, _ path: String) -> CGImage? {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = ["-x", "-o", "-l", "\(win)", path]
            try? p.run()
            p.waitUntilExit()
            return Bitmap.loadCG(URL(fileURLWithPath: path))
        }
        let tmp = NSTemporaryDirectory()
        let back = fake.isVisible ? capture(fake.windowNumber, tmp + "fake.png") : nil
        guard let pet = capture(a.windowNumber, tmp + "pet.png") else { return }
        let pf = a.windowFrame, ff = fake.frame
        let box = fake.isVisible ? pf.union(ff).insetBy(dx: -20, dy: -20) : pf
        let s = CGFloat(pet.width) / pf.width
        let c = Bitmap.context(Int(box.width * s), Int(box.height * s))
        c.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height))
        func put(_ img: CGImage, _ f: CGRect) {
            c.draw(img, in: CGRect(x: (f.minX - box.minX) * s, y: (f.minY - box.minY) * s, width: f.width * s, height: f.height * s))
        }
        if let back { put(back, ff) }
        put(pet, pf)
        Bitmap.writePNG(c.makeImage()!, to: URL(fileURLWithPath: "\(dir)/a\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    /// 自测跑的时候你可能正好不在电脑前（离开传感器会让它去睡觉），每次摆姿势前告诉它你在
    private func here(_ a: PetController) { a.handle(.userBack) }

    // MARK: 步骤

    private func run() async {
        // 场景截图和桌面上的复制会打断取文件等动作。只在真感官这一段接收。
        let external: [PetLink] = [.screenshot, .copy]
        check("截图和复制按保存的开关启动", external.allSatisfy { app.linkHub.isEnabled($0) == app.settings.isOn($0) })
        for link in external { app.linkHub?.setEnabled(link, false) }
        await wait(800)
        guard let a = stage.actors.first else { check("数据副本里有桌宠在桌面上", false); return }
        let originalPlay = app.settings.windowPlay
        if !originalPlay { app.setWindowPlay(true) }
        stage.autoHide = false
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame

        section("假窗口")
        print("屏幕可用区域 \(vf)，所有屏幕 \(NSScreen.screens.map { $0.visibleFrame })")
        fake = NSWindow(contentRect: CGRect(x: vf.minX + 260, y: vf.minY + 140, width: 520, height: 260),
                        styleMask: [.borderless], backing: .buffered, defer: false)
        fake.backgroundColor = NSColor(white: 0.97, alpha: 1)
        fake.hasShadow = true
        fake.ignoresMouseEvents = true
        fake.isReleasedWhenClosed = false
        let bar = NSView(frame: CGRect(x: 0, y: 260 - 28, width: 520, height: 28))
        bar.wantsLayer = true
        bar.layer?.backgroundColor = NSColor(white: 0.88, alpha: 1).cgColor
        fake.contentView?.addSubview(bar)
        if PetStore.offscreenTest {
            // 保留窗口编号供平台检测，内容和阴影均不绘制。
            fake.isOpaque = false
            fake.hasShadow = false
            fake.backgroundColor = .clear
            bar.isHidden = true
        }
        fake.orderFrontRegardless()          // 只放到前面，不变成键盘窗口
        stage.testPlatformWindows = [fake.windowNumber]
        let id = fake.windowNumber
        check("没有抢焦点", !fake.isKeyWindow && !NSApp.isActive)
        let found = await waitUntil(2) { self.stage.platforms.contains { $0.window == id } }
        check("找到了假窗口的顶边", found, "\(stage.platforms)")
        let top = fake.frame.maxY

        section("掉到窗口上")
        a.recall(to: CGPoint(x: fake.frame.midX, y: top + 260))
        let landed = await waitUntil(4) { a.perchWindow == id && a.mode != .falling }
        check("落在窗口顶边上", landed && abs(a.feet.y - top) < 0.5, "perch=\(String(describing: a.perchWindow)) feet=\(a.feet) top=\(top)")
        check("舞台知道有桌宠站在窗口上（读得更勤）", stage.actors.contains { $0.isPerched })

        section("坐在窗口边上")
        here(a); a.force(.sitting, duration: 60)
        await wait(600)
        check("坐着还在窗口上", a.mode == .sitting && a.perchWindow == id)
        await shot("坐在边上晃腿", a)
        let originalStyle = a.style
        for st in [PetStyle.hoodie, .cat, .mochi] {
            a.setStyle(st)
            await shot("坐在边上晃腿-\(st.template.name)", a)
        }
        a.setStyle(originalStyle)
        check("换造型时还在窗口上", a.perchWindow == id && a.style == originalStyle)
        here(a); a.force(.lying, duration: 60)
        await wait(700)
        await shot("在窗口上趴着", a)
        check("趴着还在窗口上", a.mode == .lying && a.perchWindow == id)

        section("窗口挪了跟着走")
        here(a); a.force(.sitting, duration: 60)
        let before = a.feet
        fake.setFrameOrigin(CGPoint(x: fake.frame.minX + 140, y: fake.frame.minY + 60))
        let rode = await waitUntil(2) { abs(a.feet.y - self.fake.frame.maxY) < 0.5 }
        check("跟着窗口往右上挪", rode && abs(a.feet.x - before.x - 140) < 1 && a.perchWindow == id,
              "前 \(before) 后 \(a.feet)")
        fake.setFrameOrigin(CGPoint(x: fake.frame.minX, y: fake.frame.minY - 90))
        let down = await waitUntil(2) { abs(a.feet.y - self.fake.frame.maxY) < 0.5 }
        check("窗口往下挪也跟着下去，不会掉", down && a.perchWindow == id && a.mode == .sitting)

        section("走出边掉下来")
        here(a); a.force(.walking, walkTo: fake.frame.maxX + 120)
        let fell = await waitUntil(15) { a.perchWindow == nil && a.mode != .walking && a.mode != .falling }
        check("走过头掉到地上，往前划了一道弧", fell && onFloor(a) && a.feet.x > fake.frame.maxX + 10,
              "feet=\(a.feet) mode=\(a.mode) 窗口 \(fake.frame)")

        section("跳回窗口上")
        here(a); a.force(.idle, duration: 60)
        here(a); a.force(.walking, walkTo: fake.frame.maxX - 40)
        _ = await waitUntil(15) { a.mode != .walking }
        here(a); a.force(.idle, duration: 60)
        let jumped = a.jumpUp(stage.platforms)
        check("找到跳得上去的地方", jumped)
        let up = await waitUntil(4) { a.perchWindow == id && a.mode != .falling }
        check("跳上去落在窗口上", up, "feet=\(a.feet)")

        section("在窗口上打滚、伸懒腰")
        let span = stage.platforms.first { $0.window == id && $0.contains(x: a.feet.x) }
        if let span {
            here(a); a.force(.rolling, walkTo: min(span.maxX - 40, max(span.minX + 40, a.feet.x - 120)))
            _ = await waitUntil(4) { a.mode != .rolling }
            check("打滚没滚下去", a.perchWindow == id, "feet=\(a.feet)")
        }
        here(a); a.force(.stretching, duration: PetBrain.stretchLength)
        await wait(900)
        await shot("在窗口上伸懒腰", a)
        let stretched = await waitUntil(3) { a.mode != .stretching }
        check("伸完懒腰回到发呆", stretched && a.perchWindow == id)

        section("窗口关掉")
        here(a); a.force(.sitting, duration: 60)
        fake.orderOut(nil)
        let gone = await waitUntil(4) { a.perchWindow == nil && onFloor(a) && a.mode != .falling }
        check("掉到地上", gone, "feet=\(a.feet) mode=\(a.mode)")

        section("关掉「在窗口上玩」")
        fake.orderFrontRegardless()
        _ = await waitUntil(2) { self.stage.platforms.contains { $0.window == id } }
        a.recall(to: CGPoint(x: fake.frame.midX, y: fake.frame.maxY + 200))
        let back = await waitUntil(4) { a.perchWindow == id && a.mode != .falling }
        check("又站到窗口上", back)
        app.setWindowPlay(false)
        check("存进设置", !app.store.loadSettings().windowPlay)
        let dropped = await waitUntil(4) { a.perchWindow == nil && onFloor(a) && a.mode != .falling }
        check("关掉后掉下来，也不再找窗口", dropped && stage.platforms.isEmpty)
        a.recall(to: CGPoint(x: fake.frame.midX, y: fake.frame.maxY + 200))
        let ignored = await waitUntil(4) { a.mode != .falling }
        check("关着时直接穿过窗口掉到地上", ignored && a.perchWindow == nil && onFloor(a))
        app.setWindowPlay(originalPlay)
        check("设置改回原样", app.store.loadSettings().windowPlay == originalPlay)
        fake.orderOut(nil)
        stage.testPlatformWindows = []

        await faces()
        await outfits()
        await together()
        await links()
    }

    /// 照片的表情：眨眼、睡觉闭眼、说话嘴动、吃东西嚼、开心张大嘴。
    /// 用数据副本里第一只有人脸的桌宠（不在桌面上就放上来），纸片人（整张照片）和卫衣（照片头）各看一遍
    private func faces() async {
        section("表情")
        guard let p = app.store.listPets().first(where: { $0.hasFace }) else {
            check("数据副本里有带人脸的桌宠", false); return
        }
        app.putOnDesk(p)
        guard let a = stage.actor(id: p.id) else { check("放到桌面上", false); return }
        let originalStyle = a.style
        defer { a.setStyle(originalStyle) }
        // 避免前一组窗口跳跃或刚放到桌面的落地事件覆盖表情。
        let area = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        a.recall(to: CGPoint(x: area.midX, y: area.minY + 80))
        let grounded = await waitUntil(4) { self.onFloor(a) && a.mode != .falling }
        if !grounded { check("表情检查前落地", false, "\(a.mode)") }
        func watch(_ seconds: Double) async -> Set<Int> {
            var seen = Set<Int>()
            _ = await waitUntil(seconds) { seen.insert(a.faceShown ?? -1); return false }
            return seen
        }
        for (i, st) in [PetStyle.paper, .hoodie].enumerated() {
            a.setStyle(st)
            let name = st.template.name
            let made = await waitUntil(10) { a.faceShown != nil }
            check("\(name)：照片做出了表情图（后台，几秒内）", made, "照片上没找到眼睛和嘴")
            guard made else { continue }
            here(a); a.force(.sleeping, duration: 60)
            let asleep = await waitUntil(2) { a.mode == .sleeping && a.faceShown == 6 }
            check("\(name)：睡觉闭着眼", asleep, "\(a.mode) \(String(describing: a.faceShown))")
            await shot("表情-\(name)-睡觉闭眼", a)
            here(a); a.force(.happy, duration: 60)
            let happy = await waitUntil(2) { a.mode == .happy && (a.faceShown ?? 0) % 3 == 2 }
            check("\(name)：开心时张大嘴笑", happy, "\(a.mode) \(String(describing: a.faceShown))")
            await shot("表情-\(name)-开心", a)
            guard i == 0 else { continue }       // 眨眼、说话、嚼和造型无关，看一遍就够
            here(a); a.force(.idle, duration: 60)
            let idle = await watch(8)
            check("发呆时会眨眼", idle.contains { $0 / 3 > 0 } && idle.contains(0), "\(idle.sorted())")
            // 眨眼观察会跨越 8 秒，期间可能切换动作。独立建立说话的清醒前提。
            print("说话前状态：\(a.mode)")
            here(a); a.force(.idle, duration: 60)
            a.say("你好呀，我会说话啦")
            let talk = await watch(1.2)
            check("说话时嘴一张一合", talk.contains { $0 % 3 == 1 } && talk.contains { $0 % 3 == 0 }, "\(talk.sorted())，结束状态：\(a.mode)")
            here(a); a.force(.eating, duration: 60)
            let chew = await watch(1.2)
            check("吃东西时在嚼", chew.contains { $0 % 3 == 1 } && chew.contains { $0 % 3 == 0 }, "\(chew.sorted())")
        }
        here(a); a.force(.idle, duration: 60)
    }

    /// 装扮：换上帽子 + 眼镜 + 围巾，各造型都戴得上、存进档案、详情页的全身照也戴着；最后摘掉还原
    private func outfits() async {
        section("装扮")
        guard let p = app.store.listPets().first(where: { $0.hasFace }), let a = stage.actor(id: p.id) else {
            check("有带人脸的桌宠在桌面上", false); return
        }
        let original = p.wearing, originalStyle = a.style
        defer { app.setOutfit(p.id, original); a.setStyle(originalStyle) }
        let o = Outfit(hat: .beanie, glasses: .round, neck: .scarf)
        app.perform(.setOutfit(p.id, o))
        check("存进档案", app.store.profile(p.id)?.wearing == o, "\(String(describing: app.store.profile(p.id)?.outfit))")
        check("界面列表里显示戴着的", app.petInfos().first { $0.id == p.id }?.outfit == o)
        for st in [PetStyle.paper, .hoodie, .cat, .mochi, .suit] {
            a.setStyle(st)
            here(a); a.force(.idle, duration: 60)
            _ = await waitUntil(6) { a.faceShown != nil }
            await wait(300)
            let shown = a.outfitShown
            check("\(st.template.name)：戴上了帽子、眼镜、围巾", shown == o, "实际：\(shown.summary)")
            await shot("装扮-\(st.template.name)", a)
        }
        // 换一套：派对帽 + 墨镜 + 领结，换造型后还戴着
        let o2 = Outfit(hat: .party, glasses: .shades, neck: .bowtie)
        app.perform(.setOutfit(p.id, o2))
        a.setStyle(.hoodie)
        await wait(300)
        check("换造型后装扮还在", a.outfitShown == o2, a.outfitShown.summary)
        await shot("装扮-派对", a)
        // 详情页全身照：戴着装扮的和不戴的不一样
        let dressed = app.portrait(p.id, style: .paper)
        app.setOutfit(p.id, Outfit())
        check("摘掉后什么都不画", a.outfitShown.isEmpty)
        let bare = app.portrait(p.id, style: .paper)
        check("详情页全身照会戴上装扮", dressed != nil && bare != nil && (dressed!.width != bare!.width || dressed!.height != bare!.height),
              "\(dressed.map { "\($0.width)×\($0.height)" } ?? "nil") vs \(bare.map { "\($0.width)×\($0.height)" } ?? "nil")")
        if let dir = shotsDir, let dressed {
            Bitmap.writePNG(dressed, to: URL(fileURLWithPath: "\(dir)/portrait-装扮.png"))
        }
        // 详情页本身（只截那个窗口，不抢焦点）
        app.setOutfit(p.id, o)
        app.perform(.showPets(p.id))
        await wait(1200)
        if let dir = shotsDir, app.petsWindow.isShown {
            let proc = Process()
            proc.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            proc.arguments = ["-x", "-o", "-l", "\(app.petsWindow.nsWindow.windowNumber)", "\(dir)/detail-装扮.png"]
            try? proc.run(); proc.waitUntilExit()
            // 锁屏 / 显示器睡着时截不到窗口：让窗口自己画一张（不碰屏幕）
            // 窗口临时拉高，整页（含下面的「装扮」一栏）画一张
            let w = app.petsWindow.nsWindow, old = w.frame
            w.setContentSize(NSSize(width: w.contentLayoutRect.width, height: 1500))
            await wait(800)
            if let v = w.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) {
                v.cacheDisplay(in: v.bounds, to: rep)
                try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/detail-装扮-整页.png"))
            }
            w.setFrame(old, display: false)
        }
        check("详情页开着没抢焦点", app.petsWindow.isShown && !app.petsWindow.nsWindow.isKeyWindow)
        app.petsWindow.close()
    }

    /// 几只桌宠的窗口一起截一张（按屏幕上的位置拼）
    private func shotMany(_ name: String, _ pets: [PetController]) async {
        guard let dir = shotsDir else { return }
        await wait(400)
        shotIndex += 1
        var parts: [(CGImage, CGRect)] = []
        for (k, a) in pets.enumerated() {
            let path = NSTemporaryDirectory() + "many\(k).png"
            try? FileManager.default.removeItem(atPath: path)
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = ["-x", "-o", "-l", "\(a.windowNumber)", path]
            try? p.run(); p.waitUntilExit()
            if let img = Bitmap.loadCG(URL(fileURLWithPath: path)) { parts.append((img, a.windowFrame)) }
        }
        guard let first = parts.first else { return }
        let box = parts.map(\.1).reduce(first.1) { $0.union($1) }.insetBy(dx: -20, dy: -20)
        let s = CGFloat(first.0.width) / first.1.width
        let c = Bitmap.context(Int(box.width * s), Int(box.height * s))
        c.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height))
        for (img, f) in parts {
            c.draw(img, in: CGRect(x: (f.minX - box.minX) * s, y: (f.minY - box.minY) * s, width: f.width * s, height: f.height * s))
        }
        Bitmap.writePNG(c.makeImage()!, to: URL(fileURLWithPath: "\(dir)/a\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    /// 几只之间：碰到打招呼、抢一份食物、走过去挨着睡。用数据副本里的头两只（都放上桌面）
    private func together() async {
        section("多只互动")
        let profiles = app.store.listPets()
        guard profiles.count >= 2 else { check("数据副本里至少有两只桌宠", false); return }
        for p in profiles.prefix(2) where stage.actor(id: p.id) == nil { app.putOnDesk(p) }
        guard let a = stage.actor(id: profiles[0].id), let b = stage.actor(id: profiles[1].id) else {
            check("两只都在桌面上", false); return
        }
        // 别的先收起来，免得掺和
        for o in stage.actors where o !== a && o !== b { app.perform(.putAway(o.petID ?? AppDelegate.defaultPetID)) }
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        func settle() async { _ = await waitUntil(5) { onFloor(a) && onFloor(b) && a.mode != .falling && b.mode != .falling } }
        func calm() { for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 60) } }

        // 1. 碰到打招呼：b 走到 a 身边
        a.recall(to: CGPoint(x: vf.midX - 150, y: vf.minY + 200))
        b.recall(to: CGPoint(x: vf.midX + 150, y: vf.minY + 200))
        await settle(); calm()
        stage.forgetMeetings()           // 前面几节它们可能已经碰过面了
        b.force(.walking, duration: 60, walkTo: a.feet.x + 30)
        let met = await waitUntil(12) { a.mode == .happy || b.mode == .happy }
        check("走到同伴身边会打招呼", met, "a=\(a.mode) b=\(b.mode)")
        let replied = await waitUntil(3) { a.mode == .happy && b.mode == .happy }
        check("对方也挥手回应", replied, "a=\(a.mode) \(a.lastSaid) / b=\(b.mode) \(b.lastSaid)")
        check("说的是打招呼的话（带名字或回应）",
              b.personality.greetLines(a.name).contains(b.lastSaid) && a.personality.replyLines.contains(a.lastSaid),
              "b：\(b.lastSaid)  a：\(a.lastSaid)")
        check("面对面", (b.feet.x - a.feet.x) * a.facing > 0 && (a.feet.x - b.feet.x) * b.facing > 0,
              "a 朝 \(a.facing) b 朝 \(b.facing)")
        await shotMany("打招呼", [a, b])

        // 2. 抢一份食物：两只离得一样远
        a.recall(to: CGPoint(x: vf.midX - 260, y: vf.minY + 200))
        b.recall(to: CGPoint(x: vf.midX + 260, y: vf.minY + 200))
        await settle(); calm()
        stage.spawnFood(at: CGPoint(x: vf.midX, y: vf.minY + 120))
        let raced = await waitUntil(4) { a.mode == .walking && b.mode == .walking }
        check("两只都冲过去", raced, "a=\(a.mode) b=\(b.mode)")
        let eaten = await waitUntil(10) { stage.foodCount == 0 }
        check("被吃掉了", eaten)
        await wait(150)
        let (win, lose) = a.mode == .eating ? (a, b) : (b, a)
        check("抢赢的得意", win.personality.winLines(lose.name).contains(win.lastSaid), "\(win.name)：\(win.lastSaid)")
        let gapBefore = abs(win.feet.x - lose.feet.x)
        let sulked = await waitUntil(3) { lose.personality.lostFoodLines(win.name).contains(lose.lastSaid) }
        check("没抢到的退开一步再嘟囔", sulked && abs(win.feet.x - lose.feet.x) > gapBefore + 40,
              "\(lose.name)：\(lose.lastSaid)，相距 \(Int(gapBefore)) → \(Int(abs(win.feet.x - lose.feet.x)))")
        await shotMany("抢食物", [a, b])

        // 3. 一起睡：a 睡着，你「离开了」，b 走过去挨着它睡
        a.recall(to: CGPoint(x: vf.midX - 250, y: vf.minY + 200))
        b.recall(to: CGPoint(x: vf.midX + 150, y: vf.minY + 200))
        await settle(); calm()
        a.force(.sleeping, duration: 60)
        b.handle(.userAway)
        let snuggled = await waitUntil(15) { b.isSnuggling }
        check("走过去挨着睡下", snuggled && b.mode == .sleeping, "b=\(b.mode) 说：\(b.lastSaid)")
        let gap = abs(a.feet.x - b.feet.x)
        check("挨得很近（身子稍微叠着）", gap < a.windowFrame.width * 0.45, "相距 \(Int(gap))")
        await shotMany("一起睡", [a, b])
        for p in [a, b] { p.handle(.userBack) }
        let woke = await waitUntil(3) { a.mode != .sleeping && b.mode != .sleeping }
        check("你回来了一起醒", woke)
        calm()
    }

    /// 电脑联动：演示按钮、派谁去、道具、免打扰。全部是直接往舞台上发假事件，不碰你真的下载文件夹和日历
    private func links() async {
        section("电脑联动")
        let profiles = app.store.listPets()
        guard profiles.count >= 2, let a = stage.actor(id: profiles[0].id), let b = stage.actor(id: profiles[1].id) else {
            check("两只都在桌面上", false); return
        }
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        var revealed: [String] = []
        let oldReveal = stage.revealFile
        stage.revealFile = { revealed.append($0) }
        defer { stage.revealFile = oldReveal }
        func reset() async {
            a.recall(to: CGPoint(x: vf.midX - 170, y: vf.minY + 200))
            b.recall(to: CGPoint(x: vf.midX + 170, y: vf.minY + 200))
            _ = await waitUntil(5) { onFloor(a) && onFloor(b) && a.mode != .falling && b.mode != .falling }
            for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 60) }
            stage.resetLinkCooldowns()
            stage.forgetMeetings()
        }

        // 1. 演示「电脑热」：大家一起拿扇子，错开一点、台词不重样；几秒后凉快了放下
        await reset()
        app.performSetting(.demoLink("heat"))
        let fans = await waitUntil(3) { a.propShown == .fan && b.propShown == .fan }
        check("演示电脑热：两只都拿起扇子", fans, "a=\(String(describing: a.propShown)) b=\(String(describing: b.propShown))")
        check("台词不重样", a.lastSaid != b.lastSaid && !a.lastSaid.isEmpty, "a：\(a.lastSaid) b：\(b.lastSaid)")
        await wait(1500)
        await shotMany("电脑热-扇扇子", [a, b])
        let cooled = await waitUntil(9) { a.prop == nil && b.prop == nil && !a.isHot }
        check("演示完凉快了，放下扇子", cooled)

        // 2. 截图：只派一只
        await reset()
        stage.dispatch(.screenshot, force: true)
        check("截图只派一只去比耶", stage.lastDispatch.count == 1,
              "派出 \(stage.lastDispatch.count)，免打扰 \(stage.quiet.reasons)")
        if let (p, _) = stage.lastDispatch.first {
            await wait(200)
            check("比耶说「拍到我了吗」之类", ["咔嚓! 拍到我了吗", "茄子~", "要把我拍好看点!"].contains(p.lastSaid), p.lastSaid)
            await shotMany("截图-比耶", [p])
        }

        // 3. 下载：没打开的联动不反应；打开（演示）后叼着文件，点一下在访达里显示
        await reset()
        let file = NSTemporaryDirectory() + "自测下载.pdf"
        FileManager.default.createFile(atPath: file, contents: Data("%PDF-1.4".utf8))
        stage.dispatch(.downloaded(name: "自测下载.pdf", path: file))
        check("「下载」默认关着：不反应", stage.lastDispatch.isEmpty && a.prop == nil && b.prop == nil)
        stage.dispatch(.downloaded(name: "自测下载.pdf", path: file), force: true)
        guard let (got, _) = stage.lastDispatch.first else { check("派了一只去拿文件", false); return }
        let startX = got.feet.x
        let side = startX < vf.midX ? "左" : "右"
        var edgeX = startX
        var trail: [String] = []
        let carrying = await waitUntil(30) {
            edgeX = startX < vf.midX ? min(edgeX, got.feet.x) : max(edgeX, got.feet.x)
            let m = "\(got.mode)@\(Int(got.feet.x))\(got.isFetching ? "" : "(不取了)")"
            if trail.last?.split(separator: "@").first != m.split(separator: "@").first { trail.append(m) }
            if case .file? = got.propShown, got.isFetching { return true } else { return false }
        }
        check("小跑到\(side)边屏幕边，叼起文件往回走", carrying && (edgeX < vf.minX + 90 || edgeX > vf.maxX - 90),
              "出发 x=\(Int(startX)) 最远 x=\(Int(edgeX)) 屏幕 \(Int(vf.minX))…\(Int(vf.maxX)) 经过 \(trail.joined(separator: " → "))")
        await shotMany("下载-叼着跑回来", [got])
        let back = await waitUntil(30) { !got.isFetching }
        let holding: Bool
        if case .file? = got.propShown { holding = true } else { holding = false }
        check("回到原来的地方，文件放在身边", back && holding && abs(got.feet.x - startX) < 6,
              "x=\(Int(got.feet.x)) 出发=\(Int(startX)) \(String(describing: got.propShown))")
        check("说「文件到啦」之类", ["你的文件到啦", "下载好了!", "「自测下载.pdf」到啦"].contains(got.lastSaid), got.lastSaid)
        await shotMany("下载-叼文件", [got])
        got.testPoke()
        check("点一下在访达里显示（这里只记下来）", revealed == [file], "\(revealed)")
        check("点了就收起来", got.prop == nil)
        try? FileManager.default.removeItem(atPath: file)

        // 4. 会议提醒：举牌走到屏幕中间
        await reset()
        let farX = abs(a.feet.x - vf.midX) > abs(b.feet.x - vf.midX) ? a.feet.x : b.feet.x
        stage.dispatch(.meetingSoon(title: "产品评审", time: "10:30"), force: true)
        guard let (m, _) = stage.lastDispatch.first else { check("派了一只去举牌", false); return }
        let sign = await waitUntil(2) { m.propShown == .sign("10:30\n产品评审") }
        check("举着会议牌子", sign, String(describing: m.propShown))
        let center = await waitUntil(10) { abs(m.feet.x - vf.midX) < 40 && m.mode != .walking }
        check("走到屏幕中间", center, "x=\(Int(m.feet.x)) 中间=\(Int(vf.midX)) 出发点约 \(Int(farX))")
        await shotMany("会议-举牌", [m])
        m.testPoke()
        check("点一下知道了，放下牌子", m.prop == nil)

        // 5. 番茄钟专注：坐下看书，大家安静；休息时间到叫你
        await reset()
        stage.dispatch(.focusStarted, force: true)
        let reading = await waitUntil(40) { [a, b].allSatisfy { $0.propShown == .book && $0.mode == .sitting } }
        check("专注：大家都坐下看书", reading, "a=\(a.mode) \(String(describing: a.prop)) b=\(b.mode)")
        check("各自坐到近的屏幕下角，不挤在一起", [a, b].allSatisfy { $0.feet.x > vf.maxX - 320 || $0.feet.x < vf.minX + 320 }
              && abs(a.feet.x - b.feet.x) > 50, "a.x=\(Int(a.feet.x)) b.x=\(Int(b.feet.x)) 屏幕 \(Int(vf.minX))…\(Int(vf.maxX))")
        check("专注时免打扰", stage.quiet.reason == .focus)
        await shotMany("专注-看书", [a, b])
        stage.dispatch(.breakStarted, force: true)
        check("休息时间到：不再安静", !stage.quiet.isQuiet)
        let breakLine = await waitUntil(3) { [a, b].contains { ["休息一下!", "起来动一动~", "休息时间到!"].contains($0.lastSaid) } }
        check("叫你起来动一动", breakLine, "a：\(a.lastSaid) b：\(b.lastSaid)")

        // 休息事件分批到达。等第二只也放下书，否则迟到的休息事件会收起新键盘。
        let finishedReading = await waitUntil(3) { [a, b].allSatisfy { $0.activity != .reading } }
        check("两只都已结束专注", finishedReading)

        // 6. 打字：坐下敲小键盘
        await reset()
        stage.dispatch(.typingStarted, force: true)
        guard let (k, _) = stage.lastDispatch.first else { check("派了一只去打字", false); return }
        let typing = await waitUntil(3) { k.propShown == .keyboard && k.mode == .sitting }
        check("坐下敲键盘", typing, "\(k.mode) \(String(describing: k.propShown))")
        await shotMany("打字-敲键盘", [k])
        stage.dispatch(.typingStopped, force: true)
        let putAway = await waitUntil(3) { k.prop == nil }      // 「不打了」大家都听，一只比一只晚一点
        check("不打了就收起键盘", putAway)

        // 7. 全屏免打扰：小事不反应，会议提醒照样
        await reset()
        stage.testFullscreen = true
        let quiet = await waitUntil(3) { stage.quiet.reason == .fullscreen }
        check("全屏时进入免打扰", quiet)
        stage.dispatch(.screenshot, force: true)
        check("全屏时截图不反应", stage.lastDispatch.isEmpty)
        stage.dispatch(.meetingSoon(title: "周会", time: "11:00"), force: true)
        let urgent = stage.lastDispatch.first?.0
        await wait(200)
        check("会议提醒照样说", urgent.map { ["要开会啦!", "11:00 有会哦", "别忘了开会~"].contains($0.lastSaid) } ?? false,
              urgent?.lastSaid ?? "没派")
        urgent?.testPoke()
        stage.testFullscreen = false
        let loud = await waitUntil(3) { !stage.quiet.isQuiet }
        check("退出全屏不再安静", loud)
        for p in [a, b] { p.noteInteraction(); p.force(.idle, duration: 5) }

        for link in [PetLink.screenshot, .copy] { app.linkHub?.setEnabled(link, app.settings.isOn(link)) }
        await realSensors(a, b)
        for link in [PetLink.screenshot, .copy] { app.linkHub?.setEnabled(link, false) }
        await pomodoroRun(a, b)
        await downloadsRun(a, b)
        await calendarRun(a, b)
        await typingRun(a, b)
        let downloads = app.settings.today.count(.downloaded, now: Date())
        app.demoLink("downloads")
        check("演示下载不计数", app.settings.today.count(.downloaded, now: Date()) == downloads)
        app.settings.pomodoro = Pomodoro()
        app.pomodoro(.start)
        app.demoLink("pomodoro")
        await wait(8500)
        check("演示结束仍保持真实专注", app.settings.pomodoro.isRunning && stage.quiet.reasons.contains(.focus))
        app.pomodoro(.stop)
    }

    /// 3.5 会议提醒：数据副本里的假日程（不碰你真的日历、不弹权限框）。会在 5 分钟 + 几秒后开始，看它到点举牌
    private func calendarRun(_ a: PetController, _ b: PetController) async {
        section("会议提醒：假日程")
        guard let cal = app.linkHub.calendar, let fake = cal.source as? FakeCalendarSource else {
            check("用的是假日程（不是你的日历）", false); return
        }
        check("用的是假日程（不是你的日历）", fake.url.path.hasPrefix(ProcessInfo.processInfo.environment["DESKPET_DATA_DIR"] ?? "/nowhere"))
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        func reset() async {
            a.recall(to: CGPoint(x: vf.midX - 420, y: vf.minY + 200))
            b.recall(to: CGPoint(x: vf.midX + 420, y: vf.minY + 200))
            _ = await waitUntil(5) { onFloor(a) && onFloor(b) && a.mode != .falling && b.mode != .falling }
            for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 60) }
            stage.forget(.calendar)
            stage.resetLinkCooldowns()
            stage.forgetMeetings()
        }
        func event(_ id: String, _ title: String, in seconds: Double, cal: String = "work", allDay: Bool = false) -> CalendarEvent {
            let s = Date().addingTimeInterval(seconds)
            return CalendarEvent(id: id, title: title, start: s, end: s.addingTimeInterval(1800), allDay: allDay, calendarID: cal)
        }
        let cals = [CalendarInfo(id: "work", name: "工作", color: 0x3478F6), CalendarInfo(id: "life", name: "生活", color: 0x34C759)]
        let signOf = { (p: PetController) -> String? in if case .sign(let t)? = p.propShown { return t } else { return nil } }

        await reset()
        app.setCalendarOn("life", false)
        app.setLink("calendar", true)
        let on = await waitUntil(5) { self.app.linkHub.isEnabled(.calendar) }
        check("打开「会议前举牌提醒」（假日程，不弹系统框）", on)
        // 1. 5 分钟 + 3 秒后开始的「产品评审」（工作）和同一时间的「健身」（生活，不看）
        let lead = Double(app.settings.calendarLead) * 60
        fake.write(.init(calendars: cals, events: [event("e1", "产品评审", in: lead + 3), event("e2", "健身", in: lead + 3, cal: "life"),
                                                   event("e3", "团建", in: lead + 2, allDay: true)]))
        await wait(1000)
        check("还没到提前 5 分钟：不举牌", [a, b].allSatisfy { signOf($0) == nil })
        let raised = await waitUntil(8) { [a, b].contains { signOf($0) != nil } }
        let holder = [a, b].first { signOf($0) != nil }
        let text = holder.flatMap(signOf) ?? ""
        check("到了提前 5 分钟：举牌写着时间和标题", raised && text.hasSuffix("\n产品评审"), text)
        check("只派一只", [a, b].filter { signOf($0) != nil }.count == 1)
        check("不看的日历（生活）、全天的（团建）不提醒", !text.contains("健身") && !text.contains("等"))
        if let h = holder {
            let center = await waitUntil(30) { abs(h.feet.x - vf.midX) < 40 && h.mode != .walking }
            check("走到屏幕中间举牌", center, "x=\(Int(h.feet.x)) 中间=\(Int(vf.midX))")
            await shotMany("真会议-举牌", [h])
            h.testPoke()
            check("点一下知道了，放下牌子", h.prop == nil)
        }
        await wait(2500)
        check("同一个会不再提醒", [a, b].allSatisfy { signOf($0) == nil })

        // 2. 改成提前 10 分钟：9 分 58 秒后的会马上提醒
        await reset()
        app.setCalendarLead(10)
        fake.write(.init(calendars: cals, events: [event("e4", "面试", in: 598)]))
        let ten = await waitUntil(5) { [a, b].contains { signOf($0)?.hasSuffix("\n面试") == true } }
        check("提前 10 分钟也行", ten)
        app.setCalendarLead(5)

        // 3. 关掉：到点也不举牌
        await reset()
        app.setLink("calendar", false)
        fake.write(.init(calendars: cals, events: [event("e5", "关掉以后的会", in: lead + 1)]))
        await wait(3500)
        check("关掉以后不提醒", [a, b].allSatisfy { signOf($0) == nil } && !app.linkHub.isEnabled(.calendar))
        app.setCalendarOn("life", true)
    }

    /// 3.6 打字节奏：真的感官 + 假的按键计数器（不碰真键盘、不模拟按键，只是让计数器的读数自己涨）
    private func typingRun(_ a: PetController, _ b: PetController) async {
        section("打字节奏：假的按键计数器")
        guard let sensor = app.linkHub.typing else { check("有打字的感官", false); return }
        @MainActor final class Keys { var count: UInt32 = 1000; var perTick: UInt32 = 0; var timer: Timer? }
        let keys = Keys()
        sensor.counter = { keys.count }
        var tuning = TypingRule.Tuning(); tuning.stopAfter = 4; tuning.longAfter = 14; tuning.restGap = 30
        sensor.tuning = tuning
        let t = Timer(timeInterval: 0.25, repeats: true) { _ in MainActor.assumeIsolated { keys.count &+= keys.perTick } }
        RunLoop.main.add(t, forMode: .common)
        keys.timer = t
        defer { t.invalidate(); app.setLink("typing", false) }
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        func reset() async {
            keys.perTick = 0
            a.recall(to: CGPoint(x: vf.midX - 300, y: vf.minY + 200))
            b.recall(to: CGPoint(x: vf.midX + 300, y: vf.minY + 200))
            _ = await waitUntil(5) { onFloor(a) && onFloor(b) && a.mode != .falling && b.mode != .falling }
            for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 60) }
            stage.forget(.typing)
            stage.resetLinkCooldowns()
        }
        let typers = { [a, b].filter { $0.propShown == .keyboard && $0.mode == .sitting } }

        await reset()
        app.setLink("typing", true)
        check("打开「陪你一起打字」（不要权限，马上开）", app.linkHub.isEnabled(.typing) && app.settings.linkSwitches["typing"] == true)
        // 1. 一下子涨 40（像粘贴快捷键、按住一个键）：不算打字
        keys.count &+= 40
        await wait(3000)
        check("一下子按很多不算打字", typers().isEmpty)
        // 2. 连着打（每秒 8 下）：一只坐下敲小键盘
        let started = Date()
        keys.perTick = 2
        let sat = await waitUntil(8) { !typers().isEmpty }
        check("连着打字：坐下敲小键盘", sat, "a：\(a.mode) b：\(b.mode)")
        check("只派一只", typers().count == 1)
        guard let k = typers().first else { return }
        check("大约 4 秒后坐下", Date().timeIntervalSince(started) < 6.5, "\(Date().timeIntervalSince(started)) 秒")
        await wait(2500)
        check("一直打：一直坐着敲", typers().first === k)
        await shotMany("真打字-敲键盘", [k])
        // 3. 停一下（3 秒，比「不打了」短）：还坐着
        keys.perTick = 0
        await wait(2500)
        keys.perTick = 2
        await wait(1000)
        check("停一下想一想：还坐着", typers().first === k)
        // 4. 累计打到「很久」（自测缩短成 14 秒）：叫你歇会儿手
        let longLines = ["歇会儿手吧", "手酸不酸呀", "打了好久了~"]
        let rest = await waitUntil(14) { [a, b].contains { longLines.contains($0.lastSaid) } }
        check("打了很久：「歇会儿手吧」", rest, "a：\(a.lastSaid) b：\(b.lastSaid)")
        check("是敲键盘那只说的", longLines.contains(k.lastSaid))
        // 5. 不打了：4 秒后站起来、收起键盘
        keys.perTick = 0
        await wait(2000)
        check("刚停下还坐着", typers().first === k)
        let up = await waitUntil(6) { k.prop == nil && k.mode != .sitting }
        check("不打了：收起键盘站起来", up, "\(k.mode) \(String(describing: k.propShown))")
        // 6. 开视频会议时打字：大家躲在边上，谁都不出来
        await reset()
        stage.dispatch(.meetingStarted("自测会议"), force: true)
        let hid = await waitUntil(3) { a.isHidden && b.isHidden }
        check("开会：大家躲到边上", hid)
        keys.perTick = 2
        await wait(6000)
        check("开会时打字：躲着的不出来", typers().isEmpty && a.isHidden && b.isHidden, "a：\(a.mode) b：\(b.mode)")
        keys.perTick = 0
        stage.dispatch(.meetingEnded, force: true)
        await wait(5000)                                // 等「不打了」
        // 7. 全藏起来时打字：放出来不会每只都坐着敲键盘
        await reset()
        stage.setConcealed(true)
        keys.perTick = 2
        await wait(6000)
        stage.setConcealed(false)
        await wait(800)
        check("藏起来时打字：放出来不会都在敲键盘", a.activity == nil && b.activity == nil,
              "a：\(String(describing: a.activity)) \(a.mode) b：\(String(describing: b.activity)) \(b.mode) 在打字：\(sensor.isTyping)")
        keys.perTick = 0
        await wait(5000)
        // 8. 关掉：再打也不理
        await reset()
        app.setLink("typing", false)
        check("关掉了", !app.linkHub.isEnabled(.typing) && app.settings.linkSwitches["typing"] == false)
        keys.perTick = 2
        await wait(6000)
        check("关掉以后打字不理", typers().isEmpty)
        keys.perTick = 0
    }

    /// 3.4 下载完成：真的看文件夹——数据副本里的假「下载」文件夹，不碰你真的。
    /// 照浏览器的样子造文件：先是 .crdownload，写完改名，打上「从网上下载的」标记
    private func downloadsRun(_ a: PetController, _ b: PetController) async {
        section("下载完成：真的看文件夹")
        let folder = app.downloadsFolder()
        let env = ProcessInfo.processInfo.environment
        guard folder.path.hasPrefix(env["DESKPET_DATA_DIR"] ?? "/nowhere") else {
            check("用的是假的下载文件夹（不是你的）", false, folder.path); return
        }
        check("用的是假的下载文件夹（不是你的）", true)
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        var revealed: [String] = []
        let oldReveal = stage.revealFile
        stage.revealFile = { revealed.append($0) }
        defer { stage.revealFile = oldReveal }
        func reset() async {
            a.recall(to: CGPoint(x: vf.midX - 170, y: vf.minY + 200))
            b.recall(to: CGPoint(x: vf.midX + 170, y: vf.minY + 200))
            _ = await waitUntil(5) { onFloor(a) && onFloor(b) && a.mode != .falling && b.mode != .falling }
            for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 60) }
            stage.forget(.downloads)
            stage.resetLinkCooldowns()
        }
        func make(_ name: String, quarantine: Bool = true, bytes: Int = 4000) -> String {
            let path = folder.appendingPathComponent(name).path
            FileManager.default.createFile(atPath: path, contents: Data(count: bytes))
            if quarantine {
                let q = "0081;\(String(Int(Date().timeIntervalSince1970), radix: 16));DeskPet自测;"
                _ = q.withCString { setxattr(path, "com.apple.quarantine", $0, strlen($0), 0, 0) }
            }
            return path
        }
        let fetched = { (name: String) -> PetController? in
            [a, b].first { p in if case .file(let n, _)? = p.propShown, n == name, !p.isFetching { return true } else { return false } }
        }

        app.setLink("downloads", true)
        let on = await waitUntil(5) { self.app.linkHub.isEnabled(.downloads) }
        check("打开「下载完成」（假文件夹能读，不弹系统框）", on)
        await reset()

        // 1. Chrome 的样子：下载中 → 改名 → 2 秒不变才算
        let part = make("旅行照片.zip.crdownload", bytes: 1000)
        await wait(1200)
        let noFile = { [a, b].allSatisfy { p in
            if p.isFetching { return false }
            if case .file? = p.prop { return false }
            return true
        } }
        check("下载中（.crdownload）不反应", noFile())
        // 接着写（像浏览器一样往同一个文件里追加，不换文件，隔离标记还在）
        if let h = FileHandle(forWritingAtPath: part) { h.seekToEndOfFile(); h.write(Data(count: 8000)); h.closeFile() }
        let final = folder.appendingPathComponent("旅行照片.zip").path
        try? FileManager.default.moveItem(atPath: part, toPath: final)
        let early = [a, b].contains { $0.isFetching }
        let got = await waitUntil(40) { fetched("旅行照片.zip") != nil }
        check("下完了：派一只去取、叼回来", got && !early, "a=\(String(describing: a.propShown)) b=\(String(describing: b.propShown))")
        if let p = fetched("旅行照片.zip") {
            check("只派了一只", [a, b].filter { if case .file? = $0.propShown { return true } else { return false } }.count == 1)
            await shotMany("真下载-叼回来", [p])
            p.testPoke()
            check("点一下在访达里显示的是这个文件", revealed == [final], "\(revealed)")
        }

        // 2. 自己拖进来的（没有「从网上下载」标记）：不算
        await reset()
        _ = make("自己拖进来的.txt", quarantine: false)
        await wait(4000)
        check("自己拖进来的文件不反应", noFile())

        // 3. 一下子下好几个：只去一趟，说「等 2 个」
        await reset()
        _ = make("发票-1.pdf"); _ = make("发票-2.pdf")
        let two = await waitUntil(40) { fetched("发票-1.pdf 等 2 个") != nil }
        check("同时下好几个：只取一趟，名字写「等 2 个」", two,
              "a=\(String(describing: a.propShown)) b=\(String(describing: b.propShown))")

        // 4. 关掉：再下也不理
        app.setLink("downloads", false)
        await reset()
        _ = make("关掉以后.pdf")
        await wait(4000)
        check("关掉以后不再反应", noFile() && !app.linkHub.isEnabled(.downloads))
        for n in ["旅行照片.zip", "自己拖进来的.txt", "发票-1.pdf", "发票-2.pdf", "关掉以后.pdf"] {
            try? FileManager.default.removeItem(at: folder.appendingPathComponent(n))
        }
    }

    /// 菜单栏面板截一张（只截那个窗口，不抢焦点）；再让面板自己画一张（锁屏时也能看）
    private func panelShot(_ name: String) async {
        app.showPanel()
        await wait(700)
        guard let dir = shotsDir, app.panelWindow.isShown else { return }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(app.panelWindow.windowNumber)", "\(dir)/\(name).png"]
        try? p.run(); p.waitUntilExit()
        try? app.panelWindow.render()?.representation(using: .png, properties: [:])?
            .write(to: URL(fileURLWithPath: "\(dir)/\(name)-自己画.png"))
    }

    /// 3.3 番茄钟：缩短成几秒，从开始、暂停、继续、休息、下一个、跳过到结束走一遍；存盘读回来一样
    private func pomodoroRun(_ a: PetController, _ b: PetController) async {
        section("番茄钟")
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 5) }
        check("番茄钟默认开着、能开关", app.settings.isOn(.pomodoro) && app.linkInfos().first { $0.id == "pomodoro" }?.ready == true)
        app.settings.pomodoro = Pomodoro(lengths: .init(focus: 5, shortBreak: 3, longBreak: 3))
        check("没开始：菜单栏只有图标", app.statusButton?.title.isEmpty == true)
        check("面板上有番茄钟一块", app.panelModel.pomodoro?.phase == .idle || app.pomodoroInfo()?.phase == .idle)

        await panelShot("p01-面板-番茄钟没开始")
        app.panelWindow.close()
        app.pomodoro(.start)
        check("开始：在专注", app.settings.pomodoro.phase == .focus && app.pomodoroTimer != nil)
        check("专注时免打扰", stage.quiet.reason == .focus)
        let both = await waitUntil(3) { [a, b].allSatisfy { $0.activity == .reading } }
        check("两只都拿起书（一只比一只晚一点）", both)
        await wait(1200)
        let title = app.statusButton?.title ?? ""
        check("菜单栏显示剩余时间", title.contains("0:0"), "「\(title)」")
        let menu = app.pomodoroMenuItem()
        check("右键菜单里有番茄钟：暂停 / 跳过 / 结束", menu?.title.hasPrefix("番茄钟：专注中") == true
              && menu?.submenu?.items.map(\.title).prefix(3) == ["暂停", "跳过，直接休息", "结束番茄钟"],
              "\(menu?.title ?? "nil") \(menu?.submenu?.items.map(\.title) ?? [])")
        await panelShot("p02-面板-番茄钟专注中")
        check("面板开着没抢焦点", app.panelWindow.isShown && !NSApp.isActive, "开着=\(app.panelWindow.isShown) App在前台=\(NSApp.isActive)")
        app.panelWindow.close()

        app.pomodoro(.pause)
        let left = app.settings.pomodoro.remaining(now: Date())
        let down = await waitUntil(3) { [a, b].allSatisfy { $0.activity == nil } }
        check("暂停：放下书、不再安静", down && stage.quiet.reason != .focus)
        await wait(1500)
        check("暂停时不走", abs(app.settings.pomodoro.remaining(now: Date()) - left) < 0.01 && app.pomodoroTimer == nil)
        check("菜单栏显示暂停", app.statusButton?.title.contains("⏸") == true)
        await panelShot("p03-面板-番茄钟暂停")
        app.panelWindow.close()
        app.pomodoro(.resume)
        let again = await waitUntil(3) { [a, b].allSatisfy { $0.activity == .reading } }
        check("继续：又拿起书", again && app.pomodoroTimer != nil)

        // 专注满了：休息
        let rested = await waitUntil(8) { app.settings.pomodoro.phase == .shortBreak }
        check("时间到：自己进入休息", rested)
        check("今天完成 1 个", app.settings.pomodoro.doneToday(now: Date()) == 1)
        let putDown = await waitUntil(3) { [a, b].allSatisfy { $0.activity == nil } }
        check("休息：放下书", putDown)
        let lines = ["休息一下!", "起来动一动~", "休息时间到!"]
        let called = await waitUntil(3) { [a, b].contains { lines.contains($0.lastSaid) } }
        check("叫你起来动一动", called, "a：\(a.lastSaid) b：\(b.lastSaid)")
        await shotMany("番茄钟-休息", [a, b])
        // 存盘：读回来一样（App 重开接着算）
        let saved = app.store.loadSettings().pomodoro
        check("存盘了，重开能接着算", saved == app.settings.pomodoro, "\(saved.phase) vs \(app.settings.pomodoro.phase)")

        // 休息完：自己开始下一个
        let next = await waitUntil(6) { app.settings.pomodoro.phase == .focus }
        check("休息完：接着下一个专注", next && app.settings.pomodoro.round == 1)
        let readAgain = await waitUntil(3) { [a, b].allSatisfy { $0.activity == .reading } }
        check("又坐下看书", readAgain)

        app.pomodoro(.skip)
        check("跳过专注：直接休息、不算完成", app.settings.pomodoro.phase == .shortBreak
              && app.settings.pomodoro.doneToday(now: Date()) == 1)
        app.pomodoro(.skip)
        check("跳过休息：开始下一个", app.settings.pomodoro.phase == .focus)
        app.pomodoro(.stop)
        let stopped = await waitUntil(3) { [a, b].allSatisfy { $0.activity == nil } }
        check("结束：停下、放下书、菜单栏只剩图标", app.settings.pomodoro.phase == .idle && app.pomodoroTimer == nil
              && stopped && app.statusButton?.title.isEmpty == true)
        check("结束后不再安静", stage.quiet.reason != .focus)

        // 在设置里关掉番茄钟：正在走的停下，菜单里也没有了
        app.pomodoro(.start)
        app.setLink("pomodoro", false)
        check("关掉番茄钟：停下、菜单里没有了", app.settings.pomodoro.phase == .idle && app.pomodoroMenuItem() == nil
              && app.panelModel.pomodoro == nil && [a, b].allSatisfy { $0.activity == nil })
        app.pomodoro(.start)
        check("关掉时按开始没反应", app.settings.pomodoro.phase == .idle)
        app.setLink("pomodoro", true)
        check("再打开：回来了", app.pomodoroMenuItem() != nil)
        await wait(1500)
        check("关了马上又打开：排队晚到的那只不会自己坐下看书", [a, b].allSatisfy { $0.activity == nil })
        _ = vf
    }

    /// 3.2 的真感官：开关真的启动 / 停掉感官；真截一张小图（存在你指定的文件夹里，不放桌面），看它会不会比耶
    private func realSensors(_ a: PetController, _ b: PetController) async {
        section("电脑联动：真感官")
        let hub = app.linkHub!
        let expected: Set<PetLink> = [.heat, .apps, .copy, .screenshot]
        check("不要权限的几项都接上了", expected.isSubset(of: hub.ready), "\(hub.ready.map(\.rawValue))")
        let hasBattery = hub.ready.contains(.battery)
        print("这台 Mac \(hasBattery ? "有" : "没有")电池")
        // 读数看一眼是不是正常（不判断，只打印）
        let t0 = SystemReadings.cpuTicks()
        await wait(1000)
        if let t0, let t1 = SystemReadings.cpuTicks(), t1.total > t0.total {
            print("CPU 占用（这一秒）：\(Int(Double(t1.busy - t0.busy) / Double(t1.total - t0.total) * 100))%")
        }
        print("电量：\(SystemReadings.battery().map { "\($0.percent)%\($0.onAC ? " 插着电" : "")" } ?? "没有电池")，麦克风在用：\(SystemReadings.micInUse())")
        check("能读到 CPU 占用", t0 != nil)
        check("默认开着的都在跑", hub.ready.allSatisfy { hub.isEnabled($0) == app.settings.isOn($0) })
        app.performSetting(.setLink("copy", false))
        check("关掉「复制」：感官停了、记下来了", !hub.isEnabled(.copy) && app.settings.linkSwitches["copy"] == false)
        app.performSetting(.setLink("copy", true))
        check("再打开", hub.isEnabled(.copy) && app.settings.isOn(.copy))
        check("设置页里这几项的开关能用了", app.linkInfos().filter { expected.contains(PetLink(rawValue: $0.id)!) }.allSatisfy(\.ready))

        // 真截图：要 Spotlight 收录的文件夹（/tmp 不收录），由跑自测的人给（DESKPET_INDEXED_DIR）
        guard let dir = ProcessInfo.processInfo.environment["DESKPET_INDEXED_DIR"] else {
            print("（没给 DESKPET_INDEXED_DIR，跳过真截图）"); return
        }
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        let file = dir + "/自测截图-\(Int(Date().timeIntervalSince1970)).png"
        stage.resetLinkCooldowns()
        for p in [a, b] { here(p); p.noteInteraction(); p.force(.idle, duration: 30) }
        await wait(300)
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-R0,0,24,24", file]      // 屏幕左上角 24×24 一小块
        try? p.run(); p.waitUntilExit()
        let lines = ["咔嚓! 拍到我了吗", "茄子~", "要把我拍好看点!"]
        let posed = await waitUntil(8) { [a, b].contains { lines.contains($0.lastSaid) } }
        check("真截一张图：有一只比耶", posed, "a：\(a.lastSaid) b：\(b.lastSaid)")
        if let who = [a, b].first(where: { lines.contains($0.lastSaid) }) { await shotMany("真截图-比耶", [who]) }
        try? FileManager.default.removeItem(atPath: file)
    }
}
