import CoreGraphics
import Testing
import PetCore
@testable import PetStage

private let frame = 1.0 / 60
private let screen = CGRect(x: 0, y: 0, width: 1440, height: 875)
private let shape = CGRect(x: -50, y: 0, width: 100, height: 150)   // 身体外形，相对脚底

/// 按某个状态连续跑，直到出现想要的事件（或超时）。返回期间所有事件
@discardableResult
private func simulate(_ b: PetBody, _ mode: PetMode, seconds: Double, goal: WalkGoal = .wander(0),
                      wantsReveal: Bool = false, area: CGRect = screen,
                      until stop: ((BodyEvent) -> Bool)? = nil) -> [BodyEvent] {
    var all: [BodyEvent] = []
    for _ in 0..<Int(seconds / frame) {
        let e = b.step(dt: frame, now: 0, mode: mode, goal: goal, wantsReveal: wantsReveal, area: area, shape: shape)
        all += e
        if let stop, e.contains(where: stop) { break }
    }
    return all
}

/// 从 from 拖到 to，用 duration 秒，然后松手
private func drag(_ b: PetBody, from: CGPoint, to: CGPoint, duration: Double,
                  blocked: @escaping (CGFloat) -> Bool = { _ in false }) -> ReleaseOutcome {
    b.beginDrag(mouse: from, now: 0)
    let n = 6
    for i in 1...n {
        let k = CGFloat(i) / CGFloat(n)
        b.dragMoved(mouse: CGPoint(x: from.x + (to.x - from.x) * k, y: from.y + (to.y - from.y) * k),
                    now: duration * Double(k))
    }
    return b.release(mouse: to, now: duration, area: screen, shape: shape, blocked: blocked)
}

private func isSettled(_ e: BodyEvent) -> Bool { if case .landed(_, true) = e { return true } else { return false } }

// MARK: - 掉落

@Test func fallsBouncesThenSettles() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 300))
    let events = simulate(b, .falling, seconds: 3, until: isSettled)
    let landings = events.compactMap { e -> (Double, Bool)? in
        if case .landed(let i, let s) = e { return (i, s) } else { return nil }
    }
    #expect(landings.count == 2)                       // 从 300 高掉下：弹一次再落稳
    #expect(landings.first!.0 > 1100 && !landings.first!.1)
    #expect(landings.last!.1)
    #expect(b.feet.y == 0)
}

@Test func standingInMidAirStartsFalling() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 300))
    #expect(b.step(dt: frame, now: 0, mode: .idle, area: screen, shape: shape) == [.lostGround])
}

// MARK: - 走路

@Test func walksToTargetAtGivenSpeed() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 0))
    var t = 0.0
    while b.step(dt: frame, now: 0, mode: .walking, goal: .wander(758), walkSpeed: 58, area: screen, shape: shape).isEmpty {
        t += frame
        if t > 5 { break }
    }
    #expect(abs(t - 1) < 0.1)                         // 58 点 / 58 点每秒 ≈ 1 秒
    #expect(b.facing == 1)
}

@Test func walkingToDockEndsDocked() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 0))
    b.prepareDock(side: -1)
    let e = simulate(b, .walking, seconds: 20, goal: .dock, until: { $0 == .docked })
    #expect(e.last == .docked)
    #expect(b.dockSide == -1 && b.facing == 1)        // 贴在左边，脸朝屏幕里
}

@Test func reachesFoodWithinBiteRange() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 0))
    var got: [BodyEvent] = []
    for _ in 0..<600 {
        got = b.step(dt: frame, now: 0, mode: .walking, goal: .food, walkSpeed: 95, foodX: 900, area: screen, shape: shape)
        if !got.isEmpty { break }
    }
    #expect(got == [.reachedFood])
    #expect(abs(900 - b.feet.x) < 24)
}

// MARK: - 躲边

@Test func dockedPetShowsOnlyASliver() {
    let b = PetBody()
    b.place(at: CGPoint(x: 1300, y: 0))
    b.dock(side: 1, y: 0, area: screen)
    simulate(b, .docked, seconds: 3)
    let visible = screen.maxX - (b.feet.x + shape.minX)
    #expect(abs(visible - 30) < 1)
    simulate(b, .docked, seconds: 3, wantsReveal: true)
    #expect(abs(screen.maxX - (b.feet.x + shape.minX) - 90) < 1)   // 探头：露出 90
}

@Test func biggerPetPeeksOutMoreAndKeepsFurtherFromEdges() {
    let b = PetBody()
    b.scale = 1.5
    let big = CGRect(x: -75, y: 0, width: 150, height: 225)
    b.place(at: CGPoint(x: 1300, y: 0))
    b.dock(side: 1, y: 0, area: screen)
    for _ in 0..<180 { b.step(dt: frame, now: 0, mode: .docked, area: screen, shape: big) }
    #expect(abs(screen.maxX - (b.feet.x + big.minX) - 45) < 1)       // 30 × 1.5
    // 甩到高处挂着：离屏幕顶留出 1.5 倍
    b.dock(side: 1, y: 2000, area: screen)
    #expect(b.dockY == screen.maxY - 300)
    // 平时走路不会贴得太近屏幕边
    b.place(at: CGPoint(x: 5, y: 0))
    for _ in 0..<2 { b.step(dt: frame, now: 0, mode: .idle, area: screen, shape: big) }
    #expect(b.feet.x == 60)
}

@Test func leavingDockSlidesInsteadOfTeleporting() {
    let b = PetBody()
    b.place(at: CGPoint(x: 1300, y: 400))
    b.dock(side: 1, y: 400, area: screen)              // 挂在半空
    simulate(b, .docked, seconds: 3)
    let startX = b.feet.x
    #expect(startX > screen.maxX - 40)
    b.undock()
    let first = b.step(dt: frame, now: 0, mode: .idle, area: screen, shape: shape)
    #expect(first.isEmpty)                             // 还没滑回屏幕里，先不掉
    #expect(abs(startX - b.feet.x - 4) < 0.01)         // 每帧 240/60 = 4 点
    let e = simulate(b, .idle, seconds: 3, until: { $0 == .lostGround })
    #expect(e.last == .lostGround)                     // 滑回来以后才往下掉
    #expect(b.feet.x <= screen.maxX - 40)
}

// MARK: - 拖拽 / 甩 / 戳

@Test func quickClickIsPoke() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 0))
    #expect(drag(b, from: CGPoint(x: 700, y: 50), to: CGPoint(x: 702, y: 51), duration: 0.1) == .poke)
}

@Test func releasingNearEdgeDocksThere() {
    let b = PetBody()
    b.place(at: CGPoint(x: 1200, y: 300))
    let r = drag(b, from: CGPoint(x: 1200, y: 350), to: CGPoint(x: 1380, y: 350), duration: 1.0)   // 慢慢拖到边上
    #expect(r == .dockedAtEdge)
    #expect(b.dockSide == 1 && b.dockY == 300)
}

@Test func releasingNearBlockedEdgeDoesNotDock() {
    let b = PetBody()
    b.place(at: CGPoint(x: 1200, y: 300))
    let r = drag(b, from: CGPoint(x: 1200, y: 350), to: CGPoint(x: 1380, y: 350), duration: 1.0,
                 blocked: { $0 > 0 })
    if case .thrown = r {} else { Issue.record("expected thrown, got \(r)") }
}

@Test func flingTowardEdgeFliesThereAndDocksAtThatHeight() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 400))
    let r = drag(b, from: CGPoint(x: 700, y: 450), to: CGPoint(x: 900, y: 450), duration: 0.1)   // 2000 点/秒
    #expect(r == .flung)
    #expect(b.snapSide == 1)
    let e = simulate(b, .falling, seconds: 2, until: { $0 == .docked })
    #expect(e == [.docked])                            // 中途没有落地
    #expect(b.dockSide == 1 && b.snapSide == 0)
    #expect(b.dockY > 360 && b.dockY <= 400)           // 几乎在甩出去的高度贴住
}

@Test func flingTowardBlockedEdgeIsNormalThrow() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 400))
    let r = drag(b, from: CGPoint(x: 700, y: 450), to: CGPoint(x: 900, y: 450), duration: 0.1, blocked: { $0 > 0 })
    #expect(r == .thrown(speed: 2000))
    #expect(b.snapSide == 0)
}

@Test func mostlyVerticalThrowIsNotFling() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 200))
    let r = drag(b, from: CGPoint(x: 700, y: 250), to: CGPoint(x: 800, y: 450), duration: 0.1)   // 1000 横 / 2000 竖
    if case .thrown = r {} else { Issue.record("expected thrown, got \(r)") }
}

@Test func throwSpeedIsCapped() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 200))
    _ = drag(b, from: CGPoint(x: 700, y: 250), to: CGPoint(x: 700, y: 750), duration: 0.1)   // 5000 点/秒往上
    #expect(abs(hypot(b.vel.dx, b.vel.dy) - 2600) < 1)
}

// MARK: - 舞台：多只桌宠怎么排开

@Test func spreadCentersPetsWithGaps() {
    #expect(Stage.spread(count: 1, in: screen) == [720])
    #expect(Stage.spread(count: 3, in: screen) == [540, 720, 900])
    #expect(Stage.spread(count: 0, in: screen).isEmpty)
}

@Test func spreadSqueezesOnSmallScreen() {
    let small = CGRect(x: 100, y: 0, width: 600, height: 400)
    let xs = Stage.spread(count: 6, in: small)
    #expect(xs.count == 6)
    #expect(xs.first! >= small.minX + 100 && xs.last! <= small.maxX - 100)
}

@Test func walkingTracksSmallDockHeightChanges() {
    let b = PetBody()
    b.place(at: CGPoint(x: 700, y: 62))
    for y in [62, 60, 63, 60] {
        let area = screen.offsetBy(dx: 0, dy: CGFloat(y))
        let events = b.step(dt: frame, now: 0, mode: .walking, goal: .wander(900), area: area, shape: shape)
        #expect(events.isEmpty)
        #expect(b.feet.y == area.minY)
    }
    #expect(b.feet.x > 700)
}

@Test func strideUsesTravelIncludingLastPartialStep() {
    for scale: CGFloat in [0.7, 1, 1.5] {
        let b = PetBody()
        b.scale = scale
        b.place(at: CGPoint(x: 500, y: 0))
        _ = b.step(dt: 0.05, now: 1, mode: .walking, goal: .wander(503), walkSpeed: 140,
                   area: screen, shape: shape)
        #expect(abs(b.walkPhase - 3 / (14 * scale)) < 1e-8)
        #expect(b.feet.x == 503)
    }
}

@Test func landingSpringMatchesAcrossRefreshRates() {
    var results: [CGFloat] = []
    for fps in [30, 60, 120] {
        let b = PetBody()
        b.place(at: CGPoint(x: 450, y: 0))
        b.impulse(-6)
        for tick in 1...fps {
            let dt = 1 / Double(fps)
            _ = b.step(dt: dt, now: Double(tick) * dt, mode: .idle, area: screen, shape: shape)
            if tick == fps / 10 { results.append(b.squash) }
            #expect((0.72...1.16).contains(b.squash))
            #expect(b.feet.y == 0)
        }
        #expect(abs(b.squash - 1) < 0.001)
    }
    #expect(results[0] < 0.95)
    #expect(results.max()! - results.min()! < 1e-8)
}

@Test func swingFollowsDragWithoutMovingGrabPoint() {
    let b = PetBody()
    b.place(at: CGPoint(x: 520, y: 100))
    b.beginDrag(mouse: CGPoint(x: 520, y: 190), now: 0)
    for tick in 1...12 {
        let t = Double(tick) / 60
        let x = 520 + t * 650
        b.dragMoved(mouse: CGPoint(x: x, y: 190), now: t)
        _ = b.step(dt: frame, now: t, mode: .dragging, area: screen, shape: shape)
        #expect(b.feet == CGPoint(x: x, y: 100))
    }
    #expect(b.swing > 0.5 && b.swing <= 1)
    _ = b.release(mouse: CGPoint(x: 650, y: 190), now: 0.2, area: screen, shape: shape) { _ in false }
    _ = b.step(dt: frame, now: 0.2 + frame, mode: .falling, area: screen, shape: shape)
    #expect(b.swing > 0)
    b.place(at: CGPoint(x: 300, y: 0))
    #expect(b.swing == 0 && b.squash == 1)
}

@Test func pointerLookEasesOutAndIgnoresInvalidSamples() {
    var gaze = PointerLook()
    let near = gaze.sample(dx: 100, dy: 120, dt: frame, enabled: true)
    #expect(near.x > 0 && near.x < 1 && near.y > 0 && near.y < 1)
    let far = gaze.sample(dx: -500, dy: 500, dt: frame, enabled: true)
    #expect(far.x > 0 && far.x < near.x)
    let invalid = gaze.sample(dx: .nan, dy: .infinity, dt: frame, enabled: true)
    #expect(invalid.x.isFinite && invalid.y.isFinite)
    #expect(gaze.sample(dx: 0, dy: 0, dt: 1, enabled: false) == .zero)
}
