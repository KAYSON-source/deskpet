import AppKit
import PetCore
import PetRender

/// 桌宠的大脑：状态机 + 物理 + 互动，每帧（屏幕刷新率）跑一次 update
@MainActor package final class PetController: NSObject {
    let panel: PetPanel
    let view: PetView
    private(set) var rig: PetRig
    package private(set) var style: PetStyle
    private(set) var assets: PetAssets
    package var menuProvider: (@MainActor () -> NSMenu)?

    package private(set) var mode: PetMode = .idle
    private var modeTime = 0.0, modeDuration = 2.0
    private var feet = CGPoint.zero            // 脚底位置（屏幕坐标，左下角原点）
    private var vel = CGVector.zero
    private var targetX: CGFloat = 0
    private weak var targetFood: FoodItem?
    private var facing: CGFloat = 1
    private var walkPhase = 0.0
    private var squash: CGFloat = 1, squashV: CGFloat = 0
    private var swing: CGFloat = 0
    private var t = 0.0, lastTS: CFTimeInterval = 0
    package private(set) var hunger = 80.0             // 饱食度 0...100，大约一小时饿完
    private(set) var manualSleep = false
    private var wasSleeping = false

    // 躲到侧边
    package var autoHide = true
    package var isHidden: Bool { mode == .docked || dockAfterWalk }
    private static let autoHideDelay = 25.0      // 多久不理它就去躲起来（秒）
    private var lastInteract = 0.0
    private var dockSide: CGFloat = 1            // 1 = 右边，-1 = 左边
    private weak var dockScreen: NSScreen?
    private var dockAfterWalk = false            // 正在走去躲起来的路上
    private var exitingDock = false              // 正在从屏幕外滑回来
    private var reveal: CGFloat = 0
    private var mouseWasNear = false
    private var nextPeek = 50.0, peekUntil = 0.0
    private var wasDocked = false
    private var dockY: CGFloat = 0               // 吸附在边上的高度（甩上去的可以挂在半空）
    private var snapSide: CGFloat = 0            // 被甩向哪边、飞过去吸附：1 右，-1 左，0 没有

    private var dragOffset = CGVector.zero, dragStart = CGPoint.zero, dragStartTS: CFTimeInterval = 0
    private var dragSamples: [(p: CGPoint, ts: CFTimeInterval)] = []
    private var lastMouse = CGPoint.zero, rub: CGFloat = 0, rubDir: CGFloat = 0
    private var foods: [FoodItem] = []
    private var nextZ = 0.0, nextNag = 30.0, nextHungry = 60.0
    private var link: CADisplayLink?
    private var emojiCache: [String: CGImage] = [:]

    // 台词
    private static let idleLines = ["今天也要加油鸭", "你在干嘛呀", "陪我玩~", "(发呆)", "好无聊…", "摸摸我的头嘛"]
    private static let petLines = ["嘿嘿~", "好舒服", "再摸摸!", "(蹭蹭)", "喜欢你~"]
    private static let pokeLines = ["干嘛~", "嗯?", "戳我做什么", "哼!", "别闹~"]
    private static let eatLines = ["好吃!", "嗷呜~", "还有吗?", "幸福~"]
    private static let hungryLines = ["好饿…", "肚子咕咕叫", "想吃饭团…", "喂我嘛"]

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
        feet = CGPoint(x: vf.midX, y: vf.minY + 260)
        vel = .zero
        setMode(.falling)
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
        update(dt)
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
        squashV -= 3
    }

    package func celebrate() {
        noteInteraction()
        setMode(.happy, duration: 2.4)
        burst("💗", count: 4)
    }

    package func toggleSleep() {
        noteInteraction()
        if mode == .sleeping { wake("醒啦!") } else { sleep(manual: true) }
    }

    /// 用户和桌宠有互动：重新计时；如果躲着就出来
    package func noteInteraction() {
        lastInteract = t
        if dockAfterWalk {
            dockAfterWalk = false
            if mode == .walking { setMode(.idle, duration: 1) }
        }
        if mode == .docked { undock() }
    }

    package func toggleHide() {
        if isHidden { noteInteraction(); say("出来玩啦!") } else { goDock() }
    }

    private func undock() {
        exitingDock = true
        reveal = 0
        if mode == .docked { setMode(.idle, duration: 1.5) }
    }

    private func goDock() {
        guard mode != .dragging && mode != .falling else { return }
        let scr = currentScreen()
        let vf = scr.visibleFrame
        dockScreen = scr
        dockSide = dockSideFor(scr)
        targetX = dockSide > 0 ? vf.maxX - 50 : vf.minX + 50
        targetFood = nil
        manualSleep = false
        dockAfterWalk = true
        setMode(.walking)
    }

    /// 选离得近的那一边；如果那一边连着另一块屏幕，就换另一边（免得露到隔壁屏幕上）
    private func dockSideFor(_ scr: NSScreen) -> CGFloat {
        let f = scr.frame
        let leftBlocked = sideBlocked(scr, -1), rightBlocked = sideBlocked(scr, 1)
        let preferRight = feet.x > f.midX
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

    /// 立刻吸附到某一侧（在 y 这个高度），之后由 docked 状态平滑地缩进屏幕外
    private func dock(side: CGFloat, y: CGFloat, screen scr: NSScreen) {
        let vf = scr.visibleFrame
        dockScreen = scr
        dockSide = side
        dockY = min(max(y, vf.minY), vf.maxY - 200)
        facing = -side
        reveal = 0
        snapSide = 0
        vel = .zero
        exitingDock = false
        dockAfterWalk = false
        targetFood = nil
        setMode(.docked)
    }

    package func recall() {
        noteInteraction()
        exitingDock = false
        snapSide = 0
        let vf = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        feet = CGPoint(x: vf.midX, y: vf.maxY - 220)
        vel = .zero
        manualSleep = false
        setMode(.falling)
        say("我回来啦!")
    }

    package func say(_ s: String, duration: Double = 2.8) {
        // 气泡只放在屏幕内可见的那部分窗口里（躲边时窗口有一半在屏幕外）
        let vf = currentScreen().visibleFrame
        let ox = feet.x - K.winW / 2
        let visMin = max(0, vf.minX - ox), visMax = min(K.winW, vf.maxX - ox)
        let anchor = min(max(K.winW / 2, visMin + 45), visMax - 45)
        view.bubble.show(s, anchorX: anchor, bottomY: K.feetY + rig.headRect.maxY, until: t + duration,
                         visMin: visMin, visMax: visMax)
    }

    package func spawnFood() {
        noteInteraction()
        let vf = currentScreen().visibleFrame
        let side: CGFloat = Bool.random() ? 1 : -1
        var x = feet.x + side * CGFloat.random(in: 120...220)
        if x < vf.minX + 40 || x > vf.maxX - 40 { x = feet.x - side * 170 }
        x = min(max(x, vf.minX + 60), vf.maxX - 60)
        let e = ["🍙", "🍰", "🍓", "🍗", "🍩", "🧋", "🍜"].randomElement()!
        let f = FoodItem(image: emoji(e), at: CGPoint(x: x, y: min(vf.maxY - 60, feet.y + 260)), controller: self)
        foods.append(f)
        if mode == .sleeping { wake("闻到香味了!") } else { say("哇! 有吃的!") }
    }

    // MARK: - 每帧更新

    private func update(_ dt: Double) {
        t += dt; modeTime += dt
        hunger = max(0, hunger - dt / 36)
        let vf = currentScreen().visibleFrame
        let ground = vf.minY
        let fdt = CGFloat(dt)
        // 距离用户上次操作键鼠过了多久（不需要任何权限）
        let idleSec = CGEventSource.secondsSinceLastEventType(.combinedSessionState,
                                                              eventType: CGEventType(rawValue: ~0) ?? .mouseMoved)
        updateMouse(dt)
        updateFoods(dt)

        switch mode {
        case .dragging:
            let v = dragVelocity()
            swing += (max(-1, min(1, v.dx / 1200)) - swing) * min(1, fdt * 10)

        case .falling:
            if snapSide != 0 {
                // 被甩向边上：重力很小、横向保持高速，像被"吸"过去；撞到边就贴住
                vel.dy -= 600 * fdt
                vel.dx = snapSide * max(abs(vel.dx), 1100)
                feet.x += vel.dx * fdt
                feet.y += vel.dy * fdt
                if feet.y > vf.maxY - 200 { feet.y = vf.maxY - 200; vel.dy = min(vel.dy, 0) }
                if feet.y <= ground { feet.y = ground; vel.dy = 0 }   // 先落地了就贴着地面滑过去
                if (snapSide < 0 && feet.x <= vf.minX + 40) || (snapSide > 0 && feet.x >= vf.maxX - 40) {
                    squashV -= 2.5
                    dock(side: snapSide, y: feet.y, screen: dockScreen ?? currentScreen())
                }
                break
            }
            vel.dy -= 2400 * fdt
            feet.x += vel.dx * fdt
            feet.y += vel.dy * fdt
            if feet.x < vf.minX + 40 { feet.x = vf.minX + 40; vel.dx = abs(vel.dx) * 0.5 }
            if feet.x > vf.maxX - 40 { feet.x = vf.maxX - 40; vel.dx = -abs(vel.dx) * 0.5 }
            if feet.y > vf.maxY - 200 { feet.y = vf.maxY - 200; vel.dy = min(vel.dy, 0) }
            if feet.y <= ground {
                feet.y = ground
                let impact = -vel.dy
                squashV -= min(impact, 2200) * 0.0035
                if impact > 1700 { say(["哎哟!", "好痛…", "摔死我了"].randomElement()!) }
                if impact > 450 {
                    vel.dy = impact * 0.32; vel.dx *= 0.6       // 弹一下
                } else {
                    vel = .zero
                    setMode(.idle, duration: .random(in: 1...2.5))
                }
            }

        case .walking:
            if targetFood == nil, let f = nearestFood() { goTo(food: f) }
            if let f = targetFood {
                if f.held || !f.onGround { targetFood = nil; setMode(.idle, duration: 1); break }
                targetX = f.pos.x
            }
            let dx = targetX - feet.x
            if let f = targetFood, abs(dx) < 24 {
                eat(f)
            } else if abs(dx) < 2 {
                if dockAfterWalk {
                    dock(side: dockSide, y: ground, screen: dockScreen ?? currentScreen())
                } else {
                    setMode(.idle, duration: .random(in: 1.5...4))
                }
            } else {
                facing = dx > 0 ? 1 : -1
                let speed: CGFloat = targetFood != nil ? 95 : (hunger < 20 ? 35 : 58)
                feet.x += facing * min(abs(dx), speed * fdt)
                walkPhase += dt * Double(speed) / 16
            }

        case .idle:
            if let f = nearestFood() { goTo(food: f) }
            else if autoHide && t - lastInteract > Self.autoHideDelay { goDock() }
            else if idleSec > 180 { sleep(manual: false) }
            else if modeTime > modeDuration { decideNext() }

        case .docked:
            // 鼠标靠近、或者偶尔自己偷看一眼时，多探出来一点
            let ext = rig.hitRect.union(rig.headRect)
            let visibleRect = ext.offsetBy(dx: feet.x, dy: feet.y).intersection(vf.insetBy(dx: -1, dy: -1))
            let mouse = NSEvent.mouseLocation
            let near = !visibleRect.isNull && visibleRect.insetBy(dx: -70, dy: -50).contains(mouse)
            if near && !mouseWasNear && Double.random(in: 0..<1) < 0.35 {
                say(["叫我吗?", "嘿嘿", "被你发现了", "(偷看)"].randomElement()!, duration: 1.8)
            }
            mouseWasNear = near
            if t > nextPeek { peekUntil = t + 1.6; nextPeek = t + .random(in: 35...70) }
            let target: CGFloat = (near || t < peekUntil) ? 1 : 0
            reveal += (target - reveal) * min(1, fdt * 8)
            let visible = 30 + reveal * 60          // 露在屏幕里的宽度
            let desired = dockSide > 0 ? vf.maxX - visible - ext.minX : vf.minX + visible - ext.maxX
            feet.x += (desired - feet.x) * min(1, fdt * 7)
            dockY = max(dockY, ground)
            feet.y = dockY
            if let f = nearestFood() { undock(); goTo(food: f) }

        case .sleeping:
            if !manualSleep && idleSec < 0.5 && modeTime > 2 { wake("你回来啦!") }
            if t > nextZ { nextZ = t + 1.4; burst("💤", count: 1, size: 18, rise: 50) }

        case .eating, .happy:
            if modeTime > modeDuration { setMode(.idle, duration: .random(in: 1...3)) }

        case .excited:
            break
        }

        // 不在空中时始终贴地（Dock 变化、换屏幕等）
        if mode != .dragging && mode != .falling && mode != .docked {
            let lo = vf.minX + 40, hi = vf.maxX - 40
            if exitingDock {
                // 从屏幕外滑回来，而不是瞬移；挂在半空的要先滑回屏幕里再掉下去
                if feet.x < lo { feet.x = min(lo, feet.x + 240 * fdt) }
                else if feet.x > hi { feet.x = max(hi, feet.x - 240 * fdt) }
                else { exitingDock = false }
            } else {
                feet.x = min(max(feet.x, lo), hi)
            }
            if !exitingDock && feet.y > ground + 1 { vel = .zero; setMode(.falling) }
            feet.y = max(feet.y, ground)
        }

        // 深夜催睡觉 / 饿了要吃的
        if mode == .idle {
            if t > nextNag, idleSec < 30, Calendar.current.component(.hour, from: Date()) < 5 {
                nextNag = t + 900
                say(["都几点了，快去睡觉!", "熬夜会变秃哦…", "我都困了你还不睡"].randomElement()!)
            } else if hunger < 25 && t > nextHungry {
                nextHungry = t + 90
                say(Self.hungryLines.randomElement()!)
            }
        }

        // 挤压弹簧
        squashV += (-(squash - 1) * 320 - squashV * 13) * fdt
        squash = min(1.35, max(0.62, squash + squashV * fdt))
        if mode != .dragging { swing *= max(0, 1 - fdt * 4) }

        rig.update(RigState(mode: mode, t: t, modeTime: modeTime, facing: facing,
                            walkPhase: walkPhase, squash: squash, swing: swing, reveal: reveal))
        view.updateShadow(visible: feet.y - ground < 3, scale: 2 - squash)
        view.bubble.tick(t)
        applyWindowPosition()
    }

    private func decideNext() {
        let vf = currentScreen().visibleFrame
        let r = Double.random(in: 0..<1)
        if r < 0.55 {
            targetX = min(max(feet.x + CGFloat.random(in: -380...380), vf.minX + 60), vf.maxX - 60)
            targetFood = nil
            setMode(.walking)
        } else {
            setMode(.idle, duration: .random(in: 2...5))
            if r > 0.9 { say(Self.idleLines.randomElement()!) }
        }
    }

    private func setMode(_ m: PetMode, duration: Double = 0) {
        mode = m; modeTime = 0; modeDuration = duration
    }

    private func sleep(manual: Bool) {
        manualSleep = manual
        setMode(.sleeping)
        nextZ = t + 0.5
        say("晚安… zzZ", duration: 2)
    }

    private func wake(_ line: String) {
        manualSleep = false
        setMode(.idle, duration: 2)
        squashV -= 1.5
        say(line)
    }

    // MARK: - 鼠标：穿透 + 摸头

    private func updateMouse(_ dt: Double) {
        let m = NSEvent.mouseLocation
        let head = rig.headRect.offsetBy(dx: feet.x, dy: feet.y)
        let body = rig.hitRect.offsetBy(dx: feet.x, dy: feet.y)
        // 鼠标不在桌宠身上时让点击穿透到下面的窗口
        let over = head.contains(m) || body.contains(m)
        let ignore = !(over || mode == .dragging)
        if panel.ignoresMouseEvents != ignore { panel.ignoresMouseEvents = ignore }
        if over && mode != .docked { lastInteract = t }   // 鼠标停在它身上也算在陪它玩

        // 在头上来回滑动 = 摸头
        if mode != .dragging, NSEvent.pressedMouseButtons == 0, head.insetBy(dx: -4, dy: -4).contains(m) {
            let dx = m.x - lastMouse.x
            if abs(dx) > 0.5 {
                rub += abs(dx)
                let d: CGFloat = dx > 0 ? 1 : -1
                if d != rubDir { rub += 12; rubDir = d }
            }
        }
        rub = max(0, rub - 110 * CGFloat(dt))
        if rub > 280 { rub = 0; petted() }
        lastMouse = m
    }

    private func petted() {
        noteInteraction()
        if mode == .sleeping {
            if manualSleep { say("唔…再睡五分钟"); return }
            wake("嘿嘿 被摸醒了")
        }
        setMode(.happy, duration: 2.2)
        burst("💗", count: 3)
        say(Self.petLines.randomElement()!)
    }

    // MARK: - 拖拽 / 扔 / 戳

    func beginDrag() {
        let m = NSEvent.mouseLocation, now = CACurrentMediaTime()
        dragOffset = CGVector(dx: feet.x - m.x, dy: feet.y - m.y)
        dragStart = m; dragStartTS = now
        dragSamples = [(m, now)]
        wasSleeping = mode == .sleeping
        wasDocked = mode == .docked
        snapSide = 0
        lastInteract = t
        dockAfterWalk = false
        exitingDock = false
        targetFood = nil
        setMode(.dragging)
    }

    func dragMoved() {
        guard mode == .dragging else { return }
        let m = NSEvent.mouseLocation, now = CACurrentMediaTime()
        feet = CGPoint(x: m.x + dragOffset.dx, y: m.y + dragOffset.dy)
        dragSamples.append((m, now))
        dragSamples.removeAll { now - $0.ts > 0.12 }
        applyWindowPosition()
    }

    func endDrag() {
        guard mode == .dragging else { return }
        let m = NSEvent.mouseLocation
        let moved = hypot(m.x - dragStart.x, m.y - dragStart.y)
        if moved < 4 && CACurrentMediaTime() - dragStartTS < 0.35 { poke(); return }
        var v = dragVelocity()
        let sp = hypot(v.dx, v.dy)
        if sp > 2600 { v.dx *= 2600 / sp; v.dy *= 2600 / sp }

        // 边缘吸附 ①：直接松手在屏幕边上 → 立刻贴住
        let scr = screen(containing: m)
        let vf = scr.visibleFrame
        let ext = rig.hitRect.union(rig.headRect)
        let leftGap = (feet.x + ext.minX) - vf.minX, rightGap = vf.maxX - (feet.x + ext.maxX)
        for side: CGFloat in [-1, 1] where (side < 0 ? leftGap : rightGap) < 24 && !sideBlocked(scr, side) {
            dock(side: side, y: feet.y, screen: scr)
            say(["藏好啦", "贴住了!", "我在这儿~"].randomElement()!, duration: 1.8)
            return
        }
        // 边缘吸附 ②：朝边上用力一甩（横向为主）→ 飞过去贴住
        if abs(v.dx) > 900 && abs(v.dx) > abs(v.dy) * 0.7 {
            let side: CGFloat = v.dx > 0 ? 1 : -1
            if !sideBlocked(scr, side) {
                snapSide = side
                dockScreen = scr
                vel = v
                setMode(.falling)
                say(["咻——", "飞喽~", "去墙上待着!"].randomElement()!, duration: 1.5)
                return
            }
        }

        vel = v
        setMode(.falling)
        if sp > 1400 { say(["哇啊啊——", "救命!", "飞起来啦!"].randomElement()!) }
    }

    private func dragVelocity() -> CGVector {
        guard let a = dragSamples.first, let b = dragSamples.last, b.ts - a.ts > 0.01,
              CACurrentMediaTime() - b.ts < 0.08 else { return .zero }
        let dt = CGFloat(b.ts - a.ts)
        return CGVector(dx: (b.p.x - a.p.x) / dt, dy: (b.p.y - a.p.y) / dt)
    }

    private func poke() {
        if wasDocked {
            // 点一下躲着的它：自己从边上滑出来
            undock()
            setMode(.idle, duration: 2)
            say(["被发现了!", "嘿嘿 出来啦", "找我玩吗?"].randomElement()!)
            return
        }
        if wasSleeping {
            wake("被你吵醒了…")
            vel = CGVector(dx: 0, dy: 300)
            setMode(.falling)
            return
        }
        vel = CGVector(dx: 0, dy: 420)
        setMode(.falling)
        squashV -= 2.5
        say(Self.pokeLines.randomElement()!)
    }

    // MARK: - 吃文件（拖文件到桌宠身上 → 移到废纸篓）

    func fileHover(_ on: Bool) {
        if on {
            noteInteraction()
            if mode != .dragging && mode != .excited {
                setMode(.excited)
                say("这是给我吃的吗?", duration: 5)
            }
        } else if mode == .excited {
            setMode(.idle, duration: 1.5)
            view.bubble.hide()
        }
    }

    func eatFiles(_ urls: [URL]) {
        var n = 0
        for u in urls where (try? FileManager.default.trashItem(at: u, resultingItemURL: nil)) != nil { n += 1 }
        if n > 0 {
            setMode(.eating, duration: 2.0)
            squashV -= 2
            hunger = min(100, hunger + Double(5 * n))
            burst("📄", count: min(n, 4), size: 18, rise: 40)
            say("嗝~ 吃掉了 \(n) 个文件\n(废纸篓里还能找回)", duration: 4)
        } else {
            setMode(.idle, duration: 1.5)
            say("这个…咬不动")
        }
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
        foods.filter { $0.onGround && !$0.held }.min { abs($0.pos.x - feet.x) < abs($1.pos.x - feet.x) }
    }

    private func goTo(food f: FoodItem) {
        dockAfterWalk = false
        targetFood = f
        targetX = f.pos.x
        setMode(.walking)
    }

    /// 把食物直接拖到桌宠身上 = 亲手喂
    func foodReleased(_ f: FoodItem) {
        noteInteraction()
        let body = rig.hitRect.union(rig.headRect).offsetBy(dx: feet.x, dy: feet.y).insetBy(dx: -12, dy: -12)
        if mode != .dragging, body.contains(CGPoint(x: f.pos.x, y: f.pos.y + 24)) {
            manualSleep = false
            eat(f, handFed: true)
        }
    }

    private func eat(_ f: FoodItem, handFed: Bool = false) {
        let wasHungry = hunger < 25
        foods.removeAll { $0 === f }
        f.remove()
        targetFood = nil
        hunger = min(100, hunger + 35)
        setMode(.eating, duration: 1.8)
        squashV -= 1.5
        burst("✨", count: 3, size: 16, rise: 40)
        if wasHungry { say("终于有饭吃了 T_T") }
        else if hunger >= 99 { say("撑…撑不下了") }
        else { say(((handFed ? ["啊~ 张嘴", "你喂的最好吃!"] : []) + Self.eatLines).randomElement()!) }
    }

    // MARK: - 工具

    private func burst(_ s: String, count: Int, size: CGFloat = 22, rise: CGFloat = 60) {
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

    private func currentScreen() -> NSScreen {
        // 躲边时脚底在屏幕外，按躲进去的那块屏幕算
        if mode == .docked || exitingDock || dockAfterWalk, let s = dockScreen { return s }
        return screen(containing: feet)
    }

    private func screen(containing p: CGPoint) -> NSScreen {
        NSScreen.screens.first { $0.frame.insetBy(dx: 0, dy: -1).contains(p) } ?? NSScreen.main ?? NSScreen.screens[0]
    }

    private func applyWindowPosition() {
        panel.setFrameOrigin(NSPoint(x: feet.x - K.winW / 2, y: feet.y - K.feetY))
    }
}
