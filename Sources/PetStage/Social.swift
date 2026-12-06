import CoreGraphics
import PetCore

/// 一只桌宠在舞台上的样子（给几只之间的规则用）。坐标是屏幕坐标，x / y 是脚底
package struct SocialPet: Equatable {
    package var id: Int
    package var x: CGFloat, y: CGFloat
    /// 身子宽（点，已经按大小缩放）
    package var width: CGFloat
    /// 站在哪个窗口顶上（nil = 屏幕底）
    package var surface: Int?
    /// 脚踩着东西（不在空中、没躲边、没被拎着）
    package var grounded: Bool
    package var mode: PetMode
    package var goal: WalkGoal
    /// 能走的范围（站在窗口上 = 那条顶边，站在地上 = 屏幕）
    package var bounds: ClosedRange<CGFloat>

    package init(id: Int, x: CGFloat, y: CGFloat = 0, width: CGFloat = 90, surface: Int? = nil, grounded: Bool = true,
                 mode: PetMode = .idle, goal: WalkGoal = .wander(0), bounds: ClosedRange<CGFloat> = 0...1440) {
        self.id = id; self.x = x; self.y = y; self.width = width; self.surface = surface; self.grounded = grounded
        self.mode = mode; self.goal = goal; self.bounds = bounds
    }

    /// 和另一只站在同一个地面上（同一个窗口顶边，或者都在同一块屏幕的底上）
    func sameGround(_ o: SocialPet) -> Bool {
        grounded && o.grounded && surface == o.surface && abs(y - o.y) < 4
    }
}

/// 几只桌宠之间的规则：碰到打招呼、抢食物、挨着睡。只算「谁和谁、去哪」，不碰窗口，可以直接测试
package enum Social {
    /// 同一对多久内不重复打招呼（秒）
    package static let pairCooldown = 90.0
    /// 一只刚打过招呼，多久内不再和别的打（免得三只挤在一起挥个不停）
    package static let petCooldown = 20.0

    /// 一对（不分先后）
    package struct Pair: Hashable {
        let a: Int, b: Int
        package init(_ x: Int, _ y: Int) { a = min(x, y); b = max(x, y) }
    }

    /// 这一帧碰到的：同一个地面上、都有空、身子挨上了，而且这一对、这两只最近都没打过招呼。
    /// 每只最多一对。返回（先打招呼的，回应的）：走过去的那只先开口
    package static func meetings(_ pets: [SocialPet], now: Double, lastPair: [Pair: Double],
                                 lastPet: [Int: Double]) -> [(first: Int, second: Int)] {
        func free(_ p: SocialPet) -> Bool {
            PetBrain.canMeet(mode: p.mode, goal: p.goal) && now - (lastPet[p.id] ?? -.infinity) >= petCooldown
        }
        var candidates: [(CGFloat, Int, Int)] = []
        for i in pets.indices where free(pets[i]) {
            for j in pets.indices where j > i && free(pets[j]) && pets[i].sameGround(pets[j]) {
                let d = abs(pets[i].x - pets[j].x)
                guard d <= (pets[i].width + pets[j].width) / 2 + 6,
                      now - (lastPair[Pair(pets[i].id, pets[j].id)] ?? -.infinity) >= pairCooldown else { continue }
                candidates.append((d, i, j))
            }
        }
        var used = Set<Int>(), out: [(Int, Int)] = []
        for (_, i, j) in candidates.sorted(by: { $0.0 < $1.0 }) where !used.contains(i) && !used.contains(j) {
            used.formUnion([i, j])
            let iWalks = pets[i].mode == .walking, jWalks = pets[j].mode == .walking
            out.append(jWalks && !iWalks ? (pets[j].id, pets[i].id) : (pets[i].id, pets[j].id))
        }
        return out
    }

    /// 每只去吃哪一份（foods 的下标；nil = 不去 / 没有吃的）。
    /// 先按距离从近到远一只配一份，这样两只会各吃各的；吃的不够分时，没分到的去最近那份——和别的抢
    package static func assignFood(pets: [(x: CGFloat, wants: Bool)], foods: [CGFloat]) -> [Int?] {
        var out = [Int?](repeating: nil, count: pets.count)
        guard !foods.isEmpty else { return out }
        var pairs: [(CGFloat, Int, Int)] = []
        for (i, p) in pets.enumerated() where p.wants {
            for (f, fx) in foods.enumerated() { pairs.append((abs(p.x - fx), i, f)) }
        }
        var taken = Set<Int>()
        for (_, i, f) in pairs.sorted(by: { $0.0 < $1.0 }) where out[i] == nil && !taken.contains(f) {
            out[i] = f
            taken.insert(f)
        }
        for (i, p) in pets.enumerated() where p.wants && out[i] == nil {
            out[i] = foods.indices.min { abs(foods[$0] - p.x) < abs(foods[$1] - p.x) }
        }
        return out
    }

    /// 和谁抢：每只要去的那份，还有别的也要去 → 抢
    package static func racing(_ targets: [Int?]) -> [Bool] {
        targets.map { t in t != nil && targets.filter { $0 == t }.count > 1 }
    }

    /// 你离开了，大家要去睡：同一个地面上（离得不太远）先让一只睡下（已经有在睡的就不用等，id 最小的那只先睡），
    /// 别的等它睡下再挨过去，不各睡各的
    package static func waitsForBuddy(_ me: SocialPet, among pets: [SocialPet], maxDistance: CGFloat = 700) -> Bool {
        guard me.grounded, me.mode != .sleeping else { return false }
        let group = pets.filter { $0.id != me.id && $0.sameGround(me) && abs($0.x - me.x) <= maxDistance }
        guard !group.isEmpty, !group.contains(where: { $0.mode == .sleeping }) else { return false }
        return group.contains { $0.id < me.id }
    }

    /// 挨着睡的位置：同一个地面上离它最近、在睡觉的同伴旁边（靠它这一边；这边有人了就另一边，两边都有人就算了）。
    /// 离得太远（maxDistance 外）不去
    package static func sleepSpot(for me: SocialPet, among pets: [SocialPet], maxDistance: CGFloat = 700) -> CGFloat? {
        guard me.grounded, me.mode != .sleeping else { return nil }
        let sleepers = pets.filter { $0.id != me.id && $0.mode == .sleeping && $0.sameGround(me) && abs($0.x - me.x) <= maxDistance }
        guard let s = sleepers.min(by: { abs($0.x - me.x) < abs($1.x - me.x) }) else { return nil }
        let gap = (me.width + s.width) / 2 * 0.72                 // 挤一挤：身子稍微叠一点
        let near: CGFloat = me.x < s.x ? -1 : 1
        for side in [near, -near] {
            let spot = s.x + side * gap
            guard me.bounds.contains(spot) else { continue }
            let occupied = pets.contains { k in
                guard k.id != me.id, k.id != s.id, k.sameGround(me) else { return false }
                if case .snuggle(let x) = k.goal, k.mode == .walking, abs(x - spot) < gap * 0.6 { return true }
                return abs(k.x - spot) < gap * 0.6
            }
            if !occupied { return spot }
        }
        return nil
    }
}
