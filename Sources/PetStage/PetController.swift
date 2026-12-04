import AppKit
import PetCore
import PetRender

/// 一只桌宠在桌面上的"组装件"：把大脑（PetBrain）、身体（PetBody）、外表（PetRig）和窗口连起来。
///
/// 每帧：读鼠标 / 空闲时间 → 大脑决定想干什么 → 身体按状态移动 → 身体的反馈交回大脑 → 画出来。
/// 这里只做"读系统状态"和"执行效果"，行为逻辑都在 PetBrain / PetBody 里。
@MainActor package final class PetController: NSObject {
    let panel: PetPanel
    let view: PetView
    private(set) var rig: PetRig
    package private(set) var style: PetStyle
    private(set) var assets: PetAssets
    package var menuProvider: (@MainActor () -> NSMenu)?

    private let brain = PetBrain()
    private let body = PetBody()
    private var rub = RubDetector()
    private weak var dockScreen: NSScreen?
    private var foods: [FoodItem] = []
    private var link: CADisplayLink?
    private var lastTS: CFTimeInterval = 0
    private var hour = 12, nextHourCheck = 0.0
    private var emojiCache: [String: CGImage] = [:]

    package var mode: PetMode { brain.mode }
    package var hunger: Double { brain.hunger }
    package var isHidden: Bool { brain.isHidden }
    package var autoHide: Bool {
        get { brain.autoHide }
        set { brain.autoHide = newValue }
    }

    package init(assets: PetAssets, style: PetStyle) {
        self.assets = assets
        self.style = style
        panel = PetPanel(size: NSSize(width: K.winW, height: K.winH))
        view = PetView(frame: NSRect(x: 0, y: 0, width: K.winW, height: K.winH))
        rig = RigFactory.make(style, assets)
        super.init()
        panel.contentView = view
        view.controller = self
        view.rigHost.addSublayer(rig.root)
    }

    package func start() {
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        body.place(at: CGPoint(x: vf.midX, y: vf.minY + 260))
        brain.start()
        applyWindowPosition()
        panel.orderFrontRegardless()
        let l = view.displayLink(target: self, selector: #selector(step(_:)))
        l.add(to: .main, forMode: .common)
        link = l
    }

    @objc private func step(_ l: CADisplayLink) {
        let now = CACurrentMediaTime()
        let dt = lastTS == 0 ? 1.0 / 60 : min(0.05, now - lastTS)
        lastTS = now
        update(dt, now: now)
    }

    // MARK: - 公开操作（菜单调用）

    package func setAssets(_ a: PetAssets) {
        assets = a
        rig.setAssets(a)
    }

    package func setStyle(_ s: PetStyle) {
        guard s != style else { return }
        rig.root.removeFromSuperlayer()
        rig = RigFactory.make(s, assets)
        view.rigHost.addSublayer(rig.root)
        style = s
        body.impulse(-3)
    }

    package func celebrate() { brain.celebrate(); flush() }
    package func toggleSleep() { brain.toggleSleep(); flush() }
    package func toggleHide() { brain.toggleHide(); flush() }
    package func noteInteraction() { brain.interacted(); flush() }

    package func recall() {
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        body.place(at: CGPoint(x: vf.midX, y: vf.maxY - 220))
        brain.recall()
        flush()
    }

    package func say(_ s: String, duration: Double = 2.8) {
        // 气泡只放在屏幕内可见的那部分窗口里（躲边时窗口有一半在屏幕外）
        let vf = currentScreen().visibleFrame
        let ox = body.feet.x - K.winW / 2
        let visMin = max(0, vf.minX - ox), visMax = min(K.winW, vf.maxX - ox)
        let anchor = min(max(K.winW / 2, visMin + 45), visMax - 45)
        view.bubble.show(s, anchorX: anchor, bottomY: K.feetY + rig.headRect.maxY, until: brain.t + duration,
                         visMin: visMin, visMax: visMax)
    }

    package func spawnFood() {
        brain.foodSpawned()
        flush()
        let vf = currentScreen().visibleFrame
        let feet = body.feet
        let side: CGFloat = Bool.random() ? 1 : -1
        var x = feet.x + side * CGFloat.random(in: 120...220)
        if x < vf.minX + 40 || x > vf.maxX - 40 { x = feet.x - side * 170 }
        x = min(max(x, vf.minX + 60), vf.maxX - 60)
        let e = ["🍙", "🍰", "🍓", "🍗", "🍩", "🧋", "🍜"].randomElement()!
        foods.append(FoodItem(image: emoji(e), at: CGPoint(x: x, y: min(vf.maxY - 60, feet.y + 260)), controller: self))
    }

    // MARK: - 每帧更新

    private func update(_ dt: Double, now: Double) {
        let mouse = NSEvent.mouseLocation
        // 距离用户上次操作键鼠过了多久（不需要任何权限）
        let idleSec = CGEventSource.secondsSinceLastEventType(.combinedSessionState,
                                                              eventType: CGEventType(rawValue: ~0) ?? .mouseMoved)
        if brain.t >= nextHourCheck {
            hour = Calendar.current.component(.hour, from: Date())
            nextHourCheck = brain.t + 30
        }

        let over = updateMouse(mouse, dt: dt)
        updateFoods(dt)

        brain.tick(BrainInput(dt: dt, userIdle: idleSec, hour: hour, feetX: body.feet.x,
                              area: currentScreen().visibleFrame, foodAvailable: nearestFood() != nil,
                              mouseOverPet: over, mouseNearPet: brain.mode == .docked && mouseNearDocked(mouse)))
        flush()

        let area = currentScreen().visibleFrame
        let events = body.step(dt: dt, now: now, mode: brain.mode, goal: brain.goal, walkSpeed: brain.walkSpeed,
                               foodX: nearestFood()?.pos.x, wantsReveal: brain.wantsReveal,
                               area: area, shape: shape)
        for e in events {
            if e == .reachedFood, let f = nearestFood() { eat(f) } else { brain.handle(e) }
        }
        flush()

        rig.update(RigState(mode: brain.mode, t: brain.t, modeTime: brain.modeTime, facing: body.facing,
                            walkPhase: body.walkPhase, squash: body.squash, swing: body.swing, reveal: body.reveal))
        view.updateShadow(visible: body.feet.y - area.minY < 3, scale: 2 - body.squash)
        view.bubble.tick(brain.t)
        applyWindowPosition()
    }

    /// 执行大脑攒下的效果
    private func flush() {
        for e in brain.drain() {
            switch e {
            case .say(let s, let d): say(s, duration: d)
            case .burst(let s, let n, let size, let rise): burst(s, count: n, size: size, rise: rise)
            case .squash(let v): body.impulse(v)
            case .hop(let vy): body.hop(vy)
            case .undock: body.undock()
            case .hideBubble: view.bubble.hide()
            case .chooseDockSide:
                let scr = screen(containing: body.feet)
                dockScreen = scr
                body.prepareDock(side: dockSideFor(scr))
            }
        }
    }

    // MARK: - 鼠标：穿透 + 摸头

    /// 返回鼠标是否停在桌宠身上
    private func updateMouse(_ m: CGPoint, dt: Double) -> Bool {
        let head = rig.headRect.offsetBy(dx: body.feet.x, dy: body.feet.y)
        let bodyRect = rig.hitRect.offsetBy(dx: body.feet.x, dy: body.feet.y)
        // 鼠标不在桌宠身上时让点击穿透到下面的窗口
        let over = head.contains(m) || bodyRect.contains(m)
        let ignore = !(over || brain.mode == .dragging)
        if panel.ignoresMouseEvents != ignore { panel.ignoresMouseEvents = ignore }

        let onHead = brain.mode != .dragging && NSEvent.pressedMouseButtons == 0 && head.insetBy(dx: -4, dy: -4).contains(m)
        if rub.update(mouse: m, onHead: onHead, dt: dt) {
            brain.petted()
            flush()
        }
        return over
    }

    /// 躲边时鼠标是否靠近露在屏幕里的那部分
    private func mouseNearDocked(_ m: CGPoint) -> Bool {
        let vf = currentScreen().visibleFrame
        let visible = shape.offsetBy(dx: body.feet.x, dy: body.feet.y).intersection(vf.insetBy(dx: -1, dy: -1))
        return !visible.isNull && visible.insetBy(dx: -70, dy: -50).contains(m)
    }

    // MARK: - 拖拽 / 扔 / 戳

    func beginDrag() {
        brain.beginDrag()
        body.beginDrag(mouse: NSEvent.mouseLocation, now: CACurrentMediaTime())
    }

    func dragMoved() {
        guard brain.mode == .dragging else { return }
        body.dragMoved(mouse: NSEvent.mouseLocation, now: CACurrentMediaTime())
        applyWindowPosition()
    }

    func endDrag() {
        guard brain.mode == .dragging else { return }
        let m = NSEvent.mouseLocation
        let scr = screen(containing: m)
        let outcome = body.release(mouse: m, now: CACurrentMediaTime(), area: scr.visibleFrame, shape: shape,
                                   blocked: { [unowned self] side in self.sideBlocked(scr, side) })
        if outcome == .dockedAtEdge || outcome == .flung { dockScreen = scr }
        brain.released(outcome)
        flush()
    }

    // MARK: - 吃文件（拖文件到桌宠身上 → 移到废纸篓）

    func fileHover(_ on: Bool) {
        brain.fileHover(on)
        flush()
    }

    func eatFiles(_ urls: [URL]) {
        var n = 0
        for u in urls where (try? FileManager.default.trashItem(at: u, resultingItemURL: nil)) != nil { n += 1 }
        brain.ateFiles(n)
        flush()
    }

    // MARK: - 食物

    private func updateFoods(_ dt: Double) {
        let fdt = CGFloat(dt)
        for f in foods where !f.held && !f.onGround {
            f.vy -= 2400 * fdt
            f.pos.y += f.vy * fdt
            let g = screen(containing: f.pos).visibleFrame.minY
            if f.pos.y <= g {
                f.pos.y = g
                if f.vy < -350 { f.vy = -f.vy * 0.3 } else { f.vy = 0; f.onGround = true }
            }
            f.applyPosition()
        }
    }

    private func nearestFood() -> FoodItem? {
        let x = body.feet.x
        return foods.filter { $0.onGround && !$0.held }.min { abs($0.pos.x - x) < abs($1.pos.x - x) }
    }

    /// 把食物直接拖到桌宠身上 = 亲手喂
    func foodReleased(_ f: FoodItem) {
        brain.interacted()
        flush()
        let r = shape.offsetBy(dx: body.feet.x, dy: body.feet.y).insetBy(dx: -12, dy: -12)
        if brain.mode != .dragging, r.contains(CGPoint(x: f.pos.x, y: f.pos.y + 24)) {
            eat(f, handFed: true)
        }
    }

    private func eat(_ f: FoodItem, handFed: Bool = false) {
        foods.removeAll { $0 === f }
        f.remove()
        brain.ate(handFed: handFed)
        flush()
    }

    // MARK: - 屏幕

    /// 选离得近的那一边；如果那一边连着另一块屏幕，就换另一边（免得露到隔壁屏幕上）
    private func dockSideFor(_ scr: NSScreen) -> CGFloat {
        let leftBlocked = sideBlocked(scr, -1), rightBlocked = sideBlocked(scr, 1)
        let preferRight = body.feet.x > scr.frame.midX
        if preferRight && !rightBlocked { return 1 }
        if !preferRight && !leftBlocked { return -1 }
        if !rightBlocked { return 1 }
        if !leftBlocked { return -1 }
        return preferRight ? 1 : -1
    }

    /// 这一侧是否紧挨着另一块屏幕
    private func sideBlocked(_ scr: NSScreen, _ side: CGFloat) -> Bool {
        let f = scr.frame
        let probe = side > 0 ? CGRect(x: f.maxX, y: f.minY, width: 20, height: f.height)
                             : CGRect(x: f.minX - 20, y: f.minY, width: 20, height: f.height)
        return NSScreen.screens.contains { $0 != scr && $0.frame.intersects(probe) }
    }

    private func currentScreen() -> NSScreen {
        // 躲边、走去躲边、从边上滑出来、被甩向边上时，脚底可能在屏幕外，按那块屏幕算
        if brain.isHidden || body.exitingDock || body.snapSide != 0, let s = dockScreen { return s }
        return screen(containing: body.feet)
    }

    private func screen(containing p: CGPoint) -> NSScreen {
        NSScreen.screens.first { $0.frame.insetBy(dx: 0, dy: -1).contains(p) } ?? NSScreen.main ?? NSScreen.screens[0]
    }

    // MARK: - 工具

    /// 身体外形（相对脚底）
    private var shape: CGRect { rig.hitRect.union(rig.headRect) }

    private func burst(_ s: String, count: Int, size: Double, rise: Double) {
        let base = CGPoint(x: K.winW / 2, y: K.feetY + rig.headRect.maxY - 10)
        for i in 0..<count {
            let p = CGPoint(x: base.x + .random(in: -30...30), y: base.y + .random(in: -10...10))
            view.spawnParticle(emoji(s), at: p, size: size, rise: rise + .random(in: 0...30),
                               dx: .random(in: -25...25), duration: 1.1, delay: Double(i) * 0.15)
        }
    }

    private func emoji(_ s: String) -> CGImage {
        if let c = emojiCache[s] { return c }
        let img = Emoji.image(s, px: 96)
        emojiCache[s] = img
        return img
    }

    private func applyWindowPosition() {
        panel.setFrameOrigin(NSPoint(x: body.feet.x - K.winW / 2, y: body.feet.y - K.feetY))
    }
}
