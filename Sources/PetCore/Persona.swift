import Foundation

// 人设：让桌宠说话像那个朋友。口头禅、怎么称呼你不开 AI 也会用（混进现有台词里）；
// 说话风格、你们的关系、例句留给第 4 阶段的模型模仿语气

package struct PetPersona: Codable, Equatable, Sendable {
    /// 怎么称呼你（「老板」「宝」「小王」）；空 = 就说「你」
    package var nickname: String
    /// 口头禅（几句短的）
    package var catchphrases: [String]
    /// 说话风格（一段话）
    package var style: String
    /// 你们是什么关系
    package var relationship: String
    /// 他会说的几句话（给模型模仿语气）
    package var examples: [String]

    package init(nickname: String = "", catchphrases: [String] = [], style: String = "", relationship: String = "",
                 examples: [String] = []) {
        self.nickname = nickname; self.catchphrases = catchphrases; self.style = style
        self.relationship = relationship; self.examples = examples
    }

    // 长度上限（气泡放得下、给模型的人设不至于太长）
    package static let maxNickname = 8
    package static let maxCatchphrases = 6, maxCatchphrase = 14
    package static let maxStyle = 200, maxRelationship = 100
    package static let maxExamples = 6, maxExample = 40

    package var isEmpty: Bool { cleaned() == PetPersona() }

    /// 去掉首尾空白、空的条目、重复的，截到上限
    package func cleaned() -> PetPersona {
        func trim(_ s: String, _ n: Int) -> String {
            String(s.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "\n", with: " ").prefix(n))
        }
        func list(_ a: [String], _ count: Int, _ n: Int) -> [String] {
            var seen = Set<String>(), out: [String] = []
            for s in a.map({ trim($0, n) }) where !s.isEmpty && !seen.contains(s) {
                seen.insert(s); out.append(s)
                if out.count == count { break }
            }
            return out
        }
        return PetPersona(nickname: trim(nickname, Self.maxNickname),
                          catchphrases: list(catchphrases, Self.maxCatchphrases, Self.maxCatchphrase),
                          style: String(style.trimmingCharacters(in: .whitespacesAndNewlines).prefix(Self.maxStyle)),
                          relationship: trim(relationship, Self.maxRelationship),
                          examples: list(examples, Self.maxExamples, Self.maxExample))
    }

    /// 一行一句的文字 ↔ 列表（编辑框用）
    package static func lines(_ text: String) -> [String] {
        text.split(whereSeparator: \.isNewline).map(String.init)
    }
}

/// 把人设混进现有台词（纯规则，可测试）：
/// - 称呼：台词里有「你」时，有时把第一个「你」换成称呼（「你的文件到啦」→「老板的文件到啦」）
/// - 口头禅：有时在句尾加一句口头禅（「凉快了~ 绝了」）
/// 动作描写「(发呆)」、打呼噜、太长的句子不动
package enum PersonaFlavor {
    package static let nicknameChance = 0.4
    package static let catchphraseChance = 0.2
    /// 加上口头禅后最多多长（气泡别太宽）。英语同样的意思字母多，放宽一些
    package static var maxLength: Int { maxLength(Tr.language) }
    package static func maxLength(_ language: String) -> Int { language == "en" ? 60 : language == "ko" ? 40 : 30 }

    package static func apply<R: RandomNumberGenerator>(_ line: String, _ p: PetPersona, language: String = Tr.language,
                                                        using rng: inout R) -> String {
        guard !p.nickname.isEmpty || !p.catchphrases.isEmpty, canFlavor(line) else { return line }
        var out = line
        if language == "en" {
            // 英语：句子里说到 you 时，有时在句末喊一声称呼（「Your file’s here!」→「Your file’s here, Sam!」）
            if !p.nickname.isEmpty, !out.contains(p.nickname), ChatFallback.English.has(ChatFallback.English.words(out), ["you", "your", "you're", "you’re", "you'll", "you’ll"]),
               Double.random(in: 0..<1, using: &rng) < nicknameChance {
                out = addressed(out, p.nickname)
            }
        } else if language == "ko" {
            // 韩语：说到「你」（너、네가、니가、당신）时，有时在句首叫一声（「사장님, 너 오늘 피곤해 보여」）。
            // 不换 너：助词会跟着变（너는 → 사장님은）；也不自动加 아/야：称呼常是 사장님、자기 这种
            if !p.nickname.isEmpty, !out.contains(p.nickname),
               out.contains(#/너(?!무)|네가|니가|당신/#),
               Double.random(in: 0..<1, using: &rng) < nicknameChance {
                out = p.nickname + ", " + out
            }
        } else if !p.nickname.isEmpty, let r = out.range(of: "你"), !out.contains(p.nickname),  // tr:keep 中文台词里换称呼的规则（找「你」），L2 按语言另写
           !out[r.upperBound...].hasPrefix("们"), Double.random(in: 0..<1, using: &rng) < nicknameChance {  // tr:keep 同上（「你们」不换）
            out.replaceSubrange(r, with: p.nickname)
        }
        if let c = p.catchphrases.randomElement(using: &rng), !out.contains(c),
           Double.random(in: 0..<1, using: &rng) < catchphraseChance, out.count + 1 + c.count <= maxLength(language) {
            out += " " + c
        }
        return out
    }

    /// 英语：句末喊一声称呼，标点留在最后（「See you soon!」→「See you soon, Sam!」）
    static func addressed(_ line: String, _ name: String) -> String {
        var body = line, tail = ""
        while let c = body.last, "!?.~…".contains(c) { tail = String(c) + tail; body.removeLast() }
        return body + ", " + name + tail
    }

    /// 试听用的一句：一定带上称呼和口头禅（有的话）
    package static func sample(_ p: PetPersona, personality: PetPersonality) -> String {
        var s = personality.sample
        if !p.nickname.isEmpty { s = Tr.s("pet.persona.sampleWithNickname", ["称呼": p.nickname, "台词": s]) }
        if let c = p.catchphrases.first { s += " " + c }
        return s
    }

    /// 能不能加料：动作描写、打呼噜、只有一两个字的不动
    package static func canFlavor(_ line: String) -> Bool {
        let s = line.trimmingCharacters(in: .whitespaces)
        guard s.count >= 2, let first = s.first else { return false }
        if first == "(" || first == "（" || first == "…" { return false }  // tr:keep 认动作描写的括号，不是给人看的
        if s.lowercased().contains("zz") { return false }
        return true
    }
}
