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

    package var title: String {
        switch self {
        case .easygoing: return "随和"
        case .lively: return "活泼"
        case .lazy: return "慵懒"
        case .clingy: return "黏人"
        case .tsundere: return "傲娇"
        }
    }

    /// 一句话说明（选性格时显示）
    package var blurb: String {
        switch self {
        case .easygoing: return "不吵不闹，自己溜达，偶尔找你说句话"
        case .lively: return "停不下来，到处跑，话也多"
        case .lazy: return "能躺着绝不站着，没事就打个盹"
        case .clingy: return "总想待在你身边，摸一摸就特别开心"
        case .tsundere: return "嘴上说不要，其实很在意你"
        }
    }

    /// 选性格时的示范台词
    package var sample: String {
        switch self {
        case .easygoing: return "今天也要加油鸭"
        case .lively: return "出去玩嘛出去玩嘛!"
        case .lazy: return "哈~欠…让我再躺会儿"
        case .clingy: return "你去哪我就去哪~"
        case .tsundere: return "哼，才不是在等你呢"
        }
    }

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

    package var idleLines: [String] {
        switch self {
        case .easygoing: return PetBrain.idleLines
        case .lively: return ["出去玩嘛出去玩嘛!", "我精力超多的!", "嘿嘿嘿~", "来比赛跑步吧!", "无聊无聊无聊~"]
        case .lazy: return ["好困…", "躺平中…", "哈~欠", "不想动…", "(发呆)"]
        case .clingy: return ["你在干嘛呀~ 看看我嘛", "不许不理我!", "我一直在这儿陪你哦", "想你了", "摸摸我的头嘛"]
        case .tsundere: return ["哼，才没有在等你", "你忙你的，不用管我", "……(偷看你)", "无聊死了，才不是想你陪"]
        }
    }

    package var petLines: [String] {
        switch self {
        case .easygoing: return PetBrain.petLines
        case .lively: return ["耶耶耶!", "再来再来!", "嘻嘻好痒~", "开心到转圈!"]
        case .lazy: return ["嗯…舒服…", "继续…zzz", "就这样别停…"]
        case .clingy: return ["最喜欢你了!", "不要停~", "(紧紧抱住)", "再多摸一会儿嘛"]
        case .tsundere: return ["哼…才不是因为喜欢你", "也、也就一般舒服吧", "勉强让你摸一下", "……再摸一下也行"]
        }
    }

    package var pokeLines: [String] {
        switch self {
        case .easygoing: return PetBrain.pokeLines
        case .lively: return ["哇哦!", "再戳一下!", "嘿! 抓不到我~"]
        case .lazy: return ["嗯…?", "别吵…", "让我躺会儿"]
        case .clingy: return ["你终于理我啦!", "嘿嘿~", "陪我玩吗?"]
        case .tsundere: return ["干嘛啦!", "笨蛋", "别碰我…(其实还好)", "哼!"]
        }
    }

    package var eatLines: [String] {
        switch self {
        case .easygoing: return PetBrain.eatLines
        case .lively: return ["好吃好吃!", "还要还要!", "嗷呜~"]
        case .lazy: return ["嗯…好吃…", "吃饱了就睡", "嚼…嚼…"]
        case .clingy: return ["你给的最好吃!", "谢谢你~", "幸福~"]
        case .tsundere: return ["也就还行吧", "下次多带点", "才、才不是特别好吃"]
        }
    }
}
