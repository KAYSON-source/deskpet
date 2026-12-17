import AppKit
import PetCore
import PetRender

// 第 6 阶段「鼠标跟班」：把 Tagalong（怎么动）画出来。
//
// 一个点不到的窗口（点击直接穿过去），里面是缩小的同一套骨骼。每帧由舞台驱动：
// 读指针 → Tagalong 走一步 → 把跟班的样子对应到骨骼现有的动作上。
//
// 省电：挪窗口很贵（每次都要和窗口管理进程来回好几趟），所以窗口比跟班大一圈，平时只在窗口里挪图层；
// 跟班快走到窗口边上才把窗口整个挪过去。图层都按屏幕坐标摆在 world 里，窗口挪了 world 反着挪，屏幕上看不出来

/// 指针从哪来：真鼠标，或者自测编好的路线
@MainActor package protocol PointerSource: AnyObject {
    /// 这一帧的指针。按了什么只给一次
    func read(now: Double) -> PointerInput
    /// 不用了（拿掉监听）
    func stop()
}

/// 真鼠标：位置每帧读一次；按键用监听攒起来。只知道按了哪个键，不知道点在哪个 App、点了什么；不用申请权限
@MainActor package final class SystemPointer: PointerSource {
    private var pending: [PointerClick] = []
    private var monitors: [Any] = []

    package init() {
        let mask: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown]
        // 别的 App 里按的
        if let m = NSEvent.addGlobalMonitorForEvents(matching: mask, handler: { [weak self] e in
            MainActor.assumeIsolated { self?.note(e) }
        }) { monitors.append(m) }
        // 自己 App 的窗口里按的（全局监听收不到这些）
        if let m = NSEvent.addLocalMonitorForEvents(matching: mask, handler: { [weak self] e in
            MainActor.assumeIsolated { self?.note(e) }
            return e
        }) { monitors.append(m) }
    }

    private func note(_ e: NSEvent) {
        guard pending.count < 8 else { return }
        if e.type == .rightMouseDown { pending.append(.right) }
        else if e.clickCount == 2 { pending.append(.double) }
        else if e.clickCount == 1 { pending.append(.single) }
    }

    package func read(now: Double) -> PointerInput {
        defer { pending.removeAll() }
        return PointerInput(NSEvent.mouseLocation, clicks: pending, buttonDown: NSEvent.pressedMouseButtons & 1 != 0)
    }

    package func stop() {
        for m in monitors { NSEvent.removeMonitor(m) }
        monitors.removeAll()
    }
}

/// 跟班的窗口：和桌宠窗口一样透明、不抢焦点，但**永远点不到**，而且比桌宠高一层
final class TagalongPanel: PetPanel {
    override init(size: NSSize) {
        super.init(size: size)
        ignoresMouseEvents = true
        level = NSWindow.Level(rawValue: NSWindow.Level.floating.rawValue + 2)
    }
    /// 不让任何地方把它改回能点
    override var ignoresMouseEvents: Bool {
        get { true }
        set { super.ignoresMouseEvents = true }
    }
}

@MainActor package final class TagalongActor {
    /// 是哪一只的跟班
    package let petID: UUID?
    package let motion: Tagalong
    let panel: TagalongPanel
    private let view = NSView()
    /// 按屏幕坐标摆东西的那一层（position = 窗口原点的相反数）
    private let world = CALayer()
    private let shadow = CAGradientLayer()
    /// 转圈、歪头、晕的时候整个转（绕脚底），蹦起来往上挪
    private let spinHost = CALayer()
    /// 骨骼缩小
    private let rigHost = CALayer()
    private let fx = CALayer()
    private var rig: PetRig
    /// 帮忙搬：头顶顶着的小纸箱
    private let cargo = CALayer()
    /// 晕了：绕着头转的星星
    private let halo = CALayer()
    private var haloOn = false
    /// 说话的气泡：跟着跟班走，摆在离指针远的那一侧（不挡箭头）
    private let bubbleHost = CALayer()
    private let bubble = Bubble()
    private var bubbleOn = false
    private var talkUntil = -1.0
    /// 最后说的一句话（自测用）
    package private(set) var lastSaid = ""
    private var pointer: PointerSource
    /// 这一帧指针尖在哪（气泡要让开箭头）
    private var tip: CGPoint?
    /// 缩小到多少（相对骨骼的原大小）
    package private(set) var scale: CGFloat
    private var winSize = CGSize.zero
    /// 跟班自己占的那块（含蹦起来、头顶冒的东西）：宽、高，脚底离下边多远
    private var content = CGSize.zero
    private var feetY: CGFloat = 0
    /// 窗口原点（屏幕坐标）；nil = 还没放
    private var origin: NSPoint?
    /// 窗口比跟班每边大这么多
    static let slack: CGFloat = 200

    private var mode = PetMode.sitting
    private var modeStart = 0.0
    private let t0 = CACurrentMediaTime()
    private var nextParticle = 0.0
    private var lastSettingsPoll = -1e9
    private let blinkSeed = Double.random(in: 0..<100)
    private var emojiCache: [String: CGImage] = [:]
    /// 系统的「减弱动态效果」。自测可以直接设
    package var reduceMotionOverride: Bool? {
        didSet { motion.reduceMotion = reduceMotionOverride ?? NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
    }
    /// 挪了几次窗口（自测：睡着时应该一次都不挪）
    package private(set) var windowMoves = 0
    /// 发生的事（App 用来冒气泡；自测记下来）
    package var onEvent: ((TagEvent) -> Void)?
    package private(set) var shown = false

    /// - scale: 缩小到多少（相对骨骼原大小 = 桌宠大小 × TagalongSize.factor）
    package init(petID: UUID?, assets: PetAssets, style: PetStyle, outfit: Outfit, scale: CGFloat,
                 pointer: PointerSource? = nil) {
        self.petID = petID
        self.scale = scale
        self.pointer = pointer ?? SystemPointer()
        rig = RigFactory.make(style, assets)
        rig.setOutfit(outfit)
        motion = Tagalong(size: .zero)
        panel = TagalongPanel(size: NSSize(width: 100, height: 100))
        panel.contentView = view
        view.wantsLayer = true
        let L = view.layer!
        L.backgroundColor = .clear
        shadow.type = .radial
        shadow.colors = [CGColor(gray: 0, alpha: 0.2), CGColor(gray: 0, alpha: 0)]
        shadow.startPoint = CGPoint(x: 0.5, y: 0.5)
        shadow.endPoint = CGPoint(x: 1, y: 1)
        world.anchorPoint = .zero
        world.bounds = .zero
        L.addSublayer(world)
        world.addSublayer(shadow)
        world.addSublayer(spinHost)
        spinHost.addSublayer(rigHost)
        rigHost.addSublayer(rig.root)
        cargo.contentsGravity = .resizeAspect
        cargo.isHidden = true
        spinHost.addSublayer(cargo)
        halo.isHidden = true
        spinHost.addSublayer(halo)
        world.addSublayer(fx)
        bubbleHost.bounds = .zero
        bubbleHost.anchorPoint = .zero
        world.addSublayer(bubbleHost)
        bubbleHost.addSublayer(bubble.container)
        layout()
        pollSettings(now: 0)
    }

    // MARK: 大小

    package func setScale(_ s: CGFloat) {
        guard s != scale else { return }
        scale = s
        layout()
    }

    /// 窗口大小、骨骼缩放、Tagalong 用的身体大小
    private func layout() {
        let s = scale
        let fig = rig.hitRect.union(rig.headRect)
        motion.size = CGSize(width: 2 * max(-fig.minX, fig.maxX) * s, height: fig.maxY * s)
        content = CGSize(width: ceil(max(K.winW * s, 120)), height: ceil(K.winH * s + 60))
        winSize = CGSize(width: content.width + 2 * Self.slack, height: content.height + 2 * Self.slack)
        feetY = ceil(K.feetY * s)
        panel.setContentSize(winSize)
        view.frame = CGRect(origin: .zero, size: winSize)
        CATransaction.begin(); CATransaction.setDisableActions(true)
        shadow.bounds = CGRect(x: 0, y: 0, width: 84 * s, height: 16 * s)
        spinHost.bounds = .zero
        rigHost.bounds = .zero
        rigHost.position = .zero
        rigHost.setAffineTransform(CGAffineTransform(scaleX: s, y: s))
        fx.bounds = .zero
        fx.anchorPoint = .zero
        fx.position = .zero
        let k = particleScale
        cargo.contents = emoji("📦")
        cargo.bounds = CGRect(x: 0, y: 0, width: 26 * k, height: 26 * k)
        halo.position = CGPoint(x: 0, y: motion.size.height * 0.95)
        CATransaction.commit()
        if haloOn { haloOn = false; setHalo(true) }
        origin = nil
    }

    /// 换了造型、装扮、照片：换一副骨骼（位置不变）
    package func setLook(assets: PetAssets, style: PetStyle, outfit: Outfit) {
        rig.root.removeFromSuperlayer()
        rig = RigFactory.make(style, assets)
        rig.setOutfit(outfit)
        rigHost.addSublayer(rig.root)
        layout()
    }

    /// 从这儿出发跑向指针（打开跟班时从桌面上那只的位置出发）
    package func place(at feet: CGPoint) { motion.place(at: feet, now: CACurrentMediaTime()) }

    /// 脚底在哪（屏幕坐标）
    package var feet: CGPoint { motion.feet }
    /// 身子占的那块（屏幕坐标，算上蹦起来的高度）
    package var bodyRect: CGRect { motion.box.offsetBy(dx: 0, dy: motion.lift) }

    // MARK: 出现 / 收起

    package func show() {
        guard !shown else { return }
        shown = true
        if PetStore.offscreenTest { panel.alphaValue = 0; panel.ignoresMouseEvents = true }
        panel.orderFrontRegardless()
    }

    package func hide() {
        guard shown else { return }
        shown = false
        hush()
        panel.orderOut(nil)
    }

    /// 不用了：收起窗口、拿掉鼠标监听
    package func close() {
        hide()
        pointer.stop()
    }

    /// 换一个指针来源（自测用编好的路线）
    package func usePointer(_ p: PointerSource) {
        pointer.stop()
        pointer = p
    }

    // MARK: 每帧

    /// 停着、不动、不做动作（舞台降帧率用）
    package var isCalm: Bool {
        motion.pose.isResting && motion.action == nil && motion.lift == 0
    }

    /// 窗口号（自测只截这个窗口）
    package var windowNumber: Int { panel.windowNumber }
    package var windowFrame: CGRect { panel.frame }
    package var isKeyWindow: Bool { panel.isKeyWindow }
    package var clickThrough: Bool { panel.ignoresMouseEvents }

    func update(_ dt: Double, now: Double, screens: [CGRect]) {
        pollSettings(now: now)
        let input = pointer.read(now: now)
        tip = input.location
        let events = motion.step(dt: dt, now: now, pointer: input, screens: screens)
        for e in events { react(e, now: now) }
        render(now: now)
        placeBubble(now: now, screens: screens)
        applyWindowPosition()
    }

    // MARK: 说话

    /// 冒个气泡。字号和桌面上的一样（跟班缩小了，字不缩）
    package func say(_ s: String, duration: Double = 2.8) {
        lastSaid = s
        let now = CACurrentMediaTime()
        talkUntil = now + min(duration * 0.6, 0.4 + 0.11 * Double(s.count))
        // 气泡摆在头顶，靠离指针远的那边对齐：箭头在左上，气泡的左边不越过跟班身子的左边
        let half = motion.size.width / 2
        let far: CGFloat = 1e4
        let (lo, hi) = motion.side.x > 0 ? (-min(half, 22), far) : (-far, min(half, 22))
        bubble.show(s, anchorX: 0, bottomY: motion.size.height * 0.9, until: now + duration,
                    visMin: lo, visMax: hi, maxY: far)
        bubbleOn = true
        if shown { placeBubble(now: now, screens: NSScreen.screens.map(\.visibleFrame)) }
    }

    /// 收起气泡
    package func hush() {
        bubble.hide()
        bubbleOn = false
    }

    /// 气泡在屏幕上的位置；没在说话时 nil（自测用）
    package var bubbleFrame: CGRect? { bubbleRect }

    /// 气泡在世界里的位置（屏幕坐标）；没在说话时 nil
    private var bubbleRect: CGRect? {
        bubbleOn ? bubble.container.frame.offsetBy(dx: bubbleHost.position.x, dy: bubbleHost.position.y) : nil
    }

    /// 气泡跟着跟班走，出不了屏幕
    private func placeBubble(now: Double, screens: [CGRect]) {
        guard bubbleOn else { return }
        bubble.tick(now)
        if bubble.container.opacity == 0 { bubbleOn = false; return }
        let f = bubble.container.frame
        var p = CGPoint(x: motion.feet.x, y: motion.feet.y + motion.lift * 0.5)
        let area = screens.first(where: { $0.contains(motion.feet) }) ?? screens.first
        func clamp() {
            guard let area else { return }
            p.x = min(max(p.x, area.minX + 2 - f.minX), area.maxX - 2 - f.maxX)
            p.y = min(p.y, area.maxY - 2 - f.maxY)
        }
        clamp()
        // 别压着箭头：先往离指针远的那边让，让不开（贴着屏幕边）再往上挪
        if let tip {
            let c = motion.cursorSize
            let arrow = CGRect(x: tip.x, y: tip.y - c.height, width: c.width, height: c.height).insetBy(dx: -6, dy: -6)
            var b = f.offsetBy(dx: p.x, dy: p.y)
            if b.intersects(arrow) {
                p.x += motion.side.x > 0 ? arrow.maxX - b.minX : arrow.minX - b.maxX
                clamp()
                b = f.offsetBy(dx: p.x, dy: p.y)
                if b.intersects(arrow) { p.y += arrow.maxY - b.minY; clamp() }
            }
        }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        bubbleHost.position = p
        CATransaction.commit()
    }

    /// 头顶冒几个小 emoji（桌面上那只的「爱心」「汗」这些，跟班期间冒在跟班头上）
    package func puff(_ s: String, count: Int, size: CGFloat, rise: CGFloat) {
        burst(s, count: count, size: size, rise: rise * 0.6)
    }

    /// 减弱动态效果、指针大小：两秒看一次（很少改，没必要每帧读）
    private func pollSettings(now: Double) {
        guard now - lastSettingsPoll > 2 else { return }
        lastSettingsPoll = now
        motion.reduceMotion = reduceMotionOverride ?? NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        // 系统设置 → 辅助功能 → 显示 → 指针大小（1…4 倍）
        let k = UserDefaults(suiteName: "com.apple.universalaccess")?.double(forKey: "mouseDriverCursorSize") ?? 0
        let f = CGFloat(k >= 1 ? min(k, 4) : 1)
        motion.cursorSize = CGSize(width: 17 * f, height: 24 * f)
    }

    // MARK: 画

    /// 跟班的样子对应到骨骼现有的动作上
    private func render(now: Double) {
        let m = motion
        let t = now - t0
        var mode: PetMode
        switch m.pose {
        case .run, .dash, .carry: mode = .walking
        case .stand, .dizzy: mode = .idle
        case .sit: mode = .sitting
        case .lie: mode = .lying
        case .sleep: mode = .sleeping
        }
        var rot: CGFloat = 0, flip: CGFloat = 1
        let calm = m.reduceMotion
        if let a = m.action {
            let p = CGFloat(m.actionProgress)
            switch a {
            case .hop: mode = .happy
            case .spin:
                mode = .happy
                flip = cos(2 * .pi * p)                              // 转一圈：正面 → 侧面 → 背面 → 回来
                if abs(flip) < 0.08 { flip = flip < 0 ? -0.08 : 0.08 }
            case .tilt: rot = -m.facing * 0.3 * sin(.pi * p)
            case .startle: mode = .excited
            }
        }
        if m.pose == .dizzy && !calm { rot = 0.2 * CGFloat(sin(t * 8)) }
        if mode != self.mode { self.mode = mode; modeStart = now }

        let carry = m.pose == .carry
        rig.update(RigState(mode: mode, t: t, modeTime: now - modeStart, facing: m.facing, walkPhase: m.runPhase,
                            squash: 1, swing: 0, talking: now < talkUntil, blinkSeed: blinkSeed))
        setHalo(m.pose == .dizzy)

        CATransaction.begin(); CATransaction.setDisableActions(true)
        spinHost.position = CGPoint(x: m.feet.x, y: m.feet.y + m.lift)
        shadow.position = m.feet
        spinHost.setAffineTransform(CGAffineTransform(scaleX: flip, y: 1).rotated(by: rot))
        // 影子：蹦得越高越小越淡
        let h = max(1, m.size.height)
        let k = max(0.3, 1 - m.lift / h * 2)
        shadow.opacity = Float(k)
        shadow.setAffineTransform(CGAffineTransform(scaleX: k, y: k))
        if cargo.isHidden == carry { cargo.isHidden = !carry }
        if carry {
            // 顶在头上，跟着步子一颠一颠
            let bob = calm ? 0 : CGFloat(abs(sin(m.runPhase))) * 2
            cargo.position = CGPoint(x: 0, y: m.size.height + cargo.bounds.height * 0.32 - 4 + bob)
            cargo.setAffineTransform(CGAffineTransform(rotationAngle: calm ? 0 : 0.06 * CGFloat(sin(m.runPhase))))
        }
        CATransaction.commit()

        // 睡着一直冒 Zzz
        guard now >= nextParticle else { return }
        if m.pose == .sleep {
            burst("💤", count: 1, size: 22, rise: 30)
            nextParticle = now + 2.4
        } else {
            nextParticle = now + 0.2
        }
    }

    /// 晕了：三颗星星绕着头转（减弱动态效果时不转，停在头顶）
    private func setHalo(_ on: Bool) {
        guard on != haloOn else { return }
        haloOn = on
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        halo.sublayers?.forEach { $0.removeFromSuperlayer() }
        halo.isHidden = !on
        guard on else { return }
        let k = particleScale
        let r = max(18, motion.size.width * 0.42)
        let ring = CGPath(ellipseIn: CGRect(x: -r, y: -r * 0.3, width: 2 * r, height: r * 0.6), transform: nil)
        let star = emoji("⭐")
        for i in 0..<3 {
            let l = CALayer()
            l.contents = star
            l.contentsGravity = .resizeAspect
            l.bounds = CGRect(x: 0, y: 0, width: 13 * k, height: 13 * k)
            let a = CGFloat(i) * 2 * .pi / 3
            l.position = CGPoint(x: r * cos(a), y: r * 0.3 * sin(a))
            if !motion.reduceMotion {
                let orbit = CAKeyframeAnimation(keyPath: "position")
                orbit.path = ring
                orbit.duration = 1.1
                orbit.repeatCount = .infinity
                orbit.calculationMode = .paced
                orbit.timeOffset = 1.1 * Double(i) / 3
                l.add(orbit, forKey: "orbit")
            }
            halo.addSublayer(l)
        }
    }

    /// 冒的小 emoji 放大多少（缩小后的跟班配原大小的 emoji 太小，看不见）
    private var particleScale: CGFloat { max(1, scale * 1.8) }

    private func emoji(_ s: String) -> CGImage {
        if let c = emojiCache[s] { return c }
        let img = Emoji.image(s, px: 64)
        emojiCache[s] = img
        return img
    }

    private func react(_ e: TagEvent, now: Double) {
        switch e {
        case .dizzy: burst("💫", count: 2, size: 22, rise: 14)
        case .woke: burst("❗", count: 1, size: 24, rise: 22)
        case .yawned: burst("🥱", count: 1, size: 22, rise: 18)
        case .fellAsleep: nextParticle = now + 0.6
        case .teleported: burst("💨", count: 2, size: 24, rise: 6)
        case .satDown, .recovered, .bumped, .switchedSide: break
        }
        onEvent?(e)
    }

    /// 头顶冒几个小 emoji（大小按缩小后的算，再稍微放大一点，不然太小看不见）
    private func burst(_ s: String, count: Int, size: CGFloat, rise: CGFloat) {
        let k = particleScale
        let top = motion.feet.y + motion.size.height + motion.lift
        let img = emoji(s)
        for i in 0..<count {
            let p = CGPoint(x: motion.feet.x + .random(in: -18...18) * k, y: top + .random(in: -6...4) * k)
            spawnParticle(img, at: p, size: size * k, rise: rise * k, dx: .random(in: -12...12) * k, delay: Double(i) * 0.12)
        }
    }

    private func spawnParticle(_ img: CGImage, at p: CGPoint, size: CGFloat, rise: CGFloat, dx: CGFloat, delay: Double) {
        let l = CALayer()
        l.contents = img
        l.contentsGravity = .resizeAspect
        l.bounds = CGRect(x: 0, y: 0, width: size, height: size)
        l.position = p
        l.opacity = 0
        fx.addSublayer(l)
        particlesSpawned += 1
        let move = CABasicAnimation(keyPath: "position")
        move.fromValue = NSValue(point: p)
        move.toValue = NSValue(point: CGPoint(x: p.x + dx, y: p.y + rise))
        let fade = CAKeyframeAnimation(keyPath: "opacity")
        fade.values = [0, 1, 1, 0]
        fade.keyTimes = [0, 0.15, 0.6, 1]
        let g = CAAnimationGroup()
        g.animations = [move, fade]
        g.duration = 1.1
        g.beginTime = CACurrentMediaTime() + delay
        g.fillMode = .both
        g.isRemovedOnCompletion = false
        g.timingFunction = CAMediaTimingFunction(name: .easeOut)
        CATransaction.begin()
        CATransaction.setCompletionBlock { MainActor.assumeIsolated { l.removeFromSuperlayer() } }
        l.add(g, forKey: "float")
        CATransaction.commit()
    }

    /// 自测：现在冒着几个小 emoji、一共冒过几个
    package var particleCount: Int { fx.sublayers?.count ?? 0 }
    package private(set) var particlesSpawned = 0

    /// 跟班自己占的那块（屏幕坐标）
    private var contentRect: CGRect {
        CGRect(x: motion.feet.x - content.width / 2, y: motion.feet.y - feetY, width: content.width, height: content.height)
    }

    /// 跟班自己占的那块在窗口里的位置（自测截图时裁出来）
    package var contentRectInWindow: CGRect {
        guard let o = origin else { return .zero }
        var c = contentRect
        if let b = bubbleRect { c = c.union(b) }
        return c.offsetBy(dx: -o.x, dy: -o.y)
    }

    /// 快走出窗口了才挪窗口（挪到跟班在正中间）；world 反着挪，屏幕上看不出来
    private func applyWindowPosition() {
        var c = contentRect
        if let b = bubbleRect { c = c.union(b) }
        if let o = origin, CGRect(origin: o, size: winSize).insetBy(dx: 4, dy: 4).contains(c) { return }
        let o = NSPoint(x: (c.midX - winSize.width / 2).rounded(), y: (c.midY - winSize.height / 2).rounded())
        CATransaction.begin(); CATransaction.setDisableActions(true)
        world.position = CGPoint(x: -o.x, y: -o.y)
        CATransaction.commit()
        panel.setFrameOrigin(o)
        origin = o
        windowMoves += 1
    }}
