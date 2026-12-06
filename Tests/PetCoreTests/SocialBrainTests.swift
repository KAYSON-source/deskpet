import CoreGraphics
import Testing
@testable import PetCore

private let frame = 1.0 / 60

private func lines(_ effects: [PetEffect]) -> [String] {
    effects.compactMap { if case .say(let s, _) = $0 { return s } else { return nil } }
}

/// 落地站稳、闲着的大脑
private func standing(seed: UInt64 = 1, _ p: PetPersonality = .easygoing) -> PetBrain {
    let b = PetBrain(rng: PetRandom(seed: seed))
    b.personality = p
    b.autoHide = false
    b.start()
    b.handle(.landed(impact: 0, settled: true))
    _ = b.drain()
    return b
}

private func tick(_ b: PetBrain, _ seconds: Double, _ input: BrainInput = BrainInput(dt: frame)) -> [PetEffect] {
    var out: [PetEffect] = []
    let end = b.t + seconds
    while b.t < end { b.tick(input); out += b.drain() }
    return out
}

// MARK: - 打招呼

/// 碰到同伴：先停下来，到时间挥手、说一句带名字的招呼；回应的说回应的话
@Test func greetsAfterDelay() {
    let a = standing(), b = standing(seed: 2)
    #expect(a.meet("阿呆"))
    #expect(b.meet("小胖墩", delay: 0.7, reply: true))
    let ea = tick(a, 0.05)
    #expect(a.mode == .happy)
    #expect(ea.contains(.burst("👋", count: 1, size: 22, rise: 40)))
    #expect(PetPersonality.easygoing.greetLines("阿呆").contains(lines(ea).first ?? ""))
    // 回应的那只：0.7 秒内停着不动、不说话
    let early = tick(b, 0.5)
    #expect(b.mode == .idle && lines(early).isEmpty)
    let late = tick(b, 0.3)
    #expect(b.mode == .happy)
    #expect(PetPersonality.easygoing.replyLines.contains(lines(late).first ?? ""))
}

/// 正忙着（睡觉、吃东西、去吃的路上）就不理
@Test func busyPetsDoNotGreet() {
    let b = standing()
    b.toggleSleep(); _ = b.drain()
    #expect(!b.meet("阿呆"))
    let c = standing()
    _ = tick(c, frame, BrainInput(dt: frame, foodAvailable: true))
    #expect(c.mode == .walking && c.goal == .food)
    #expect(!c.meet("阿呆"))
    #expect(PetBrain.canMeet(mode: .walking, goal: .wander(10)))
    #expect(!PetBrain.canMeet(mode: .walking, goal: .snuggle(10)))
    #expect(!PetBrain.canMeet(mode: .eating, goal: .wander(0)))
}

// MARK: - 抢食物

/// 有同伴抢同一份：跑得更快；被抢先吃掉了生气，抢赢的得意
@Test func racingForFood() {
    let b = standing()
    _ = tick(b, frame, BrainInput(dt: frame, foodAvailable: true))
    let normal = b.walkSpeed
    _ = tick(b, frame, BrainInput(dt: frame, foodAvailable: true, racing: true))
    #expect(b.racing && b.walkSpeed > normal * 1.2)
    b.lostFood(to: "阿呆", handFed: false)
    let e = b.drain()
    #expect(b.mode == .idle && !b.racing)
    #expect(e.contains(.burst("💢", count: 1, size: 20, rise: 40)))
    #expect(PetPersonality.easygoing.lostFoodLines("阿呆").contains(lines(e).first ?? ""))

    let w = standing(seed: 3, .tsundere)
    w.ate(handFed: false, beat: "阿呆")
    #expect(PetPersonality.tsundere.winLines("阿呆").contains(lines(w.drain()).first ?? ""))
}

/// 挤在吃的那只身上：先退开，退到了再嘟囔
@Test func loserStepsBackBeforeComplaining() {
    let b = standing()
    _ = tick(b, frame, BrainInput(dt: frame, foodAvailable: true))
    b.lostFood(to: "阿呆", handFed: false, feetX: 500, eaterX: 520)
    let now = b.drain()
    #expect(b.mode == .walking && b.goal == .wander(500 - PetBrain.backOff))
    #expect(lines(now).isEmpty && now.contains(.burst("💢", count: 1, size: 20, rise: 40)))
    #expect(lines(tick(b, 1)).isEmpty)       // 还在退
    b.handle(.arrived)
    let later = tick(b, frame)
    #expect(PetPersonality.easygoing.lostFoodLines("阿呆").contains(lines(later).first ?? ""))
}

/// 你把吃的喂给了同伴：说「偏心」；没在去吃的路上就不在意
@Test func handFeedingTheOtherIsUnfair() {
    let b = standing()
    _ = tick(b, frame, BrainInput(dt: frame, foodAvailable: true))
    b.lostFood(to: "阿呆", handFed: true)
    let s = lines(b.drain()).first ?? ""
    #expect(["偏心!", "我也要!", "怎么只喂阿呆…"].contains(s))
    let idle = standing()
    idle.lostFood(to: "阿呆", handFed: true)
    #expect(idle.drain().isEmpty && idle.mode == .idle)
}

// MARK: - 一起睡

/// 慵懒的看到同伴在睡，走过去挨着睡下（你在的时候只是打个盹，过一会儿自己醒）
@Test func lazyJoinsSleepingBuddy() {
    let b = standing(seed: 5, .lazy)
    let input = BrainInput(dt: frame, feetX: 300, sleepSpot: 420)
    var went = false
    for _ in 0..<(60 * 60) {
        b.tick(input); _ = b.drain()
        if b.mode == .walking, case .snuggle(let x) = b.goal { #expect(x == 420); went = true; break }
        if b.mode == .walking || b.mode == .rolling { b.handle(.arrived) }
        if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
    }
    #expect(went)
    b.handle(.arrived)
    let e = b.drain()
    #expect(b.mode == .sleeping && b.snuggling)
    #expect(PetPersonality.lazy.snuggleLines.contains(lines(e).first ?? ""))
    #expect(b.napUntil != nil)
    _ = tick(b, 41)
    #expect(b.mode != .sleeping && !b.snuggling)
}

/// 走在去挨着睡的路上，同伴醒了：不去了
@Test func snuggleCancelledWhenBuddyWakes() {
    let b = standing()
    b.react(to: .userAway)
    _ = tick(b, frame, BrainInput(dt: frame, sleepSpot: 500))
    #expect(b.mode == .walking && b.goal == .snuggle(500))
    _ = tick(b, frame, BrainInput(dt: frame, sleepSpot: 510))
    #expect(b.goal == .snuggle(510))        // 跟着位置走
    _ = tick(b, frame, BrainInput(dt: frame))
    #expect(b.mode == .idle)
}

/// 你离开了：有同伴在等它先睡 → 先不睡（最多等 8 秒）；同伴睡下了 → 挨过去；没人可等 → 直接睡
@Test func waitsForBuddyWhenUserLeaves() {
    let b = standing()
    b.react(to: .userAway)
    _ = tick(b, 3, BrainInput(dt: frame, waitForBuddy: true))
    #expect(b.mode == .idle)
    _ = tick(b, frame, BrainInput(dt: frame, sleepSpot: 640, waitForBuddy: false))
    #expect(b.mode == .walking && b.goal == .snuggle(640))

    let c = standing()
    c.react(to: .userAway)
    _ = tick(c, PetBrain.waitForBuddyLimit + 0.5, BrainInput(dt: frame, waitForBuddy: true))
    #expect(c.mode == .sleeping)            // 等不到就自己睡

    let d = standing()
    d.react(to: .userAway)
    _ = tick(d, frame)
    #expect(d.mode == .sleeping && !d.snuggling)
}

/// 每种性格都有完整的台词
@Test func socialLinesForEveryPersonality() {
    for p in PetPersonality.allCases {
        #expect(!p.greetLines("x").isEmpty && !p.replyLines.isEmpty && !p.raceLines.isEmpty)
        #expect(!p.lostFoodLines("x").isEmpty && !p.winLines("x").isEmpty && !p.snuggleLines.isEmpty)
        #expect(p.snuggleChance > 0 && p.snuggleChance < 1)
    }
}
