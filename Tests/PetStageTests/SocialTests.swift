import CoreGraphics
import Testing
import PetCore
@testable import PetStage

private func pet(_ id: Int, _ x: CGFloat, mode: PetMode = .idle, goal: WalkGoal = .wander(0), surface: Int? = nil,
                 y: CGFloat = 0, grounded: Bool = true) -> SocialPet {
    SocialPet(id: id, x: x, y: y, width: 90, surface: surface, grounded: grounded, mode: mode, goal: goal, bounds: 60...1380)
}

// MARK: - 碰到

/// 身子挨上了才算碰到；走过去的那只先开口
@Test func meetWhenTouching() {
    let far = Social.meetings([pet(1, 100), pet(2, 300)], now: 100, lastPair: [:], lastPet: [:])
    #expect(far.isEmpty)
    let m = Social.meetings([pet(1, 100), pet(2, 180, mode: .walking)], now: 100, lastPair: [:], lastPet: [:])
    #expect(m.count == 1 && m[0].first == 2 && m[0].second == 1)
}

/// 不在同一个地面上（一只在窗口上、一只在地上；或者在空中）不算
@Test func meetOnlyOnSameGround() {
    #expect(Social.meetings([pet(1, 100), pet(2, 150, surface: 7, y: 400)], now: 100, lastPair: [:], lastPet: [:]).isEmpty)
    #expect(Social.meetings([pet(1, 100), pet(2, 150, grounded: false)], now: 100, lastPair: [:], lastPet: [:]).isEmpty)
    #expect(Social.meetings([pet(1, 100, surface: 7), pet(2, 150, surface: 7)], now: 100, lastPair: [:], lastPet: [:]).count == 1)
}

/// 忙着的、刚打过招呼的（这一对 90 秒内、这一只 20 秒内）不打
@Test func meetCooldownsAndBusy() {
    let pair = [Social.Pair(1, 2): 50.0]
    #expect(Social.meetings([pet(1, 100), pet(2, 150)], now: 100, lastPair: pair, lastPet: [:]).isEmpty)
    #expect(Social.meetings([pet(1, 100), pet(2, 150)], now: 141, lastPair: pair, lastPet: [:]).count == 1)
    #expect(Social.meetings([pet(1, 100), pet(2, 150)], now: 100, lastPair: [:], lastPet: [2: 90]).isEmpty)
    #expect(Social.meetings([pet(1, 100, mode: .sleeping), pet(2, 150)], now: 100, lastPair: [:], lastPet: [:]).isEmpty)
    #expect(Social.meetings([pet(1, 100, mode: .walking, goal: .food), pet(2, 150)], now: 100, lastPair: [:], lastPet: [:]).isEmpty)
}

/// 三只挤在一起：每只最多一对，最近的两只先
@Test func meetEachPetOnce() {
    let m = Social.meetings([pet(1, 100), pet(2, 160), pet(3, 200)], now: 100, lastPair: [:], lastPet: [:])
    #expect(m.count == 1)
    #expect(Set([m[0].first, m[0].second]) == [2, 3])
}

// MARK: - 分食物

/// 两份两只：各吃各的（不两只都冲向最近那份）
@Test func foodSplitsBetweenPets() {
    // 两只都离 500 那份最近；但 1 离 200 更近，所以 1 去 200、2 去 500
    let t = Social.assignFood(pets: [(x: 300, wants: true), (x: 520, wants: true)], foods: [500, 200])
    #expect(t == [1, 0])
    #expect(Social.racing(t) == [false, false])
}

/// 一份两只：都去，抢；不想吃的（睡着的）不去
@Test func singleFoodIsRaced() {
    let t = Social.assignFood(pets: [(x: 100, wants: true), (x: 900, wants: true), (x: 400, wants: false)], foods: [500])
    #expect(t == [0, 0, nil])
    #expect(Social.racing(t) == [true, true, false])
    #expect(Social.assignFood(pets: [(x: 1, wants: true)], foods: []) == [nil])
}

// MARK: - 挨着睡

/// 同一个地面上有同伴在睡：去它靠自己这边；那边有人了换另一边；两边都有人就不去
@Test func sleepSpotBesideSleeper() {
    let sleeper = pet(2, 600, mode: .sleeping)
    let me = pet(1, 200)
    let spot = Social.sleepSpot(for: me, among: [me, sleeper])!
    #expect(spot < 600 && spot > 520)                       // 左边，挤一挤（比两个半身宽近）
    let left = pet(3, spot, mode: .sleeping)
    let other = Social.sleepSpot(for: me, among: [me, sleeper, left])!
    // 最近的睡着的现在是 3（在左边）：去 3 的左边
    #expect(other < spot)
    let right = pet(4, 600 + (600 - spot), mode: .idle)
    let blocked = Social.sleepSpot(for: me, among: [me, sleeper, right, pet(5, spot, mode: .walking, goal: .snuggle(spot))])
    #expect(blocked == nil)
}

/// 没有在睡的、不在同一个地面上、太远、自己在空中：都没有
@Test func noSleepSpot() {
    let me = pet(1, 200)
    #expect(Social.sleepSpot(for: me, among: [me, pet(2, 600)]) == nil)
    #expect(Social.sleepSpot(for: me, among: [me, pet(2, 600, mode: .sleeping, surface: 3, y: 300)]) == nil)
    #expect(Social.sleepSpot(for: me, among: [me, pet(2, 1200, mode: .sleeping)]) == nil)
    #expect(Social.sleepSpot(for: pet(1, 200, grounded: false), among: [pet(2, 600, mode: .sleeping)]) == nil)
    // 靠墙那边放不下：去另一边
    let wall = SocialPet(id: 1, x: 900, width: 90, bounds: 60...1380)
    let s = Social.sleepSpot(for: wall, among: [wall, pet(2, 1360, mode: .sleeping)])!
    #expect(s < 1360)
}

/// 你离开了：同一个地面上 id 最小的先睡，别的等它；已经有在睡的就不用等
@Test func whoWaitsWhenUserLeaves() {
    let a = pet(1, 200), b = pet(2, 400), c = pet(3, 1300)
    #expect(!Social.waitsForBuddy(a, among: [a, b]))
    #expect(Social.waitsForBuddy(b, among: [a, b]))
    #expect(!Social.waitsForBuddy(c, among: [a, c]))           // 太远：不等
    #expect(!Social.waitsForBuddy(b, among: [pet(1, 200, mode: .sleeping), b]))
}
