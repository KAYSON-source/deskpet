import CoreGraphics
import Foundation
import Testing
@testable import PetCore

private let t0 = Date(timeIntervalSince1970: 1_800_000_000)

private func book(_ lines: [String: [String]]) -> LineBook {
    LineBook(lines: lines, createdAt: t0, fingerprint: "fp", author: "测试")
}

/// 读模型写的：前后有废话也能找到 JSON；不合格的句子丢掉；太少就不算写成
@Test func lineBookParseAndClean() throws {
    var obj: [String: [String]] = [:]
    for k in LineKey.allCases { obj[k.rawValue] = ["\(k.rawValue) 第一句", "「\(k.rawValue) 第二句」"] }
    obj["batteryLow"] = ["只剩 {电量} 啦", "{密码} 是多少", String(repeating: "长", count: 40), "两行\n不行", "**加粗**"]
    obj["downloaded"] = ["{文件名} 到啦", "快递到了"]
    obj["meetingSoon"] = ["{时间} 开「{会议}」", "{时间} 有会哦"]
    obj["screenshot"] = ["咔嚓", "咔嚓", "茄子"]
    let json = String(decoding: try JSONSerialization.data(withJSONObject: obj), as: UTF8.self)
    let parsed = try #require(LineBook.parse("好的，这是台词本：\n" + json + "\n希望你喜欢", details: false))
    #expect(parsed["batteryLow"] == ["只剩 {电量} 啦"])                       // 别的占位符、太长、两行、Markdown 都丢掉
    #expect(parsed["downloaded"] == ["快递到了"])                             // 没开「带具体内容」：{文件名} 的不收
    #expect(parsed["meetingSoon"] == ["{时间} 有会哦"])
    #expect(parsed["screenshot"] == ["咔嚓", "茄子"])                         // 重复的去掉
    #expect(parsed["busy"] == ["busy 第一句", "busy 第二句"])                 // 去引号
    let withDetails = try #require(LineBook.parse(json, details: true))
    #expect(withDetails["downloaded"] == ["{文件名} 到啦", "快递到了"] && withDetails["meetingSoon"]?.count == 2)
    // 占位符放错了事：截图不能用 {时间}
    #expect(LineBook.clean("{时间} 咔嚓", key: .screenshot, details: true) == nil)
    // 太少、不是 JSON
    #expect(LineBook.parse(#"{"busy":["好热"],"cooled":["凉快"]}"#, details: false) == nil)
    #expect(LineBook.parse("我不想写", details: false) == nil)
}

/// 挑一句：填好占位符；值没有、不让带具体内容的跳过；几只错开；尽量不和上次重样；没有就 nil
@Test func lineBookPick() {
    let b = book([
        "meetingSoon": ["{时间} 开「{会议}」啦", "{时间} 有会哦"],
        "screenshot": ["咔嚓", "茄子", "拍好看点"],
        "downloaded": ["{文件名} 到啦"],
    ])
    let v: [LinePlaceholder: String] = [.time: "10:30", .meeting: "周会"]
    #expect(b.pick(.meetingSoon, cue: Cue(), values: v, details: false) == "10:30 有会哦")
    #expect(b.pick(.meetingSoon, cue: Cue(), values: v, details: true) == "10:30 开「周会」啦")
    #expect(b.pick(.downloaded, cue: Cue(), values: [.file: "a.pdf"], details: false) == nil)
    #expect(b.pick(.downloaded, cue: Cue(), values: [.file: "a.pdf"], details: true) == "a.pdf 到啦")
    #expect(b.pick(.downloaded, cue: Cue(), values: [:], details: true) == nil)            // 没给值
    #expect(b.pick(.busy, cue: Cue(), values: [:], details: true) == nil)                  // 没写这种事
    let a0 = b.pick(.screenshot, cue: Cue(index: 0, seed: 4), values: [:], details: false)
    let a1 = b.pick(.screenshot, cue: Cue(index: 1, seed: 4), values: [:], details: false)
    #expect(a0 != a1)
    #expect(b.pick(.screenshot, cue: Cue(index: 0, seed: 4), values: [:], details: false, avoid: a0) != a0)
}

/// 什么时候重写、什么时候不用了；指纹跟着人设变
@Test func lineBookFreshness() {
    let b = book(["busy": ["热"]])
    #expect(!b.needsRefresh(now: t0.addingTimeInterval(3600), fingerprint: "fp"))
    #expect(b.needsRefresh(now: t0.addingTimeInterval(3600), fingerprint: "别的"))
    #expect(b.needsRefresh(now: t0.addingTimeInterval(LineBook.refreshAfter + 1), fingerprint: "fp"))
    #expect(!b.needsRefresh(now: t0.addingTimeInterval(2 * 86_400), fingerprint: "fp"))     // 3 天一本
    #expect(b.isUsable(now: t0.addingTimeInterval(6 * 86_400)) && !b.isUsable(now: t0.addingTimeInterval(8 * 86_400)))
    let p = PetPersona(nickname: "老板")
    let f1 = LineBook.fingerprint(name: "阿呆", personality: .lively, persona: p, details: false)
    #expect(f1 == LineBook.fingerprint(name: "阿呆", personality: .lively, persona: p, details: false))
    #expect(f1 != LineBook.fingerprint(name: "阿呆", personality: .lazy, persona: p, details: false))
    #expect(f1 != LineBook.fingerprint(name: "阿呆", personality: .lively, persona: PetPersona(nickname: "宝"), details: false))
    #expect(f1 != LineBook.fingerprint(name: "阿呆", personality: .lively, persona: p, details: true))
    let back = try? JSONDecoder().decode(LineBook.self, from: JSONEncoder().encode(b))
    #expect(back == b)
}

/// 发给模型的请求：每种事都有，没有具体文件名、会议名；占位符按设置给；Schema 是合法 JSON
@Test func lineBookPrompt() throws {
    let off = LineBookPrompt.request(details: false)
    for k in LineKey.allCases { #expect(off.contains("- \(k.rawValue)：")) }
    #expect(off.contains("{时间}") && off.contains("{电量}") && !off.contains("{文件名}") && !off.contains("{会议}"))
    let on = LineBookPrompt.request(details: true)
    #expect(on.contains("{文件名}") && on.contains("{会议}") && on.contains("{App}"))
    // 写台词本的 system：有人设，没有聊天的「一两句、不超过 40 个字」，要 JSON
    let sys = LineBookPrompt.system(name: "阿呆", personality: .tsundere, persona: PetPersona(nickname: "老板", catchphrases: ["绝了"]))
    #expect(sys.contains("「阿呆」") && sys.contains("「绝了」") && sys.contains("称呼用户为「老板」") && sys.contains("JSON"))
    #expect(!sys.contains("不超过 40 个字") && !sys.contains("一两句"))
    let schema = try #require(try JSONSerialization.jsonObject(with: Data(LineBookPrompt.schema.utf8)) as? [String: Any])
    #expect((schema["required"] as? [String])?.count == LineKey.allCases.count)
}

/// 大脑：有台词本时说台词本里的（原样说），没有的事、没开带具体内容的退回内置
@Test func brainUsesLineBook() {
    let b = PetBrain(rng: PetRandom(seed: 1))
    b.autoHide = false
    b.start()
    for _ in 0..<30 {                                     // 落地站稳
        b.tick(BrainInput(dt: 1.0 / 60))
        if b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
    }
    _ = b.drain()
    b.perform(.screenshot, cue: Cue())
    #expect(b.drain().contains { if case .say = $0 { return true } else { return false } })   // 没台词本：内置
    b.lineBook = book(["screenshot": ["（台词本）咔嚓"], "meetingSoon": ["{时间} 开「{会议}」啦"]])
    b.perform(.screenshot, cue: Cue())
    #expect(b.drain().contains(.sayAsIs("（台词本）咔嚓", duration: 2.8)))
    b.perform(.meetingSoon(title: "周会", time: "10:30"), cue: Cue())
    let e = b.drain()
    #expect(!e.contains { if case .sayAsIs = $0 { return true } else { return false } })     // 没开带具体内容：内置
    b.bookDetails = true
    b.perform(.meetingSoon(title: "周会", time: "10:30"), cue: Cue())
    #expect(b.drain().contains(.sayAsIs("10:30 开「周会」啦", duration: 4)))
    b.perform(.screenshot, cue: Cue(quiet: true))
    #expect(!b.drain().contains { if case .sayAsIs = $0 { return true } else { return false } })   // 免打扰：不出声
}
