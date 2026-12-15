import CoreGraphics
import Foundation

// 答题纸的格式，和 Windows 那边 windows/tests/Tufty.Core.Tests/Shared/Answer.cs 一模一样

enum Answer {
    /// 数字：最短又能原样读回的十进制写法，不用科学计数法（1.0 → 1，0.1 → 0.1，-0 → 0）
    static func num(_ x: Double) -> String {
        if x.isNaN { return "nan" }
        if x.isInfinite { return x > 0 ? "inf" : "-inf" }
        if x == 0 { return "0" }
        var s = "\(x)".lowercased()
        let neg = s.hasPrefix("-")
        if neg { s.removeFirst() }
        var exp = 0
        if let e = s.firstIndex(of: "e") {
            exp = Int(s[s.index(after: e)...].replacingOccurrences(of: "+", with: ""))!
            s = String(s[..<e])
        }
        var intPart = s, frac = ""
        if let d = s.firstIndex(of: ".") {
            intPart = String(s[..<d])
            frac = String(s[s.index(after: d)...])
        }
        var digits = Array(intPart + frac)
        var point = intPart.count + exp
        while digits.first == "0" { digits.removeFirst(); point -= 1 }
        while digits.last == "0" { digits.removeLast() }
        let body: String
        if point <= 0 {
            body = "0." + String(repeating: "0", count: -point) + String(digits)
        } else if point >= digits.count {
            body = String(digits) + String(repeating: "0", count: point - digits.count)
        } else {
            body = String(digits[..<point]) + "." + String(digits[point...])
        }
        return neg ? "-" + body : body
    }

    static func num(_ x: CGFloat) -> String { num(Double(x)) }

    static func bool(_ b: Bool) -> String { b ? "true" : "false" }

    /// 文字：换行、制表这些写成 \n \t，整句还在一行里
    static func str(_ s: String?) -> String {
        guard let s else { return "nil" }
        return s.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\n", with: "\\n")
            .replacingOccurrences(of: "\r", with: "\\r").replacingOccurrences(of: "\t", with: "\\t")
    }

    static func mode(_ m: PetMode) -> String { "\(m)" }

    static func goal(_ g: WalkGoal) -> String {
        switch g {
        case .wander(let x): return "wander(\(num(x)))"
        case .food: return "food"
        case .dock: return "dock"
        case .snuggle(let x): return "snuggle(\(num(x)))"
        }
    }

    static func prop(_ p: Prop?) -> String {
        switch p {
        case nil: return "nil"
        case .fan?: return "fan"
        case .sign(let t)?: return "sign(\(str(t)))"
        case .file(let name, let path)?: return "file(\(str(name)),\(str(path)))"
        case .keyboard?: return "keyboard"
        case .book?: return "book"
        }
    }

    static func effect(_ e: PetEffect) -> String {
        switch e {
        case .say(let s, let d): return "say|\(str(s))|\(num(d))"
        case .sayAsIs(let s, let d): return "asis|\(str(s))|\(num(d))"
        case .burst(let emoji, let count, let size, let rise): return "burst|\(emoji)|\(count)|\(num(size))|\(num(rise))"
        case .squash(let x): return "squash|\(num(x))"
        case .hop(let x): return "hop|\(num(x))"
        case .jump(let p): return "jump|\(num(p.x))|\(num(p.y))"
        case .undock: return "undock"
        case .chooseDockSide: return "chooseDockSide"
        case .hideBubble: return "hideBubble"
        case .revealFile(let p): return "reveal|\(str(p))"
        }
    }

    static func happening(_ h: Happening) -> String {
        switch h {
        case .batteryLow(let p): return "batteryLow(\(p))"
        case .gameOpened(let a): return "gameOpened(\(str(a)))"
        case .meetingStarted(let a): return "meetingStarted(\(str(a)))"
        case .copied(let b): return "copied(\(bool(b)))"
        case .downloaded(let n, let p, _): return "downloaded(\(str(n)),\(str(p)))"
        case .meetingSoon(let t, let time): return "meetingSoon(\(str(t)),\(str(time)))"
        case .busy: return "busy"
        case .overheated: return "overheated"
        case .cooled: return "cooled"
        case .pluggedIn: return "pluggedIn"
        case .meetingEnded: return "meetingEnded"
        case .screenshot: return "screenshot"
        case .focusStarted: return "focusStarted"
        case .breakStarted: return "breakStarted"
        case .focusEnded: return "focusEnded"
        case .typingStarted: return "typingStarted"
        case .typingStopped: return "typingStopped"
        case .typedLong: return "typedLong"
        }
    }

    // MARK: 读题

    typealias J = [String: Any]

    static func d(_ o: J?, _ k: String, _ def: Double = 0) -> Double { (o?[k] as? NSNumber)?.doubleValue ?? def }
    static func i(_ o: J?, _ k: String, _ def: Int = 0) -> Int { (o?[k] as? NSNumber)?.intValue ?? def }
    static func b(_ o: J?, _ k: String) -> Bool { (o?[k] as? Bool) ?? false }
    static func s(_ o: J?, _ k: String) -> String? { o?[k] as? String }
    static func a(_ o: J?, _ k: String) -> [Any] { (o?[k] as? [Any]) ?? [] }
    static func has(_ o: J?, _ k: String) -> Bool { o?[k] != nil && !(o?[k] is NSNull) }
    static func doubles(_ x: Any) -> [Double] { ((x as? [Any]) ?? []).map { ($0 as! NSNumber).doubleValue } }

    static func readHappening(_ h: J) -> Happening {
        switch s(h, "what")! {
        case "busy": return .busy
        case "overheated": return .overheated
        case "cooled": return .cooled
        case "batteryLow": return .batteryLow(i(h, "percent"))
        case "pluggedIn": return .pluggedIn
        case "gameOpened": return .gameOpened(s(h, "app")!)
        case "meetingStarted": return .meetingStarted(s(h, "app")!)
        case "meetingEnded": return .meetingEnded
        case "copied": return .copied(burst: b(h, "burst"))
        case "screenshot": return .screenshot
        case "focusStarted": return .focusStarted
        case "breakStarted": return .breakStarted
        case "focusEnded": return .focusEnded
        case "downloaded": return .downloaded(name: s(h, "name")!, path: s(h, "path")!)
        case "meetingSoon": return .meetingSoon(title: s(h, "title")!, time: s(h, "time")!)
        case "typingStarted": return .typingStarted
        case "typingStopped": return .typingStopped
        case "typedLong": return .typedLong
        case let other: fatalError("不认识的事：\(other)")
        }
    }

    static func readCue(_ c: J?) -> Cue { Cue(index: i(c, "index"), seed: i(c, "seed"), quiet: b(c, "quiet")) }

    static func readBook(_ lines: J) -> LineBook {
        var out: [String: [String]] = [:]
        for (k, v) in lines { out[k] = (v as! [Any]).map { $0 as! String } }
        return LineBook(lines: out, createdAt: Date(timeIntervalSinceReferenceDate: 0), fingerprint: "", author: "")
    }

    static func readPersona(_ p: J?) -> PetPersona {
        PetPersona(nickname: s(p, "nickname") ?? "", catchphrases: a(p, "catchphrases").map { $0 as! String },
                   style: s(p, "style") ?? "", relationship: s(p, "relationship") ?? "",
                   examples: a(p, "examples").map { $0 as! String })
    }

    static func personality(_ name: String) -> PetPersonality { PetPersonality(rawValue: name)! }

    static func petMode(_ name: String) -> PetMode {
        switch name {
        case "idle": return .idle
        case "walking": return .walking
        case "sleeping": return .sleeping
        case "dragging": return .dragging
        case "falling": return .falling
        case "eating": return .eating
        case "happy": return .happy
        case "excited": return .excited
        case "docked": return .docked
        case "sitting": return .sitting
        case "lying": return .lying
        case "rolling": return .rolling
        case "stretching": return .stretching
        default: fatalError("不认识的动作：\(name)")
        }
    }

    static func placeholder(_ name: String) -> LinePlaceholder {
        switch name {
        case "time": return .time
        case "battery": return .battery
        case "app": return .app
        case "file": return .file
        case "meeting": return .meeting
        default: fatalError("不认识的占位符：\(name)")
        }
    }
}

/// 一本答题纸：每道题一段，「== 题目名」开头
final class Sheet {
    private(set) var text = ""
    func caseName(_ name: String) { text += "== " + name + "\n" }
    func line(_ l: String) { text += l + "\n" }
}
