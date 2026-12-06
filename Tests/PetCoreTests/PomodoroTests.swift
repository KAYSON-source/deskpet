import Foundation
import Testing
@testable import PetCore

private let t0 = Date(timeIntervalSince1970: 1_800_000_000)
private func at(_ s: Double) -> Date { t0.addingTimeInterval(s) }
private var utc: Calendar { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC")!; return c }

/// 25 分钟专注 → 5 分钟休息 → 接着下一个专注
@Test func pomodoroFocusThenBreakThenFocus() {
    var p = Pomodoro()
    #expect(p.start(now: t0) == [.focusStarted])
    #expect(p.phase == .focus && p.isRunning)
    #expect(p.remaining(now: at(60)) == 24 * 60)
    #expect(p.tick(now: at(25 * 60 - 1), calendar: utc).isEmpty)
    #expect(p.tick(now: at(25 * 60), calendar: utc) == [.breakStarted])
    #expect(p.phase == .shortBreak && p.doneToday(now: at(25 * 60), calendar: utc) == 1)
    #expect(p.tick(now: at(30 * 60), calendar: utc) == [.focusStarted])
    #expect(p.phase == .focus && p.round == 1)
}

/// 第 4 个之后长休息；长休息完一整轮结束，不会一直转下去
@Test func pomodoroLongBreakEndsTheCycle() {
    var p = Pomodoro(lengths: .init(focus: 10, shortBreak: 2, longBreak: 5))
    _ = p.start(now: t0)
    var t = 0.0
    for k in 1...4 {
        t += 10
        #expect(p.tick(now: at(t), calendar: utc) == [.breakStarted])
        #expect(p.phase == (k == 4 ? .longBreak : .shortBreak))
        if k < 4 { t += 2; #expect(p.tick(now: at(t), calendar: utc) == [.focusStarted]) }
    }
    #expect(p.doneToday(now: at(t), calendar: utc) == 4)
    #expect(p.tick(now: at(t + 5), calendar: utc).isEmpty)
    #expect(p.phase == .idle && !p.isRunning && p.round == 0)
    #expect(p.doneToday(now: at(t + 5), calendar: utc) == 4)    // 今天的数还在
}

/// 暂停时不走；继续接着剩下的时间
@Test func pomodoroPauseResume() {
    var p = Pomodoro()
    _ = p.start(now: t0)
    #expect(p.pause(now: at(600)) == [.focusEnded])          // 桌宠先放下书
    #expect(p.isPaused && p.remaining(now: at(9999)) == 15 * 60)
    #expect(p.tick(now: at(99_999), calendar: utc).isEmpty)  // 暂停着，多久都不算完
    #expect(p.pause(now: at(700)).isEmpty)                    // 重复按没事
    #expect(p.resume(now: at(1000)) == [.focusStarted])
    #expect(p.remaining(now: at(1000)) == 15 * 60)
    #expect(p.tick(now: at(1000 + 15 * 60), calendar: utc) == [.breakStarted])
    // 休息暂停了再按「开始」= 不休息了，开始专注
    _ = p.pause(now: at(2000))
    #expect(p.start(now: at(2100)) == [.focusStarted])
    #expect(p.phase == .focus && p.isRunning && !p.isPaused)
    // 专注暂停了按「开始」= 继续
    _ = p.pause(now: at(2200))
    #expect(p.start(now: at(2300)) == [.focusStarted] && p.remaining(now: at(2300)) == 25 * 60 - 100)
}

/// 跳过：专注跳过不算完成、直接休息；休息跳过直接下一个
@Test func pomodoroSkip() {
    var p = Pomodoro()
    #expect(p.skip(now: t0).isEmpty)                         // 没开始：没东西可跳
    _ = p.start(now: t0)
    #expect(p.skip(now: at(60)) == [.breakStarted])
    #expect(p.phase == .shortBreak && p.doneToday(now: at(60), calendar: utc) == 0)
    #expect(p.skip(now: at(70)) == [.focusStarted])
    #expect(p.phase == .focus && p.remaining(now: at(70)) == 25 * 60)
    // 休息中按「开始」= 提前结束休息
    _ = p.skip(now: at(80))
    #expect(p.start(now: at(90)) == [.focusStarted] && p.phase == .focus)
}

/// 结束：专注中结束桌宠放下书；暂停着结束不用再说一次
@Test func pomodoroStop() {
    var p = Pomodoro()
    #expect(p.stop().isEmpty)
    _ = p.start(now: t0)
    #expect(p.stop() == [.focusEnded])
    #expect(p.phase == .idle && !p.isRunning)
    _ = p.start(now: t0)
    _ = p.pause(now: at(10))
    #expect(p.stop().isEmpty && p.phase == .idle)
}

/// App 重开：存下来的状态读回来接着算；中间过了太久（电脑睡着了）就停掉，不补发一串
@Test func pomodoroSurvivesRelaunch() throws {
    var p = Pomodoro()
    _ = p.start(now: t0)
    let data = try JSONEncoder().encode(p)
    var back = try JSONDecoder().decode(Pomodoro.self, from: data)
    #expect(back == p)
    #expect(back.remaining(now: at(300)) == 20 * 60)
    #expect(back.tick(now: at(25 * 60 + 30), calendar: utc) == [.breakStarted])   // 刚过一会儿：照常休息

    var slept = try JSONDecoder().decode(Pomodoro.self, from: data)
    #expect(slept.tick(now: at(3 * 3600), calendar: utc) == [.focusEnded])        // 睡了 3 小时：记上这个、停下
    #expect(slept.phase == .idle && slept.doneToday(now: at(3 * 3600), calendar: utc) == 1)

    // 旧版本存的设置里没有番茄钟：给一个空的
    let old = try JSONDecoder().decode(Pomodoro.self, from: Data("{}".utf8))
    #expect(old.phase == .idle && old.lengths == .standard)
}

/// 休息时过了太久：不自己开始下一个专注
@Test func pomodoroStaleBreakStops() {
    var p = Pomodoro()
    _ = p.start(now: t0)
    _ = p.tick(now: at(25 * 60), calendar: utc)
    #expect(p.tick(now: at(25 * 60 + 5 * 60 + Pomodoro.staleAfter + 1), calendar: utc).isEmpty)
    #expect(p.phase == .idle)
}

/// 今天完成几个：跨过半夜清零
@Test func pomodoroCountsPerDay() {
    let midnight = Date(timeIntervalSince1970: 1_800_057_600)   // UTC 零点
    var p = Pomodoro(lengths: .init(focus: 60, shortBreak: 10, longBreak: 10))
    _ = p.start(now: midnight.addingTimeInterval(-120))
    _ = p.tick(now: midnight.addingTimeInterval(-60), calendar: utc)
    #expect(p.doneToday(now: midnight.addingTimeInterval(-30), calendar: utc) == 1)
    #expect(p.doneToday(now: midnight.addingTimeInterval(30), calendar: utc) == 0)
    _ = p.tick(now: midnight.addingTimeInterval(-50), calendar: utc)   // 休息完开始下一个
    _ = p.tick(now: midnight.addingTimeInterval(10), calendar: utc)    // 过了零点完成
    #expect(p.doneToday(now: midnight.addingTimeInterval(20), calendar: utc) == 1)
}

@Test func pomodoroClockText() {
    #expect(Pomodoro.clock(25 * 60) == "25:00")
    #expect(Pomodoro.clock(65.2) == "1:06")
    #expect(Pomodoro.clock(0) == "0:00")
}

/// 和 App 一样经过设置文件存一次再读回来：一点不差（设置文件里的日期只精确到秒，番茄钟自己存秒数）
@Test func pomodoroSavedInSettingsExactly() throws {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("pomo-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: dir) }
    let store = PetStore(root: dir)
    var s = AppSettings()
    _ = s.pomodoro.start(now: Date().addingTimeInterval(0.123_456))
    _ = s.pomodoro.tick(now: Date().addingTimeInterval(25 * 60 + 0.5))
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    try store.saveSettings(s)
    #expect(store.loadSettings().pomodoro == s.pomodoro)
}
