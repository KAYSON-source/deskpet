import AppKit
import ImageIO
import PetCore
import PetStage

/// 自测用的指针：按编好的路线走，按键由自测塞进去。不碰真鼠标
@MainActor final class ScriptedPointer: PointerSource {
    var path: (Double) -> CGPoint
    var buttonDown = false
    private var pending: [PointerClick] = []

    init(at p: CGPoint) { path = { _ in p } }

    func hold(_ p: CGPoint) { path = { _ in p } }
    func click(_ c: PointerClick...) { pending += c }

    func read(now: Double) -> PointerInput {
        defer { pending.removeAll() }
        return PointerInput(path(now), clicks: pending, buttonDown: buttonDown)
    }
    func stop() {}
}

/// `Tufty --self-test-tagalong [--shots <目录>]`：鼠标跟班（6.2：画出来）。
///
/// 用编好的指针路线驱动（不动你的鼠标、不模拟点击、不抢焦点），逐个摆出姿势，只截跟班那一个小窗口；
/// 最后量一下 CPU。只能在数据副本上跑
@MainActor final class TagalongSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0
    private var events: [TagEvent] = []

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-tagalong")
            exit(2)
        }
        // 固定路线只验证跟班动作，避免真实前台窗口暂停舞台。全屏切换另见 FollowSelfTest。
        app.stage.testFullscreen = false
        app.stage.checkFullscreenNow()
        SelfTestWatchdog.arm("tagalong", seconds: 220)
        Task { @MainActor in
            await wait(1500)
            await run()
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
    private func wait(_ ms: Int) async { try? await Task.sleep(for: .milliseconds(ms)) }
    private var now: Double { CACurrentMediaTime() }

    /// 只截跟班那一个窗口，再裁出跟班那一块（窗口比跟班大一圈）
    private func shot(_ t: TagalongActor, _ name: String) {
        guard let dir = shotsDir else { return }
        shotIndex += 1
        let path = "\(dir)/t\(String(format: "%02d", shotIndex))-\(name).png"
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(t.windowNumber)", path]
        try? p.run()
        p.waitUntilExit()
        let url = URL(fileURLWithPath: path)
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil),
              let img = CGImageSourceCreateImageAtIndex(src, 0, nil) else { return }
        let k = CGFloat(img.width) / t.windowFrame.width
        let r = t.contentRectInWindow.insetBy(dx: -30, dy: -10)
        let crop = CGRect(x: r.minX * k, y: (t.windowFrame.height - r.maxY) * k, width: r.width * k, height: r.height * k).integral
        guard let out = img.cropping(to: crop),
              let dst = CGImageDestinationCreateWithURL(url as CFURL, "public.png" as CFString, 1, nil) else { return }
        CGImageDestinationAddImage(dst, out, nil)
        CGImageDestinationFinalize(dst)
    }

    private func notStealing(_ t: TagalongActor, _ what: String) {
        check("\(what)：点不到、没抢焦点", t.clickThrough && !t.isKeyWindow && !NSApp.isActive)
    }

    private func tipFree(_ t: TagalongActor, _ tip: CGPoint, _ what: String) {
        let m = Tagalong.tipMargin - 0.5
        check("\(what)：没挡住箭头尖", !t.motion.box.insetBy(dx: -m, dy: -m).contains(tip), "tip=\(tip) box=\(t.motion.box)")
    }

    /// 这段时间里进程用了多少 CPU（一个核的百分之几）
    private func cpu(_ seconds: Double) async -> Double {
        let c0 = clock_gettime_nsec_np(CLOCK_PROCESS_CPUTIME_ID), w0 = now
        await wait(Int(seconds * 1000))
        let c1 = clock_gettime_nsec_np(CLOCK_PROCESS_CPUTIME_ID), w1 = now
        return Double(c1 - c0) / 1e9 / (w1 - w0) * 100
    }

    // MARK: 测试

    private func run() async {
        guard let stage = app.stage, let pet = stage.actors.first(where: { $0.petID != nil }) ?? stage.actors.first else {
            check("数据副本里有一只在桌面上的桌宠", false)
            return
        }
        app.setPetsHidden(false)          // 数据副本可能是隐藏着退出的
        await wait(800)
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        let c = CGPoint(x: vf.midX - 200, y: vf.midY)
        let ptr = ScriptedPointer(at: c)
        let scale = CGFloat(stage.petScale * TagalongSize.medium.factor)
        let t = TagalongActor(petID: pet.petID, assets: pet.currentAssets, style: pet.style, outfit: pet.outfit,
                              scale: scale, pointer: ptr)
        t.reduceMotionOverride = false
        t.onEvent = { [weak self] e in self?.events.append(e) }
        stage.setTagalong(t)

        section("出现")
        await wait(1200)
        check("窗口出来了", t.shown && t.windowFrame.width > 0)
        check("永远点不到", t.clickThrough)
        check("比桌宠窗口高一层", (NSApp.windows.first { $0.windowNumber == t.windowNumber }?.level.rawValue ?? 0)
              > NSWindow.Level.floating.rawValue)
        check("坐在指针右下", t.motion.pose == .sit && t.motion.side == (1, -1) && t.motion.box.minX > c.x && t.motion.box.maxY < c.y)
        check("大小：设置里的「中」", abs(t.scale - scale) < 0.001 && t.motion.size.height > 25 && t.motion.size.height < 140,
              "\(t.motion.size)")
        tipFree(t, c, "坐着")
        notStealing(t, "出现")
        shot(t, "坐")

        section("跑")
        let s0 = now
        ptr.path = { n in CGPoint(x: c.x + CGFloat(n - s0) * 350, y: c.y - CGFloat(n - s0) * 60) }
        await wait(700)
        check("追：跑", t.motion.pose == .run, "\(t.motion.pose)")
        tipFree(t, ptr.path(now), "跑")
        shot(t, "跑")
        let far = CGPoint(x: c.x - 250, y: c.y + 120)
        ptr.hold(far)
        await wait(70)
        check("一下子离远了：冲刺", t.motion.pose == .dash, "\(t.motion.pose)")
        shot(t, "冲刺")
        await wait(900)

        section("帮忙搬")
        let s1 = now
        ptr.buttonDown = true
        ptr.path = { n in CGPoint(x: far.x + CGFloat(n - s1) * 300, y: far.y) }
        await wait(600)
        check("按住拖着走：帮忙搬", t.motion.pose == .carry, "\(t.motion.pose)")
        shot(t, "帮忙搬")
        ptr.buttonDown = false
        let here = ptr.path(now)
        ptr.hold(here)
        await wait(1600)
        check("停下：坐", t.motion.pose == .sit, "\(t.motion.pose)")

        section("按鼠标")
        ptr.click(.single)
        await wait(170)
        check("单击：蹦起来", t.motion.action == .hop && t.motion.lift > 5, "lift=\(t.motion.lift)")
        shot(t, "蹦")
        await wait(700)
        check("落回来", t.motion.action == nil && t.motion.lift < 1)
        ptr.click(.single, .double)
        await wait(260)
        check("双击：转圈", t.motion.action == .spin)
        shot(t, "转圈")
        await wait(800)
        ptr.click(.right)
        await wait(420)
        check("右键：歪头", t.motion.action == .tilt)
        shot(t, "歪头")
        await wait(800)
        notStealing(t, "按鼠标")

        section("停着")
        events.removeAll()
        t.motion.pretendIdle(for: 31, now: now)
        await wait(700)
        check("停了 30 秒：打哈欠、趴下", t.motion.pose == .lie && events.contains(.yawned), "\(t.motion.pose)")
        shot(t, "趴")
        let before = t.particlesSpawned
        t.motion.pretendIdle(for: 125, now: now)
        // 等到正冒着 Zzz 的时候截图
        for _ in 0..<30 where t.particlesSpawned == before || t.motion.pose != .sleep { await wait(100) }
        await wait(350)
        check("停了 2 分钟：睡着、冒 Zzz", t.motion.pose == .sleep && t.particlesSpawned > before, "\(t.motion.pose)")
        shot(t, "睡")
        let moves = t.windowMoves
        await wait(1500)
        check("睡着时窗口一动不动", t.windowMoves == moves && t.isCalm, "挪了 \(t.windowMoves - moves) 次")
        events.removeAll()
        ptr.hold(CGPoint(x: here.x + 40, y: here.y))
        await wait(150)
        check("指针一动：吓一跳醒过来", events.contains(.woke) && t.motion.action == .startle)
        shot(t, "吓一跳")
        await wait(1200)

        section("晃晕")
        events.removeAll()
        let s2 = now
        let mid = ptr.path(now)
        ptr.path = { n in CGPoint(x: mid.x + 150 * CGFloat(sin((n - s2) * 2 * .pi * 3)), y: mid.y) }
        await wait(1700)
        check("快速来回晃：晕了", t.motion.pose == .dizzy && events.contains(.dizzy), "\(t.motion.pose)")
        shot(t, "晕")
        ptr.hold(mid)
        await wait(2800)
        check("过一会儿缓过来", events.contains(.recovered) && t.motion.pose != .dizzy)

        section("减弱动态效果")
        t.reduceMotionOverride = true
        await wait(300)
        ptr.click(.single)
        await wait(170)
        check("单击：不蹦", t.motion.action == .hop && t.motion.lift == 0)
        ptr.click(.double)
        await wait(100)
        check("双击：只歪头，不转圈", t.motion.action == .tilt)
        shot(t, "减弱动态效果")
        t.reduceMotionOverride = false
        await wait(1000)

        section("靠边")
        let corner = CGPoint(x: vf.maxX - 20, y: vf.minY + 30)
        ptr.hold(corner)
        await wait(1500)
        check("靠右下角：换到指针左上", t.motion.side == (-1, 1) && vf.contains(t.motion.box))
        tipFree(t, corner, "靠边")
        shot(t, "靠边")
        ptr.hold(c)
        await wait(1500)
        check("回到中间：回到右下", t.motion.side == (1, -1))

        section("全部藏起来")
        app.setPetsHidden(true)
        await wait(300)
        check("跟班也藏起来", !t.shown && !(NSApp.windows.first { $0.windowNumber == t.windowNumber }?.isVisible ?? false))
        app.setPetsHidden(false)
        await wait(500)
        check("显示：跟班也回来", t.shown)
        notStealing(t, "藏起来又出来")

        section("别的造型")
        for (style, label) in [(PetStyle.hoodie, "大头小人"), (.cat, "猫猫"), (.mochi, "团子")] {
            let ts = TagalongActor(petID: pet.petID, assets: pet.currentAssets, style: style, outfit: pet.outfit,
                                   scale: scale, pointer: ptr)
            ts.reduceMotionOverride = false
            ptr.hold(c)
            stage.setTagalong(ts)
            await wait(1300)
            var poses: [TagPose] = [ts.motion.pose]
            shot(ts, "\(label)-坐")
            let s5 = now
            ptr.path = { n in CGPoint(x: c.x + CGFloat(n - s5) * 350, y: c.y) }
            await wait(600)
            poses.append(ts.motion.pose)
            shot(ts, "\(label)-跑")
            ptr.buttonDown = true
            await wait(300)
            poses.append(ts.motion.pose)
            shot(ts, "\(label)-帮忙搬")
            ptr.buttonDown = false
            let stop = ptr.path(now)
            ptr.hold(stop)
            await wait(1600)
            ts.motion.pretendIdle(for: 31, now: now)
            await wait(900)
            poses.append(ts.motion.pose)
            shot(ts, "\(label)-趴")
            ts.motion.pretendIdle(for: 125, now: now)
            await wait(1200)
            poses.append(ts.motion.pose)
            shot(ts, "\(label)-睡")
            ptr.hold(CGPoint(x: stop.x + 40, y: stop.y))
            await wait(1200)
            let s6 = now
            ptr.path = { n in CGPoint(x: stop.x + 40 + 150 * CGFloat(sin((n - s6) * 2 * .pi * 3)), y: stop.y) }
            await wait(1700)
            poses.append(ts.motion.pose)
            shot(ts, "\(label)-晕")
            ptr.hold(stop)
            check("\(label)：坐、跑、帮忙搬、趴、睡、晕都对", poses == [.sit, .run, .carry, .lie, .sleep, .dizzy], "\(poses)")
            notStealing(ts, label)
            await wait(2600)
        }

        section("CPU（一个核的百分比）")
        // 没有跟班的在最前和最后各量一次取平均；每种先停 2 秒再量
        stage.setTagalong(nil)
        await wait(2000)
        let none1 = await cpu(6)
        let t2 = TagalongActor(petID: pet.petID, assets: pet.currentAssets, style: pet.style, outfit: pet.outfit,
                               scale: scale, pointer: ptr)
        ptr.hold(c)
        stage.setTagalong(t2)
        await wait(2500)
        let sitting = await cpu(6)
        let s3 = now
        ptr.path = { n in
            let a = (n - s3) * 1.6
            return CGPoint(x: c.x + 260 * CGFloat(cos(a)), y: c.y + 160 * CGFloat(sin(a)))
        }
        await wait(1000)
        let m0 = t2.windowMoves
        let running = await cpu(6)
        let movesPerSec = Double(t2.windowMoves - m0) / 6
        ptr.hold(c)
        await wait(1500)
        t2.motion.pretendIdle(for: 125, now: now)
        await wait(2000)
        let sleeping = await cpu(6)
        stage.setTagalong(nil)
        await wait(2000)
        let none2 = await cpu(6)
        let none = (none1 + none2) / 2
        print(String(format: "   没有跟班 %.1f%%（%.1f / %.1f）  ·  坐着 %.1f%%  ·  跑着 %.1f%%（每秒挪窗口 %.1f 次）  ·  睡着 %.1f%%",
                     none, none1, none2, sitting, running, movesPerSec, sleeping))
        // CPU 受桌面上其他桌宠、你在不在用电脑影响，上下会跳，只设宽松的上限；稳的指标是挪窗口的次数
        check("跑着：窗口不是每帧都挪（每秒最多 6 次）", movesPerSec <= 6, String(format: "%.1f 次", movesPerSec))
        check("跑着比没有跟班多不到 5%", running - none < 5, String(format: "多了 %.1f%%", running - none))
        check("坐着、睡着比没有跟班多不到 3%", sitting - none < 3 && sleeping - none < 3,
              String(format: "坐 %.1f%% 睡 %.1f%%", sitting - none, sleeping - none))
        check("拿掉跟班：窗口收起", !t.shown && !t2.shown && stage.tagalong == nil)
    }
}
