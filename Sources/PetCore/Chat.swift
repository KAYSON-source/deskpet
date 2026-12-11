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
        func line(_ n: Int) -> String { Tr.s("today.\(rawValue)", ["个数": "\(n)"]) }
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
        if pomodoros > 0 { out.append(Tr.s("today.pomodoros", ["个数": "\(pomodoros)"])) }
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
    package static func reply(to message: String, personality: PetPersonality, language: String = Tr.language,
                              using rng: inout some RandomNumberGenerator) -> String {
        if language == "ko" { return korean(message, personality: personality, using: &rng) }
        if language == "en" { return english(message, personality: personality, using: &rng) }
        let m = message
        if m.contains("晚安") || m.contains("睡了") || m.contains("去睡") || m.contains("早点睡") || m.contains("睡觉") {  // tr:keep 认用户说的话的中文关键词，L2 按语言另写
            return pick(Tr.list("chat.goodnight"), &rng)
        }
        if m.contains("早上好") || m.contains("早安") || (m.hasPrefix("早") && m.count <= 4 && !m.contains("早点")) {  // tr:keep 认用户说的话的中文关键词，L2 按语言另写
            return pick(Tr.list("chat.morning"), &rng)
        }
        if m.contains("谢") { return pick(Tr.list("chat.thanks"), &rng) }  // tr:keep 认用户说的话的中文关键词，L2 按语言另写
        if m.contains("累") || m.contains("烦") || m.contains("难受") {  // tr:keep 认用户说的话的中文关键词，L2 按语言另写
            return pick(Tr.list("chat.tired"), &rng)
        }
        if m.hasSuffix("吗") || m.hasSuffix("吗？") || m.hasSuffix("吗?") || m.hasSuffix("？") || m.hasSuffix("?") {  // tr:keep 认用户说的话的中文关键词，L2 按语言另写
            return pick(Tr.list("chat.question"), &rng)
        }
        return pick(lines(personality), &rng)
    }

    static func lines(_ p: PetPersonality) -> [String] { Tr.list("personality.\(p.rawValue).chat") }

    /// 英语：按整词认（不分大小写），「tonight」「this morning」不算晚安、早安
    enum English {
        static let goodnight = ["good night", "goodnight", "night night", "nighty night", "gn", "going to bed", "off to bed",
                                "heading to bed", "bedtime", "go to sleep", "going to sleep", "gotta sleep", "time to sleep", "nite"]
        static let morning = ["good morning", "goodmorning", "g'morning", "gm", "rise and shine"]
        /// 整句只有这几个词时也算早安（「morning!」）；「this morning」不算
        static let morningAlone = ["morning", "mornin", "morning all", "morning everyone"]
        static let thanks = ["thank", "thanks", "thank you", "thx", "ty", "tysm", "appreciate it", "cheers"]
        static let down = ["tired", "exhausted", "worn out", "stressed", "stressful", "annoyed", "frustrated", "fed up",
                           "sad", "upset", "rough day", "bad day", "long day", "ugh", "feel awful", "feel bad", "feel sick",
                           "burned out", "burnt out", "sleepy"]
        static let questionStarts = ["what", "why", "how", "when", "where", "who", "can", "could", "do", "does", "did",
                                     "is", "are", "should", "would", "will"]

        /// 小写、标点换成空格、首尾加空格：「Good night!!」→「 good night 」
        static func words(_ s: String) -> String {
            let cleaned = s.lowercased().map { $0.isLetter || $0.isNumber || $0 == "'" || $0 == "’" ? $0 : " " }
            return " " + String(cleaned).split(separator: " ").joined(separator: " ") + " "
        }

        static func has(_ w: String, _ list: [String]) -> Bool { list.contains { w.contains(" \($0) ") } }
    }

    /// 韩语：去掉空格后按片段认（「잘 자」「잘자」都算）。片段挑得长一点，免得「잘했어」「자료」误认成晚安
    enum Korean {
        static let goodnight = ["잘자", "자러", "잘게", "잘께", "자야겠", "자야지", "자야돼", "굿나잇", "굿밤", "좋은꿈",
                                "안녕히주무", "주무세요", "꿀잠", "이만잘", "먼저잘", "gn"]
        static let morning = ["좋은아침", "굿모닝", "모닝", "일어났", "기상", "잘잤", "안녕히주무셨"]
        static let thanks = ["고마", "고맙", "감사", "땡큐", "땡규", "thx", "ㄱㅅ", "ㄳ"]
        static let down = ["피곤", "힘들", "힘드", "지쳤", "지친", "지쳐", "졸려", "짜증", "빡쳐", "빡치", "열받", "우울",
                           "속상", "서러", "슬퍼", "슬프", "스트레스", "멘붕", "현타", "아프", "아파", "죽겠", "하기싫",
                           "ㅠㅠ", "ㅜㅜ", "퇴근하고싶", "야근"]
        static let questionEnds = ["까", "니", "냐", "나요", "가요", "까요", "죠", "어때", "뭐야", "뭐지", "왜"]

        /// 空格去掉、末尾的 ~ ㅋ ㅎ . ! 去掉
        static func squeezed(_ s: String) -> String {
            var t = s.lowercased().filter { !$0.isWhitespace }
            while let c = t.last, "~ㅋㅎ.!…".contains(c) { t.removeLast() }
            return t
        }
    }

    private static func korean(_ message: String, personality: PetPersonality, using rng: inout some RandomNumberGenerator) -> String {
        let m = Korean.squeezed(message)
        if Korean.goodnight.contains(where: m.contains) && !m.contains("잘잤") { return pick(Tr.list("chat.goodnight"), &rng) }
        if Korean.morning.contains(where: m.contains) { return pick(Tr.list("chat.morning"), &rng) }
        if Korean.thanks.contains(where: m.contains) { return pick(Tr.list("chat.thanks"), &rng) }
        if Korean.down.contains(where: m.contains) { return pick(Tr.list("chat.tired"), &rng) }
        if m.hasSuffix("?") || m.hasSuffix("？") || Korean.questionEnds.contains(where: m.hasSuffix) {   // tr:keep 认用户打的全角问号（不是给用户看的字）
            return pick(Tr.list("chat.question"), &rng)
        }
        return pick(lines(personality), &rng)
    }

    private static func english(_ message: String, personality: PetPersonality, using rng: inout some RandomNumberGenerator) -> String {
        let w = English.words(message)
        let trimmed = w.trimmingCharacters(in: .whitespaces)
        if English.has(w, English.goodnight) { return pick(Tr.list("chat.goodnight"), &rng) }
        if English.has(w, English.morning) || English.morningAlone.contains(trimmed) { return pick(Tr.list("chat.morning"), &rng) }
        if English.has(w, English.thanks) { return pick(Tr.list("chat.thanks"), &rng) }
        if English.has(w, English.down) { return pick(Tr.list("chat.tired"), &rng) }
        let first = trimmed.split(separator: " ").first.map(String.init) ?? ""
        if message.trimmingCharacters(in: .whitespacesAndNewlines).hasSuffix("?") || English.questionStarts.contains(first) {
            return pick(Tr.list("chat.question"), &rng)
        }
        return pick(lines(personality), &rng)
    }

    private static func pick(_ a: [String], _ rng: inout some RandomNumberGenerator) -> String {
        a[Int(rng.next() % UInt64(a.count))]
    }
}
