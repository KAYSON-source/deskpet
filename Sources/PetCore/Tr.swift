import Foundation

// 文字表：给用户看的文字都在仓库根目录的 text/<语言>/*.json 里，Mac 和 Windows 读同一份（多语言计划 L1）。
// 代码里只写键：Tr.s("settings.general.title")、Tr.list("personality.easygoing.idle", ["名字": name])。
//
// 文件格式（text/README.md 里有完整说明）：
//   一个键对应一句话（字符串）或一组台词（数组，顺序不能乱改：同一个随机种子挑第几句，Mac 和 Windows 要一样）
//   {名字} 这样的花括号是程序填进去的空
//   「键@mac」「键@windows」：只在这个平台上用的说法，盖过不带后缀的那一句（比如 废纸篓 / 回收站）
//   「说明」「version」和 _ 开头的键不是文字，读的时候跳过
//
// 找文字表的地方（按顺序）：环境变量 TUFTY_TEXT_DIR → App 包里的 Contents/Resources/text → 源代码旁边的仓库 text/（swift build、swift test 时）

package enum Tr {
    /// 这一份是哪个平台：读「键@mac」
    package static let platform = "mac"
    /// 文字表的「底」：别的语言缺了哪句，最后从这里拿
    package static let base = "zh-Hans"
    /// 能选的语言（文字表里有这个文件夹才真的能用，见 available）
    package static let all = ["zh-Hans", "ko", "en"]

    /// 现在用的语言。App 一启动先按设置调 use(_:)，之后不再变（换语言要重开）
    package static var language: String {
        lock.lock(); defer { lock.unlock() }
        if let c = chosen { return c }
        let c = resolve(nil); chosen = c
        return c
    }

    /// 现在的语言对应的 Locale（日期、数字的格式跟着它）
    package static var locale: Locale { Locale(identifier: language) }

    /// 文字表里真的有的语言
    package static var available: [String] {
        guard let root = folder else { return [base] }
        return all.filter { FileManager.default.fileExists(atPath: root.appendingPathComponent($0).path) }
    }

    /// 设置里选的语言 → 真正用的语言。
    /// 顺序：环境变量 TUFTY_LANG（自测用）→ 设置里选的 → 系统语言（中文 → 中文，韩语 → 韩语，其余 → 英语）。
    /// 选的语言文字表里没有，就当跟随系统
    package static func resolve(_ setting: String?, preferred: [String] = Locale.preferredLanguages,
                                available: [String] = Tr.available,
                                env: String? = ProcessInfo.processInfo.environment["TUFTY_LANG"]) -> String {
        for want in [env, setting] {
            if let w = want, available.contains(w) { return w }
        }
        let first = (preferred.first ?? "").lowercased()
        let sys = first.hasPrefix("zh") ? "zh-Hans" : first.hasPrefix("ko") ? "ko" : "en"
        if available.contains(sys) { return sys }
        return available.contains("en") ? "en" : base
    }

    /// 定下这次用哪种语言（App 启动时、测试里）。setting：设置里存的（nil / "" = 跟随系统）
    package static func use(_ setting: String?) {
        let lang = resolve(setting?.isEmpty == true ? nil : setting)
        lock.lock(); chosen = lang; current = nil; lock.unlock()
    }

    /// 文字表所在的文件夹（下面一层是语言）
    package static let folder: URL? = {
        let fm = FileManager.default
        if let env = ProcessInfo.processInfo.environment["TUFTY_TEXT_DIR"], !env.isEmpty {
            return URL(fileURLWithPath: env)
        }
        if let r = Bundle.main.resourceURL?.appendingPathComponent("text"), fm.fileExists(atPath: r.path) {
            return r
        }
        // Sources/PetCore/Tr.swift → 仓库根目录/text
        let repo = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("text")
        return fm.fileExists(atPath: repo.path) ? repo : nil
    }()

    /// 读出来的一种语言
    package struct Table: Sendable {
        package var entries: [String: [String]] = [:]
        /// 同一个键在两个文件（或同一个文件）里出现了两次：file: key
        package var duplicates: [String] = []
        /// 读不了的文件、格式不对的项
        package var problems: [String] = []
        /// 键来自哪个文件（测试、报错用）
        package var fileOf: [String: String] = [:]
    }

    /// 读一种语言的全部文件。platform：用哪个平台的「@」说法
    package static func load(language: String, platform: String = Tr.platform, from root: URL? = Tr.folder) -> Table {
        var t = Table()
        guard let root else { t.problems.append("找不到文字表文件夹 text/"); return t }   // tr:keep 文字表自己的报错（给开发看）
        let dir = root.appendingPathComponent(language)
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? [])
            .filter { $0.hasSuffix(".json") }.sorted()
        if files.isEmpty { t.problems.append("\(language)/ 里没有 .json 文件") }   // tr:keep 文字表自己的报错（给开发看）
        var overrides: [String: [String]] = [:]
        for f in files {
            let url = dir.appendingPathComponent(f)
            guard let data = try? Data(contentsOf: url),
                  let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                t.problems.append("\(f)：不是一个 JSON 对象"); continue   // tr:keep 文字表自己的报错（给开发看）
            }
            for (key, value) in obj {
                if key == "说明" || key == "version" || key.hasPrefix("_") { continue }   // tr:keep 文字表自己的报错（给开发看）
                let lines: [String]
                if let s = value as? String { lines = [s] }
                else if let a = value as? [String] { lines = a }
                else { t.problems.append("\(f)：「\(key)」不是一句话也不是一组"); continue }   // tr:keep 文字表自己的报错（给开发看）
                if let at = key.firstIndex(of: "@") {
                    let base = String(key[..<at]), p = String(key[key.index(after: at)...])
                    if p == platform { overrides[base] = lines }
                    if t.fileOf[key] != nil { t.duplicates.append("\(f): \(key)") }
                    t.fileOf[key] = f
                    continue
                }
                if t.fileOf[key] != nil { t.duplicates.append("\(f): \(key)（\(t.fileOf[key]!) 里也有）") }   // tr:keep 文字表自己的报错（给开发看）
                t.fileOf[key] = f
                t.entries[key] = lines
            }
            // 同一个文件里重复的键 JSONSerialization 会悄悄留下最后一个：按原文再数一遍
            if let text = String(data: data, encoding: .utf8) {
                var seen = Set<String>()
                for k in topLevelKeys(text) where !seen.insert(k).inserted {
                    t.duplicates.append("\(f): \(k)（同一个文件里出现两次）")   // tr:keep 文字表自己的报错（给开发看）
                }
            }
        }
        for (k, v) in overrides {
            if t.entries[k] == nil { t.problems.append("「\(k)@\(platform)」没有对应的「\(k)」") }   // tr:keep 文字表自己的报错（给开发看）
            t.entries[k] = v
        }
        return t
    }

    /// JSON 文本里第一层的键（按出现顺序；只用来查重复）
    package static func topLevelKeys(_ text: String) -> [String] {
        var keys: [String] = []
        var depth = 0, i = text.startIndex
        var expectKey = false
        while i < text.endIndex {
            let c = text[i]
            if c == "{" || c == "[" {
                depth += 1; if depth == 1 && c == "{" { expectKey = true }
            } else if c == "}" || c == "]" {
                depth -= 1
            } else if c == "," && depth == 1 {
                expectKey = true
            } else if c == "\"" {
                var j = text.index(after: i), s = ""
                while j < text.endIndex && text[j] != "\"" {
                    if text[j] == "\\" { s.append(text[j]); j = text.index(after: j) }
                    if j < text.endIndex { s.append(text[j]); j = text.index(after: j) }
                }
                if depth == 1 && expectKey { keys.append(s); expectKey = false }
                i = j
            }
            if i < text.endIndex { i = text.index(after: i) }
        }
        return keys
    }

    private static let lock = NSLock()
    nonisolated(unsafe) private static var current: Table?
    /// 底（中文）：现在的语言缺的句子从这里拿（顺序：现在的语言 → 英语 → 中文）
    nonisolated(unsafe) private static var fallbacks: [Table] = []
    nonisolated(unsafe) private static var chosen: String?
    nonisolated(unsafe) private static var missingKeys = Set<String>()

    private static var table: Table {
        let lang = language
        lock.lock(); defer { lock.unlock() }
        if let t = current { return t }
        let t = load(language: lang)
        current = t
        fallbacks = (lang == "en" || lang == base ? [] : [load(language: "en")]) + (lang == base ? [] : [load(language: base)])
        return t
    }

    private static func lines(_ key: String) -> [String]? {
        let t = table
        if let l = t.entries[key] { return l }
        lock.lock(); let fb = fallbacks; lock.unlock()
        for f in fb { if let l = f.entries[key] { noteMissing("\(key)（\(language) 里没有）"); return l } }   // tr:keep 文字表自己的报错（给开发看）
        return nil
    }

    /// 问过、但文字表里没有的键（测试用；正常情况下永远是空的）
    package static var missing: Set<String> {
        lock.lock(); defer { lock.unlock() }
        return missingKeys
    }

    private static func noteMissing(_ key: String) {
        lock.lock(); missingKeys.insert(key); lock.unlock()
    }

    /// 文字表里有没有这个键
    package static func has(_ key: String) -> Bool { lines(key) != nil }

    /// 指定语言的一句、一组（给模型的提示词按语言取，测试里也用）。缺了按 这种语言 → 英语 → 中文 找
    nonisolated(unsafe) private static var byLanguage: [String: Table] = [:]
    private static func lines(_ key: String, language: String) -> [String]? {
        if language == Self.language { return lines(key) }
        var order = [language]
        if language != "en" && language != base { order.append("en") }
        if language != base { order.append(base) }
        for l in order {
            lock.lock()
            let t = byLanguage[l] ?? load(language: l)
            byLanguage[l] = t
            lock.unlock()
            if let v = t.entries[key] { return v }
        }
        return nil
    }

    package static func list(_ key: String, _ fill: [String: String] = [:], language: String) -> [String] {
        guard let lines = lines(key, language: language) else { noteMissing(key); return ["⟦\(key)⟧"] }
        return fill.isEmpty ? lines : lines.map { Self.fill($0, fill) }
    }

    package static func s(_ key: String, _ fill: [String: String] = [:], language: String) -> String {
        list(key, fill, language: language).first ?? "⟦\(key)⟧"
    }

    /// 一组台词。fill：花括号里的空填什么，比如 ["名字": "阿呆"] 把 {名字} 换掉
    package static func list(_ key: String, _ fill: [String: String] = [:]) -> [String] {
        guard let lines = lines(key) else {
            noteMissing(key)
            return ["⟦\(key)⟧"]
        }
        return fill.isEmpty ? lines : lines.map { Self.fill($0, fill) }
    }

    /// 一句话
    package static func s(_ key: String, _ fill: [String: String] = [:]) -> String {
        let lines = list(key, fill)
        if lines.count != 1 { noteMissing("\(key)（是一组，不是一句）") }   // tr:keep 文字表自己的报错（给开发看）
        return lines.first ?? "⟦\(key)⟧"
    }

    /// 填空。除了 {名字}，还认：
    /// - 单复数 {个数|pet|pets}：填进来的数是 1 用前一个，否则用后一个（英语）
    /// - 韩语助词 {名字:이/가}：名字后面接按收音选的助词（见 Josa）
    package static func fill(_ line: String, _ fill: [String: String]) -> String {
        var out = line
        if out.contains("|") {
            for (name, value) in fill {
                let one = Double(value.replacingOccurrences(of: ",", with: "")) == 1
                while let open = out.range(of: "{\(name)|") {
                    guard let close = out.range(of: "}", range: open.upperBound..<out.endIndex) else { break }
                    let forms = out[open.upperBound..<close.lowerBound].split(separator: "|", omittingEmptySubsequences: false)
                    let pick = forms.count == 2 ? String(one ? forms[0] : forms[1]) : String(forms.first ?? "")
                    out.replaceSubrange(open.lowerBound..<close.upperBound, with: pick)
                }
            }
        }
        // 韩语助词 {名字:이/가}：名字 + 按名字选的助词
        if out.contains(":") {
            for (name, value) in fill {
                while let open = out.range(of: "{\(name):") {
                    guard let close = out.range(of: "}", range: open.upperBound..<out.endIndex) else { break }
                    let pair = String(out[open.upperBound..<close.lowerBound])
                    out.replaceSubrange(open.lowerBound..<close.upperBound, with: value + Josa.pick(value, pair))
                }
            }
        }
        for (name, value) in fill { out = out.replacingOccurrences(of: "{\(name)}", with: value) }
        return out
    }
}
