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
    /// 现在用的语言（L2 起能换）
    package static let language = "zh-Hans"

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
    nonisolated(unsafe) private static var missingKeys = Set<String>()

    private static var table: Table {
        lock.lock(); defer { lock.unlock() }
        if let t = current { return t }
        let t = load(language: language)
        current = t
        return t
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
    package static func has(_ key: String) -> Bool { table.entries[key] != nil }

    /// 一组台词。fill：花括号里的空填什么，比如 ["名字": "阿呆"] 把 {名字} 换掉
    package static func list(_ key: String, _ fill: [String: String] = [:]) -> [String] {
        guard let lines = table.entries[key] else {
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

    package static func fill(_ line: String, _ fill: [String: String]) -> String {
        var out = line
        for (name, value) in fill { out = out.replacingOccurrences(of: "{\(name)}", with: value) }
        return out
    }
}
