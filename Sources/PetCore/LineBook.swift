import Foundation

// 第 4 阶段 4.4「事件台词本」的纯规则：模型按人设给每只写一本台词（每种事几句），
// 平时发生事件时直接从里面挑——不慢、不花钱、没网也行。
// 台词本只描述「哪一类事」：文件名、会议标题这些具体内容不发给模型，要说的话用占位符，在本机填进去

// MARK: - 哪些事

/// 台词本里的一种事（对应大脑里会说话的那些电脑联动）
package enum LineKey: String, CaseIterable, Codable, Sendable {
    case busy, overheated, cooled
    case batteryLow, pluggedIn
    case gameOpened, meetingEnded
    case copiedBurst, screenshot
    case focusStarted, breakStarted
    case downloaded, meetingSoon
    case typedLong

    /// 告诉模型这是什么事
    /// 这种事是什么（写进请模型写台词本的那句话里）
    package func what(_ language: String = Tr.language) -> String { Tr.s("prompt.lineKey.\(rawValue)", language: language) }

    /// 这件事的台词能用哪些占位符
    package var placeholders: [LinePlaceholder] {
        switch self {
        case .batteryLow: return [.battery]
        case .gameOpened: return [.app]
        case .downloaded: return [.file]
        case .meetingSoon: return [.time, .meeting]
        default: return []
        }
    }
}

/// 台词里的占位符：在本机填进去，不发给模型
package enum LinePlaceholder: String, CaseIterable, Sendable {
    case time = "{时间}"          // 「10:30」；tr:keep 占位符本身：台词本里存的就是它（三种语言都用这个写法）
    case battery = "{电量}"       // 「20%」；tr:keep 占位符本身：台词本里存的就是它（三种语言都用这个写法）
    case app = "{App}"            // 游戏名
    case file = "{文件名}"  // tr:keep 占位符本身：台词本里存的就是它（三种语言都用这个写法）
    case meeting = "{会议}"       // 会议标题；tr:keep 占位符本身：台词本里存的就是它（三种语言都用这个写法）

    /// 算「具体内容」：设置里打开「台词里带具体内容」才能用
    package var isDetail: Bool { self == .app || self == .file || self == .meeting }

    /// 占位符代表什么（写进提示词）
    package func hint(_ language: String = Tr.language) -> String {
        let name: String
        switch self {
        case .time: name = "time"
        case .battery: name = "battery"
        case .app: name = "app"
        case .file: name = "file"
        case .meeting: name = "meeting"
        }
        return Tr.s("prompt.linePlaceholder.\(name)", language: language)
    }
}

// MARK: - 台词本

package struct LineBook: Codable, Equatable, Sendable {
    /// 事 → 几句台词（已经检查过）
    package var lines: [String: [String]]
    package var createdAt: Date
    /// 按什么人设写的（人设、名字、性格、能不能带具体内容变了就重写）
    package var fingerprint: String
    /// 谁写的（「Claude Opus 5.5」「Apple 本机模型」「假模型」）
    package var author: String

    /// 每种事最多留几句、一句最长多少字（气泡放得下）
    package static let maxPerKey = 6
    package static var maxLength: Int { maxLength(Tr.language) }
    package static func maxLength(_ language: String) -> Int { language == "en" ? 80 : language == "ko" ? 40 : 30 }
    /// 用哪种语言写的（nil = 中文，L2 之前写的都是中文）。和现在的界面语言不一样就不用，换语言后重写
    package var language: String?
    /// 写好多久以后该重写（3 天一本；人设变了马上重写）
    package static let refreshAfter: TimeInterval = 3 * 86_400
    /// 多久以后就不用了（重写一直失败时退回内置台词）
    package static let expireAfter: TimeInterval = 7 * 86_400
    /// 至少要有几种事有台词才算写成了
    package static let minKeys = 8

    package init(lines: [String: [String]], createdAt: Date, fingerprint: String, author: String,
                 language: String? = Tr.language == Tr.base ? nil : Tr.language) {
        self.lines = lines; self.createdAt = createdAt; self.fingerprint = fingerprint; self.author = author
        self.language = language
    }

    package var count: Int { lines.values.reduce(0) { $0 + $1.count } }

    package func needsRefresh(now: Date, fingerprint fp: String) -> Bool {
        fp != fingerprint || now.timeIntervalSince(createdAt) > Self.refreshAfter || now < createdAt
    }

    package func isUsable(now: Date, language: String = Tr.language) -> Bool {
        (self.language ?? Tr.base) == language
            && now.timeIntervalSince(createdAt) < Self.expireAfter && now >= createdAt.addingTimeInterval(-60)
    }

    /// 发生这件事时挑一句、填好占位符。没有能用的（没写这种事、要的值没有、不让带具体内容）就是 nil → 用内置台词。
    /// 同一次派出去的几只按 cue 错开；avoid = 上次说的那句，尽量不重样
    package func pick(_ key: LineKey, cue: Cue, values: [LinePlaceholder: String], details: Bool,
                      avoid: String? = nil) -> String? {
        let usable = (lines[key.rawValue] ?? []).filter { line in
            Self.placeholders(in: line).allSatisfy { p in values[p] != nil && (details || !p.isDetail) }
        }
        guard !usable.isEmpty else { return nil }
        var i = (cue.seed + cue.index) % usable.count
        if usable.count > 1, Self.fill(usable[i], values) == avoid { i = (i + 1) % usable.count }
        return Self.fill(usable[i], values)
    }

    package static func fill(_ line: String, _ values: [LinePlaceholder: String]) -> String {
        values.reduce(line) { $0.replacingOccurrences(of: $1.key.rawValue, with: $1.value) }
    }

    static func placeholders(in line: String) -> [LinePlaceholder] {
        LinePlaceholder.allCases.filter { line.contains($0.rawValue) }
    }

    // MARK: 读模型写的

    /// 读模型的回答（JSON：事 → 一组台词）。前后有别的字也能找出来；不合格的句子丢掉。
    /// 写成的种类太少就是 nil
    package static func parse(_ text: String, details: Bool) -> [String: [String]]? {
        guard let start = text.firstIndex(of: "{"), let end = text.lastIndex(of: "}"), start < end,
              let obj = try? JSONSerialization.jsonObject(with: Data(text[start...end].utf8)) as? [String: Any]
        else { return nil }
        var out: [String: [String]] = [:]
        for key in LineKey.allCases {
            guard let raw = obj[key.rawValue] as? [Any] else { continue }
            var seen = Set<String>()
            let good = raw.compactMap { ($0 as? String).flatMap { clean($0, key: key, details: details) } }
                .filter { seen.insert($0).inserted }
            if !good.isEmpty { out[key.rawValue] = Array(good.prefix(maxPerKey)) }
        }
        return out.count >= minKeys ? out : nil
    }

    /// 一句台词合不合格：去引号空白；一行、不太长不太短；只用这件事允许的占位符（具体内容的要设置里打开）；
    /// 不能有别的 {…}、Markdown
    package static func clean(_ raw: String, key: LineKey, details: Bool) -> String? {
        var s = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        for (a, b) in [("「", "」"), ("“", "”"), ("\"", "\"")] where s.hasPrefix(a) && s.hasSuffix(b) && s.count > 2 {  // tr:keep 去掉模型回答外面的引号，不是给人看的
            s = String(s.dropFirst().dropLast()).trimmingCharacters(in: .whitespaces)
        }
        guard s.count >= 2, s.count <= maxLength, !s.contains("\n") else { return nil }
        guard !s.contains("**"), !s.hasPrefix("-"), !s.hasPrefix("#") else { return nil }
        var rest = s
        for p in placeholders(in: s) {
            guard key.placeholders.contains(p), details || !p.isDetail else { return nil }
            rest = rest.replacingOccurrences(of: p.rawValue, with: "")
        }
        guard !rest.contains("{"), !rest.contains("}") else { return nil }
        return s
    }

    /// 人设的「指纹」：这些变了就该重写
    package static func fingerprint(name: String, personality: PetPersonality, persona: PetPersona, details: Bool) -> String {
        let p = persona.cleaned()
        let text = [name, personality.rawValue, p.nickname, p.catchphrases.joined(separator: "|"), p.style, p.relationship,
                    p.examples.joined(separator: "|"), details ? "1" : "0"].joined(separator: "\u{1F}")
            + (Tr.language == Tr.base ? "" : "\u{1F}" + Tr.language)   // 换了语言要重写（中文的和以前一样）
        var h: UInt64 = 0xcbf29ce484222325           // FNV-1a
        for b in text.utf8 { h = (h ^ UInt64(b)) &* 0x100000001b3 }
        return String(h, radix: 16)
    }
}

// MARK: - 让模型写

package enum LineBookPrompt {
    /// 写台词本用的 system：人设 + 写台词的规则（不用聊天的「一两句话、不写列表」，那会让它写得太少、不肯写 JSON）
    package static func system(name: String, personality: PetPersonality, persona: PetPersona,
                               language: String = Tr.language) -> String {
        let rules = Tr.list("prompt.book.rules", ["字数": "\(LineBook.maxLength(language))"], language: language)
        return VoicePrompt.persona(name: name, personality: personality, persona: persona, language: language)
            + "\n" + Tr.s("prompt.book.intro", language: language)
            + "\n" + Tr.s("prompt.book.rules.title", language: language) + "\n" + VoicePrompt.bullets(rules)
    }

    /// 请模型写台词本的那句话（只描述事的类型，没有任何具体文件名、会议名）
    package static func request(details: Bool, language: String = Tr.language) -> String {
        var s = Tr.s("prompt.book.request", ["字数": "\(LineBook.maxLength(language))"], language: language) + "\n"
        for k in LineKey.allCases {
            s += Tr.s("prompt.book.item", ["键": k.rawValue, "说明": k.what(language)], language: language)
            let ps = k.placeholders.filter { details || !$0.isDetail }
            if !ps.isEmpty {
                let list = ps.map { Tr.s("prompt.book.placeholder", ["占位符": $0.rawValue, "说明": $0.hint(language)], language: language) }
                    .joined(separator: Tr.s("prompt.book.placeholder.separator", language: language))
                s += Tr.s("prompt.book.placeholders", ["占位符": list], language: language)
            }
            s += "\n"
        }
        s += "\n" + Tr.s("prompt.book.onlyPlaceholders", language: language)
        s += "\n" + Tr.s("prompt.book.json", language: language)
        return s
    }

    /// Claude 结构化输出用的 JSON Schema（每种事一个字符串数组）
    package static var schema: String {
        let props = LineKey.allCases.map { "\"\($0.rawValue)\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}}" }
        let req = LineKey.allCases.map { "\"\($0.rawValue)\"" }
        return "{\"type\":\"object\",\"properties\":{\(props.joined(separator: ","))},\"required\":[\(req.joined(separator: ","))],\"additionalProperties\":false}"
    }
}
