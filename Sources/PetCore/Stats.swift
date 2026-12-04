import Foundation

/// 一只桌宠的属性，存在 pets/<id>/stats.json，关掉再打开还在
package struct PetStats: Codable, Equatable {
    /// 饱食度 0...100。在桌面上时大约一小时饿完
    package var hunger: Double
    /// 亲密度 0...100：摸头、喂食都会涨
    package var affection: Double
    package var timesPetted: Int
    package var foodsEaten: Int
    package var filesEaten: Int
    /// 上次保存的时间，用来补算不在桌面上这段时间
    package var updatedAt: Date

    package init(hunger: Double = 80, affection: Double = 0, timesPetted: Int = 0, foodsEaten: Int = 0,
                 filesEaten: Int = 0, updatedAt: Date = Date()) {
        self.hunger = hunger; self.affection = affection; self.timesPetted = timesPetted
        self.foodsEaten = foodsEaten; self.filesEaten = filesEaten; self.updatedAt = updatedAt
    }

    // MARK: 离线补算

    /// 不在桌面上（App 关着、或者被收起来）时饿得慢：每小时掉 25（在桌面上是 100）
    package static let offlineHungerPerHour = 25.0
    /// 离线最多饿到这里，不会关一晚上就饿坏；本来就比这低的保持不变
    package static let offlineHungerFloor = 20.0

    /// 补算从 updatedAt 到 now 这段离线时间
    package func caughtUp(to now: Date) -> PetStats {
        let hours = now.timeIntervalSince(updatedAt) / 3600
        var s = self
        s.updatedAt = now
        guard hours > 0 else { return s }           // 时钟被往回调了：什么都不补
        let floor = min(hunger, Self.offlineHungerFloor)
        s.hunger = max(floor, hunger - hours * Self.offlineHungerPerHour)
        return s
    }

    // 读的时候缺字段就用默认值：以后加新属性，旧文件依然能读
    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        hunger = try c.decodeIfPresent(Double.self, forKey: .hunger) ?? 80
        affection = try c.decodeIfPresent(Double.self, forKey: .affection) ?? 0
        timesPetted = try c.decodeIfPresent(Int.self, forKey: .timesPetted) ?? 0
        foodsEaten = try c.decodeIfPresent(Int.self, forKey: .foodsEaten) ?? 0
        filesEaten = try c.decodeIfPresent(Int.self, forKey: .filesEaten) ?? 0
        updatedAt = try c.decodeIfPresent(Date.self, forKey: .updatedAt) ?? Date()
    }
}
