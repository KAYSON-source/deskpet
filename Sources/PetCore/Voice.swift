import Foundation

// 第 4 阶段「会说话」的纯规则：用哪个模型、多少钱、花了多少、发出去的文字长什么样。
// 真正发请求的在 PetVoice 模块；这里不碰网络、钥匙串，可以直接测试

// MARK: - 模型

/// 用谁的模型
package enum VoiceEngineKind: String, Codable, CaseIterable, Sendable {
    case apple       // Apple 本机模型：免费、不出电脑
    case claude      // Claude：用你自己的 API Key

    package var title: String {
        switch self {
        case .apple: return Tr.s("voice.engine.local")
        case .claude: return "Claude"
        }
    }
}

/// Claude 用哪一档
package enum ClaudeModel: String, Codable, CaseIterable, Sendable {
    case opus = "claude-opus-5-5"
    case sonnet = "claude-sonnet-5-5"
    case haiku = "claude-haiku-5-5"

    package var title: String {
        switch self {
        case .opus: return "Opus 5.5"
        case .sonnet: return "Sonnet 5.5"
        case .haiku: return "Haiku 5.5"
        }
    }

    package var blurb: String {
        switch self {
        case .opus: return Tr.s("model.opus.blurb")
        case .sonnet: return Tr.s("model.sonnet.blurb")
        case .haiku: return Tr.s("model.haiku.blurb")
        }
    }

    /// 每百万 token 的美元价格（Anthropic 官方 API，2026-11）。缓存写入按 5 分钟那档
    package var price: VoicePrice {
        switch self {
        case .opus: return VoicePrice(input: 4, output: 20, cacheRead: 0.20, cacheWrite: 5)
        case .sonnet: return VoicePrice(input: 2, output: 10, cacheRead: 0.10, cacheWrite: 2.5)
        case .haiku: return VoicePrice(input: 0.10, output: 0.50, cacheRead: 0.01, cacheWrite: 0.125)
        }
    }

    /// 被安全规则拒绝时服务器能不能自动换一个模型接着答（Haiku 没有这个）
    package var hasServerFallback: Bool { self != .haiku }
}

/// 一次请求用了多少 token
package struct VoiceUsage: Codable, Equatable, Sendable {
    package var input = 0, output = 0, cacheRead = 0, cacheWrite = 0
    package init(input: Int = 0, output: Int = 0, cacheRead: Int = 0, cacheWrite: Int = 0) {
        self.input = input; self.output = output; self.cacheRead = cacheRead; self.cacheWrite = cacheWrite
    }
    package static func + (a: VoiceUsage, b: VoiceUsage) -> VoiceUsage {
        VoiceUsage(input: a.input + b.input, output: a.output + b.output,
                   cacheRead: a.cacheRead + b.cacheRead, cacheWrite: a.cacheWrite + b.cacheWrite)
    }
}

/// 每百万 token 多少美元
package struct VoicePrice: Equatable, Sendable {
    package var input: Double, output: Double, cacheRead: Double, cacheWrite: Double

    /// 这次花了多少美元
    package func cost(_ u: VoiceUsage) -> Double {
        (Double(u.input) * input + Double(u.output) * output
         + Double(u.cacheRead) * cacheRead + Double(u.cacheWrite) * cacheWrite) / 1_000_000
    }
}

// MARK: - 设置

package struct VoiceSettings: Codable, Equatable, Sendable {
    /// 总开关（默认关：不打开一个字都不往外发）
    package var on = false
    package var engine = VoiceEngineKind.apple
    package var model = ClaudeModel.opus
    /// 每天最多花多少美元；nil = 不设上限
    package var dailyCap: Double? = 1.0
    /// 事件台词能不能带具体内容（文件名、会议标题）；默认不带
    package var shareDetails = false

    package init() {}

    /// 每天上限能选的几档
    package static let capChoices: [Double?] = [0.3, 1, 3, nil]

    private enum CodingKeys: String, CodingKey { case on, engine, model, dailyCap, shareDetails }

    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        on = try c.decodeIfPresent(Bool.self, forKey: .on) ?? false
        engine = (try? c.decodeIfPresent(VoiceEngineKind.self, forKey: .engine)) ?? .apple
        model = (try? c.decodeIfPresent(ClaudeModel.self, forKey: .model)) ?? .opus
        // 存成 -1 表示「不设上限」（nil 存不下来：decodeIfPresent 分不清没写和不设）
        let cap = try c.decodeIfPresent(Double.self, forKey: .dailyCap) ?? 1
        dailyCap = cap < 0 ? nil : cap
        shareDetails = try c.decodeIfPresent(Bool.self, forKey: .shareDetails) ?? false
    }

    package func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(on, forKey: .on)
        try c.encode(engine, forKey: .engine)
        try c.encode(model, forKey: .model)
        try c.encode(dailyCap ?? -1, forKey: .dailyCap)
        try c.encode(shareDetails, forKey: .shareDetails)
    }
}

/// 花了多少钱（只算 Claude；本机模型免费）。按天、按月记，跨天 / 跨月自己清零
package struct VoiceLedger: Codable, Equatable, Sendable {
    package private(set) var day = ""
    package private(set) var dayUSD = 0.0
    package private(set) var dayRequests = 0
    package private(set) var month = ""
    package private(set) var monthUSD = 0.0

    package init() {}

    package mutating func add(_ usd: Double, now: Date, calendar: Calendar = .current) {
        let (d, m) = Self.keys(now, calendar)
        if day != d { day = d; dayUSD = 0; dayRequests = 0 }
        if month != m { month = m; monthUSD = 0 }
        dayUSD += usd; monthUSD += usd; dayRequests += 1
    }

    package func today(now: Date, calendar: Calendar = .current) -> Double {
        day == Self.keys(now, calendar).day ? dayUSD : 0
    }

    /// 今天问了几次
    package func requestsToday(now: Date, calendar: Calendar = .current) -> Int {
        day == Self.keys(now, calendar).day ? dayRequests : 0
    }

    package func thisMonth(now: Date, calendar: Calendar = .current) -> Double {
        month == Self.keys(now, calendar).month ? monthUSD : 0
    }

    /// 今天花到上限了
    package func overCap(_ cap: Double?, now: Date, calendar: Calendar = .current) -> Bool {
        guard let cap else { return false }
        return today(now: now, calendar: calendar) >= cap
    }

    private static func keys(_ d: Date, _ c: Calendar) -> (day: String, month: String) {
        let x = c.dateComponents([.year, .month, .day], from: d)
        return ("\(x.year ?? 0)-\(x.month ?? 0)-\(x.day ?? 0)", "\(x.year ?? 0)-\(x.month ?? 0)")
    }

    /// 「$0.12」「不到 1 分钱」
    package static func money(_ usd: Double) -> String {
        if usd <= 0 { return "$0" }
        if usd < 0.01 { return Tr.s("voice.cost.underCent") }
        return String(format: "$%.2f", usd)
    }
}

// MARK: - 发出去的文字

/// 聊天里的一句
package struct VoiceTurn: Codable, Equatable, Sendable {
    package enum Who: String, Codable, Sendable { case you, pet }
    package var who: Who
    package var text: String
    package init(_ who: Who, _ text: String) { self.who = who; self.text = text }
}

/// 拼出发给模型的文字：人设放在最前面、不变（以后能用上缓存）；今天的小事、你说的话放在后面。
/// 只有文字：没有照片、没有文件名、没有会议标题（除非你在设置里打开了「带具体内容」，那也是 App 自己决定往 today 里放什么）
package enum VoicePrompt {
    /// 一次最多带几句聊天记录
    package static let historyLimit = 20
    /// 回答最长多少字（气泡放得下）。英语同样的意思字母多，按语言分开
    package static var replyLimit: Int { replyLimit(Tr.language) }
    package static func replyLimit(_ language: String) -> Int { language == "en" ? 120 : language == "ko" ? 50 : 40 }

    /// 用哪种语言说（L2、L3 先在中文提示词里加这一条；L4 再按语言整个重写）
    static func speakRule(_ language: String) -> String {
        switch language {   // tr:keep L4：给模型的提示词
        case "en": return "- 一律用英语口语回答（用户的界面是英语），像朋友发消息：一般一两句，不超过 \(replyLimit(language)) 个字母。"   // tr:keep L4：给模型的提示词
        case "ko": return "- 一律用韩语口语回答（用户的界面是韩语，用반말），像朋友发카톡：一般一两句，不超过 \(replyLimit(language)) 个字。"   // tr:keep L4：给模型的提示词
        default: return "- 用中文口语，像朋友发微信：一般一两句，不超过 \(replyLimit(language)) 个字。"   // tr:keep L4：给模型的提示词
        }
    }

    /// 聊天用：人设 + 说话规则
    package static func system(name: String, personality: PetPersonality, persona: PetPersona) -> String {
        Self.persona(name: name, personality: personality, persona: persona) + /* tr:keep L4：给模型的提示词 */ """

        说话规则：
        \(speakRule(Tr.language))
        - 只说话本身：不用 Markdown、列表、引号，不写动作说明。
        - 你是以朋友为原型的桌宠，不假装是朋友本人，不替朋友做承诺，不编朋友的私事。
        - 不知道的事就说不知道；不给医疗、法律、投资建议，只陪聊。
        - 用户心情不好时温和地陪着。
        """
    }

    /// 人设部分（聊天和写台词本共用）：名字、性格、关系、风格、口头禅、称呼、例句
    package static func persona(name: String, personality: PetPersonality, persona: PetPersona) -> String {
        let p = persona.cleaned()
        var s = /* tr:keep L4：给模型的提示词 */ """
        你是桌面宠物「\(name)」，住在用户的 Mac 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。
        性格：\(personality.title)（\(personality.blurb)）。
        """
        if !p.relationship.isEmpty { s += "\n你们的关系：\(p.relationship)。" }  // tr:keep L4：给模型的提示词
        if !p.style.isEmpty { s += "\n说话风格：\(p.style)" }  // tr:keep L4：给模型的提示词
        if !p.catchphrases.isEmpty {
            s += "\n口头禅：" + p.catchphrases.map { "「\($0)」" }.joined(separator: "、") + "（偶尔用，不要每句都用）。"  // tr:keep L4：给模型的提示词
        }
        s += p.nickname.isEmpty ? "\n称呼用户为「你」。" : "\n称呼用户为「\(p.nickname)」。"  // tr:keep L4：给模型的提示词
        if !p.examples.isEmpty {
            s += "\n这位朋友平时会这样说话（学语气，不要照抄）：\n" + p.examples.map { "- \($0)" }.joined(separator: "\n")  // tr:keep L4：给模型的提示词
        }
        return s
    }

    /// 聊天：最近的聊天记录 + 你这句（今天的小事放在你这句前面，只有次数）
    package static func chat(history: [VoiceTurn], message: String, today: [String]) -> [VoiceTurn] {
        // 一问一答交替：连着几句同一个人说的合成一句（你连着说了两句、它用内置台词回的不记）
        var turns: [VoiceTurn] = []
        for t in history.suffix(historyLimit) {
            if let last = turns.last, last.who == t.who { turns[turns.count - 1].text += "\n" + t.text } else { turns.append(t) }
        }
        // 第一句要是你说的：开头是它说的就去掉
        while turns.first?.who == .pet { turns.removeFirst() }
        var text = message
        // 上一句也是你说的（它没来得及回）：合成一句
        if turns.last?.who == .you, let last = turns.popLast() { text = last.text + "\n" + text }
        if !today.isEmpty { text = "（今天的小事：" + today.joined(separator: "；") + "）\n" + text }  // tr:keep L4：给模型的提示词
        turns.append(VoiceTurn(.you, text))
        return turns
    }

    /// 回答太长就截短（模型偶尔不听话），去掉首尾的引号、空白
    package static func tidy(_ reply: String) -> String {
        var s = reply.trimmingCharacters(in: .whitespacesAndNewlines)
        for (a, b) in [("「", "」"), ("“", "”"), ("\"", "\"")] where s.hasPrefix(a) && s.hasSuffix(b) && s.count > 2 {  // tr:keep 去掉模型回答外面的引号，不是给人看的
            s = String(s.dropFirst().dropLast())
        }
        s = s.replacingOccurrences(of: "\n", with: " ")
        if s.count > replyLimit * 2 { s = String(s.prefix(replyLimit * 2)) + "…" }
        return s
    }
}
