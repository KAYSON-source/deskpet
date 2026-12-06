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

// MARK: - 下载完成

/// 「下载」文件夹里的一项（只看名字、大小、是不是文件夹、有没有「从网上下载的」隔离标记）
package struct DownloadItem: Equatable, Sendable {
    package var name: String
    package var size: Int64
    package var isDirectory: Bool
    /// 有 com.apple.quarantine 标记 = 浏览器、AirDrop 下下来的（你自己拖进来的文件没有）
    package var quarantined: Bool
    package init(name: String, size: Int64, isDirectory: Bool = false, quarantined: Bool = true) {
        self.name = name; self.size = size; self.isDirectory = isDirectory; self.quarantined = quarantined
    }
}

/// 判断「下完了」：新出现的、不是下载中的临时文件、旁边没有同名的临时文件、大小 2 秒没变。
/// 启动时已经在的不算；一次下好几个的合成一件事
package struct DownloadRule {
    /// 各家浏览器下载中的临时文件（Chrome / Edge、Safari、Firefox、旧版 Opera、各种下载器）
    package static let partialExtensions: Set<String> = ["crdownload", "download", "part", "partial", "opdownload", "tmp", "!qb", "aria2"]
    package static let stableFor = 2.0

    private var known: Set<String>?
    private var pending: [String: (size: Int64, since: Double)] = [:]

    package init() {}

    /// 已经见过（不是新的）：感官对这些就不用去读隔离标记了
    package func isKnown(_ name: String) -> Bool { known?.contains(name) ?? true }
    /// 有新文件在等「大小不变」：感官要接着每秒看一次
    package var hasPending: Bool { !pending.isEmpty }

    package static func isPartial(_ name: String) -> Bool {
        let ext = (name as NSString).pathExtension.lowercased()
        return partialExtensions.contains(ext) || name.hasPrefix(".") || name.hasPrefix("Unconfirmed ")
    }

    /// 每次文件夹有变化、或者每秒，喂一份当前的清单；返回这次下完的文件名（按名字排）
    package mutating func update(_ items: [DownloadItem], now: Double) -> [String] {
        let names = Set(items.map(\.name))
        guard let seen = known else {
            known = names          // 第一次：只记下来
            return []
        }
        // 正在下（有临时文件）的「主名字」：Firefox 先放一个 0 字节的空文件，旁边是 .part
        let busy = Set(items.filter { Self.isPartial($0.name) }.map { ($0.name as NSString).deletingPathExtension })
        var done: [String] = []
        for it in items where !seen.contains(it.name) {
            guard !Self.isPartial(it.name), it.quarantined, !busy.contains(it.name), it.size > 0 || it.isDirectory else {
                pending[it.name] = nil
                continue
            }
            if let p = pending[it.name], p.size == it.size {
                if now - p.since >= Self.stableFor { done.append(it.name) }
            } else {
                pending[it.name] = (it.size, now)
            }
        }
        // 下完的不再看；临时文件也记成见过（改名成正式名字时才算新的）。
        // 没有隔离标记的（你自己拖进来的）不记：万一标记晚一点才打上，之后还能算
        known = seen.union(done).union(items.filter { Self.isPartial($0.name) }.map(\.name))
        pending = pending.filter { names.contains($0.key) && !done.contains($0.key) }
        // 被删掉的名字忘掉：之后再下一个同名的照样算
        known = known?.intersection(names)
        return done.sorted()
    }

    /// 一次下好几个：说第一个的名字 + 一共几个
    package static func happening(_ done: [String], folder: URL) -> Happening? {
        guard let first = done.first else { return nil }
        let name = done.count == 1 ? first : "\(first) 等 \(done.count) 个"
        return .downloaded(name: name, path: folder.appendingPathComponent(first).path)
    }
}
