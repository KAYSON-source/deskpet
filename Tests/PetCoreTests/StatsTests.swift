import Foundation
import Testing
@testable import PetCore

private let t0 = Date(timeIntervalSince1970: 1_800_000_000)
private func hours(_ h: Double) -> Date { t0.addingTimeInterval(h * 3600) }

// MARK: - 离线补算

@Test func eightHoursOfflineDoesNotStarve() {
    let s = PetStats(hunger: 80, updatedAt: t0).caughtUp(to: hours(8))
    #expect(s.hunger == PetStats.offlineHungerFloor)      // 关一晚上：饿了，但不会饿坏
    #expect(s.updatedAt == hours(8))
}

@Test func oneHourOfflineIsSlowerThanOnline() {
    let s = PetStats(hunger: 80, updatedAt: t0).caughtUp(to: hours(1))
    #expect(s.hunger == 55)                               // 离线每小时 25（在桌面上是 100）
}

@Test func offlineNeverRaisesHunger() {
    let s = PetStats(hunger: 10, updatedAt: t0).caughtUp(to: hours(8))
    #expect(s.hunger == 10)                               // 本来就比下限低：保持不变，不会被"补"高
}

@Test func clockGoingBackwardsChangesNothing() {
    let s = PetStats(hunger: 70, updatedAt: t0).caughtUp(to: hours(-5))
    #expect(s.hunger == 70)
}

@Test func catchUpKeepsOtherStats() {
    let s = PetStats(hunger: 90, affection: 33, timesPetted: 4, foodsEaten: 2, filesEaten: 7, updatedAt: t0)
        .caughtUp(to: hours(2))
    #expect(s.affection == 33 && s.timesPetted == 4 && s.foodsEaten == 2 && s.filesEaten == 7)
}

// MARK: - 存盘

@Test func statsRoundTripThroughStore() throws {
    let store = PetStore(root: FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)"))
    let img = Bitmap.render(2, 2) { _ in }
    let p = try store.createPet(name: "A", style: .hoodie,
                                assets: PetAssets(head: img, body: img, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: false),
                                algo: 2, sourcePhoto: nil)
    #expect(store.loadStats(p.id) == nil)                  // 新建的还没存过
    let s = PetStats(hunger: 42.5, affection: 7, timesPetted: 3, foodsEaten: 1, filesEaten: 9, updatedAt: t0)
    try store.saveStats(p.id, s)
    #expect(store.loadStats(p.id) == s)

    try store.deletePet(p.id, toTrash: false)
    try store.saveStats(p.id, s)                           // 删掉以后再存：什么都不做，也不会把文件夹建回来
    #expect(store.loadStats(p.id) == nil)
    #expect(store.listPets().isEmpty)
}

@Test func oldOrPartialStatsFileStillLoads() throws {
    let data = #"{"hunger": 33}"#.data(using: .utf8)!
    let s = try JSONDecoder().decode(PetStats.self, from: data)
    #expect(s.hunger == 33 && s.affection == 0 && s.timesPetted == 0)
}

// MARK: - 大脑更新属性

@Test func pettingAndFeedingRaiseAffectionAndCounters() {
    let b = PetBrain(rng: PetRandom(seed: 3))
    b.petted()
    b.petted()
    b.ate(handFed: true)
    b.ate(handFed: false)
    b.ateFiles(4)
    #expect(b.stats.timesPetted == 2)
    #expect(b.stats.foodsEaten == 2)
    #expect(b.stats.filesEaten == 4)
    #expect(b.stats.affection == 2 + 2 + 3 + 1)
}

@Test func affectionCapsAt100() {
    let b = PetBrain(rng: PetRandom(seed: 3))
    b.stats.affection = 99
    b.petted()
    #expect(b.stats.affection == 100)
}

@Test func restoredStatsDriveBehavior() {
    let b = PetBrain(rng: PetRandom(seed: 3))
    b.stats = PetStats(hunger: 10)
    #expect(b.hunger == 10)
    #expect(b.walkSpeed == 35)                            // 读回来的饿肚子状态马上生效
}
