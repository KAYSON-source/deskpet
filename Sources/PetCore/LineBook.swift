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
    package var what: String {
        switch self {
        case .busy: return "电脑一直很忙，开始发热"  // tr:keep L4：给模型的提示词
        case .overheated: return "电脑热得厉害，你热得趴下了"  // tr:keep L4：给模型的提示词
        case .cooled: return "电脑凉快下来了"  // tr:keep L4：给模型的提示词
        case .batteryLow: return "笔记本快没电了"  // tr:keep L4：给模型的提示词
        case .pluggedIn: return "快没电时用户插上了电源"  // tr:keep L4：给模型的提示词
        case .gameOpened: return "用户打开了一个游戏"  // tr:keep L4：给模型的提示词
        case .meetingEnded: return "用户开完视频会议"  // tr:keep L4：给模型的提示词
        case .copiedBurst: return "用户短时间里复制了很多次东西"  // tr:keep L4：给模型的提示词
        case .screenshot: return "用户截了一张屏幕截图"  // tr:keep L4：给模型的提示词
        case .focusStarted: return "番茄钟开始，你陪用户一起专注（你在旁边看书）"  // tr:keep L4：给模型的提示词
        case .breakStarted: return "番茄钟专注结束，该休息了"  // tr:keep L4：给模型的提示词
        case .downloaded: return "用户下载好了一个文件，你帮忙取过来"  // tr:keep L4：给模型的提示词
        case .meetingSoon: return "几分钟后用户有个会，你举牌提醒"  // tr:keep L4：给模型的提示词
        case .typedLong: return "用户一口气打字打了很久"  // tr:keep L4：给模型的提示词
        }
    }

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
    case time = "{时间}"          // 「10:30」；tr:keep 占位符本身（台词本里存的就是它，也写进提示词），L4 再看
    case battery = "{电量}"       // 「20%」；tr:keep 占位符本身（台词本里存的就是它，也写进提示词），L4 再看
    case app = "{App}"            // 游戏名
    case file = "{文件名}"  // tr:keep 占位符本身（台词本里存的就是它，也写进提示词），L4 再看
    case meeting = "{会议}"       // 会议标题；tr:keep 占位符本身（台词本里存的就是它，也写进提示词），L4 再看

    /// 算「具体内容」：设置里打开「台词里带具体内容」才能用
    package var isDetail: Bool { self == .app || self == .file || self == .meeting }

    package var hint: String {
        switch self {
        case .time: return "几点开会，比如 10:30"  // tr:keep L4：给模型的提示词
        case .battery: return "剩多少电，比如 20%"  // tr:keep L4：给模型的提示词
        case .app: return "游戏的名字"  // tr:keep L4：给模型的提示词
        case .file: return "文件名"  // tr:keep L4：给模型的提示词
        case .meeting: return "会议的标题"  // tr:keep L4：给模型的提示词
        }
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
    /// 台词用哪种语言写（L4 再按语言整个重写提示词）
    static var lineLanguage: String {
        switch Tr.language {   // tr:keep L4：给模型的提示词
        case "en": return "一律用英语口语写（用户的界面是英语）"   // tr:keep L4：给模型的提示词
        case "ko": return "一律用韩语口语写（用户的界面是韩语，用반말）"   // tr:keep L4：给模型的提示词
        default: return "中文口语"   // tr:keep L4：给模型的提示词
        }
    }

    /// 写台词本用的 system：人设 + 写台词的规则（不用聊天的「一两句话、不写列表」，那会让它写得太少、不肯写 JSON）
    package static func system(name: String, personality: PetPersonality, persona: PetPersona) -> String {
        VoicePrompt.persona(name: name, personality: personality, persona: persona) + /* tr:keep L4：给模型的提示词 */ """

        这次不是聊天：是给你自己写一本台词，电脑上发生某件事时，你会从里面挑一句说出来。
        写台词的规则：
        - 每句都是你会说的一句话：\(Self.lineLanguage)，像朋友随口说的，不超过 \(LineBook.maxLength) 个\(Tr.language == "en" ? "字母" : "字")，不写动作说明。
        - 你是以朋友为原型的桌宠，不假装是朋友本人，不编朋友的私事。
        - 按要求只回答 JSON，JSON 前后不写别的。
        """
    }

    /// 请模型写台词本的那句话（只描述事的类型，没有任何具体文件名、会议名）
    package static func request(details: Bool) -> String {
        var s = /* tr:keep L4：给模型的提示词 */ """
        请按你的人设，给下面每一种事写 4 到 5 句你会说的话。像朋友随口说的，\(Self.lineLanguage)，每句不超过 \(LineBook.maxLength) 个\(Tr.language == "en" ? "字母" : "字")，不要编号、不要引号、不要动作说明。
        同一种事的几句要有变化；口头禅偶尔用，不要每句都用。

        """
        for k in LineKey.allCases {
            s += "- \(k.rawValue)：\(k.what)"  // tr:keep L4：给模型的提示词
            let ps = k.placeholders.filter { details || !$0.isDetail }
            if !ps.isEmpty {
                s += "（可以用 " + ps.map { "\($0.rawValue) 代表\($0.hint)" }.joined(separator: "，") + "，程序会填进去；也可以不用）"  // tr:keep L4：给模型的提示词
            }
            s += "\n"
        }
        s += "\n只用上面写出来的占位符，不要自己编别的花括号。"  // tr:keep L4：给模型的提示词
        s += "\n用 JSON 回答：键是上面的英文名，值是台词数组。"  // tr:keep L4：给模型的提示词
        return s
    }

    /// Claude 结构化输出用的 JSON Schema（每种事一个字符串数组）
    package static var schema: String {
        let props = LineKey.allCases.map { "\"\($0.rawValue)\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}}" }
        let req = LineKey.allCases.map { "\"\($0.rawValue)\"" }
        return "{\"type\":\"object\",\"properties\":{\(props.joined(separator: ","))},\"required\":[\(req.joined(separator: ","))],\"additionalProperties\":false}"
    }
}
