import CoreGraphics
import Foundation

// 第 6 阶段「鼠标跟班」：缩小的桌宠跟着指针跑。这里只管「怎么动」。
//
// 和 PetBody 一样是纯计算：指针在哪、按了什么、屏幕多大都从外面传进来，所以能用编好的指针路线做单元测试，
// 不用动真鼠标。坐标是屏幕坐标（左下角原点），`feet` 是脚底中心，身体是脚底上方 size 大小的一块。

/// 鼠标按了什么（只知道按了，不知道点在哪个 App、点了什么）
package enum PointerClick: Equatable, Sendable { case single, double, right }

/// 一帧的指针输入
package struct PointerInput: Equatable, Sendable {
    /// 指针尖（箭头指着的那个点）
    package var location: CGPoint
    /// 上一帧以来按了几下
    package var clicks: [PointerClick] = []
    /// 左键按着（拖文件、选文字）
    package var buttonDown = false

    package init(_ location: CGPoint, clicks: [PointerClick] = [], buttonDown: Bool = false) {
        self.location = location; self.clicks = clicks; self.buttonDown = buttonDown
    }
}

/// 跟班现在的样子（一直持续的那种）
package enum TagPose: Equatable, Sendable {
    case run      // 追
    case dash     // 离得远，冲刺
    case carry    // 按住鼠标拖东西时，小跑跟着帮忙搬
    case stand    // 刚追到：站一下喘口气，0.6 秒后坐下
    case sit      // 指针停下来：坐在旁边
    case lie      // 停了 30 秒：趴下
    case sleep    // 停了 2 分钟：睡着
    case dizzy    // 指针快速来回晃：晕了

    /// 停着不动的几种（降帧率用）
    package var isResting: Bool { self == .sit || self == .lie || self == .sleep }
}

/// 一下子的动作（做完就回到原来的样子）
package enum TagAction: Equatable, Sendable {
    case hop      // 单击：蹦一下
    case spin     // 双击：转个圈
    case tilt     // 右键：歪头看
    case startle  // 睡着时被吵醒：吓一跳

    /// 持续多久（秒）
    package var duration: Double {
        switch self {
        case .hop: 0.45
        case .spin: 0.7
        case .tilt: 0.9
        case .startle: 0.6
        }
    }
}

/// 这一帧发生的事（App 用来冒气泡、放特效）
package enum TagEvent: Equatable, Sendable {
    case satDown
    case yawned          // 停了 30 秒，趴下前打个哈欠
    case fellAsleep
    case woke
    case dizzy
    case recovered
    /// 离得太远（换了屏幕），「噗」地一下出现在指针旁边
    case teleported(from: CGPoint)
    /// 指针撞到它身上，它被挤开
    case bumped
    /// 换到指针的另一边（靠近屏幕边）
    case switchedSide
}

package final class Tagalong {
    // MARK: 外面设的

    /// 身体大小（缩小后的桌宠）
    package var size: CGSize
    /// 指针箭头的大小（系统设置里可以把指针调大）
    package var cursorSize = CGSize(width: 17, height: 24)
    /// 系统「减弱动态效果」：不蹦不转
    package var reduceMotion = false

    // MARK: 状态

    package private(set) var feet = CGPoint.zero
    package private(set) var vel = CGVector.zero
    package private(set) var facing: CGFloat = 1
    package private(set) var pose = TagPose.sit
    package private(set) var action: TagAction?
    /// 动作做到哪儿了 0...1
    package private(set) var actionProgress = 0.0
    /// 离地多高（跑起来一蹦一蹦、蹦一下）。画的时候往上挪这么多
    package private(set) var lift: CGFloat = 0
    /// 跑步的相位（画腿用）
    package private(set) var runPhase = 0.0
    /// 在指针的哪边：x 1 = 右，-1 = 左；y -1 = 下，1 = 上
    package private(set) var side = (x: CGFloat(1), y: CGFloat(-1))
    /// 放到屏幕上了没有（第一次直接出现在指针旁边）
    package private(set) var placed = false

    private var actionStart = 0.0
    private var standSince = 0.0
    /// 指针最后一次动 / 按（用来算停了多久）
    private var lastActive = 0.0
    private var lastPointer: CGPoint?
    /// 睡着时指针在哪（离开一点点才算动了）
    private var sleepPointer = CGPoint.zero
    // 晃晕
    private var shakeSign: CGFloat = 0
    private var reversals: [Double] = []
    private var dizzyUntil = 0.0
    private var lastDizzy = -1e9
    private var lastBump = -1e9

    // MARK: 常数

    /// 离指针尖至少这么远（箭头指着的东西不被挡住）
    package static let tipMargin: CGFloat = 10
    /// 离屏幕边留多少
    static let edgeMargin: CGFloat = 4
    /// 回到喜欢的那边（右下）要多留这么多空，免得在边上来回换
    static let sideHysteresis: CGFloat = 30
    static let runSpeed: CGFloat = 900, dashSpeed: CGFloat = 1800
    static let dashDistance: CGFloat = 200
    static let accel: CGFloat = 7000
    /// 刹车的减速度：快到了按这个减速，正好停在位置上
    static let brake: CGFloat = 5000
    /// 坐着 / 趴着时，指针挪了这么一点就蹭过去，不站起来
    static let scootDistance: CGFloat = 18
    /// 换屏幕离这么远就直接出现；同一块屏幕离这么远也直接出现
    static let teleportOtherScreen: CGFloat = 500, teleportSameScreen: CGFloat = 1800
    static let sitAfter = 0.6, lieAfter = 30.0, sleepAfter = 120.0
    static let dizzySpeed: CGFloat = 900, dizzyReversals = 4, dizzyWindow = 1.2, dizzyFor = 2.5, dizzyCooldown = 8.0

    package init(size: CGSize) { self.size = size }

    /// 自测：假装指针已经停了这么久（不用真等 2 分钟）
    package func pretendIdle(for seconds: Double, now: Double) { lastActive = min(lastActive, now - seconds) }

    /// 从这儿出发（桌面上那只的位置）：下一帧开始跑向指针，不是直接出现在指针旁边。
    /// 离得太远（换屏幕 500 点以上、同一块屏幕 1800 点以上）还是直接出现
    package func place(at p: CGPoint, now: Double) {
        feet = p; vel = .zero; placed = true
        pose = .stand; standSince = now; lastActive = now
        action = nil; lift = 0
    }

    /// 身体占的那块（不算 lift）
    package var box: CGRect { CGRect(x: feet.x - size.width / 2, y: feet.y, width: size.width, height: size.height) }

    /// 指针在 tip 时，它想待的位置（脚底）。按现在在哪边算，不管屏幕边
    package func spot(for tip: CGPoint, side s: (x: CGFloat, y: CGFloat)? = nil) -> CGPoint {
        let s = s ?? side
        let x = s.x > 0 ? tip.x + cursorSize.width * 0.6 + size.width / 2      // 箭头往右下伸，右边要多让一点
                        : tip.x - Self.tipMargin - 2 - size.width / 2
        let y = s.y < 0 ? tip.y - cursorSize.height * 0.8 - size.height
                        : tip.y + Self.tipMargin + 2
        return CGPoint(x: x, y: y)
    }

    // MARK: 每帧

    /// 按这一帧的指针走一步。screens 是每块屏幕的可用区域（visibleFrame）
    @discardableResult
    package func step(dt rawDT: Double, now: Double, pointer: PointerInput, screens: [CGRect]) -> [TagEvent] {
        guard rawDT > 0, let area = Self.screen(for: pointer.location, in: screens) else { return [] }
        let dt = min(rawDT, 0.1), fdt = CGFloat(dt)
        var events: [TagEvent] = []
        let tip = pointer.location

        // 指针动了多少
        let delta = lastPointer.map { CGVector(dx: tip.x - $0.x, dy: tip.y - $0.y) } ?? .zero
        lastPointer = tip
        let moved = hypot(delta.dx, delta.dy) > 0.5
        if moved || !pointer.clicks.isEmpty { lastActive = now }

        // 待在哪边、目标位置
        if chooseSide(tip: tip, area: area) && placed { events.append(.switchedSide) }
        let target = clamp(spot(for: tip), in: area)

        if !placed {
            feet = target; vel = .zero; placed = true; lastActive = now
            pose = .sit
            facing = tip.x >= feet.x ? 1 : -1
            return events
        }

        // 太远了：直接出现在指针旁边
        let dist = hypot(target.x - feet.x, target.y - feet.y)
        let here = Self.screen(for: CGPoint(x: feet.x, y: feet.y + size.height / 2), in: screens)
        if (here != area && dist > Self.teleportOtherScreen) || dist > Self.teleportSameScreen {
            events.append(.teleported(from: feet))
            feet = target; vel = .zero
            if pose == .sleep || pose == .lie || pose == .dizzy { pose = .sit }
        }

        // 晃晕
        events += checkShake(delta: delta, dt: dt, now: now)

        // 按了鼠标
        for c in pointer.clicks {
            if pose == .sleep {
                wake(now: now, into: &events)
            } else {
                switch c {
                case .single: start(.hop, now: now)
                case .double: start(reduceMotion ? .tilt : .spin, now: now)
                case .right: start(.tilt, now: now)
                }
            }
        }

        // 睡着时指针挪开一点才算醒（手碰一下桌子的抖动不算）
        if pose == .sleep, hypot(tip.x - sleepPointer.x, tip.y - sleepPointer.y) > 8 {
            wake(now: now, into: &events)
        }

        move(to: target, dt: fdt, now: now, pointer: pointer, area: area, events: &events)
        bump(tip: tip, area: area, now: now, events: &events)
        updateLift(dt: dt, now: now)
        return events
    }

    // MARK: 怎么走

    private func move(to target: CGPoint, dt fdt: CGFloat, now: Double, pointer: PointerInput, area: CGRect,
                      events: inout [TagEvent]) {
        let dx = target.x - feet.x, dy = target.y - feet.y
        let dist = hypot(dx, dy)

        if pose == .dizzy {
            vel = CGVector(dx: vel.dx * max(0, 1 - fdt * 6), dy: vel.dy * max(0, 1 - fdt * 6))
            feet.x += vel.dx * fdt; feet.y += vel.dy * fdt
            feet = clamp(feet, in: area)
            if now >= dizzyUntil {
                pose = .sit
                events.append(.recovered)
            }
            return
        }
        if pose == .sleep { vel = .zero; return }

        // 坐着 / 趴着，指针只挪了一点：蹭过去，不站起来
        if (pose == .sit || pose == .lie) && dist < Self.scootDistance {
            let k = min(1, fdt * 8)
            feet.x += dx * k; feet.y += dy * k
            vel = .zero
            facing = pointer.location.x >= feet.x ? 1 : -1
            rest(now: now, events: &events)
            return
        }

        if dist < 2.5 {
            // 到了：先站一下，停稳了再坐
            feet = target; vel = .zero
            if !pose.isResting && pose != .stand { pose = .stand; standSince = now }
            facing = pointer.location.x >= feet.x ? 1 : -1
            rest(now: now, events: &events)
            return
        }

        // 追：直线会挡住箭头尖就先绕到箭头旁边。离得远冲刺；快到了匀减速刹住（不磨蹭）。加速度有上限，不会一下子掉头
        let aim = detour(from: feet, to: target, tip: pointer.location, area: area)
        let ax = aim.x - feet.x, ay = aim.y - feet.y
        let toAim = max(hypot(ax, ay), 0.001)
        let left = toAim + hypot(target.x - aim.x, target.y - aim.y)     // 还要跑多远
        let dash = left > Self.dashDistance
        let cap = dash ? Self.dashSpeed : Self.runSpeed
        let want = min(cap, (2 * Self.brake * left).squareRoot())
        let desired = CGVector(dx: ax / toAim * want, dy: ay / toAim * want)
        let maxDV = Self.accel * fdt
        var dv = CGVector(dx: desired.dx - vel.dx, dy: desired.dy - vel.dy)
        let dvLen = hypot(dv.dx, dv.dy)
        if dvLen > maxDV { dv = CGVector(dx: dv.dx / dvLen * maxDV, dy: dv.dy / dvLen * maxDV) }
        vel.dx += dv.dx; vel.dy += dv.dy
        var step = CGVector(dx: vel.dx * fdt, dy: vel.dy * fdt)
        if hypot(step.dx, step.dy) >= toAim { step = CGVector(dx: ax, dy: ay) }   // 不冲过头
        feet.x += step.dx; feet.y += step.dy
        feet = clamp(feet, in: area)

        let speed = hypot(vel.dx, vel.dy)
        pose = pointer.buttonDown ? .carry : (dash || speed > 1000 ? .dash : .run)
        if abs(vel.dx) > 30 { facing = vel.dx > 0 ? 1 : -1 }
        runPhase += Double(fdt * min(speed, 600) / 30)       // 跑得再快腿也最多一秒三步多（太快看着像抽筋）
    }

    /// 停着：站一下 → 坐 → 30 秒趴下 → 2 分钟睡着
    private func rest(now: Double, events: inout [TagEvent]) {
        let still = now - lastActive
        if pose == .stand {
            guard now - standSince >= Self.sitAfter else { return }
            pose = .sit
            events.append(.satDown)
        }
        if still >= Self.sleepAfter, pose != .sleep {
            pose = .sleep
            sleepPointer = lastPointer ?? .zero
            events.append(.fellAsleep)
        } else if still >= Self.lieAfter, pose == .sit {
            pose = .lie
            events.append(.yawned)
        } else if still < Self.lieAfter, pose == .lie {
            pose = .sit     // 按了一下鼠标：坐起来
        }
    }

    private func wake(now: Double, into events: inout [TagEvent]) {
        pose = .sit
        lastActive = now
        start(.startle, now: now)
        events.append(.woke)
    }

    private func start(_ a: TagAction, now: Double) {
        // 双击会先来一下单击：转圈接着蹦的后面做，不重新开始
        if a == .hop, action == .spin { return }
        action = a
        actionStart = now
        actionProgress = 0
    }

    /// 脚底在这块里，身体就会挡住箭头尖
    private func tipZone(_ tip: CGPoint) -> CGRect {
        let m = Self.tipMargin
        return CGRect(x: tip.x - size.width / 2 - m, y: tip.y - size.height - m,
                      width: size.width + 2 * m, height: size.height + 2 * m)
    }

    /// 先确认拐角能通往终点，否则脚下的角会一直被当成最短路线。
    private func detour(from a: CGPoint, to b: CGPoint, tip: CGPoint, area: CGRect) -> CGPoint {
        let zone = tipZone(tip)
        guard !zone.contains(a), Self.segment(a, b, hits: zone) else { return b }
        let r = zone.insetBy(dx: -6, dy: -6)
        let corners = [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.maxX, y: r.minY),
                       CGPoint(x: r.minX, y: r.maxY), CGPoint(x: r.maxX, y: r.maxY)]
            .map { clamp($0, in: area) }
        func clear(_ p: CGPoint, _ q: CGPoint) -> Bool { !Self.segment(p, q, hits: zone) }
        func length(_ p: CGPoint, _ q: CGPoint) -> CGFloat { hypot(p.x - q.x, p.y - q.y) }
        let entries = corners.filter { clear(a, $0) }
        let exits = corners.filter { clear($0, b) }
        var best = b, shortest = CGFloat.infinity
        for entry in entries where clear(entry, b) {
            let distance = length(a, entry) + length(entry, b)
            if distance < shortest { best = entry; shortest = distance }
        }
        if shortest.isFinite { return best }

        // 必须绕过两个角时，连同中间一段一起判断。极窄屏幕无可行路线时由 bump 保底。
        for entry in entries {
            for exit in exits where clear(entry, exit) {
                let distance = length(a, entry) + length(entry, exit) + length(exit, b)
                if distance < shortest { best = entry; shortest = distance }
            }
        }
        return best
    }

    /// 线段 a→b 穿过 r 吗（Liang–Barsky）
    static func segment(_ a: CGPoint, _ b: CGPoint, hits r: CGRect) -> Bool {
        let d = CGVector(dx: b.x - a.x, dy: b.y - a.y)
        var t0: CGFloat = 0, t1: CGFloat = 1
        for (p, q) in [(-d.dx, a.x - r.minX), (d.dx, r.maxX - a.x), (-d.dy, a.y - r.minY), (d.dy, r.maxY - a.y)] {
            if p == 0 { if q < 0 { return false }; continue }
            let t = q / p
            if p < 0 { t0 = max(t0, t) } else { t1 = min(t1, t) }
            if t0 > t1 { return false }
        }
        return true
    }

    // MARK: 指针撞上来

    /// 指针尖不能被挡住：碰到了就把它挤到最近的一边（尽量不挤出屏幕）
    private func bump(tip: CGPoint, area: CGRect, now: Double, events: inout [TagEvent]) {
        let m = Self.tipMargin
        let b = box
        guard b.insetBy(dx: -m, dy: -m).contains(tip) else { return }
        let w = size.width, h = size.height
        let options = [
            CGPoint(x: tip.x + m + 0.5 + w / 2, y: feet.y),       // 挤到右边
            CGPoint(x: tip.x - m - 0.5 - w / 2, y: feet.y),       // 左边
            CGPoint(x: feet.x, y: tip.y + m + 0.5),               // 上面
            CGPoint(x: feet.x, y: tip.y - m - 0.5 - h),           // 下面
        ]
        func fits(_ p: CGPoint) -> Bool {
            area.insetBy(dx: -0.5, dy: -0.5).contains(CGRect(x: p.x - w / 2, y: p.y, width: w, height: h))
        }
        func cost(_ p: CGPoint) -> CGFloat { hypot(p.x - feet.x, p.y - feet.y) }
        let inside = options.filter(fits)
        guard let best = (inside.isEmpty ? options : inside).min(by: { cost($0) < cost($1) }) else { return }
        feet = best
        if now - lastBump > 0.5 { events.append(.bumped) }
        lastBump = now
    }

    // MARK: 晃晕

    private func checkShake(delta: CGVector, dt: Double, now: Double) -> [TagEvent] {
        reversals.removeAll { now - $0 > Self.dizzyWindow }
        let vx = delta.dx / CGFloat(dt)
        if abs(vx) >= Self.dizzySpeed {
            let s: CGFloat = vx > 0 ? 1 : -1
            if shakeSign != 0 && s != shakeSign { reversals.append(now) }
            shakeSign = s
        }
        guard pose != .dizzy, pose != .sleep, reversals.count >= Self.dizzyReversals,
              now - lastDizzy >= Self.dizzyCooldown else { return [] }
        pose = .dizzy
        dizzyUntil = now + Self.dizzyFor
        lastDizzy = now
        reversals.removeAll()
        action = nil
        return [.dizzy]
    }

    // MARK: 离地多高

    private func updateLift(dt: Double, now: Double) {
        if let a = action {
            actionProgress = min(1, (now - actionStart) / a.duration)
            if actionProgress >= 1 { action = nil; actionProgress = 0 }
        }
        guard !reduceMotion else { lift = 0; return }
        let h = size.height
        if let a = action {
            let arc = CGFloat(sin(Double.pi * actionProgress))
            switch a {
            case .hop: lift = arc * h * 0.22
            case .spin: lift = arc * h * 0.10
            case .startle: lift = arc * h * 0.16
            case .tilt: lift = 0
            }
            return
        }
        switch pose {
        case .run, .carry: lift = CGFloat(abs(sin(runPhase))) * h * 0.06
        case .dash: lift = CGFloat(abs(sin(runPhase))) * h * 0.09
        default: lift = max(0, lift - CGFloat(dt) * h * 2)     // 落回地上
        }
    }

    // MARK: 屏幕边

    /// 在指针的哪边：默认右下；那边放不下才换，回来要多留点空（不在边上来回跳）。换了返回 true
    private func chooseSide(tip: CGPoint, area: CGRect) -> Bool {
        let old = side
        func fitsX(_ sx: CGFloat, extra: CGFloat) -> Bool {
            let x = spot(for: tip, side: (sx, side.y)).x
            return x - size.width / 2 >= area.minX + Self.edgeMargin + (sx < 0 ? extra : 0)
                && x + size.width / 2 <= area.maxX - Self.edgeMargin - (sx > 0 ? extra : 0)
        }
        func fitsY(_ sy: CGFloat, extra: CGFloat) -> Bool {
            let y = spot(for: tip, side: (side.x, sy)).y
            return y >= area.minY + Self.edgeMargin + (sy < 0 ? extra : 0)
                && y + size.height <= area.maxY - Self.edgeMargin - (sy > 0 ? extra : 0)
        }
        if side.x > 0 { if !fitsX(1, extra: 0) && fitsX(-1, extra: 0) { side.x = -1 } }
        else if fitsX(1, extra: Self.sideHysteresis) || !fitsX(-1, extra: 0) && fitsX(1, extra: 0) { side.x = 1 }
        if side.y < 0 { if !fitsY(-1, extra: 0) && fitsY(1, extra: 0) { side.y = 1 } }
        else if fitsY(-1, extra: Self.sideHysteresis) || !fitsY(1, extra: 0) && fitsY(-1, extra: 0) { side.y = -1 }
        return side != old
    }

    /// 脚底放在 p 时整个身体在屏幕里
    private func clamp(_ p: CGPoint, in area: CGRect) -> CGPoint {
        let m = Self.edgeMargin
        let loX = area.minX + m + size.width / 2, hiX = area.maxX - m - size.width / 2
        let loY = area.minY + m, hiY = area.maxY - m - size.height
        return CGPoint(x: loX <= hiX ? min(max(p.x, loX), hiX) : area.midX,
                       y: loY <= hiY ? min(max(p.y, loY), hiY) : area.minY)
    }

    /// 指针在哪块屏幕上（指针跑到两块屏幕的缝里：最近的那块）
    static func screen(for p: CGPoint, in screens: [CGRect]) -> CGRect? {
        if let s = screens.first(where: { $0.contains(p) }) { return s }
        return screens.min { distance(p, $0) < distance(p, $1) }
    }

    private static func distance(_ p: CGPoint, _ r: CGRect) -> CGFloat {
        hypot(max(r.minX - p.x, 0, p.x - r.maxX), max(r.minY - p.y, 0, p.y - r.maxY))
    }
}
