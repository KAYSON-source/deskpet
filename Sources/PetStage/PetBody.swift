import CoreGraphics
import PetCore

/// 桌宠的身体：位置、速度、重力、走路、躲边定位、拖拽和甩出去。
///
/// 只管"怎么动"，不决定"想干什么"（那是 PetBrain 的事）。
/// 纯计算，不碰窗口和 NSScreen：屏幕可用区域和身体外形每帧由外面传进来，所以可以单元测试。
/// 坐标都是屏幕坐标（左下角原点），`feet` 是脚底中心。
package final class PetBody {
    package private(set) var feet = CGPoint.zero
    package private(set) var vel = CGVector.zero
    package private(set) var facing: CGFloat = 1
    package private(set) var walkPhase = 0.0
    package private(set) var squash: CGFloat = 1
    private var squashV: CGFloat = 0
    private var swingV: CGFloat = 0
    package private(set) var swing: CGFloat = 0

    // 躲边
    package private(set) var dockSide: CGFloat = 1      // 1 = 右边，-1 = 左边
    package private(set) var dockY: CGFloat = 0         // 贴在边上的高度（甩上去的可以挂在半空）
    package private(set) var snapSide: CGFloat = 0      // 被甩向哪边、正飞过去：1 右，-1 左，0 没有
    package private(set) var exitingDock = false        // 正在从屏幕外滑回来
    package private(set) var reveal: CGFloat = 0        // 躲边时探出来的程度 0...1

    // 站在别的窗口顶边上
    package private(set) var standingOn: Int?         // 窗口号；nil = 站在屏幕底（或在空中）
    private var previousFloor: CGFloat?
    private var standWindowX: CGFloat = 0
    /// 脚下这段窗口顶边（站在地上时 nil）
    package private(set) var perch: Platform?

    // 拖拽
    private var dragOffset = CGVector.zero, dragStart = CGPoint.zero, dragStartTS = 0.0
    private var dragSamples: [(p: CGPoint, ts: Double)] = []

    /// 桌宠大小（设置里的「桌宠大小」）。离屏幕边多远、躲边露多少都按它放大缩小；1 时和以前完全一样
    package var scale: CGFloat = 1

    package init() {}

    // MARK: 每帧

    /// 按大脑当前的状态移动一帧，返回这一帧发生的物理事件
    /// - area: 当前屏幕可用区域（visibleFrame）
    /// - shape: 身体外形，相对脚底的矩形（头 ∪ 身体）
    /// - now: 单调时钟（用来算拖拽速度）
    /// - platforms: 能站的窗口顶边（「在窗口上玩」关掉时是空的）
    package func step(dt: Double, now: Double, mode: PetMode, goal: WalkGoal = .wander(0), walkSpeed: CGFloat = 58,
                      foodX: CGFloat? = nil, wantsReveal: Bool = false,
                      area vf: CGRect, shape: CGRect, platforms: [Platform] = []) -> [BodyEvent] {
        var events: [BodyEvent] = []
        var mode = mode     // 这一帧里如果状态已经变了，后面的贴地逻辑按新状态走
        let fdt = CGFloat(dt)
        let floor = vf.minY
        var ground = floor
        // Dock 高度微调时，原本站在地面的宠物跟随地面。真正走下窗口、跨屏大落差仍自由落体。
        if let old = previousFloor, standingOn == nil, !exitingDock,
           mode != .falling && mode != .dragging && mode != .docked,
           feet.y == old, abs(old - floor) <= 8 {
            feet.y = floor
        }
        previousFloor = floor

        // 站在窗口上：窗口挪了就跟着挪；窗口没了 / 走出了顶边 → 脚下悬空，掉下去
        perch = nil
        if let id = standingOn {
            let mine = platforms.filter { $0.window == id }
            if mode == .dragging || mode == .falling || mode == .docked || mine.isEmpty {
                standingOn = nil
            } else {
                feet.x += mine[0].windowX - standWindowX
                standWindowX = mine[0].windowX
                if let p = mine.first(where: { $0.contains(x: feet.x, margin: 4) }) {
                    perch = p
                    ground = p.y
                } else {
                    standingOn = nil
                }
            }
        }

        /// 落在 y 这个高度上（地面或窗口顶边）
        func land(at y: CGFloat, on p: Platform?) {
            feet.y = y
            let impact = -vel.dy
            squashV -= min(impact, 1850) * 0.0048
            if impact > 450 {
                vel.dy = impact * 0.32; vel.dx *= 0.6       // 弹一下
                events.append(.landed(impact: Double(impact), settled: false))
            } else {
                vel = .zero
                events.append(.landed(impact: Double(impact), settled: true))
                mode = .idle
                if let p { standingOn = p.window; standWindowX = p.windowX; perch = p; ground = p.y }
            }
        }

        switch mode {
        case .dragging:
            break   // 摆动与松手后的余摆使用同一组弹簧

        case .falling:
            if snapSide != 0 {
                // 被甩向边上：重力很小、横向保持高速，像被"吸"过去；撞到边就贴住
                vel.dy -= 600 * fdt
                vel.dx = snapSide * max(abs(vel.dx), 1100)
                feet.x += vel.dx * fdt
                feet.y += vel.dy * fdt
                if feet.y > vf.maxY - 200 * scale { feet.y = vf.maxY - 200 * scale; vel.dy = min(vel.dy, 0) }
                if feet.y <= floor { feet.y = floor; vel.dy = 0 }   // 先落地了就贴着地面滑过去
                if (snapSide < 0 && feet.x <= vf.minX + 40 * scale) || (snapSide > 0 && feet.x >= vf.maxX - 40 * scale) {
                    squashV -= 2.5
                    dock(side: snapSide, y: feet.y, area: vf)
                    events.append(.docked)
                    mode = .docked
                }
                break
            }
            let prevY = feet.y
            vel.dy -= Self.gravity * fdt
            feet.x += vel.dx * fdt
            feet.y += vel.dy * fdt
            if feet.x < vf.minX + 40 * scale { feet.x = vf.minX + 40 * scale; vel.dx = abs(vel.dx) * 0.5 }
            if feet.x > vf.maxX - 40 * scale { feet.x = vf.maxX - 40 * scale; vel.dx = -abs(vel.dx) * 0.5 }
            if feet.y > vf.maxY - 200 * scale { feet.y = vf.maxY - 200 * scale; vel.dy = min(vel.dy, 0) }
            // 往下掉的时候穿过某个窗口的顶边 → 落在上面
            if vel.dy < 0, let p = platforms.filter({ prevY >= $0.y - 0.5 && feet.y <= $0.y && $0.contains(x: feet.x) })
                .max(by: { $0.y < $1.y }) {
                land(at: p.y, on: p)
            } else if feet.y <= floor {
                land(at: floor, on: nil)
            }

        case .walking, .rolling:
            let target: CGFloat?
            switch goal {
            case .wander(let x), .snuggle(let x): target = x
            case .food:
                // 地上的食物要先落地才能吃。离开当前顶边，避免下一帧又落回同一条边。
                if perch != nil {
                    standingOn = nil
                    perch = nil
                    ground = floor
                    feet.y -= 1
                    target = nil
                } else {
                    let inset = 40 * scale
                    target = foodX.map { min(max($0, vf.minX + inset), vf.maxX - inset) }
                }
            case .dock: target = dockSide > 0 ? vf.maxX - 50 * scale : vf.minX + 50 * scale
            }
            guard let tx = target else { break }
            let dx = tx - feet.x
            if goal == .food && abs(dx) < 24 && abs(feet.y - floor) < 3 {
                events.append(.reachedFood)
            } else if abs(dx) < 2 {
                if goal == .dock {
                    dock(side: dockSide, y: floor, area: vf)
                    events.append(.docked)
                    mode = .docked
                } else {
                    events.append(.arrived)
                }
            } else {
                facing = dx > 0 ? 1 : -1
                let distance = min(abs(dx), walkSpeed * fdt)
                feet.x += facing * distance
                walkPhase += Double(distance / (14 * max(0.1, scale)))
            }

        case .docked:
            standingOn = nil
            // 缩进屏幕外，只露一点；鼠标靠近或偷看时多探出来
            reveal += ((wantsReveal ? 1 : 0) - reveal) * min(1, fdt * 8)
            let visible = (30 + reveal * 60) * scale   // 露在屏幕里的宽度
            let desired = dockSide > 0 ? vf.maxX - visible - shape.minX : vf.minX + visible - shape.maxX
            feet.x += (desired - feet.x) * min(1, fdt * 7)
            dockY = max(dockY, floor)
            feet.y = dockY

        case .idle, .sleeping, .eating, .happy, .excited, .sitting, .lying, .stretching:
            break
        }

        // 不在空中时始终贴地（Dock 栏变化、换屏幕等）
        if mode != .dragging && mode != .falling && mode != .docked {
            if standingOn == nil { perch = nil; ground = floor }
            let lo = vf.minX + 40 * scale, hi = vf.maxX - 40 * scale
            if exitingDock {
                // 从屏幕外滑回来，而不是瞬移；挂在半空的要先滑回屏幕里再掉下去
                if feet.x < lo { feet.x = min(lo, feet.x + 240 * fdt) }
                else if feet.x > hi { feet.x = max(hi, feet.x - 240 * fdt) }
                else { exitingDock = false }
            } else {
                feet.x = min(max(feet.x, lo), hi)
            }
            if perch != nil {
                feet.y = ground       // 窗口往上 / 往下挪了：跟着走
            } else {
                if !exitingDock && feet.y > ground + 1 {
                    // 从窗口边上走下去：带着走路的速度往前掉，划一道弧
                    vel = CGVector(dx: mode == .walking || mode == .rolling ? facing * walkSpeed : 0, dy: 0)
                    events.append(.lostGround)
                }
                feet.y = max(feet.y, ground)
            }
        }

        // 闭式阻尼振子。落地点、甩出速度仍由上面的碰撞和指针采样决定。
        if squash != 1 || squashV != 0 {
            Self.spring(&squash, &squashV, target: 1, decay: 10, frequency: 18, dt: fdt)
            squash = min(1.16, max(0.72, squash))
        }
        if mode == .dragging || swing != 0 || swingV != 0 {
            let target = mode == .dragging ? max(-1, min(1, dragVelocity(now: now).dx / 850)) : 0
            Self.spring(&swing, &swingV, target: target, decay: 12, frequency: 15, dt: fdt)
            swing = min(1, max(-1, swing))
        }
        return events
    }

    private static func spring(_ value: inout CGFloat, _ speed: inout CGFloat,
                               target: CGFloat, decay: CGFloat, frequency: CGFloat, dt: CGFloat) {
        let offset = value - target
        let damp = exp(-decay * dt), c = cos(frequency * dt), s = sin(frequency * dt)
        let b = (speed + decay * offset) / frequency
        value = target + damp * (offset * c + b * s)
        speed = damp * (speed * c - (frequency * offset + decay * b) * s)
        if abs(value - target) < 0.0001 && abs(speed) < 0.001 { value = target; speed = 0 }
    }

    // MARK: 大脑的指令

    /// 直接放到某个位置（启动、召回）；清掉躲边和飞行状态
    package func place(at p: CGPoint) {
        previousFloor = nil
        squash = 1; squashV = 0
        swing = 0; swingV = 0; dragSamples.removeAll(keepingCapacity: true)
        feet = p
        standingOn = nil; perch = nil
        vel = .zero
        snapSide = 0
        exitingDock = false
        reveal = 0
    }

    package func impulse(_ s: CGFloat) { squashV += s }
    package func hop(_ vy: CGFloat) { vel = CGVector(dx: 0, dy: vy) }

    static let gravity: CGFloat = 2400

    /// 脚踩在地上或者窗口顶边上（不在空中）
    /// 转过去朝着某个 x（打招呼时面对面）
    package func face(toward x: CGFloat) {
        if abs(x - feet.x) > 1 { facing = x > feet.x ? 1 : -1 }
    }

    package func onSurface(area vf: CGRect) -> Bool { perch != nil || feet.y - vf.minY < 3 }

    /// 站在地上时，附近有没有跳得上去的窗口顶边：返回落脚点（离得最近的那个）
    package func jumpTarget(_ platforms: [Platform], area vf: CGRect) -> CGPoint? {
        guard standingOn == nil, feet.y - vf.minY < 3 else { return nil }
        let margin = 50 * scale
        let options = platforms.compactMap { p -> CGPoint? in
            let rise = p.y - feet.y
            guard rise >= 80 * scale, rise <= 420 * scale, p.maxX - p.minX >= 2 * margin else { return nil }
            let x = min(max(feet.x + facing * 60 * scale, p.minX + margin), p.maxX - margin)
            guard abs(x - feet.x) <= 420 * scale else { return nil }
            return CGPoint(x: x, y: p.y)
        }
        return options.min { abs($0.x - feet.x) + ($0.y - feet.y) * 0.5 < abs($1.x - feet.x) + ($1.y - feet.y) * 0.5 }
    }

    /// 跳到 target（脚底落点）：抛物线最高点比起跳点和落点都高一截，落下来时正好落在 target
    package func jump(to target: CGPoint) {
        let g = Self.gravity
        let apex = max(feet.y, target.y) + 70 * scale
        let up = (2 * g * (apex - feet.y)).squareRoot()
        let time = up / g + (2 * (apex - target.y) / g).squareRoot()
        vel = CGVector(dx: (target.x - feet.x) / time, dy: up)
        if abs(target.x - feet.x) > 1 { facing = target.x > feet.x ? 1 : -1 }
        squashV -= 1.2
    }
    package func prepareDock(side: CGFloat) { dockSide = side }

    package func undock() {
        exitingDock = true
        reveal = 0
    }

    /// 立刻吸附到某一侧（在 y 这个高度），之后 docked 状态会平滑地缩进屏幕外
    package func dock(side: CGFloat, y: CGFloat, area vf: CGRect) {
        dockSide = side
        dockY = min(max(y, vf.minY), vf.maxY - 200 * scale)
        facing = -side
        reveal = 0
        snapSide = 0
        vel = .zero
        exitingDock = false
    }

    // MARK: 拖拽

    package func beginDrag(mouse m: CGPoint, now: Double) {
        standingOn = nil; perch = nil
        dragOffset = CGVector(dx: feet.x - m.x, dy: feet.y - m.y)
        dragStart = m; dragStartTS = now
        dragSamples = [(m, now)]
        snapSide = 0
        exitingDock = false
    }

    package func dragMoved(mouse m: CGPoint, now: Double) {
        feet = CGPoint(x: m.x + dragOffset.dx, y: m.y + dragOffset.dy)
        dragSamples.append((m, now))
        dragSamples.removeAll { now - $0.ts > 0.12 }
    }

    /// 松开鼠标：判断是点一下、在边上松手、朝边上甩，还是普通地扔出去，并设置好对应的速度 / 吸附
    /// - area: 松手位置所在屏幕的可用区域
    /// - blocked: 这一侧是否连着另一块屏幕（连着就不吸附）
    package func release(mouse m: CGPoint, now: Double, area vf: CGRect, shape: CGRect,
                         blocked: (CGFloat) -> Bool) -> ReleaseOutcome {
        let moved = hypot(m.x - dragStart.x, m.y - dragStart.y)
        if moved < 4 && now - dragStartTS < 0.35 { return .poke }
        var v = dragVelocity(now: now)
        let sp = hypot(v.dx, v.dy)
        if sp > 2600 { v.dx *= 2600 / sp; v.dy *= 2600 / sp }

        // 边缘吸附 ①：直接松手在屏幕边上 → 立刻贴住
        let leftGap = (feet.x + shape.minX) - vf.minX, rightGap = vf.maxX - (feet.x + shape.maxX)
        for side: CGFloat in [-1, 1] where (side < 0 ? leftGap : rightGap) < 24 && !blocked(side) {
            dock(side: side, y: feet.y, area: vf)
            return .dockedAtEdge
        }
        // 边缘吸附 ②：朝边上用力一甩（横向为主）→ 飞过去贴住
        if abs(v.dx) > 900 && abs(v.dx) > abs(v.dy) * 0.7 {
            let side: CGFloat = v.dx > 0 ? 1 : -1
            if !blocked(side) {
                snapSide = side
                vel = v
                return .flung
            }
        }
        vel = v
        return .thrown(speed: Double(sp))
    }

    package func dragVelocity(now: Double) -> CGVector {
        guard let a = dragSamples.first, let b = dragSamples.last, b.ts - a.ts > 0.01, now - b.ts < 0.08 else {
            return .zero
        }
        let dt = CGFloat(b.ts - a.ts)
        return CGVector(dx: (b.p.x - a.p.x) / dt, dy: (b.p.y - a.p.y) / dt)
    }
}
