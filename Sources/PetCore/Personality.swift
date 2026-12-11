/// 性格：同一套动作，不同的脾气。影响走动、发呆多久、话多不多、多久去躲边、亲密度涨多快、说什么话
package enum PetPersonality: String, Codable, CaseIterable, Sendable {
    case easygoing   // 随和
    case lively      // 活泼
    case lazy        // 慵懒
    case clingy      // 黏人
    case tsundere    // 傲娇

    /// 存档里认不出来的值（以后加了新性格、又装回旧版本）按「随和」处理，不让整只桌宠读不出来
    package init(from decoder: Decoder) throws {
        let raw = try decoder.singleValueContainer().decode(String.self)
        self = PetPersonality(rawValue: raw) ?? .easygoing
    }

    package var title: String { Tr.s("personality.\(rawValue).title") }

    /// 一句话说明（选性格时显示）
    package var blurb: String { Tr.s("personality.\(rawValue).blurb") }

    /// 选性格时的示范台词
    package var sample: String { Tr.s("personality.\(rawValue).sample") }

    /// SF Symbol
    package var symbol: String {
        switch self {
        case .easygoing: return "leaf.fill"
        case .lively: return "bolt.fill"
        case .lazy: return "moon.zzz.fill"
        case .clingy: return "heart.fill"
        case .tsundere: return "crown.fill"
        }
    }

    // MARK: 行为参数

    /// 闲下来时去溜达的概率（其余是原地发呆）
    package var wanderChance: Double {
        switch self {
        case .easygoing, .clingy, .tsundere: return 0.55
        case .lively: return 0.75
        case .lazy: return 0.3
        }
    }

    /// 每次发呆多久（秒）
    package var idleRange: ClosedRange<Double> {
        switch self {
        case .easygoing, .clingy, .tsundere: return 2...5
        case .lively: return 1...3
        case .lazy: return 4...8
        }
    }

    /// 发呆时自己冒一句话的概率
    package var chatChance: Double {
        switch self {
        case .easygoing, .tsundere: return 0.1
        case .lively, .clingy: return 0.2
        case .lazy: return 0.08
        }
    }

    /// 走路速度倍数
    package var walkScale: Double {
        switch self {
        case .lively: return 1.25
        case .lazy: return 0.75
        default: return 1
        }
    }

    /// 多久不理它就去躲边：倍数（黏人的不舍得走）
    package var autoHideScale: Double {
        switch self {
        case .lively: return 1.6
        case .lazy: return 0.8
        case .clingy: return 3
        default: return 1
        }
    }

    /// 亲密度涨多快
    package var affectionScale: Double {
        switch self {
        case .clingy: return 1.5
        case .tsundere: return 0.8
        default: return 1
        }
    }

    /// 发呆时自己打个盹的概率（只有慵懒的会）
    package var napChance: Double { self == .lazy ? 0.15 : 0 }

    /// 不走动时：坐下 / 趴着 / 伸懒腰的概率（其余是站着发呆）
    package var sitChance: Double {
        switch self {
        case .lazy: return 0.25
        case .lively: return 0.1
        default: return 0.2
        }
    }
    package var lieChance: Double {
        switch self {
        case .lazy: return 0.35
        case .lively: return 0.05
        default: return 0.12
        }
    }
    package var stretchChance: Double { self == .lazy ? 0.12 : 0.08 }
    /// 坐着 / 趴着多久（秒）
    package var restRange: ClosedRange<Double> {
        switch self {
        case .lazy: return 8...18
        case .lively: return 3...6
        default: return 5...11
        }
    }
    /// 走动时改成打滚的概率
    package var rollChance: Double {
        switch self {
        case .lively: return 0.18
        case .lazy: return 0.03
        default: return 0.07
        }
    }
    /// 走动时旁边有窗口，跳上去的概率
    package var climbChance: Double {
        switch self {
        case .lively: return 0.35
        case .lazy: return 0.05
        default: return 0.18
        }
    }

    // MARK: 台词

    package var idleLines: [String] { Tr.list("personality.\(rawValue).idle") }

    package var petLines: [String] { Tr.list("personality.\(rawValue).pet") }

    package var pokeLines: [String] { Tr.list("personality.\(rawValue).poke") }

    package var eatLines: [String] { Tr.list("personality.\(rawValue).eat") }

    // MARK: 和同伴

    /// 闲着时旁边有同伴在睡觉，去挨着它睡的概率
    package var snuggleChance: Double {
        switch self {
        case .lazy: return 0.6
        case .clingy: return 0.5
        case .easygoing: return 0.3
        case .tsundere: return 0.25
        case .lively: return 0.12
        }
    }

    /// 碰到同伴先打招呼
    package func greetLines(_ name: String) -> [String] { Tr.list("personality.\(rawValue).greet", ["名字": name]) }

    /// 回应同伴的招呼
    package var replyLines: [String] { Tr.list("personality.\(rawValue).reply") }

    /// 发现有同伴和它抢同一份吃的
    package var raceLines: [String] { Tr.list("personality.\(rawValue).race") }

    /// 被同伴抢先吃掉了
    package func lostFoodLines(_ name: String) -> [String] { Tr.list("personality.\(rawValue).lostFood", ["名字": name]) }

    /// 抢赢了
    package func winLines(_ name: String) -> [String] { Tr.list("personality.\(rawValue).win", ["名字": name]) }

    /// 走到睡着的同伴旁边，挨着睡下
    package var snuggleLines: [String] { Tr.list("personality.\(rawValue).snuggle") }
}
