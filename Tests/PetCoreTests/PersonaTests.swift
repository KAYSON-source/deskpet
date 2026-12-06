import Foundation
import Testing
@testable import PetCore

private let friend = PetPersona(nickname: "老板", catchphrases: ["绝了", "冲冲冲"])

/// 整理：去空白、空条目、重复，截到上限
@Test func personaCleaned() {
    let raw = PetPersona(nickname: "  老板大人大人大人大人  ", catchphrases: ["绝了", " ", "绝了", "冲冲冲", "一二三四五六七八九十一二三四五六"],
                         style: "  爱抬杠\n", relationship: "室友\n大学", examples: ["你又熬夜?", "", "你又熬夜?"])
    let c = raw.cleaned()
    #expect(c.nickname == "老板大人大人大人")                          // 8 个字
    #expect(c.catchphrases == ["绝了", "冲冲冲", "一二三四五六七八九十一二三四"])
    #expect(c.style == "爱抬杠" && c.relationship == "室友 大学")
    #expect(c.examples == ["你又熬夜?"])
    #expect(PetPersona(nickname: " ", catchphrases: [""]).isEmpty && !friend.isEmpty)
    #expect(PetPersona.lines("a\n\nb\r\nc") == ["a", "b", "c"])
}

/// 混进台词：多试几次，称呼、口头禅都会出现，但不是每句都有；句子本身还在
@Test func flavorMixesNicknameAndCatchphrase() {
    var rng = PetRandom(seed: 7)
    var withNick = 0, withPhrase = 0, plain = 0
    for _ in 0..<400 {
        let s = PersonaFlavor.apply("你的文件到啦", friend, using: &rng)
        if s.hasPrefix("老板的文件到啦") { withNick += 1 } else { #expect(s.hasPrefix("你的文件到啦")) }
        if s.hasSuffix(" 绝了") || s.hasSuffix(" 冲冲冲") { withPhrase += 1 }
        if s == "你的文件到啦" { plain += 1 }
    }
    // 称呼约 40%，口头禅约 20%
    #expect((120...200).contains(withNick), "称呼 \(withNick)")
    #expect((50...120).contains(withPhrase), "口头禅 \(withPhrase)")
    #expect(plain > 100)
}

/// 只换第一个「你」，「你们」不换；已经有称呼的不再换
@Test func flavorNicknameRules() {
    let nickOnly = PetPersona(nickname: "宝")
    var rng = PetRandom(seed: 1)
    var seen = Set<String>()
    for _ in 0..<100 { seen.insert(PersonaFlavor.apply("你忙你的，不用管我", nickOnly, using: &rng)) }
    #expect(seen == ["你忙你的，不用管我", "宝忙你的，不用管我"])
    for _ in 0..<50 { #expect(PersonaFlavor.apply("你们好呀", nickOnly, using: &rng) == "你们好呀") }
    for _ in 0..<50 { #expect(PersonaFlavor.apply("宝，你回来啦", nickOnly, using: &rng) == "宝，你回来啦") }
}

/// 动作描写、打呼噜、一个字的、已经很长的不加口头禅
@Test func flavorLeavesSomeLinesAlone() {
    var rng = PetRandom(seed: 3)
    for line in ["(发呆)", "（偷看你）", "…", "zzZ", "晚安… zzZ", "嗯"] {
        for _ in 0..<30 { #expect(PersonaFlavor.apply(line, friend, using: &rng) == line, "\(line)") }
    }
    let long = String(repeating: "长", count: 28)
    for _ in 0..<50 { #expect(!PersonaFlavor.apply(long, friend, using: &rng).contains("冲冲冲")) }
    // 没有人设：一个字都不动
    for _ in 0..<50 { #expect(PersonaFlavor.apply("你的文件到啦", PetPersona(), using: &rng) == "你的文件到啦") }
}

/// 试听的一句一定带上称呼和口头禅
@Test func personaSample() {
    #expect(PersonaFlavor.sample(friend, personality: .tsundere) == "老板，哼，才不是在等你呢 绝了")
    #expect(PersonaFlavor.sample(PetPersona(), personality: .lively) == PetPersonality.lively.sample)
}

/// 档案：存了人设读回来一样；旧档案没有人设 = 空的
@Test func personaSavedInProfile() throws {
    var p = PetProfile(name: "阿呆")
    p.persona = PetPersona(nickname: "老板", catchphrases: ["绝了"], style: "爱抬杠", relationship: "室友", examples: ["你又熬夜?"])
    let back = try JSONDecoder().decode(PetProfile.self, from: JSONEncoder().encode(p))
    #expect(back.voice == p.persona)
    var old = p; old.persona = nil
    let oldBack = try JSONDecoder().decode(PetProfile.self, from: JSONEncoder().encode(old))
    #expect(oldBack.voice == PetPersona() && oldBack.voice.isEmpty)
}
