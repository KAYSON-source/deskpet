import CoreGraphics

// MARK: - 电脑上发生的一件事（电脑联动）

/// 电脑联动的一件事，带上桌宠反应要用的内容（文件名、会议标题……）。
/// 由各个感官发出（包在 `PetEvent.computer` 里），舞台按 `Dispatcher` 的规则决定派哪只去反应
package enum Happening: Equatable, Sendable {
    // 电脑热 / CPU 忙
    case busy                    // CPU 持续很高
    case overheated              // 系统发热严重
    case cooled                  // 恢复了
    // 电量
    case batteryLow(Int)         // 电量百分比（20、10 各提醒一次）
    case pluggedIn
    // 切换 App
    case gameOpened(String)      // App 名
    case meetingStarted(String)  // 开视频会议（App 名）
    case meetingEnded
    // 复制、截图
    case copied(burst: Bool)     // burst = 短时间里复制了很多次
    case screenshot
    // 番茄钟
    case focusStarted
    case breakStarted
    case focusEnded              // 番茄钟停了 / 一轮结束不再继续
    // 下载、日历
    case downloaded(name: String, path: String)
    case meetingSoon(title: String, time: String)   // time = "10:30"
    // 打字
    case typingStarted
    case typingStopped
    case typedLong

    /// 属于哪一项联动（设置里一项一个开关）
    package var link: PetLink {
        switch self {
        case .busy, .overheated, .cooled: return .heat
        case .batteryLow, .pluggedIn: return .battery
        case .gameOpened, .meetingStarted, .meetingEnded: return .apps
        case .copied: return .copy
        case .screenshot: return .screenshot
        case .focusStarted, .breakStarted, .focusEnded: return .pomodoro
        case .downloaded: return .downloads
        case .meetingSoon: return .calendar
        case .typingStarted, .typingStopped, .typedLong: return .typing
        }
    }

    /// 「状态」类：一个持续状态的开始 / 结束（电脑热了 → 凉快了）。
    /// 一定要送到，不受冷却和免打扰影响（不然热完了它还一直扇扇子）；免打扰时只是不出声
    package var isState: Bool {
        switch self {
        case .busy, .overheated, .cooled, .batteryLow, .pluggedIn, .meetingStarted, .meetingEnded,
             .focusStarted, .breakStarted, .focusEnded, .typingStarted, .typingStopped:
            return true
        default:
            return false
        }
    }

    /// 只有跟班一只的时候，在指针旁边冒的那句（跟班不跑去取快递、不举牌，只说一声）。nil = 不说
    package var tagalongLine: String? {
        switch self {
        case .downloaded(let name, _): return "「\(name)」下载好了"
        case .meetingSoon(let title, let time): return "\(time) 要开会：\(title)"
        case .batteryLow(let p): return "电量只剩 \(p)% 了"
        case .pluggedIn: return "充上电啦"
        case .overheated: return "电脑好烫…"
        case .screenshot: return "咔嚓!"
        case .focusStarted: return "一起专注!"
        case .breakStarted: return "休息一下!"
        case .meetingEnded: return "开完会啦?"
        case .typedLong: return "歇会儿手吧"
        case .gameOpened(let name): return "玩\(name)呀"
        case .busy, .cooled, .meetingStarted, .copied, .focusEnded, .typingStarted, .typingStopped: return nil
        }
    }

    /// 免打扰时也要提醒（会议马上开始）
    package var urgent: Bool {
        if case .meetingSoon = self { return true }
        return false
    }

    /// 派谁去：一只（离你鼠标最近的）/ 大家（都能感觉到的，比如电脑热、快没电）
    package var audience: Audience {
        switch self {
        case .busy, .overheated, .cooled, .batteryLow, .pluggedIn, .meetingStarted, .meetingEnded,
             .focusStarted, .breakStarted, .focusEnded,
             .typingStopped:   // 不打了：在敲键盘的那只不一定还是离鼠标最近的，大家都听一下（没在敲的不理）
            return .everyone
        default:
            return .one
        }
    }

    /// 同一类事多久内不重复反应（秒，按「提醒频率：正常」算）；nil = 不限
    package var cooldown: (key: String, seconds: Double)? {
        switch self {
        case .copied(let burst): return (burst ? "copy-burst" : "copy", burst ? 300 : 45)
        case .screenshot: return ("screenshot", 20)
        case .gameOpened: return ("game", 600)
        case .typedLong: return ("typedLong", 1800)
        case .downloaded: return ("download", 8)
        default: return nil
        }
    }

    /// 演示用的一份（设置页「让它演示一下」）
    package static func demo(_ l: PetLink) -> [Happening] {
        switch l {
        case .heat: return [.busy]
        case .battery: return [.batteryLow(18)]
        case .apps: return [.gameOpened("小游戏")]
        case .copy: return [.copied(burst: false)]
        case .screenshot: return [.screenshot]
        case .pomodoro: return [.focusStarted]
        case .downloads: return [.downloaded(name: "旅行照片.zip", path: "/tmp/旅行照片.zip")]
        case .calendar: return [.meetingSoon(title: "产品评审", time: "10:30")]
        case .typing: return [.typingStarted]
        }
    }

    /// 演示完多久收尾（状态类的要发一个「结束」，不然一直扇扇子）；nil = 不用收尾
    package static func demoEnd(_ l: PetLink) -> (after: Double, Happening)? {
        switch l {
        case .heat: return (7, .cooled)
        case .battery: return (6, .pluggedIn)
        case .pomodoro: return (8, .focusEnded)
        case .typing: return (7, .typingStopped)
        default: return nil
        }
    }
}

/// 派几只去反应
package enum Audience: Equatable, Sendable {
    case one        // 离你鼠标最近、有空的那只
    case everyone   // 大家一起（错开一点时间、台词不重样）
}

// MARK: - 联动项（设置里一项一行）

package enum PetLink: String, CaseIterable, Sendable {
    case heat, battery, apps, copy, screenshot, pomodoro, downloads, calendar, typing

    package var name: String {
        switch self {
        case .heat: return "电脑热了会流汗"
        case .battery: return "快没电时犯困"
        case .apps: return "打开游戏、开会时"
        case .copy: return "复制时飘便签"
        case .screenshot: return "截图时比耶"
        case .pomodoro: return "番茄钟陪你专注"
        case .downloads: return "下载完叼文件来"
        case .calendar: return "会议前举牌提醒"
        case .typing: return "陪你一起打字"
        }
    }

    package var detail: String {
        switch self {
        case .heat: return "电脑一直很忙、发热时，它冒汗、扇扇子；凉下来了会告诉你"
        case .battery: return "电量低于 20% 又没在充电，它走得慢、打哈欠；插上电源会蹦一下"
        case .apps: return "打开游戏它凑过来看；开视频会议时自己躲到边上不出声"
        case .copy: return "复制一下头顶飘张小便签。只知道「复制了」，不看复制了什么"
        case .screenshot: return "截图时比个耶「拍到我了吗」"
        case .pomodoro: return "专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在菜单栏面板或右键菜单里开始"
        case .downloads: return "下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在访达里显示"
        case .calendar: return "会议快开始时（默认提前 5 分钟），它走到屏幕中间举牌写着几点、什么会；点它一下表示知道了"
        case .typing: return "你连续打字时它坐下跟着敲小键盘。只数按键次数，不知道按了什么"
        }
    }

    package var symbol: String {
        switch self {
        case .heat: return "thermometer.sun.fill"
        case .battery: return "battery.25percent"
        case .apps: return "gamecontroller.fill"
        case .copy: return "doc.on.doc.fill"
        case .screenshot: return "camera.viewfinder"
        case .pomodoro: return "timer"
        case .downloads: return "arrow.down.circle.fill"
        case .calendar: return "calendar.badge.clock"
        case .typing: return "keyboard.fill"
        }
    }

    /// 需要什么系统权限；nil = 不需要
    package var permission: String? {
        switch self {
        case .downloads: return "「下载」文件夹（只看有没有新文件、叫什么，不打开文件）"
        case .calendar: return "日历（只读，只在本机看）"
        default: return nil
        }
    }

    /// 默认开不开（要权限的、可能嫌吵的默认关）
    package var defaultOn: Bool {
        switch self {
        case .downloads, .calendar, .typing: return false
        default: return true
        }
    }
}

// MARK: - 道具

/// 桌宠手里 / 身边的道具（贴纸风，和装扮一样）
package enum Prop: Equatable, Sendable {
    case fan                              // 小团扇（电脑热）
    case sign(String)                     // 举着的牌子，上面写字（会议提醒）
    case file(name: String, path: String) // 叼来的文件
    case keyboard                         // 小键盘（陪你打字）
    case book                             // 书（番茄钟专注）

    package var kind: PropKind {
        switch self {
        case .fan: return .fan
        case .sign: return .sign
        case .file: return .file
        case .keyboard: return .keyboard
        case .book: return .book
        }
    }
}

package enum PropKind: String, CaseIterable, Sendable {
    case fan, sign, file, keyboard, book

    /// 什么姿势下拿得住（睡着、被拎着、躲边、打滚、趴着时先收起来）。书和键盘要坐下才拿出来
    package func shown(in mode: PetMode) -> Bool {
        switch mode {
        case .sleeping, .dragging, .falling, .docked, .rolling, .lying: return false
        case .sitting: return true
        case .idle, .walking, .happy, .excited, .eating, .stretching:
            return self == .fan || self == .sign || self == .file
        }
    }
}

// MARK: - 派谁去

/// 派给一只桌宠的那一份
package struct Cue: Equatable, Sendable {
    /// 第几个去的（0 = 第一个）。几只一起反应时用来错开台词
    package var index: Int
    /// 这次大家共用的随机数：index 不同的台词就不一样
    package var seed: Int
    /// 免打扰中：做动作但不说话
    package var quiet: Bool

    package init(index: Int = 0, seed: Int = 0, quiet: Bool = false) {
        self.index = index; self.seed = seed; self.quiet = quiet
    }

    /// 从一组台词里挑一句：同一次派出去的几只不重样
    package func line(_ lines: [String]) -> String { lines[(seed + index) % lines.count] }
}

/// 电脑上的事派给谁：冷却、免打扰、只派一只还是大家一起。纯规则，不碰窗口，可以直接测试
package struct Dispatcher {
    /// 一只桌宠现在的样子
    package struct Pet: Equatable {
        package var id: Int
        package var x: CGFloat
        /// 能去反应（在桌面上、没被你拎着）
        package var free: Bool
        /// 醒着（只派一只时先派醒着的，睡着的要被叫醒）
        package var awake: Bool
        package init(id: Int, x: CGFloat, free: Bool = true, awake: Bool = true) {
            self.id = id; self.x = x; self.free = free; self.awake = awake
        }
    }

    /// 几只一起反应时，一只比一只晚多久（秒）
    package static let stagger = 0.9

    private var last: [String: Double] = [:]

    package init() {}

    /// 这件事派给谁：返回（哪只, 晚几秒, 给它的 Cue）。空 = 这次不反应
    /// - mouseX: 鼠标横坐标（离它最近的去）；nil = 随便第一只有空的
    /// - quiet: 免打扰中（全屏、开会、专注）
    package mutating func plan(_ h: Happening, pets: [Pet], mouseX: CGFloat?, now: Double, quiet: Bool,
                               frequency: ReminderFrequency, seed: Int = 0) -> [(id: Int, delay: Double, cue: Cue)] {
        guard !pets.isEmpty else { return [] }
        if !h.isState {
            if quiet && !h.urgent { return [] }
            if let c = h.cooldown, let t = last[c.key], now - t < c.seconds * frequency.linkScale { return [] }
        }
        let byDistance = pets.sorted { a, b in
            guard let m = mouseX else { return a.id < b.id }
            return abs(a.x - m) < abs(b.x - m)
        }
        let chosen: [Pet]
        switch h.audience {
        case .everyone:
            // 状态类大家都要知道（睡着的也记下来，醒了照样热）；先派有空的
            chosen = byDistance.filter(\.free) + byDistance.filter { !$0.free }
        case .one:
            guard let p = byDistance.first(where: { $0.free && $0.awake }) ?? byDistance.first(where: \.free) else { return [] }
            chosen = [p]
        }
        if let c = h.cooldown { last[c.key] = now }
        let q = quiet && !h.urgent
        return chosen.enumerated().map { i, p in (p.id, Double(i) * Self.stagger, Cue(index: i, seed: seed, quiet: q)) }
    }

    /// 忘掉冷却（自测、演示用）
    package mutating func reset() { last = [:] }
}

package extension ReminderFrequency {
    /// 电脑联动的冷却时间乘多少
    var linkScale: Double {
        switch self {
        case .fewer: return 2
        case .normal: return 1
        case .more: return 0.5
        }
    }
}

// MARK: - 免打扰

/// 为什么安静
package enum QuietReason: String, Equatable, Sendable {
    case fullscreen    // 你在全屏看视频、演示、玩游戏
    case meeting       // 视频会议中
    case focus         // 番茄钟专注中

    package var title: String {
        switch self {
        case .fullscreen: return "全屏中"
        case .meeting: return "开会中"
        case .focus: return "专注中"
        }
    }
}

/// 免打扰的判断（纯规则）：几种原因同时有的时候，按最先开始的显示
package struct QuietState: Equatable {
    package private(set) var reasons: [QuietReason] = []

    package init() {}

    package var isQuiet: Bool { !reasons.isEmpty }
    package var reason: QuietReason? { reasons.first }

    package mutating func set(_ r: QuietReason, _ on: Bool) {
        if on { if !reasons.contains(r) { reasons.append(r) } } else { reasons.removeAll { $0 == r } }
    }

    /// 这件事会不会让它进入 / 离开免打扰
    package mutating func apply(_ h: Happening) {
        switch h {
        case .meetingStarted: set(.meeting, true)
        case .meetingEnded: set(.meeting, false)
        case .focusStarted: set(.focus, true)
        case .breakStarted, .focusEnded: set(.focus, false)
        default: break
        }
    }

    /// 全屏判断：最前面那个 App 有一个窗口盖满了整块屏幕（含菜单栏那一条）。
    /// 桌宠自己、桌面、Dock 这些不算（由外面传进来之前就去掉）
    package static func isFullscreen(frontWindows: [CGRect], screens: [CGRect]) -> Bool {
        frontWindows.contains { w in
            screens.contains { s in
                w.minX <= s.minX + 1 && w.minY <= s.minY + 1 && w.maxX >= s.maxX - 1 && w.maxY >= s.maxY - 1
            }
        }
    }
}
