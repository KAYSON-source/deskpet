import Foundation
import PetCore

// 电脑联动的判断规则：只吃读数、吐事件，不碰系统，可以直接测试。读系统的部分在 LinkSensors.swift

// MARK: - 电脑热 / CPU 忙

/// 发热等级（和 ProcessInfo.ThermalState 一一对应，单独定义好测试）
package enum Thermal: Int, Comparable, Sendable {
    case nominal, fair, serious, critical
    package static func < (a: Thermal, b: Thermal) -> Bool { a.rawValue < b.rawValue }
}

/// CPU 要「持续」很忙才算热（编译一下、开个网页的尖峰不算）；系统说发热严重就直接算过热。
/// 凉下来也要持续一会儿才算，免得在门槛上来回跳
package struct HeatRule {
    /// 整机 CPU 占用（0...1）多高算忙、要持续多久
    package static let busyLoad = 0.7, busyFor = 30.0
    /// 多低算闲下来、要持续多久
    package static let calmLoad = 0.4, calmFor = 20.0

    package private(set) var hot = false
    package private(set) var overheated = false
    private var highSince: Double?, lowSince: Double?

    package init() {}

    /// 每隔几秒喂一次读数，返回要发的事
    package mutating func update(load: Double, thermal: Thermal, now: Double) -> [Happening] {
        var out: [Happening] = []
        highSince = load >= Self.busyLoad ? (highSince ?? now) : nil
        lowSince = load < Self.calmLoad ? (lowSince ?? now) : nil

        if thermal >= .serious {
            if !overheated { overheated = true; hot = true; out.append(.overheated) }
            return out
        }
        if !hot, let h = highSince, now - h >= Self.busyFor {
            hot = true
            out.append(.busy)
        }
        // 凉下来：系统不再发热、CPU 闲了一会儿（过热之后只要系统降温、CPU 不再持续高也算）
        if hot {
            let calmCPU = lowSince.map { now - $0 >= Self.calmFor } ?? false
            if calmCPU || (overheated && highSince == nil && thermal <= .fair) {
                hot = false; overheated = false
                out.append(.cooled)
            }
        }
        return out
    }
}

// MARK: - 电量

/// 电量低于 20% 又没插电提醒一次，10% 再提醒一次；之后插上电源说一声（提醒过才说）
package struct BatteryRule {
    package static let levels = [20, 10]
    private var warned: Set<Int> = []
    private var lastOnAC: Bool?

    package init() {}

    package mutating func update(percent: Int, onAC: Bool) -> [Happening] {
        defer { lastOnAC = onAC }
        if onAC {
            // 插上电源：提醒过低电量的话说一声，然后重新算
            let wasWarned = !warned.isEmpty
            warned = []
            return wasWarned && lastOnAC == false ? [.pluggedIn] : []
        }
        // 一次掉过两档（比如合盖睡醒就只剩 8%）只提醒最低那档
        let due = Self.levels.filter { percent <= $0 && !warned.contains($0) }
        guard let level = due.min() else { return [] }
        warned.formUnion(Self.levels.filter { $0 >= level })
        return [.batteryLow(percent)]
    }
}

// MARK: - 开视频会议

/// 开会 = 会议 App 开着、而且麦克风正在被用（只看麦克风「在不在用」，不听声音）。
/// 连续两次都是才算开始；连续一阵子都不是才算结束（会中静音、切走窗口都不算结束）
package struct MeetingRule {
    package static let startAfter = 2, endAfter = 5
    package private(set) var inMeeting: String?
    private var yes = 0, no = 0

    package init() {}

    /// - app: 正在跑的会议 App 的名字（没有 = nil）
    package mutating func update(app: String?, micInUse: Bool) -> Happening? {
        let now = app != nil && micInUse
        if now { yes += 1; no = 0 } else { no += 1; yes = 0 }
        if inMeeting == nil, now, yes >= Self.startAfter, let app {
            inMeeting = app
            return .meetingStarted(app)
        }
        if inMeeting != nil, no >= Self.endAfter {
            inMeeting = nil
            return .meetingEnded
        }
        return nil
    }

    /// 哪些算会议 App（按 App 的 bundle id）
    package static let meetingApps: Set<String> = [
        "us.zoom.xos",                       // Zoom
        "com.tencent.meeting",               // 腾讯会议
        "com.tencent.tencentmeeting",
        "com.apple.FaceTime",
        "com.microsoft.teams", "com.microsoft.teams2",
        "com.cisco.webexmeetingsapp", "Cisco-Systems.Spark",   // Webex
        "com.alibaba.DingTalkMac",           // 钉钉
        "com.electron.lark", "com.bytedance.lark.Feishu",      // 飞书
        "com.hnc.Discord", "com.tinyspeck.slackmacgap",
        "com.skype.skype",
    ]
}

// MARK: - 游戏

package enum GameRule {
    /// App 自己声明的类别是游戏（public.app-category.games，或者 action-games、puzzle-games 这些细分）
    package static func isGame(category: String?) -> Bool {
        guard let c = category?.lowercased(), c.hasPrefix("public.app-category.") else { return false }
        return c.hasSuffix("games")
    }
}

// MARK: - 复制

/// 剪贴板「变了几次」的计数变了 = 复制了一次（不读内容）。一分钟里复制很多次算「搬运」
package struct CopyRule {
    package static let burstCount = 8, burstWindow = 60.0
    private var lastCount: Int?
    private var times: [Double] = []

    package init() {}

    package mutating func update(changeCount: Int, now: Double) -> Happening? {
        defer { lastCount = changeCount }
        guard let last = lastCount, changeCount != last else { return nil }   // 第一次读只记下来
        times = times.filter { now - $0 < Self.burstWindow } + [now]
        return .copied(burst: times.count >= Self.burstCount)
    }
}

// MARK: - 截图

/// 系统给截图文件打了「这是截图」的标记。启动时已经有的不算，只算刚截的（10 秒内创建的）、每张只算一次
package struct ScreenshotRule {
    package static let freshWithin = 10.0
    private var seen: Set<String> = []

    package init() {}

    package mutating func added(path: String, created: Date?, now: Date) -> Happening? {
        guard !seen.contains(path) else { return nil }
        seen.insert(path)
        if seen.count > 500 { seen = [path] }
        guard let c = created, now.timeIntervalSince(c) < Self.freshWithin, now.timeIntervalSince(c) > -5 else { return nil }
        return .screenshot
    }
}
