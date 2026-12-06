import Foundation

// 第 4 阶段「跟它聊天」的纯规则：聊天记录怎么存、今天发生了几件事、没有模型时怎么回你。
// 不碰网络、不碰窗口，可以直接测试

// MARK: - 聊天记录

/// 聊天里的一句（带时间，存盘用）
package struct ChatLine: Codable, Equatable, Sendable {
    package var who: VoiceTurn.Who
    package var text: String
    package var at: Date
    package init(_ who: VoiceTurn.Who, _ text: String, at: Date) { self.who = who; self.text = text; self.at = at }
}

/// 一只桌宠的聊天记录（存在它自己的文件夹里，只在本机）
package struct ChatLog: Codable, Equatable, Sendable {
    package private(set) var lines: [ChatLine] = []
    /// 最多留多少句（再多就扔掉最早的）
    package static let keep = 200
    /// 你一句最多多少字
    package static let maxMessage = 200
    /// 隔了这么久再聊算新的一次：之前的不再带给模型（免得它接着几天前的话说）
    package static let freshAfter: TimeInterval = 6 * 3600

    package init() {}

    package var count: Int { lines.count }
    package var isEmpty: Bool { lines.isEmpty }

    package mutating func add(_ who: VoiceTurn.Who, _ text: String, at: Date) {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty else { return }
        lines.append(ChatLine(who, t, at: at))
        if lines.count > Self.keep { lines.removeFirst(lines.count - Self.keep) }
    }

    /// 带给模型的最近几句：只要这一次聊天的（中间隔了很久的不算），最多 `limit` 句
    package func recent(now: Date, limit: Int = VoicePrompt.historyLimit) -> [VoiceTurn] {
        var out: [ChatLine] = []
        var later = now
        for l in lines.reversed() {
            if later.timeIntervalSince(l.at) > Self.freshAfter || out.count >= limit { break }
            out.append(l)
            later = l.at
        }
        return out.reversed().map { VoiceTurn($0.who, $0.text) }
    }

    /// 你打的字整理一下：去首尾空白，太长截短；空的是 nil
    package static func clean(_ raw: String) -> String? {
        let t = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty else { return nil }
        return t.count > maxMessage ? String(t.prefix(maxMessage)) : t
    }
}

// MARK: - 今天发生了什么

/// 今天的几件小事各发生了几次（只有次数，没有内容）。跨天自己清零
package struct DayTally: Codable, Equatable, Sendable {
    package enum Kind: String, Codable, CaseIterable, Sendable {
        case fed          // 喂了几个文件
        case petted       // 摸了几次头
        case downloaded   // 下载好了几个文件
        case screenshot   // 截了几次图
        case meeting      // 开了几次视频会议
        case typedLong    // 一口气打字很久

        /// 带给模型的一句（从桌宠的角度说）
        func line(_ n: Int) -> String {
            switch self {
            case .fed: return "用户今天喂了你 \(n) 个文件"
            case .petted: return "用户今天摸了你 \(n) 次头"
            case .downloaded: return "今天下载好了 \(n) 个文件"
            case .screenshot: return "今天截了 \(n) 次图"
            case .meeting: return "今天开了 \(n) 次视频会议"
            case .typedLong: return "今天有 \(n) 次一口气打字很久"
            }
        }
    }

    package private(set) var day = ""
    package private(set) var counts: [String: Int] = [:]

    package init() {}

    package mutating func bump(_ k: Kind, by n: Int = 1, now: Date, calendar: Calendar = .current) {
        guard n > 0 else { return }
        let d = Self.key(now, calendar)
        if day != d { day = d; counts = [:] }
        counts[k.rawValue, default: 0] += n
    }

    package func count(_ k: Kind, now: Date, calendar: Calendar = .current) -> Int {
        day == Self.key(now, calendar) ? counts[k.rawValue] ?? 0 : 0
    }

    /// 今天发生过的（没发生的不说），番茄钟的次数从番茄钟那边拿
    package func lines(now: Date, pomodoros: Int = 0, calendar: Calendar = .current) -> [String] {
        var out = Kind.allCases.compactMap { k -> String? in
            let n = count(k, now: now, calendar: calendar)
            return n > 0 ? k.line(n) : nil
        }
        if pomodoros > 0 { out.append("今天完成了 \(pomodoros) 个番茄钟") }
        return out
    }

    private static func key(_ d: Date, _ c: Calendar) -> String {
        let x = c.dateComponents([.year, .month, .day], from: d)
        return "\(x.year ?? 0)-\(x.month ?? 0)-\(x.day ?? 0)"
    }
}

// MARK: - 没有模型时

/// 没开「会说话」、没网、出错、到上限时它怎么回你：内置的几句（按性格），会过一遍人设的称呼和口头禅
package enum ChatFallback {
    package static func reply(to message: String, personality: PetPersonality, using rng: inout some RandomNumberGenerator) -> String {
        let m = message
        if m.contains("晚安") || m.contains("睡了") || m.contains("去睡") || m.contains("早点睡") || m.contains("睡觉") {
            return pick(["晚安~ 早点睡", "晚安，做个好梦", "嗯嗯 晚安"], &rng)
        }
        if m.contains("早上好") || m.contains("早安") || (m.hasPrefix("早") && m.count <= 4 && !m.contains("早点")) {
            return pick(["早呀~", "早！今天也加油", "早上好~"], &rng)
        }
        if m.contains("谢") { return pick(["不客气~", "嘿嘿 小事", "应该的"], &rng) }
        if m.contains("累") || m.contains("烦") || m.contains("难受") {
            return pick(["辛苦啦，歇会儿吧", "抱抱你", "我陪着你呢"], &rng)
        }
        if m.hasSuffix("吗") || m.hasSuffix("吗？") || m.hasSuffix("吗?") || m.hasSuffix("？") || m.hasSuffix("?") {
            return pick(["嗯…让我想想", "这个我也不知道诶", "你猜~"], &rng)
        }
        return pick(lines(personality), &rng)
    }

    static func lines(_ p: PetPersonality) -> [String] {
        switch p {
        case .easygoing: return ["嗯嗯，我在听", "这样啊~", "然后呢？", "(点点头)"]
        case .lively: return ["哇真的吗！", "然后然后？", "哈哈哈哈", "好耶~"]
        case .lazy: return ["嗯…", "(打了个哈欠) 你说~", "好哒…", "听着呢…"]
        case .clingy: return ["我在呢~", "多跟我说说嘛", "嘿嘿 最喜欢听你说话", "然后呢然后呢"]
        case .tsundere: return ["哼，知道了", "才、才没有在听呢", "嗯…还行吧", "所以呢？"]
        }
    }

    private static func pick(_ a: [String], _ rng: inout some RandomNumberGenerator) -> String {
        a[Int(rng.next() % UInt64(a.count))]
    }
}
