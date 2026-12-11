import Foundation
import Testing
@testable import PetCore

// 多语言（L2 起）：别的语言的文字表要和中文的对得上。
// 中文是「底」：键以中文为准；别的语言每个键都要有（缺了会退回英语、再退回中文，屏幕上就漏出别的语言）

@Suite struct LanguageTests {
    static let base = Tr.load(language: Tr.base)
    static var others: [String] { Tr.available.filter { $0 != Tr.base } }

    /// {名字}、{个数|pet|pets} 里的名字
    static func placeholders(_ s: String) -> Set<String> {
        var out = Set<String>()
        var rest = s[...]
        while let o = rest.firstIndex(of: "{"), let c = rest[o...].firstIndex(of: "}") {
            let inner = rest[rest.index(after: o)..<c]
            out.insert(String(inner.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).first ?? ""))
            rest = rest[rest.index(after: c)...]
        }
        return out
    }

    static func hasHan(_ s: String) -> Bool {
        s.unicodeScalars.contains { (0x4E00...0x9FFF).contains($0.value) || (0x3400...0x4DBF).contains($0.value)
            || (0x3000...0x303F).contains($0.value) || (0xFF01...0xFF5E).contains($0.value) }
    }
    static func hasHangul(_ s: String) -> Bool {
        s.unicodeScalars.contains { (0xAC00...0xD7AF).contains($0.value) || (0x1100...0x11FF).contains($0.value) || (0x3130...0x318F).contains($0.value) }
    }

    /// 代码额外给、中文用不到的空：键 → 名字
    static let extras: [String: Set<String>] = ["sensor.downloads.many": ["其余"], "sensor.calendar.many": ["其余"]]
    /// 别的语言可以不用的空：键 → 名字
    static let mayDrop: [String: Set<String>] = ["talk.claude.cap.option": ["人民币"],
                                                 "sensor.downloads.many": ["个数"], "sensor.calendar.many": ["个数"]]

    @Test func englishExists() { #expect(Tr.available.contains("en")) }

    @Test func otherLanguagesLoadCleanly() {
        for lang in Self.others {
            let t = Tr.load(language: lang)
            #expect(t.problems.isEmpty, "\(lang): \(t.problems)")
            #expect(t.duplicates.isEmpty, "\(lang): \(t.duplicates)")
            for (k, v) in t.entries { #expect(!v.isEmpty && v.allSatisfy { !$0.isEmpty }, "\(lang) \(k) 有空的") }
        }
    }

    @Test func noKeysThatChineseDoesNotHave() {
        for lang in Self.others {
            let t = Tr.load(language: lang)
            let extra = Set(t.fileOf.keys).subtracting(Self.base.fileOf.keys).sorted()
            #expect(extra.isEmpty, "\(lang) 多出来的键（中文里没有）：\(extra.prefix(20))")
        }
    }

    @Test func everyLanguageIsComplete() {
        for lang in Self.others {
            let t = Tr.load(language: lang)
            let missing = Set(Self.base.entries.keys).subtracting(t.entries.keys).sorted()
            #expect(missing.isEmpty, "\(lang) 还缺 \(missing.count) 句：\(missing.prefix(20))")
        }
    }

    @Test func samePlaceholders() {
        for lang in Self.others {
            let t = Tr.load(language: lang)
            for (k, lines) in t.entries {
                guard let zh = Self.base.entries[k] else { continue }
                let zhNames = zh.reduce(into: Set<String>()) { $0.formUnion(Self.placeholders($1)) }
                // 可以少用（英语不用显示人民币），不能用中文里没有的——除非代码专门为别的语言多给了（extras）
                let ok = zhNames.union(Self.extras[k] ?? [])
                for l in lines { #expect(Self.placeholders(l).isSubset(of: ok), "\(lang) \(k)：\(l) ↔ \(zh)") }
                if zh.count == 1 && lines.count == 1 {
                    let dropped = zhNames.subtracting(Self.placeholders(lines[0])).subtracting(Self.mayDrop[k] ?? [])
                    #expect(dropped.isEmpty, "\(lang) \(k) 漏了 \(dropped)：\(lines[0])")
                }
                #expect((zh.count == 1) == (lines.count == 1) || zh.count > 1, "\(lang) \(k)：中文是一句，这里变成一组了")
            }
        }
    }

    /// 英语表里不能有汉字、全角标点、韩文（「中文」「한국어」这两个语言名字除外）
    @Test func englishHasNoChineseOrKorean() {
        let en = Tr.load(language: "en")
        let allowed: Set<String> = ["language.name.zh-Hans", "language.name.ko"]
        for (k, lines) in en.entries where !allowed.contains(k) {
            for l in lines {
                let text = l.replacingOccurrences(of: #"\{[^{}]*\}"#, with: "", options: .regularExpression)   // {名字} 这样的空是代码，不算
                #expect(!Self.hasHan(text) && !Self.hasHangul(text), "en \(k)：\(l)")
            }
        }
    }

    /// 语言自己的名字在每种语言里都一样（菜单里看到的是这种语言自己的写法）
    @Test func languageNamesAreTheSameEverywhere() {
        for lang in Self.others {
            let t = Tr.load(language: lang)
            for code in Tr.all { #expect(t.entries["language.name.\(code)"] == Self.base.entries["language.name.\(code)"], "\(lang) \(code)") }
        }
    }

    @Test func pluralFill() {
        #expect(Tr.fill("{个数} {个数|pet|pets}", ["个数": "1"]) == "1 pet")
        #expect(Tr.fill("{个数} {个数|pet|pets}", ["个数": "3"]) == "3 pets")
        #expect(Tr.fill("{个数} {个数|pet|pets}", ["个数": "0"]) == "0 pets")
        #expect(Tr.fill("{个数|is|are} {个数} — {名字}", ["个数": "1", "名字": "Dango"]) == "is 1 — Dango")
        #expect(Tr.fill("{个数}只", ["个数": "1"]) == "1只")
    }

    @Test func resolveLanguage() {
        let all = ["zh-Hans", "ko", "en"]
        #expect(Tr.resolve(nil, preferred: ["zh-Hans-KR"], available: all, env: nil) == "zh-Hans")
        #expect(Tr.resolve(nil, preferred: ["zh-Hant-TW"], available: all, env: nil) == "zh-Hans")
        #expect(Tr.resolve(nil, preferred: ["ko-KR"], available: all, env: nil) == "ko")
        #expect(Tr.resolve(nil, preferred: ["ja-JP"], available: all, env: nil) == "en")
        #expect(Tr.resolve(nil, preferred: ["en-US"], available: all, env: nil) == "en")
        #expect(Tr.resolve(nil, preferred: ["ko-KR"], available: ["zh-Hans", "en"], env: nil) == "en")   // 韩语还没有时
        #expect(Tr.resolve("en", preferred: ["zh-Hans"], available: all, env: nil) == "en")
        #expect(Tr.resolve("fr", preferred: ["zh-Hans"], available: all, env: nil) == "zh-Hans")       // 认不出的设置 = 跟随系统
        #expect(Tr.resolve("zh-Hans", preferred: ["en"], available: all, env: "en") == "en")          // 自测用的环境变量最优先
    }

    @Test func settingsKeepLanguage() throws {
        var s = AppSettings()
        #expect(s.language == nil)
        s.language = "en"
        let d = try JSONEncoder().encode(s)
        #expect(try JSONDecoder().decode(AppSettings.self, from: d).language == "en")
        #expect(try JSONDecoder().decode(AppSettings.self, from: Data("{}".utf8)).language == nil)
    }
}

@Suite struct EnglishRulesTests {
    struct Fixed: RandomNumberGenerator { mutating func next() -> UInt64 { 0 } }   // Double.random 永远是 0：每次都加料

    @Test func englishChatKeywords() {
        var r = Fixed()
        func kind(_ m: String) -> String {
            let reply = ChatFallback.reply(to: m, personality: .easygoing, language: "en", using: &r)
            for k in ["chat.goodnight", "chat.morning", "chat.thanks", "chat.tired", "chat.question"] where Tr.list(k).contains(reply) { return k }
            return "personality"
        }
        #expect(kind("Good night!") == "chat.goodnight")
        #expect(kind("ok I'm going to bed") == "chat.goodnight")
        #expect(kind("see you tonight") == "personality")
        #expect(kind("Morning!") == "chat.morning")
        #expect(kind("good morning :)") == "chat.morning")
        #expect(kind("I was busy this morning") == "personality")
        #expect(kind("thanks buddy") == "chat.thanks")
        #expect(kind("Thank you!!") == "chat.thanks")
        #expect(kind("so tired today") == "chat.tired")
        #expect(kind("are you hungry") == "chat.question")
        #expect(kind("lunch?") == "chat.question")
        #expect(kind("hi there") == "personality")
    }

    @Test func englishNicknameAndCatchphrase() {
        var r = Fixed()
        var p = PetPersona(); p.nickname = "Sam"
        #expect(PersonaFlavor.apply("Your file’s here!", p, language: "en", using: &r) == "Your file’s here, Sam!")
        #expect(PersonaFlavor.apply("Missed you…", p, language: "en", using: &r) == "Missed you, Sam…")
        #expect(PersonaFlavor.apply("Snack time!", p, language: "en", using: &r) == "Snack time!")   // 没说到 you：不喊
        #expect(PersonaFlavor.addressed("hello", "Sam") == "hello, Sam")
        #expect(PersonaFlavor.maxLength("en") > PersonaFlavor.maxLength("zh-Hans"))
    }
}
