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
            out.insert(String(inner.split(whereSeparator: { $0 == "|" || $0 == ":" }).first ?? ""))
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
        for platform in ["mac", "windows"] {
            let base = Tr.load(language: Tr.base, platform: platform)
            for lang in Tr.available {
                let t = Tr.load(language: lang, platform: platform)
                #expect(t.problems.isEmpty && t.duplicates.isEmpty)
                #expect(Set(t.entries.keys) == Set(base.entries.keys))
                for key in t.fileOf.keys where key.contains("@") {
                    let parts = key.components(separatedBy: "@")
                    #expect(parts.count == 2 && ["mac", "windows"].contains(parts[1]))
                }
            }
        }
        for lang in Self.others {
            let t = Tr.load(language: lang)
            let extra = Set(t.entries.keys).subtracting(Self.base.entries.keys).sorted()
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

    @Test(arguments: ["mac", "windows"]) func samePlaceholders(_ platform: String) {
        for lang in Self.others {
            let t = Tr.load(language: lang, platform: platform)
            let base = Tr.load(language: Tr.base, platform: platform)
            for (k, lines) in t.entries {
                guard let zh = base.entries[k] else { continue }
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

    /// 韩语表里不能有汉字、中文标点（「中文」这个语言名字除外）；助词写法要对
    @Test func koreanHasNoChinese() throws {
        guard Tr.available.contains("ko") else { return }
        let ko = Tr.load(language: "ko")
        let pairs: Set<String> = ["이/가", "은/는", "을/를", "과/와", "아/야", "이랑/랑", "이에요/예요", "으로/로", "이나/나", "이라고/라고", "이라서/라서", "이면/면", "이야/야"]
        for (k, lines) in ko.entries where k != "language.name.zh-Hans" {
            for l in lines {
                let text = l.replacingOccurrences(of: #"\{[^{}]*\}"#, with: "", options: .regularExpression)
                #expect(!Self.hasHan(text), "ko \(k)：\(l)")
                for m in l.matches(of: #/\{[^{}:]+:([^{}]+)\}/#) {
                    #expect(pairs.contains(String(m.1)), "ko \(k)：助词写法 \(m.1) 认不出（应该是 이/가 这样：有收音/没收音）")
                }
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

@Suite struct JosaTests {
    @Test func hangulNames() {
        #expect(Tr.fill("{名字:이/가} 배고파", ["名字": "모찌"]) == "모찌가 배고파")
        #expect(Tr.fill("{名字:이/가} 배고파", ["名字": "사장님"]) == "사장님이 배고파")
        #expect(Tr.fill("{名字:은/는}", ["名字": "모찌"]) == "모찌는")
        #expect(Tr.fill("{名字:을/를}", ["名字": "곰"]) == "곰을")
        #expect(Tr.fill("{名字:과/와}", ["名字": "모찌"]) == "모찌와")
        #expect(Tr.fill("{名字:아/야}", ["名字": "민준"]) == "민준아")
        #expect(Tr.fill("{名字:아/야}", ["名字": "지우"]) == "지우야")
        #expect(Tr.fill("{名字:이에요/예요}", ["名字": "모찌"]) == "모찌예요")
    }

    @Test func rieulAndEuro() {
        #expect(Josa.pick("서울", "으로/로") == "로")    // ㄹ 收音也用 로
        #expect(Josa.pick("집", "으로/로") == "으로")
        #expect(Josa.pick("모찌", "으로/로") == "로")
        #expect(Josa.pick("서울", "이/가") == "이")
    }

    @Test func otherNames() {
        #expect(Josa.pick("Sam", "이/가") == "이")       // 샘
        #expect(Josa.pick("Mike", "이/가") == "가")      // 마이크
        #expect(Josa.pick("Bill", "으로/로") == "로")    // 빌
        #expect(Josa.pick("ytl", "은/는") == "은")
        #expect(Josa.pick("Dango", "은/는") == "는")
        #expect(Josa.pick("桌宠 2", "이/가") == "가")    // 2 = 이
        #expect(Josa.pick("No.3", "이/가") == "이")      // 3 = 삼
        #expect(Josa.pick("모찌!", "이/가") == "가")     // 末尾的标点不算
        #expect(Josa.pick("我的桌宠", "이/가") == "이(가)")   // 汉字认不出：两个都写
        #expect(Josa.pick("阿呆", "으로/로") == "(으)로")
        #expect(Josa.pick("", "을/를") == "을(를)")
    }

    @Test func pluralAndJosaTogether() {
        #expect(Tr.fill("{名字:이/가} {个数}개", ["名字": "모찌", "个数": "3"]) == "모찌가 3개")
        #expect(Tr.fill("{名字} {名字:이/가}", ["名字": "곰"]) == "곰 곰이")
    }
}

@Suite struct KoreanRulesTests {
    struct Fixed: RandomNumberGenerator { mutating func next() -> UInt64 { 0 } }

    @Test func koreanChatKeywords() {
        var r = Fixed()
        func kind(_ m: String) -> String {
            let reply = ChatFallback.reply(to: m, personality: .easygoing, language: "ko", using: &r)
            for k in ["chat.goodnight", "chat.morning", "chat.thanks", "chat.tired", "chat.question"] where Tr.list(k).contains(reply) { return k }
            return "personality"
        }
        // 这里只看规则挑中了哪一组（台词本身是哪种语言不要紧）
        #expect(kind("잘 자~") == "chat.goodnight")
        #expect(kind("나 이제 자러 갈게") == "chat.goodnight")
        #expect(kind("잘했어!") == "personality")
        #expect(kind("굿모닝ㅎㅎ") == "chat.morning")
        #expect(kind("잘 잤어?") == "chat.morning")
        #expect(kind("고마워!!") == "chat.thanks")
        #expect(kind("오늘 너무 피곤해ㅠㅠ") == "chat.tired")
        #expect(kind("밥 먹었니") == "chat.question")
        #expect(kind("배고파?") == "chat.question")
        #expect(kind("안녕") == "personality")
    }

    @Test func koreanNickname() {
        var r = Fixed()
        var p = PetPersona(); p.nickname = "사장님"
        #expect(PersonaFlavor.apply("너 오늘 피곤해 보여", p, language: "ko", using: &r) == "사장님, 너 오늘 피곤해 보여")
        #expect(PersonaFlavor.apply("너무 졸려…", p, language: "ko", using: &r) == "너무 졸려…")   // 「너무」不是「你」
        #expect(PersonaFlavor.maxLength("ko") == 40)
    }

    @Test func promptsFollowLanguage() {
        func sys(_ l: String) -> String { VoicePrompt.system(name: "x", personality: .easygoing, persona: PetPersona(), language: l) }
        #expect(sys("zh-Hans").contains("中文"))
        #expect(sys("en").contains("English"))
        #expect(sys("ko").contains("한국어"))
        for l in ["en", "ko"] {   // 别的语言的提示词里不能混中文（用户写的名字、人设除外）
            let text = sys(l) + LineBookPrompt.system(name: "x", personality: .lazy, persona: PetPersona(), language: l)
                + LineBookPrompt.request(details: true, language: l)
            let stripped = text.replacingOccurrences(of: #"\{[^{}]*\}"#, with: "", options: .regularExpression)
            #expect(!LanguageTests.hasHan(stripped), "\(l)：\(text)")
        }
        #expect(VoicePrompt.replyLimit("en") > VoicePrompt.replyLimit("zh-Hans"))
        #expect(LineBook.maxLength("ko") == 40)
    }

    @Test func lineBookOnlyInItsLanguage() {
        let now = Date()
        let zh = LineBook(lines: [:], createdAt: now, fingerprint: "x", author: "a", language: nil)
        let ko = LineBook(lines: [:], createdAt: now, fingerprint: "x", author: "a", language: "ko")
        #expect(zh.isUsable(now: now, language: "zh-Hans") && !zh.isUsable(now: now, language: "ko"))
        #expect(ko.isUsable(now: now, language: "ko") && !ko.isUsable(now: now, language: "en"))
        let old = try! JSONDecoder().decode(LineBook.self, from: Data(#"{"lines":{},"createdAt":0,"fingerprint":"x","author":"a"}"#.utf8))
        #expect(old.language == nil && old.isUsable(now: Date(timeIntervalSinceReferenceDate: 10), language: "zh-Hans"))
    }
}
