import Foundation
import Testing
@testable import PetCore

// 文字表（text/）的检查：读得出来、没有重复、代码里要的键都有、表里的键都有人用、
// 代码里不再直接写给用户看的中文（开发用的、写日志的除外）

private let repo = URL(fileURLWithPath: #filePath)
    .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
private let sources = repo.appendingPathComponent("Sources")

/// 开发用的文件：自测、界面样板、图标草稿、抠图对比、下载页配图、--snapshot。里面的中文只给开发看，不搬
private func devOnly(_ file: String) -> Bool {
    let name = (file as NSString).lastPathComponent
    return name.hasPrefix("SelfTest") || [
        "SamplePage.swift", "SampleWindow.swift", "MattingLab.swift", "SiteArt.swift",
        "AppIconFlat.swift", "AppIconArt.swift", "SnapshotCommand.swift", "main.swift",
    ].contains(name)
}

/// 写日志、断言这类：给开发看的，留在代码里
private let logCalls = ["logDiag(", "NSLog(", "print(", "fatalError(", "precondition(", "assert(", "assertionFailure("]

private struct Literal {
    let file: String; let line: Int; let text: String; let lineText: String
    /// 字典的键：前面是「[」或「,」、后面紧跟「:」（比如 Tr.s("…", ["名字": name]) 里填空的名字），不是给人看的
    var dictKey = false
}

/// 一个 Swift 文件里的字符串字面量（跳过注释；插值 \( … ) 里套的字符串算在外面那个里）
private func literals(in src: String, file: String) -> [Literal] {
    let s = Array(src.unicodeScalars)
    let lines = src.components(separatedBy: "\n")
    var out: [Literal] = []
    var i = 0, line = 1
    func starts(_ p: String, _ at: Int) -> Bool {
        let u = Array(p.unicodeScalars)
        return at + u.count <= s.count && Array(s[at..<at + u.count]) == u
    }
    func text(_ a: Int, _ b: Int) -> String {
        var v = String.UnicodeScalarView(); v.append(contentsOf: s[a..<min(b, s.count)]); return String(v)
    }
    while i < s.count {
        let c = s[i]
        if c == "\n" { line += 1; i += 1; continue }
        if starts("//", i) { while i < s.count && s[i] != "\n" { i += 1 }; continue }
        if starts("/*", i) {
            var j = i + 2
            while j < s.count && !starts("*/", j) { if s[j] == "\n" { line += 1 }; j += 1 }
            i = j + 2; continue
        }
        if starts("\"\"\"", i) {
            var j = i + 3
            while j < s.count && !starts("\"\"\"", j) { j += 1 }
            let t = text(i, j + 3)
            out.append(Literal(file: file, line: line, text: t, lineText: lines[line - 1]))
            line += t.filter { $0 == "\n" }.count
            i = j + 3; continue
        }
        if c == "\"" {
            var j = i + 1
            while j < s.count {
                if s[j] == "\\" && j + 1 < s.count && s[j + 1] == "(" {
                    j += 2; var depth = 1
                    while j < s.count && depth > 0 {
                        if s[j] == "\"" {
                            var k = j + 1
                            while k < s.count && s[k] != "\"" { k += s[k] == "\\" ? 2 : 1 }
                            j = k + 1; continue
                        }
                        if s[j] == "(" { depth += 1 } else if s[j] == ")" { depth -= 1 }
                        j += 1
                    }
                    continue
                }
                if s[j] == "\\" { j += 2; continue }
                if s[j] == "\"" || s[j] == "\n" { break }
                j += 1
            }
            var lit = Literal(file: file, line: line, text: text(i, j + 1), lineText: lines[line - 1])
            var before = i - 1
            while before >= 0 && (s[before] == " " || s[before] == "\n" || s[before] == "\t") { before -= 1 }
            var after = j + 1
            while after < s.count && (s[after] == " " || s[after] == "\t") { after += 1 }
            lit.dictKey = before >= 0 && (s[before] == "[" || s[before] == ",") && after < s.count && s[after] == ":"
            out.append(lit)
            i = j + 1; continue
        }
        i += 1
    }
    return out
}

private func swiftFiles() -> [(path: String, src: String)] {
    let fm = FileManager.default
    guard let e = fm.enumerator(atPath: sources.path) else { return [] }
    return e.compactMap { $0 as? String }.filter { $0.hasSuffix(".swift") }.sorted().compactMap { rel in
        (try? String(contentsOf: sources.appendingPathComponent(rel), encoding: .utf8)).map { (rel, $0) }
    }
}

private func hasChinese(_ s: String) -> Bool {
    s.unicodeScalars.contains { (0x4E00...0x9FFF).contains($0.value) || (0x3000...0x303F).contains($0.value) || (0xFF00...0xFFEF).contains($0.value) }
}

/// 代码里问文字表的地方：Tr.s("键" 和 Tr.list("键"。键里有 \( … ) 的是拼出来的键，变成一个模式
private struct Usage { let file: String; let key: String; let dynamic: Bool }

private func usages() -> [Usage] {
    let re = try! NSRegularExpression(pattern: #"Tr\.(?:s|list|has)\(\s*"((?:[^"\\]|\\.)*)""#)
    var out: [Usage] = []
    for (file, src) in swiftFiles() where !file.hasSuffix("PetCore/Tr.swift") {
        let ns = src as NSString
        for m in re.matches(in: src, range: NSRange(location: 0, length: ns.length)) {
            let key = ns.substring(with: m.range(at: 1))
            out.append(Usage(file: file, key: key, dynamic: key.contains("\\(")))
        }
    }
    return out
}

/// 拼出来的键 → 正则："personality.\(id).idle" → ^personality\.[^.]+\.idle$
private func pattern(_ key: String) -> NSRegularExpression {
    var p = "^", i = key.startIndex
    while i < key.endIndex {
        if key[i...].hasPrefix("\\(") {
            var depth = 0, j = key.index(i, offsetBy: 1)
            repeat {
                if key[j] == "(" { depth += 1 } else if key[j] == ")" { depth -= 1 }
                j = key.index(after: j)
            } while depth > 0 && j < key.endIndex
            p += "[A-Za-z0-9_-]+(?:\\.[A-Za-z0-9_-]+)*"
            i = j
        } else {
            p += NSRegularExpression.escapedPattern(for: String(key[i])); i = key.index(after: i)
        }
    }
    return try! NSRegularExpression(pattern: p + "$")
}

private func matches(_ re: NSRegularExpression, _ s: String) -> Bool {
    re.firstMatch(in: s, range: NSRange(location: 0, length: (s as NSString).length)) != nil
}

@Suite struct TrTests {
    let zh = Tr.load(language: "zh-Hans")

    @Test func zhHansLoadsCleanly() {
        #expect(Tr.folder != nil)
        #expect(zh.problems.isEmpty, "\(zh.problems)")
        #expect(zh.duplicates.isEmpty, "重复的键：\(zh.duplicates)")
        #expect(!zh.entries.isEmpty)
    }

    @Test func noEmptyLines() {
        let empty = zh.entries.filter { $0.value.isEmpty || $0.value.contains("") }.map(\.key).sorted()
        #expect(empty.isEmpty, "空的：\(empty)")
    }

    /// 代码里写死的键，文字表里都有
    @Test func everyKeyInCodeExists() {
        let missing = usages().filter { !$0.dynamic && zh.entries[$0.key] == nil }.map { "\($0.file): \($0.key)" }
        #expect(missing.isEmpty, "文字表里没有：\n\(missing.joined(separator: "\n"))")
    }

    /// 拼出来的键，至少能对上文字表里的一个
    @Test func everyKeyPatternMatchesSomething() {
        let keys = Array(zh.entries.keys)
        let dead = usages().filter(\.dynamic).filter { u in !keys.contains { matches(pattern(u.key), $0) } }
            .map { "\($0.file): \($0.key)" }
        #expect(dead.isEmpty, "对不上任何键：\n\(dead.joined(separator: "\n"))")
    }

    /// 下载页三种语言都是按文字表最新生成的（改了 site.json 或 page.html 要跑 python3 site/build.py）
    @Test func sitePagesAreBuilt() throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/env")
        p.arguments = ["python3", repo.appendingPathComponent("site/build.py").path, "--check"]
        let out = Pipe(); p.standardOutput = out; p.standardError = out
        try p.run(); p.waitUntilExit()
        let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
        #expect(p.terminationStatus == 0, "\(text)")
    }

    /// 文字表里的每个键 Mac 版都有人用（win. 开头的是只有 Windows 用的）
    @Test func everyKeyIsUsed() {
        let us = usages()
        let fixed = Set(us.filter { !$0.dynamic }.map(\.key))
        let pats = us.filter(\.dynamic).map { pattern($0.key) }
        // 下载页的字（site.）在 site/page.html 里用（site/build.py 填；htmlLang、lang.label 是 build.py 自己用）
        let page = (try? String(contentsOf: repo.appendingPathComponent("site/page.html"), encoding: .utf8)) ?? ""
        let unused = zh.entries.keys.filter { k in
            !k.hasPrefix("win.") && !fixed.contains(k) && !pats.contains { matches($0, k) }
                && !(k.hasPrefix("site.") && (page.contains("{{\(k)}}") || page.contains("{{list:\(k)}}") || ["site.htmlLang", "site.lang.label"].contains(k)))
        }.sorted()
        #expect(unused.isEmpty, "没人用（删掉，或者是只有 Windows 用的就改成 win. 开头）：\n\(unused.joined(separator: "\n"))")
    }

    /// 给用户看的中文不再写在代码里：都要放进文字表。开发用的文件、写日志的、
    /// 和标了「// tr:keep 原因」的（比如 L4 再搬的提示词）除外
    @Test func noUserFacingChineseInCode() {
        var left: [String] = []
        for (file, src) in swiftFiles() where !devOnly(file) {
            for lit in literals(in: src, file: file) where hasChinese(lit.text) {
                if lit.dictKey || lit.lineText.contains("tr:keep") { continue }
                if logCalls.contains(where: { lit.lineText.contains($0) }) { continue }
                left.append("\(file):\(lit.line): \(lit.text.prefix(60))")
            }
        }
        #expect(left.isEmpty, "还写在代码里的中文（\(left.count) 处）：\n\(left.prefix(80).joined(separator: "\n"))")
    }

    @Test func fillAndMissing() {
        #expect(Tr.fill("嗨，{名字}!", ["名字": "阿呆"]) == "嗨，阿呆!")
        #expect(Tr.fill("{个数} 个", ["个数": "3"]) == "3 个")
        #expect(Tr.s("没有这个键.test") == "⟦没有这个键.test⟧")
        #expect(Tr.missing.contains("没有这个键.test"))
    }

    @Test func platformOverrideAndDuplicates() throws {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("TrTests-\(UUID().uuidString)")
        let dir = root.appendingPathComponent("xx")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        try #"{"说明": "测试", "a": "废纸篓", "a@windows": "回收站", "b": ["1", "2"], "b": ["3"]}"#
            .write(to: dir.appendingPathComponent("one.json"), atomically: true, encoding: .utf8)
        try #"{"c": "x", "a": "又一个"}"#.write(to: dir.appendingPathComponent("two.json"), atomically: true, encoding: .utf8)
        let mac = Tr.load(language: "xx", platform: "mac", from: root)
        let win = Tr.load(language: "xx", platform: "windows", from: root)
        #expect(win.entries["a"] == ["回收站"])
        #expect(mac.entries["a"] != ["回收站"])
        #expect(mac.duplicates.contains { $0.contains("one.json: b") })
        #expect(mac.duplicates.contains { $0.contains("two.json: a") })
        #expect(mac.entries["说明"] == nil)
    }
}
