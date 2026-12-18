import CoreGraphics
import Testing
@testable import PetCore

private let frame = 1.0 / 60

private func makeBrain(seed: UInt64 = 1) -> PetBrain { PetBrain(rng: PetRandom(seed: seed)) }

/// 用"瞬移的假身体"跑大脑：随便走走立刻到达、掉下来立刻落稳。走去躲边不会自动到达。
/// 返回这段时间里大脑发出的全部效果
@discardableResult
private func run(_ b: PetBrain, seconds: Double, _ input: BrainInput = BrainInput(dt: frame),
                 until stop: ((PetBrain) -> Bool)? = nil) -> [PetEffect] {
    var out: [PetEffect] = []
    let end = b.t + seconds
    while b.t < end {
        b.tick(input)
        if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
        if b.mode == .walking || b.mode == .rolling, case .wander = b.goal { b.handle(.arrived) }
        out += b.drain()
        if let stop, stop(b) { break }
    }
    return out
}

private func lines(_ effects: [PetEffect]) -> [String] {
    effects.compactMap { if case .say(let s, _) = $0 { return s } else { return nil } }
}

/// 让它走到侧边躲好
private func dockedBrain() -> PetBrain {
    let b = makeBrain()
    b.start()
    run(b, seconds: 1)
    b.toggleHide()
    b.handle(.docked)
    _ = b.drain()
    #expect(b.mode == .docked)
    return b
}

// MARK: - 自动躲边

@Test func goesToHideAfter25SecondsWithoutInteraction() {
    let b = makeBrain()
    b.start()
    let effects = run(b, seconds: 60, until: { $0.isHidden })
    #expect(b.isHidden)
    #expect(b.mode == .walking && b.goal == .dock)
    #expect(b.t > PetBrain.autoHideDelay && b.t < PetBrain.autoHideDelay + 0.1)
    #expect(effects.contains(.chooseDockSide))
}

@Test func interactionResetsHideTimer() {
    let b = makeBrain()
    b.start()
    run(b, seconds: 20)
    b.interacted()
    run(b, seconds: 60, until: { $0.isHidden })
    #expect(b.t > 45 && b.t < 45.1)
}

@Test func mouseRestingOnPetCountsAsInteraction() {
    let b = makeBrain()
    b.start()
    run(b, seconds: 60, BrainInput(dt: frame, mouseOverPet: true))
    #expect(!b.isHidden)
}

@Test func neverHidesWhenAutoHideOff() {
    let b = makeBrain()
    b.autoHide = false
    b.start()
    run(b, seconds: 120)
    #expect(!b.isHidden)
}

@Test func interactingWhileDockedComesOut() {
    let b = dockedBrain()
    b.interacted()
    #expect(b.drain().contains(.undock))
    #expect(b.mode == .idle && !b.isHidden)
}

@Test func interactingOnTheWayToHideCancelsIt() {
    let b = makeBrain()
    b.start()
    run(b, seconds: 1)
    b.toggleHide()
    #expect(b.isHidden)
    b.interacted()
    #expect(!b.isHidden && b.mode == .idle)
}

@Test func foodLuresItOutOfHiding() {
    let b = dockedBrain()
    b.tick(BrainInput(dt: frame, foodAvailable: true))
    #expect(b.drain().contains(.undock))
    #expect(b.mode == .walking && b.goal == .food)
    #expect(b.walkSpeed == 95)
}

@Test func peeksOutWhenMouseComesNear() {
    let b = dockedBrain()
    b.tick(BrainInput(dt: frame))
    #expect(!b.wantsReveal)
    b.tick(BrainInput(dt: frame, mouseNearPet: true))
    #expect(b.wantsReveal)
    #expect(b.mode == .docked)   // 只是探头，不会出来
}

// MARK: - 拖拽 / 甩 / 戳

@Test func pokingDockedPetSlidesItOut() {
    let b = dockedBrain()
    b.beginDrag()
    #expect(b.mode == .dragging)
    b.released(.poke)
    #expect(b.drain().contains(.undock))
    #expect(b.mode == .idle && !b.isHidden)
}

@Test func pokingAwakePetMakesItHop() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.beginDrag()
    b.released(.poke)
    let e = b.drain()
    #expect(e.contains(.hop(420)))
    #expect(b.mode == .falling)
    #expect(lines(e).allSatisfy { PetBrain.pokeLines.contains($0) })
}

@Test func flingThenSnapEndsDocked() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.beginDrag()
    b.released(.flung)
    #expect(b.mode == .falling && !b.isHidden)
    b.handle(.docked)
    #expect(b.mode == .docked && b.isHidden)
}

@Test func releasingAtEdgeDocksImmediately() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.beginDrag()
    b.released(.dockedAtEdge)
    #expect(b.mode == .docked)
}

@Test func hardLandingSaysOuch() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.beginDrag()
    b.released(.thrown(speed: 2000))
    _ = b.drain()
    b.handle(.landed(impact: 2000, settled: false))
    #expect(b.mode == .falling)   // 还在弹
    #expect(lines(b.drain()).count == 1)
    b.handle(.landed(impact: 300, settled: true))
    #expect(b.mode == .idle)
    #expect(lines(b.drain()).isEmpty)
}

@Test func sleepRequestedMidAirHappensAfterLanding() {
    let b = makeBrain()
    b.start()                       // 刚出来，还在往下掉
    #expect(b.mode == .falling)
    b.toggleSleep()
    #expect(b.mode == .falling)     // 不会在半空睡着
    b.handle(.landed(impact: 2000, settled: false))
    #expect(b.mode == .falling)     // 还在弹
    b.handle(.landed(impact: 200, settled: true))
    #expect(b.mode == .sleeping && b.manualSleep)   // 落稳就睡
}

@Test func sleepRequestMidAirCanBeCancelled() {
    let b = makeBrain()
    b.start()
    b.toggleSleep()
    b.toggleSleep()                 // 又按了一次：算了
    b.handle(.landed(impact: 200, settled: true))
    #expect(b.mode == .idle)
}

@Test func cannotStartHidingMidAir() {
    let b = makeBrain()
    b.start()
    b.toggleHide()
    #expect(b.mode == .falling && !b.isHidden)
}

// MARK: - 睡觉

@Test func fallsAsleepWhenUserAwayAndWakesWhenBack() {
    let b = makeBrain()
    b.autoHide = false
    b.start()
    run(b, seconds: 5)
    #expect(b.mode != .sleeping)
    b.react(to: .userAway)
    run(b, seconds: 10, until: { $0.mode == .sleeping })
    #expect(b.mode == .sleeping && !b.manualSleep)
    run(b, seconds: 5)
    #expect(b.mode == .sleeping)
    _ = b.drain()
    b.react(to: .userBack)
    #expect(b.mode == .stretching)      // 睡醒先伸个懒腰
    #expect(lines(b.drain()) == ["你回来啦!"])
}

@Test func manualSleepIgnoresUserActivityAndPetting() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.toggleSleep()
    #expect(b.mode == .sleeping && b.manualSleep)
    b.react(to: .userBack)
    run(b, seconds: 10)
    #expect(b.mode == .sleeping)
    _ = b.drain()
    b.petted()
    #expect(lines(b.drain()) == ["唔…再睡五分钟"])
    #expect(b.mode == .sleeping)
    b.toggleSleep()
    #expect(b.mode == .stretching)
}

@Test func foodWakesItUp() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.toggleSleep()
    b.foodSpawned()
    #expect(b.mode == .stretching)
    b.tick(BrainInput(dt: frame, foodAvailable: true))
    #expect(b.mode == .walking && b.goal == .food)    // 伸懒腰也挡不住吃的
    #expect(lines(b.drain()).last == "闻到香味了!")
}

// MARK: - 饱食度 / 吃东西

@Test func hungerDropsAboutOnePointEvery36Seconds() {
    let b = makeBrain()
    b.autoHide = false
    b.start()
    run(b, seconds: 360)
    #expect(abs(b.hunger - 70) < 0.1)
}

@Test func eatingFillsUpToHundred() {
    let b = makeBrain()
    b.hunger = 80
    b.ate(handFed: false)
    #expect(b.hunger == 100)
    #expect(b.mode == .eating)
    #expect(lines(b.drain()) == ["撑…撑不下了"])
}

@Test func starvingPetIsGratefulAndComplains() {
    let b = makeBrain()
    b.autoHide = false
    b.hunger = 19
    b.start()
    #expect(b.walkSpeed == 35)   // 饿得走不动
    let e = run(b, seconds: 65)
    #expect(lines(e).contains { PetBrain.hungryLines.contains($0) })
    b.ate(handFed: false)
    #expect(lines(b.drain()) == ["终于有饭吃了 T_T"])
}

@Test func hungerNagFollowsReminderFrequency() {
    func nags(_ f: ReminderFrequency) -> Int {
        let b = makeBrain()
        b.autoHide = false
        b.hunger = 15
        b.hungerNagInterval = f.hungerInterval
        b.start()
        return lines(run(b, seconds: 900)).filter { PetBrain.hungryLines.contains($0) }.count
    }
    let fewer = nags(.fewer), normal = nags(.normal), more = nags(.more)
    #expect(fewer < normal && normal < more)
    #expect(fewer <= 900 / 240 + 1)
    #expect(more >= 900 / 45 / 2)
}

@Test func foodTakenAwayStopsChase() {
    let b = makeBrain()
    b.start(); run(b, seconds: 1)
    b.tick(BrainInput(dt: frame, foodAvailable: true))
    #expect(b.mode == .walking && b.goal == .food)
    b.tick(BrainInput(dt: frame, foodAvailable: false))
    #expect(b.mode == .idle)
}

@Test func eatingFiles() {
    let b = makeBrain()
    b.hunger = 50
    b.fileHover(true)
    #expect(b.mode == .excited)
    b.ateFiles(3)
    #expect(b.hunger == 65 && b.mode == .eating)
    b.ateFiles(0)
    #expect(b.hunger == 65 && b.mode == .idle)
    #expect(lines(b.drain()).last == "这个…咬不动")
}

@Test func fileDraggedAwayCalmsDown() {
    let b = makeBrain()
    b.fileHover(true)
    _ = b.drain()
    b.fileHover(false)
    #expect(b.mode == .idle)
    #expect(b.drain() == [.hideBubble])
}

// MARK: - 其它

@Test func lateNightNagWaitsUntilPetIsFree() {
    let isNag: (String) -> Bool = { PetBrain.nagLines.contains($0) }
    let b = makeBrain()
    b.autoHide = false
    b.start()
    #expect(!lines(run(b, seconds: 35)).contains(where: isNag))   // 没有事件就不催
    b.beginDrag()                        // 正被拖着：先不说
    b.react(to: .lateNight)
    #expect(b.drain().isEmpty)
    b.released(.thrown(speed: 0))
    let e = run(b, seconds: 2)           // 落地闲下来了才说，而且只说一次
    #expect(lines(e).filter(isNag).count == 1)
}

@Test func wanderTargetStaysOnScreen() {
    let area = CGRect(x: 0, y: 0, width: 800, height: 600)
    for seed in 1...20 as ClosedRange<UInt64> {
        let b = makeBrain(seed: seed)
        b.autoHide = false
        b.start()
        b.tick(BrainInput(dt: frame)); b.handle(.landed(impact: 0, settled: true))
        for _ in 0..<600 {
            b.tick(BrainInput(dt: frame, feetX: 790, area: area))
            if b.mode == .walking, case .wander(let x) = b.goal {
                #expect(x >= 60 && x <= 740)
                b.handle(.arrived)
            }
        }
    }
}

@Test func sameSeedSameBehavior() {
    func trace(_ seed: UInt64) -> [String] {
        let b = makeBrain(seed: seed); b.autoHide = false; b.start()
        return lines(run(b, seconds: 300))
    }
    #expect(trace(7) == trace(7))
}

// MARK: - 摸头

@Test func rubbingBackAndForthCountsAsPetting() {
    var r = RubDetector()
    var fired = 0
    var x: CGFloat = 100
    for i in 0..<60 {      // 1 秒内来回滑，每次 10 点
        x += (i / 4) % 2 == 0 ? 10 : -10
        if r.update(mouse: CGPoint(x: x, y: 200), onHead: true, dt: frame) { fired += 1 }
    }
    #expect(fired >= 1)
}

@Test func mouseNotOnHeadIsNotPetting() {
    var r = RubDetector()
    var x: CGFloat = 100
    for i in 0..<240 {
        x += (i / 4) % 2 == 0 ? 10 : -10
        let fired = r.update(mouse: CGPoint(x: x, y: 200), onHead: false, dt: frame)
        #expect(!fired)
    }
}

@Test func slowHoverIsNotPetting() {
    var r = RubDetector()
    var x: CGFloat = 100
    for _ in 0..<600 {     // 每帧 1 点，慢慢挪：衰减比积累快
        x += 1
        let fired = r.update(mouse: CGPoint(x: x, y: 200), onHead: true, dt: frame)
        #expect(!fired)
    }
}

// MARK: - 性格（1.3）

/// 黏人的不舍得走：25 秒不理它也不躲，75 秒才躲
@Test func clingyWaitsLongerBeforeHiding() {
    let b = makeBrain()
    b.personality = .clingy
    b.start()
    run(b, seconds: 200, until: { $0.isHidden })
    #expect(b.t > PetBrain.autoHideDelay * 3 && b.t < PetBrain.autoHideDelay * 3 + 0.1)
}

/// 活泼的走得快、更爱溜达；慵懒的走得慢、更爱发呆
@Test func personalityChangesHowMuchItWanders() {
    func wanders(_ p: PetPersonality) -> Int {
        let b = makeBrain(seed: 7)
        b.personality = p
        b.autoHide = false
        b.start()
        var n = 0
        let end = b.t + 600
        while b.t < end {
            b.tick(BrainInput(dt: frame))
            if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
            if b.mode == .walking || b.mode == .rolling, case .wander = b.goal { n += 1; b.handle(.arrived) }
            if b.mode == .sleeping, b.napUntil == nil { b.toggleSleep() }
            _ = b.drain()
        }
        return n
    }
    let lively = wanders(.lively), easy = wanders(.easygoing), lazy = wanders(.lazy)
    #expect(lively > easy && easy > lazy, "\(lively) \(easy) \(lazy)")
    let b = makeBrain()
    b.personality = .lively
    #expect(b.walkSpeed > 58)
    b.personality = .lazy
    #expect(b.walkSpeed < 58)
}

/// 慵懒的会自己打盹，过一会儿自己醒；别的性格不会
@Test func lazyNapsAndWakesUpByItself() {
    let b = makeBrain(seed: 3)
    b.personality = .lazy
    b.autoHide = false
    b.start()
    let e = run(b, seconds: 300, until: { $0.mode == .sleeping })
    #expect(b.mode == .sleeping && !b.manualSleep)
    #expect(lines(e).contains("打个盹…"))
    let e2 = run(b, seconds: 40, until: { $0.mode != .sleeping })
    #expect(b.mode != .sleeping)
    #expect(lines(e2).contains("睡饱啦~"))

    let easy = makeBrain(seed: 3)
    easy.autoHide = false
    easy.start()
    run(easy, seconds: 300)
    #expect(easy.mode != .sleeping)
}

/// 黏人的亲密度涨得快、傲娇的慢；说的话也是自己的
@Test func personalityChangesAffectionAndLines() {
    func pet(_ p: PetPersonality) -> (Double, String?) {
        let b = makeBrain()
        b.personality = p
        b.start()
        run(b, seconds: 1)
        b.petted()
        return (b.stats.affection, lines(b.drain()).last)
    }
    let base = pet(.easygoing).0
    #expect(pet(.clingy).0 > base)
    #expect(pet(.tsundere).0 < base)
    let (_, line) = pet(.tsundere)
    #expect(line.map { PetPersonality.tsundere.petLines.contains($0) } == true)
    for p in PetPersonality.allCases {
        #expect(!p.idleLines.isEmpty && !p.petLines.isEmpty && !p.pokeLines.isEmpty && !p.eatLines.isEmpty)
        #expect(!p.title.isEmpty && !p.blurb.isEmpty && !p.sample.isEmpty)
    }
}

// MARK: - 新动作（2.2）

/// 闲着的时候会坐下、趴着、打滚、伸懒腰；慵懒的趴得多，活泼的滚得多
@Test func idlePetDoesTheNewActions() {
    func count(_ p: PetPersonality) -> [PetMode: Int] {
        let b = makeBrain(seed: 3)
        b.personality = p
        b.autoHide = false
        b.start()
        var n: [PetMode: Int] = [:]
        var last = b.mode
        let end = b.t + 1800
        while b.t < end {
            b.tick(BrainInput(dt: frame))
            if b.mode != last { n[b.mode, default: 0] += 1; last = b.mode }
            if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
            if b.mode == .walking || b.mode == .rolling, case .wander = b.goal { b.handle(.arrived) }
            if b.mode == .sleeping, b.napUntil == nil { b.toggleSleep() }
            _ = b.drain()
        }
        return n
    }
    let easy = count(.easygoing), lazy = count(.lazy), lively = count(.lively)
    for m in [PetMode.sitting, .lying, .rolling, .stretching] { #expect(easy[m, default: 0] > 0, "\(m)") }
    #expect(lazy[.lying, default: 0] > lively[.lying, default: 0])
    #expect(lively[.rolling, default: 0] > lazy[.rolling, default: 0])
}

/// 坐着、趴着时有吃的照样去吃；时间到了自己起来
@Test func restingPetGetsUpForFoodAndByItself() {
    let b = makeBrain(seed: 3)
    b.autoHide = false
    b.start()
    run(b, seconds: 600, until: { $0.mode == .lying })
    #expect(b.mode == .lying)
    b.tick(BrainInput(dt: frame, foodAvailable: true))
    #expect(b.mode == .walking && b.goal == .food)
    run(b, seconds: 600, until: { $0.mode == .sitting })
    #expect(b.mode == .sitting)
    let d = b.modeDuration
    run(b, seconds: d + 1, until: { $0.mode != .sitting })
    #expect(b.mode == .idle || b.mode == .stretching)
}

/// 你离开电脑时它坐着也会去睡；睡醒先伸懒腰，伸完回到发呆
@Test func stretchesAfterWaking() {
    let b = makeBrain()
    b.autoHide = false
    b.start(); run(b, seconds: 1)
    b.toggleSleep(); b.toggleSleep()
    #expect(b.mode == .stretching)
    run(b, seconds: PetBrain.stretchLength + 0.05)
    #expect(b.mode != .stretching || b.modeTime < 0.1)
}

/// 站在窗口顶上时，大多数时候只在这条边上走；打滚一定不滚下去
@Test func wandersWithinTheWindowTopItStandsOn() {
    let b = makeBrain(seed: 5)
    b.personality = .lively
    b.autoHide = false
    b.start()
    var inside = 0, outside = 0
    let span: ClosedRange<CGFloat> = 400...700
    let end = b.t + 1200
    while b.t < end {
        b.tick(BrainInput(dt: frame, feetX: 550, span: span))
        if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
        if case .wander(let x) = b.goal, b.mode == .walking || b.mode == .rolling {
            if span.contains(x) { inside += 1 } else { outside += 1; #expect(b.mode == .walking) }
            b.handle(.arrived)
        }
        _ = b.drain()
    }
    #expect(inside > outside * 3 && outside > 0, "\(inside) \(outside)")
}

/// 旁边有跳得上去的窗口：有时会跳上去（发出 jump），站在窗口上时不再往别的窗口跳
@Test func jumpsOntoNearbyWindow() {
    func jumps(span: ClosedRange<CGFloat>?) -> Int {
        let b = makeBrain(seed: 9)
        b.personality = .lively
        b.autoHide = false
        b.start()
        var n = 0
        let end = b.t + 600
        while b.t < end {
            b.tick(BrainInput(dt: frame, span: span, jumpTarget: CGPoint(x: 800, y: 300)))
            let e = b.drain()
            if e.contains(.jump(to: CGPoint(x: 800, y: 300))) { n += 1; #expect(b.mode == .falling) }
            if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
            if b.mode == .walking || b.mode == .rolling, case .wander = b.goal { b.handle(.arrived) }
        }
        return n
    }
    #expect(jumps(span: nil) > 0)
    #expect(jumps(span: 400...900) == 0)
}

/// 聊天框开着：躲着的出来、睡着的醒来；一直站着听，不走、不躲边、不睡、不催；关了接着玩
@Test func listeningStaysPutAndQuiet() {
    let isNag: (String) -> Bool = { PetBrain.nagLines.contains($0) || PetBrain.hungryLines.contains($0) }
    let d = dockedBrain()
    d.startListening()
    #expect(d.drain().contains(.undock) && d.listening && !d.isHidden)

    let s = makeBrain()
    s.start()
    run(s, seconds: 1)
    s.toggleSleep()
    _ = s.drain()
    #expect(s.mode == .sleeping)
    s.startListening()
    #expect(s.mode != .sleeping && lines(s.drain()) == ["嗯？你叫我？"])

    let b = makeBrain(seed: 3)
    b.start()
    b.startListening()
    b.react(to: .lateNight)
    let e = run(b, seconds: 300)                                     // 五分钟：比躲边、发呆的时间都长
    #expect(!e.contains { if case .jump = $0 { return true } else { return false } })
    #expect(!lines(e).contains(where: isNag))
    #expect(b.mode != .walking && b.mode != .rolling && b.mode != .sleeping && !b.isHidden)
    b.stopListening()
    #expect(lines(run(b, seconds: 2)).contains(where: isNag))         // 关了以后该催的接着催
}

@Test func freeChoicesBreakRunsAndExpire() {
    var history = FreeChoices()
    #expect([0.0, 4, 8].map { history.accept(.walking, at: $0) } == [.walking, .walking, .idle])
    #expect(history.accept(.idle, at: 10) == .idle)
    #expect(history.accept(.idle, at: 12) == .sitting)
    #expect(history.accept(.sitting, at: 17) == .idle)
    #expect(history.accept(.lying, at: 20) == .lying)
    #expect(history.accept(.lying, at: 38) == .lying)
    #expect(history.accept(.lying, at: 46) == .idle)
}

@Test func freeCooldownSurvivesOtherChoices() {
    var history = FreeChoices()
    #expect(history.accept(.rolling, at: 0) == .rolling)
    #expect(history.accept(.stretching, at: 4) == .stretching)
    #expect(history.accept(.rolling, at: 23.99) == .walking)
    #expect(history.accept(.rolling, at: 24) == .rolling)
    #expect(history.accept(.stretching, at: 27.99) == .idle)
    #expect(history.accept(.stretching, at: 28) == .stretching)
}
