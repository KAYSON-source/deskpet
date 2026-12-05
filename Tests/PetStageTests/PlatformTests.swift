import CoreGraphics
import Testing
import PetCore
@testable import PetStage

private let frame = 1.0 / 60
private let screen = CGRect(x: 0, y: 0, width: 1440, height: 875)
private let shape = CGRect(x: -50, y: 0, width: 100, height: 150)
private typealias Box = PlatformFinder.Box

private func find(_ w: [Box]) -> [Platform] { PlatformFinder.platforms(from: w, areas: [screen], headroom: 200) }

// MARK: - 找窗口顶边

@Test func windowTopIsAPlatform() {
    let p = find([Box(id: 1, frame: CGRect(x: 100, y: 200, width: 600, height: 300))])
    #expect(p == [Platform(window: 1, y: 500, minX: 100, maxX: 700, windowX: 100)])
}

@Test func frontWindowCutsTheTopEdge() {
    // 前面的窗口挡住了后面窗口顶边的中间一段 → 剩左右两段
    let front = Box(id: 1, frame: CGRect(x: 300, y: 300, width: 200, height: 400))
    let back = Box(id: 2, frame: CGRect(x: 100, y: 200, width: 600, height: 300))
    let p = find([front, back]).filter { $0.window == 2 }
    #expect(p.map { [$0.minX, $0.maxX] } == [[100, 300], [500, 700]])
}

@Test func frontWindowBelowTheEdgeDoesNotCutIt() {
    let front = Box(id: 1, frame: CGRect(x: 300, y: 100, width: 200, height: 200))   // 顶在 300，后面的顶边在 500
    let back = Box(id: 2, frame: CGRect(x: 100, y: 200, width: 600, height: 300))
    #expect(find([front, back]).filter { $0.window == 2 }.count == 1)
}

@Test func tinyOrTooHighWindowsAreSkipped() {
    let narrow = Box(id: 1, frame: CGRect(x: 100, y: 200, width: 80, height: 300))
    let underMenuBar = Box(id: 2, frame: CGRect(x: 100, y: 200, width: 600, height: 600))   // 顶在 800，头会顶到菜单栏
    let atBottom = Box(id: 3, frame: CGRect(x: 100, y: -500, width: 600, height: 505))      // 顶在 5，几乎就是地面
    #expect(find([narrow, underMenuBar, atBottom]).isEmpty)
}

@Test func leftoverSliversAreSkipped() {
    // 被挡得只剩 40 宽的一小段：站不下
    let front = Box(id: 1, frame: CGRect(x: 140, y: 300, width: 600, height: 400))
    let back = Box(id: 2, frame: CGRect(x: 100, y: 200, width: 600, height: 300))
    #expect(find([front, back]).filter { $0.window == 2 }.isEmpty)
}

@Test func edgeIsClippedToTheScreen() {
    let p = find([Box(id: 1, frame: CGRect(x: -200, y: 200, width: 600, height: 300))])
    #expect(p.first?.minX == 0 && p.first?.maxX == 400)
}

// MARK: - 站在窗口上

private func step(_ b: PetBody, _ mode: PetMode, _ platforms: [Platform], goal: WalkGoal = .wander(0), seconds: Double = frame,
                  until stop: ((BodyEvent) -> Bool)? = nil) -> [BodyEvent] {
    var all: [BodyEvent] = []
    for _ in 0..<max(1, Int((seconds / frame).rounded())) {
        let e = b.step(dt: frame, now: 0, mode: mode, goal: goal, area: screen, shape: shape, platforms: platforms)
        all += e
        if let stop, e.contains(where: stop) { break }
    }
    return all
}

private func settled(_ e: BodyEvent) -> Bool { if case .landed(_, true) = e { return true } else { return false } }

private let desk = Platform(window: 7, y: 400, minX: 300, maxX: 800, windowX: 300)

/// 从上面掉下来，掉在窗口顶边上
private func perchedBody(x: CGFloat = 500) -> PetBody {
    let b = PetBody()
    b.place(at: CGPoint(x: x, y: 600))
    step(b, .falling, [desk], seconds: 3, until: settled)
    return b
}

@Test func fallingPetLandsOnWindowTop() {
    let b = perchedBody()
    #expect(b.feet.y == 400 && b.standingOn == 7 && b.perch == desk)
}

@Test func missingTheWindowFallsToTheFloor() {
    let b = PetBody()
    b.place(at: CGPoint(x: 1000, y: 600))
    step(b, .falling, [desk], seconds: 3, until: settled)
    #expect(b.feet.y == 0 && b.standingOn == nil)
}

@Test func jumpingUpThroughTheEdgeDoesNotLandOnTheWayUp() {
    let b = PetBody()
    b.place(at: CGPoint(x: 500, y: 0))
    b.hop(1500)   // 从窗口前面往上蹦，穿过顶边：上去的时候不算落地，下来时才落在上面
    let e = step(b, .falling, [desk], seconds: 3, until: settled)
    #expect(b.standingOn == 7 && b.feet.y == 400)
    #expect(e.filter(settled).count == 1)
}

@Test func ridesAlongWhenTheWindowMoves() {
    let b = perchedBody()
    var moved = desk
    moved.windowX += 120; moved.minX += 120; moved.maxX += 120; moved.y += 50
    let e = step(b, .idle, [moved])
    #expect(b.feet == CGPoint(x: 620, y: 450) && e.isEmpty)
    moved.y -= 150    // 窗口往下挪：跟着下去，不会掉
    #expect(step(b, .idle, [moved]).isEmpty && b.feet.y == 300)
}

@Test func walkingOffTheEdgeFalls() {
    let b = perchedBody(x: 760)
    let e = step(b, .walking, [desk], goal: .wander(1000), seconds: 3, until: { $0 == .lostGround })
    #expect(e.contains(.lostGround) && b.standingOn == nil && b.feet.x > 800)
    #expect(b.vel.dx > 0)            // 带着走路的速度往前掉
    let edgeX = b.feet.x
    step(b, .falling, [desk], seconds: 3, until: settled)
    #expect(b.feet.y == 0 && b.feet.x > edgeX + 5)
}

@Test func windowClosedFalls() {
    let b = perchedBody()
    #expect(step(b, .sitting, []).contains(.lostGround))
    #expect(b.perch == nil)
}

@Test func coveredByAnotherWindowFalls() {
    let b = perchedBody(x: 500)
    // 别的窗口挡住了它脚下那段：剩下两段都不在脚下
    let left = Platform(window: 7, y: 400, minX: 300, maxX: 420, windowX: 300)
    let right = Platform(window: 7, y: 400, minX: 640, maxX: 800, windowX: 300)
    #expect(step(b, .idle, [left, right]).contains(.lostGround))
}

@Test func draggingOffTheWindowForgetsIt() {
    let b = perchedBody()
    b.beginDrag(mouse: CGPoint(x: 500, y: 450), now: 0)
    #expect(b.standingOn == nil)
}

@Test func jumpTargetIsANearbyHigherEdge() {
    let b = PetBody()
    b.place(at: CGPoint(x: 500, y: 0))
    let low = Platform(window: 1, y: 300, minX: 300, maxX: 800, windowX: 300)
    let tooHigh = Platform(window: 2, y: 600, minX: 300, maxX: 800, windowX: 300)
    let far = Platform(window: 3, y: 300, minX: 1200, maxX: 1400, windowX: 1200)
    #expect(b.jumpTarget([tooHigh, far], area: screen) == nil)
    let t = b.jumpTarget([tooHigh, far, low], area: screen)
    #expect(t?.y == 300 && (350...750).contains(t!.x))
}

@Test func jumpLandsOnTheTarget() {
    let b = PetBody()
    b.place(at: CGPoint(x: 400, y: 0))
    let p = Platform(window: 1, y: 320, minX: 500, maxX: 900, windowX: 500)
    let t = b.jumpTarget([p], area: screen)!
    b.jump(to: t)
    step(b, .falling, [p], seconds: 3, until: settled)
    #expect(b.standingOn == 1 && abs(b.feet.x - t.x) < 60)
}

@Test func noJumpWhileAlreadyOnAWindow() {
    let b = perchedBody()
    let higher = Platform(window: 9, y: 600, minX: 300, maxX: 800, windowX: 300)
    #expect(b.jumpTarget([desk, higher], area: screen) == nil)
}

@Test func rollingMovesLikeWalking() {
    let b = PetBody()
    b.place(at: CGPoint(x: 500, y: 0))
    let e = step(b, .rolling, [], goal: .wander(700), seconds: 6, until: { $0 == .arrived })
    #expect(e.contains(.arrived) && abs(b.feet.x - 700) < 2 && b.walkPhase > 0, "\(e) \(b.feet) \(b.walkPhase)")
}
