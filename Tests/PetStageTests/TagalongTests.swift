import CoreGraphics
import Foundation
import Testing
@testable import PetStage

// 鼠标跟班：用编好的指针路线跑，不动真鼠标

private let frame = 1.0 / 60
/// 一块屏幕的可用区域（底下留了 Dock，上面留了菜单栏）
private let screen = CGRect(x: 0, y: 80, width: 1440, height: 770)
/// 右边再接一块
private let right = CGRect(x: 1440, y: 0, width: 1920, height: 1050)
private let size = CGSize(width: 70, height: 90)

/// 指针路线：第几秒在哪、按了什么
private typealias Path = (Double) -> PointerInput

/// 跑一段，每一帧检查：箭头尖没被挡住、身体在屏幕里。返回 (时间, 事件)
@discardableResult
private func run(_ t: Tagalong, from t0: Double = 0, seconds: Double, screens: [CGRect] = [screen],
                 _ path: Path) -> [(Double, TagEvent)] {
    var out: [(Double, TagEvent)] = []
    var now = t0
    while now < t0 + seconds - 1e-9 {
        now += frame
        let p = path(now)
        for e in t.step(dt: frame, now: now, pointer: p, screens: screens) { out.append((now, e)) }
        expectTipFree(t, p.location, at: now)
        #expect(screens.contains { $0.insetBy(dx: -1, dy: -1).contains(t.box) }, "身体跑出屏幕 \(t.box) @\(now)")
    }
    return out
}

private func expectTipFree(_ t: Tagalong, _ tip: CGPoint, at now: Double) {
    let m = Tagalong.tipMargin - 0.01
    #expect(!t.box.insetBy(dx: -m, dy: -m).contains(tip), "挡住了箭头尖 tip=\(tip) box=\(t.box) @\(now)")
}

private func still(_ p: CGPoint) -> Path { { _ in PointerInput(p) } }

/// 从 a 匀速走到 b（用 d 秒，从 t0 开始），之后停在 b
private func line(_ a: CGPoint, _ b: CGPoint, start t0: Double = 0, duration d: Double) -> Path {
    { t in
        let k = CGFloat(min(1, max(0, (t - t0) / d)))
        return PointerInput(CGPoint(x: a.x + (b.x - a.x) * k, y: a.y + (b.y - a.y) * k))
    }
}

private func events(_ list: [(Double, TagEvent)]) -> [TagEvent] { list.map(\.1) }

// MARK: - 出现、追、坐下

/// 第一帧直接出现在指针右下，挡不住箭头
@Test func tagalongAppearsBesideTip() {
    let t = Tagalong(size: size)
    let tip = CGPoint(x: 600, y: 500)
    t.step(dt: frame, now: 0, pointer: PointerInput(tip), screens: [screen])
    #expect(t.placed && t.pose == .sit)
    #expect(t.box.minX > tip.x && t.box.maxY < tip.y)          // 右下
    #expect(t.feet == t.spot(for: tip))
    expectTipFree(t, tip, at: 0)
}

/// 指针横着划过去：先跑（离得远时冲刺），停下后追上、站一下、坐下（只坐一次）
@Test func tagalongChasesThenSits() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 200, y: 500), b = CGPoint(x: 1100, y: 450)
    t.step(dt: frame, now: 0, pointer: PointerInput(a), screens: [screen])
    var poses: Set<String> = []
    var arrivedAt: Double?
    var now = 0.0
    let path = line(a, b, duration: 0.5)
    var evs: [(Double, TagEvent)] = []
    while now < 3 {
        now += frame
        let p = path(now)
        evs += t.step(dt: frame, now: now, pointer: p, screens: [screen]).map { (now, $0) }
        poses.insert("\(t.pose)")
        if arrivedAt == nil, now > 0.5, t.feet == t.spot(for: b) { arrivedAt = now }
    }
    #expect(poses.contains("dash") && poses.contains("run"))
    let arrived = try! #require(arrivedAt)
    #expect(arrived < 1.3, "指针停下 \(arrived - 0.5) 秒后才追上")
    let sat = evs.filter { $0.1 == .satDown }
    #expect(sat.count == 1)
    #expect(sat.first.map { $0.0 - arrived } ?? 0 >= 0.55)       // 站一下再坐
    #expect(t.pose == .sit && t.facing == -1)                    // 坐在右边、朝着指针
    #expect(t.lift == 0)
}

/// 坐着时指针只挪一点点：蹭过去，不站起来
@Test func tagalongScootsWithoutStandingUp() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 600, y: 500)
    run(t, seconds: 2, still(a))
    #expect(t.pose == .sit)
    var poses: Set<String> = []
    var now = 2.0
    let path = line(a, CGPoint(x: 610, y: 494), start: 2, duration: 0.3)
    while now < 3.5 { now += frame; t.step(dt: frame, now: now, pointer: path(now), screens: [screen]); poses.insert("\(t.pose)") }
    #expect(poses == ["sit"])
    #expect(hypot(t.feet.x - t.spot(for: CGPoint(x: 610, y: 494)).x, t.feet.y - t.spot(for: CGPoint(x: 610, y: 494)).y) < 1)
}

/// 按住鼠标拖着走：小跑帮忙搬
@Test func tagalongCarriesWhileDragging() {
    let t = Tagalong(size: size)
    let path = line(CGPoint(x: 300, y: 400), CGPoint(x: 900, y: 600), duration: 1)
    run(t, seconds: 0.8) { now in
        var p = path(now); p.buttonDown = true
        return p
    }
    #expect(t.pose == .carry)
}

// MARK: - 不挡箭头

/// 各种乱七八糟的路线（包括直接往它身上撞），每一帧箭头尖都没被挡住、身体都在屏幕里
@Test(arguments: 1...12) func tagalongNeverCoversTip(_ seed: Int) {
    var rng = SeededRandom(seed: UInt64(seed))
    let t = Tagalong(size: seed % 3 == 0 ? CGSize(width: 110, height: 140) : size)
    if seed % 4 == 0 { t.cursorSize = CGSize(width: 40, height: 56) }   // 系统设置里把指针调大了
    // 一串随机的点，有的在屏幕角上；每段走 0.05…0.8 秒，有的停一下
    var pts: [(t: Double, p: CGPoint)] = [(0, CGPoint(x: 700, y: 400))]
    var now = 0.0
    for _ in 0..<40 {
        now += Double.random(in: 0.05...0.8, using: &rng)
        let corner = Int.random(in: 0..<6, using: &rng) == 0
        let p = corner ? CGPoint(x: [screen.minX + 2, screen.maxX - 2].randomElement(using: &rng)!,
                                 y: [screen.minY + 2, screen.maxY - 2].randomElement(using: &rng)!)
                       : CGPoint(x: .random(in: screen.minX...screen.maxX, using: &rng),
                                 y: .random(in: screen.minY...screen.maxY, using: &rng))
        pts.append((now, p))
        if Bool.random(using: &rng) { now += 0.3; pts.append((now, p)) }
    }
    let total = now
    run(t, seconds: total) { s in
        let i = pts.lastIndex { $0.t <= s } ?? 0
        guard i + 1 < pts.count else { return PointerInput(pts[i].p) }
        let (a, b) = (pts[i], pts[i + 1])
        let k = CGFloat((s - a.t) / (b.t - a.t))
        return PointerInput(CGPoint(x: a.p.x + (b.p.x - a.p.x) * k, y: a.p.y + (b.p.y - a.p.y) * k))
    }
}

/// 指针往回直直地戳进它身体：被挤开（只报一次「被撞了」），箭头尖一直露着
@Test func tagalongGetsBumpedOutOfTheWay() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 600, y: 500)
    run(t, seconds: 1.5, still(a))
    let center = CGPoint(x: t.box.midX, y: t.box.midY)
    let evs = run(t, from: 1.5, seconds: 0.3, line(a, center, start: 1.5, duration: 0.05))
    #expect(events(evs).filter { $0 == .bumped }.count == 1)
}

// MARK: - 屏幕边

/// 靠近右边换到左边、靠近底下换到上面；回来要多留点空，在边上抖不会来回换
@Test func tagalongSwitchesSideNearEdges() {
    let t = Tagalong(size: size)
    run(t, seconds: 1, still(CGPoint(x: 700, y: 500)))
    #expect(t.side == (1, -1))
    run(t, from: 1, seconds: 1.5, line(CGPoint(x: 700, y: 500), CGPoint(x: screen.maxX - 30, y: screen.minY + 40), start: 1, duration: 0.5))
    #expect(t.side == (-1, 1))
    #expect(t.box.maxX < screen.maxX - 30 && t.box.minY > screen.minY + 40)       // 在指针左上
    // 在右边那条线附近来回抖 3 个点：不来回换
    let edgeX = screen.maxX - 4 - 70 - 17 * 0.6
    let evs = run(t, from: 2.5, seconds: 3) { now in
        PointerInput(CGPoint(x: edgeX + 3 * CGFloat(sin(now * 20)), y: 500))
    }
    #expect(events(evs).filter { $0 == .switchedSide }.count <= 2)    // 上下换一次、左右最多一次
    // 回到屏幕中间：回到右下
    run(t, from: 5.5, seconds: 1.5, line(CGPoint(x: edgeX, y: 500), CGPoint(x: 700, y: 500), start: 5.5, duration: 0.3))
    #expect(t.side == (1, -1))
}

/// 指针在 Dock 那一条（可用区域外面）：它待在可用区域里，不跑到 Dock 上
@Test func tagalongStaysInVisibleArea() {
    let t = Tagalong(size: size)
    run(t, seconds: 2, still(CGPoint(x: 700, y: 30)))
    #expect(screen.contains(t.box))
}

// MARK: - 换屏幕

/// 指针一下子跳到另一块屏幕：「噗」地出现在那边；慢慢划过去就跑过去
@Test func tagalongTeleportsAcrossScreens() {
    let t = Tagalong(size: size)
    run(t, seconds: 1, screens: [screen, right], still(CGPoint(x: 400, y: 500)))
    let evs = run(t, from: 1, seconds: 1, screens: [screen, right], still(CGPoint(x: 2800, y: 700)))
    #expect(events(evs).contains(.teleported(from: CGPoint(x: 400 + 17 * 0.6 + 35, y: 500 - 24 * 0.8 - 90))))
    #expect(right.contains(t.box))
    // 慢慢划回来（贴着两块屏幕的缝）：跑过去，不瞬移
    let evs2 = run(t, from: 2, seconds: 3, screens: [screen, right],
                   line(CGPoint(x: 1600, y: 500), CGPoint(x: 1300, y: 500), start: 2.2, duration: 1.5))
    #expect(!events(evs2).contains { if case .teleported = $0 { true } else { false } })   // 同一块屏幕上跳 1200 也是跑过去
}

// MARK: - 停着：坐、趴、睡、醒

@Test func tagalongLiesDownThenSleepsThenWakes() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 700, y: 500)
    var evs = run(t, seconds: 29, still(a))
    #expect(t.pose == .sit)
    evs += run(t, from: 29, seconds: 2, still(a))
    #expect(t.pose == .lie && events(evs).contains(.yawned))
    evs += run(t, from: 31, seconds: 90, still(a))
    #expect(t.pose == .sleep && events(evs).filter { $0 == .fellAsleep }.count == 1)
    // 手碰了一下桌子（3 个点）：不醒
    run(t, from: 121, seconds: 1, still(CGPoint(x: 703, y: 500)))
    #expect(t.pose == .sleep)
    // 真的动了：吓一跳醒过来
    let wake = run(t, from: 122, seconds: 0.2, line(CGPoint(x: 703, y: 500), CGPoint(x: 760, y: 500), start: 122, duration: 0.15))
    #expect(events(wake).contains(.woke))
    #expect(t.action == .startle || t.pose != .sleep)
}

/// 趴着时按一下鼠标：坐起来，重新计时
@Test func tagalongClickWakesFromLying() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 700, y: 500)
    run(t, seconds: 31, still(a))
    #expect(t.pose == .lie)
    t.step(dt: frame, now: 31 + frame, pointer: PointerInput(a, clicks: [.single]), screens: [screen])
    #expect(t.pose == .sit && t.action == .hop)
    run(t, from: 31 + frame, seconds: 20, still(a))
    #expect(t.pose == .sit)                         // 30 秒从按的那下重新算
}

/// 睡着时按鼠标：醒过来（不是蹦一下）
@Test func tagalongClickWakesFromSleep() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 700, y: 500)
    run(t, seconds: 121, still(a))
    #expect(t.pose == .sleep)
    let e = t.step(dt: frame, now: 121 + frame, pointer: PointerInput(a, clicks: [.single]), screens: [screen])
    #expect(e == [.woke] && t.action == .startle && t.pose == .sit)
}

// MARK: - 按鼠标

@Test func tagalongReactsToClicks() {
    let t = Tagalong(size: size)
    let a = CGPoint(x: 700, y: 500)
    run(t, seconds: 2, still(a))
    // 单击：蹦起来又落下
    t.step(dt: frame, now: 2 + frame, pointer: PointerInput(a, clicks: [.single]), screens: [screen])
    #expect(t.action == .hop)
    var top: CGFloat = 0
    var now = 2 + frame
    while now < 2.6 { now += frame; t.step(dt: frame, now: now, pointer: PointerInput(a), screens: [screen]); top = max(top, t.lift) }
    #expect(top > size.height * 0.15 && t.action == nil && t.lift < 1)
    // 双击（先来一下单击）：转圈，不被后面那下单击打断
    t.step(dt: frame, now: now + frame, pointer: PointerInput(a, clicks: [.single]), screens: [screen])
    t.step(dt: frame, now: now + 2 * frame, pointer: PointerInput(a, clicks: [.double, .single]), screens: [screen])
    #expect(t.action == .spin)
    run(t, from: now + 2 * frame, seconds: 1, still(a))
    #expect(t.action == nil)
    // 右键：歪头
    t.step(dt: frame, now: now + 3, pointer: PointerInput(a, clicks: [.right]), screens: [screen])
    #expect(t.action == .tilt && t.lift == 0)
}

/// 减弱动态效果：不蹦不转（跑起来也不颠）
@Test func tagalongReduceMotion() {
    let t = Tagalong(size: size)
    t.reduceMotion = true
    let a = CGPoint(x: 300, y: 500)
    var maxLift: CGFloat = 0
    var now = 0.0
    let path = line(a, CGPoint(x: 1100, y: 500), duration: 0.6)
    while now < 1.5 { now += frame; t.step(dt: frame, now: now, pointer: path(now), screens: [screen]); maxLift = max(maxLift, t.lift) }
    t.step(dt: frame, now: now + frame, pointer: PointerInput(CGPoint(x: 1100, y: 500), clicks: [.double]), screens: [screen])
    #expect(t.action == .tilt)
    t.step(dt: frame, now: now + 2 * frame, pointer: PointerInput(CGPoint(x: 1100, y: 500), clicks: [.single]), screens: [screen])
    maxLift = max(maxLift, t.lift)
    #expect(maxLift == 0)
}

// MARK: - 晃晕

/// 快速来回晃指针：晕 2.5 秒，晕的时候不追；接着晃也不会马上又晕
@Test func tagalongGetsDizzyFromShaking() {
    let t = Tagalong(size: size)
    run(t, seconds: 1, still(CGPoint(x: 700, y: 500)))
    let shake: Path = { now in PointerInput(CGPoint(x: 700 + 150 * CGFloat(sin((now - 1) * 2 * .pi * 3)), y: 500)) }
    let evs = run(t, from: 1, seconds: 1.5, shake)
    let dizzyAt = try! #require(evs.first { $0.1 == .dizzy }?.0)
    #expect(dizzyAt < 2.3)
    #expect(t.pose == .dizzy)
    let more = run(t, from: 2.5, seconds: 4, shake)
    #expect(events(more).contains(.recovered))
    #expect(!events(more).contains(.dizzy))                    // 冷却中
    #expect(events(more).filter { $0 == .recovered }.count == 1)
    let rec = more.first { $0.1 == .recovered }!.0
    #expect(abs(rec - dizzyAt - 2.5) < 0.1)
}

/// 慢慢来回挪（在找东西）：不晕
@Test func tagalongSlowBackAndForthIsFine() {
    let t = Tagalong(size: size)
    let evs = run(t, seconds: 6) { now in PointerInput(CGPoint(x: 700 + 150 * CGFloat(sin(now * 2)), y: 500)) }
    #expect(!events(evs).contains(.dizzy))
}

// MARK: - 边角情况

@Test func tagalongIgnoresBadInput() {
    let t = Tagalong(size: size)
    #expect(t.step(dt: frame, now: 0, pointer: PointerInput(.zero), screens: []) == [])
    #expect(!t.placed)
    t.step(dt: 0, now: 0, pointer: PointerInput(CGPoint(x: 100, y: 100)), screens: [screen])
    #expect(!t.placed)
    t.step(dt: frame, now: 0, pointer: PointerInput(CGPoint(x: 100, y: 500)), screens: [screen])
    // 卡了 5 秒才来下一帧（电脑睡醒）：只走 0.1 秒那么多，不飞出去
    let before = t.feet
    t.step(dt: 5, now: 5, pointer: PointerInput(CGPoint(x: 900, y: 500)), screens: [screen])
    #expect(hypot(t.feet.x - before.x, t.feet.y - before.y) <= Tagalong.dashSpeed * 0.1 + 1)
    #expect(screen.contains(t.box))
}

/// 指针调大了：离得更远
@Test func tagalongRespectsCursorSize() {
    let t = Tagalong(size: size)
    let tip = CGPoint(x: 700, y: 500)
    let normal = t.spot(for: tip)
    t.cursorSize = CGSize(width: 34, height: 48)
    let big = t.spot(for: tip)
    #expect(big.x > normal.x && big.y < normal.y)
}

// MARK: - 可重复的随机数

private struct SeededRandom: RandomNumberGenerator {
    var state: UInt64
    init(seed: UInt64) { state = seed &* 0x9E3779B97F4A7C15 | 1 }
    mutating func next() -> UInt64 {
        state ^= state << 13; state ^= state >> 7; state ^= state << 17
        return state
    }
}

// MARK: - 从桌面上出发（6.3：打开跟班时）

/// 从桌面上那只的位置出发：跑过去，不是直接出现；路上不挡箭头尖，到了站一下再坐下
@Test func tagalongRunsFromDeskSpot() {
    let t = Tagalong(size: size)
    let desk = CGPoint(x: 300, y: 80)                 // 桌面上那只站在屏幕底下
    let tip = CGPoint(x: 1000, y: 600)
    t.place(at: desk, now: 0)
    #expect(t.placed && t.feet == desk && t.pose == .stand)
    var evs = run(t, seconds: 0.1, still(tip))
    #expect(t.pose == .run || t.pose == .dash)
    #expect(hypot(t.feet.x - desk.x, t.feet.y - desk.y) > 1)
    evs += run(t, from: 0.1, seconds: 2.5, still(tip))
    #expect(!events(evs).contains { if case .teleported = $0 { true } else { false } })
    #expect(t.feet == t.spot(for: tip))
    #expect(t.pose == .sit)
}

/// 桌面上那只在另一块屏幕上、离得很远：直接出现在指针旁边（「噗」）
@Test func tagalongFromOtherScreenTeleports() {
    let t = Tagalong(size: size)
    t.place(at: CGPoint(x: 2400, y: 40), now: 0)
    let evs = run(t, seconds: 0.2, screens: [screen, right], still(CGPoint(x: 300, y: 500)))
    #expect(events(evs).contains { if case .teleported = $0 { true } else { false } })
}

/// 从避让区左上方追到右下。只检查不挡箭头会漏掉原地跑步。
@Test(arguments: [30, 60, 120])
func oppositeCornerMakesProgress(_ fps: Int) {
    let tip = CGPoint(x: 600, y: 500)
    for k: CGFloat in [1, 1.25, 1.5, 2] {
        let body = CGSize(width: 34.8 * k, height: 60.9 * k)
        for extra: CGFloat in [0, 16 * (k - 1), 40, 100] {
            let t = Tagalong(size: body)
            t.cursorSize = CGSize(width: 17 * k, height: 24 * k)
            t.reduceMotion = extra == 40
            let pad = Tagalong.tipMargin + 6 + extra
            t.place(at: CGPoint(x: tip.x - body.width / 2 - pad, y: tip.y + pad), now: 0)
            var safe = true
            for i in 1...(5 * fps) {
                let events = t.step(dt: 1 / Double(fps), now: Double(i) / Double(fps),
                                    pointer: PointerInput(tip), screens: [screen])
                let margin = Tagalong.tipMargin - 0.01
                if t.box.insetBy(dx: -margin, dy: -margin).contains(tip) ||
                    !screen.contains(t.box) || events.contains(where: { if case .teleported = $0 { true } else { false } }) { safe = false }
            }
            let goal = t.spot(for: tip)
            #expect(safe)
            #expect(t.pose == .sit)
            #expect(hypot(t.feet.x - goal.x, t.feet.y - goal.y) < 1)
        }
    }
}

@Test func clippedCornerStillReachesPointer() {
    let area = CGRect(x: 0, y: 0, width: 1440, height: 900)
    let tip = CGPoint(x: 62, y: 78)
    let t = Tagalong(size: CGSize(width: 34.8, height: 60.9))
    t.place(at: CGPoint(x: 50, y: 15), now: 0)
    let events = run(t, seconds: 5, screens: [area], still(tip))
    #expect(!events.contains { if case .teleported = $0.1 { true } else { false } })
    #expect(t.pose == .sit)
    #expect(t.feet == t.spot(for: tip))
}
