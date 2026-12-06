import Foundation
import Testing
@testable import PetCore

private var utc: Calendar { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC")!; return c }

/// 价格：按官方价算一次花多少
@Test func voicePriceCost() {
    let u = VoiceUsage(input: 2000, output: 300)
    #expect(abs(ClaudeModel.opus.price.cost(u) - 0.014) < 1e-9)        // 2000×4 + 300×20 = 14000 / 1M
    #expect(abs(ClaudeModel.haiku.price.cost(u) - 0.00035) < 1e-9)
    let cached = VoiceUsage(input: 100, output: 100, cacheRead: 1000, cacheWrite: 500)
    #expect(abs(ClaudeModel.opus.price.cost(cached) - (400 + 2000 + 200 + 2500) / 1_000_000.0) < 1e-12)
    #expect(!ClaudeModel.haiku.hasServerFallback && ClaudeModel.opus.hasServerFallback)
}

/// 花费：按天、按月记，跨天清零；到上限了
@Test func voiceLedgerDaysAndCap() {
    let d1 = Date(timeIntervalSince1970: 1_800_000_000), d2 = d1.addingTimeInterval(86_400)
    var l = VoiceLedger()
    l.add(0.4, now: d1, calendar: utc); l.add(0.7, now: d1, calendar: utc)
    #expect(abs(l.today(now: d1, calendar: utc) - 1.1) < 1e-9 && l.dayRequests == 2)
    #expect(l.overCap(1, now: d1, calendar: utc) && !l.overCap(nil, now: d1, calendar: utc) && !l.overCap(3, now: d1, calendar: utc))
    #expect(l.today(now: d2, calendar: utc) == 0 && !l.overCap(1, now: d2, calendar: utc))   // 第二天清零
    l.add(0.2, now: d2, calendar: utc)
    #expect(abs(l.thisMonth(now: d2, calendar: utc) - 1.3) < 1e-9)
    #expect(VoiceLedger.money(0) == "$0" && VoiceLedger.money(0.004) == "不到 $0.01" && VoiceLedger.money(0.126) == "$0.13")
}

/// 设置存取：默认关、Apple、Opus、上限 $1、不带具体内容；「不设上限」存得下来；旧设置没有这一项
@Test func voiceSettingsCoding() throws {
    let d = VoiceSettings()
    #expect(!d.on && d.engine == .apple && d.model == .opus && d.dailyCap == 1 && !d.shareDetails)
    var s = VoiceSettings(); s.on = true; s.engine = .claude; s.model = .haiku; s.dailyCap = nil; s.shareDetails = true
    let back = try JSONDecoder().decode(VoiceSettings.self, from: JSONEncoder().encode(s))
    #expect(back == s)
    #expect(try JSONDecoder().decode(VoiceSettings.self, from: Data("{}".utf8)) == VoiceSettings())
    #expect(try JSONDecoder().decode(VoiceSettings.self, from: Data(#"{"engine":"gpt","model":"x"}"#.utf8)) == VoiceSettings())
    var app = AppSettings(); app.voice.on = true
    let appBack = try JSONDecoder().decode(AppSettings.self, from: JSONEncoder().encode(app))
    #expect(appBack.voice.on)
}

/// 人设写进 system：名字、性格、关系、风格、口头禅、称呼、例句、说话规则
@Test func voiceSystemPrompt() {
    let p = PetPersona(nickname: "老板", catchphrases: ["绝了"], style: "爱抬杠", relationship: "大学室友", examples: ["你又熬夜?"])
    let s = VoicePrompt.system(name: "阿呆", personality: .tsundere, persona: p)
    for want in ["「阿呆」", "傲娇", "大学室友", "爱抬杠", "「绝了」", "称呼用户为「老板」", "- 你又熬夜?", "不超过 40 个字", "不假装是朋友本人"] {
        #expect(s.contains(want), "缺少 \(want)")
    }
    let plain = VoicePrompt.system(name: "团子", personality: .easygoing, persona: PetPersona())
    #expect(plain.contains("称呼用户为「你」") && !plain.contains("口头禅") && !plain.contains("你们的关系"))
}

/// 聊天：只带最近 20 句；开头是它说的去掉；今天的小事放在你这句前面；连着两句你说的合成一句
@Test func voiceChatTurns() {
    var history: [VoiceTurn] = [VoiceTurn(.pet, "我来啦")]
    for i in 0..<30 { history.append(VoiceTurn(i % 2 == 0 ? .you : .pet, "第\(i)句")) }
    let t = VoicePrompt.chat(history: history, message: "在吗", today: ["完成了 3 个番茄", "喂了 2 个文件"])
    #expect(t.first?.who == .you && t.last?.who == .you)
    #expect(t.count <= VoicePrompt.historyLimit + 1)
    #expect(t.last?.text == "（今天的小事：完成了 3 个番茄；喂了 2 个文件）\n在吗")
    #expect(zip(t, t.dropFirst()).allSatisfy { $0.who != $1.who })      // 一问一答交替
    let twice = VoicePrompt.chat(history: [VoiceTurn(.you, "你好")], message: "人呢", today: [])
    #expect(twice == [VoiceTurn(.you, "你好\n人呢")])
    // 中间连着两句你说的也合成一句；今天的小事放在最前面
    let mid = VoicePrompt.chat(history: [VoiceTurn(.you, "累"), VoiceTurn(.you, "在吗"), VoiceTurn(.pet, "在")],
                               message: "吃了吗", today: ["截了 1 次图"])
    #expect(mid == [VoiceTurn(.you, "累\n在吗"), VoiceTurn(.pet, "在"), VoiceTurn(.you, "（今天的小事：截了 1 次图）\n吃了吗")])
}

/// 回答整理：去引号、换行，太长截短
@Test func voiceTidy() {
    #expect(VoicePrompt.tidy("  「好哒」 ") == "好哒")
    #expect(VoicePrompt.tidy("第一行\n第二行") == "第一行 第二行")
    let long = VoicePrompt.tidy(String(repeating: "长", count: 200))
    #expect(long.count == VoicePrompt.replyLimit * 2 + 1 && long.hasSuffix("…"))
}
