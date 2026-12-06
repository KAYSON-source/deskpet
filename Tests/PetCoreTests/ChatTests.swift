import Foundation
import Testing
@testable import PetCore

private var utc: Calendar { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC")!; return c }
private let t0 = Date(timeIntervalSince1970: 1_800_000_000)

/// 聊天记录：空的不记、最多留 200 句、带给模型的只要这一次的最近 20 句
@Test func chatLogKeepsAndTrims() {
    var log = ChatLog()
    log.add(.you, "   ", at: t0)
    #expect(log.isEmpty)
    for i in 0..<250 { log.add(i % 2 == 0 ? .you : .pet, " 第\(i)句 ", at: t0.addingTimeInterval(Double(i))) }
    #expect(log.count == ChatLog.keep && log.lines.first?.text == "第50句")
    let r = log.recent(now: t0.addingTimeInterval(300))
    #expect(r.count == VoicePrompt.historyLimit && r.last == VoiceTurn(.pet, "第249句"))
}

/// 隔了很久再聊：之前的不带（中间断开的地方往前都不要）
@Test func chatLogFreshAfterGap() {
    var log = ChatLog()
    log.add(.you, "昨天的话", at: t0)
    log.add(.pet, "昨天的回答", at: t0.addingTimeInterval(5))
    let later = t0.addingTimeInterval(ChatLog.freshAfter + 100)
    #expect(log.recent(now: later).isEmpty)
    log.add(.you, "今天", at: later)
    #expect(log.recent(now: later.addingTimeInterval(1)) == [VoiceTurn(.you, "今天")])
    // 存取
    let back = try? JSONDecoder().decode(ChatLog.self, from: JSONEncoder().encode(log))
    #expect(back == log)
}

/// 你打的字：去空白、空的不发、太长截短
@Test func chatMessageClean() {
    #expect(ChatLog.clean("  在吗 \n") == "在吗")
    #expect(ChatLog.clean(" \n ") == nil)
    #expect(ChatLog.clean(String(repeating: "啊", count: 500))?.count == ChatLog.maxMessage)
}

/// 今天的小事：只记次数、跨天清零、没发生的不说、番茄钟加在后面
@Test func dayTallyCountsAndLines() {
    var d = DayTally()
    d.bump(.fed, by: 2, now: t0, calendar: utc)
    d.bump(.fed, now: t0, calendar: utc)
    d.bump(.screenshot, now: t0, calendar: utc)
    d.bump(.petted, by: 0, now: t0, calendar: utc)
    #expect(d.count(.fed, now: t0, calendar: utc) == 3)
    #expect(d.lines(now: t0, pomodoros: 2, calendar: utc)
            == ["用户今天喂了你 3 个文件", "今天截了 1 次图", "今天完成了 2 个番茄钟"])
    let tomorrow = t0.addingTimeInterval(86_400)
    #expect(d.count(.fed, now: tomorrow, calendar: utc) == 0 && d.lines(now: tomorrow, calendar: utc).isEmpty)
    d.bump(.meeting, now: tomorrow, calendar: utc)
    #expect(d.lines(now: tomorrow, calendar: utc) == ["今天开了 1 次视频会议"])
    var s = AppSettings(); s.today = d
    let back = try? JSONDecoder().decode(AppSettings.self, from: JSONEncoder().encode(s))
    #expect(back?.today == d)
}

/// 没模型时：按话里的意思挑几句，其他按性格
@Test func chatFallbackReplies() {
    var rng = PetRandom(seed: 7)
    #expect(["晚安~ 早点睡", "晚安，做个好梦", "嗯嗯 晚安"].contains(ChatFallback.reply(to: "我睡了晚安", personality: .lively, using: &rng)))
    #expect(["辛苦啦，歇会儿吧", "抱抱你", "我陪着你呢"].contains(ChatFallback.reply(to: "今天好累", personality: .lazy, using: &rng)))
    let night = ["晚安~ 早点睡", "晚安，做个好梦", "嗯嗯 晚安"], morning = ["早呀~", "早！今天也加油", "早上好~"]
    #expect(night.contains(ChatFallback.reply(to: "我去早点睡了", personality: .lively, using: &rng)))   // 不是「早呀」
    #expect(night.contains(ChatFallback.reply(to: "困了，睡觉去", personality: .lively, using: &rng)))
    #expect(morning.contains(ChatFallback.reply(to: "早", personality: .lively, using: &rng)))
    #expect(morning.contains(ChatFallback.reply(to: "早上好呀", personality: .lively, using: &rng)))
    for p in PetPersonality.allCases {
        let r = ChatFallback.reply(to: "我今天去公园了", personality: p, using: &rng)
        #expect(ChatFallback.lines(p).contains(r))
    }
}
