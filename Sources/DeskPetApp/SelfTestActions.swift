import AppKit
import PetCore
import PetRender
import PetStage

/// `DeskPet --self-test-actions [--shots <目录>]`：2.2 的新动作和「在窗口上玩」。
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
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> DeskPet --self-test-actions")
            exit(2)
        }
        SelfTestWatchdog.arm("actions")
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
    private var floorY: CGFloat { (NSScreen.main ?? NSScreen.screens[0]).visibleFrame.minY }
    private func onFloor(_ a: PetController) -> Bool { abs(a.feet.y - floorY) < 1 }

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
    }
}
