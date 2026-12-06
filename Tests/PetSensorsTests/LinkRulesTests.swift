import Foundation
import Testing
@testable import PetSensors
import PetCore

// MARK: - 电脑热

/// 每 2 秒喂一次同样的读数，喂 seconds 秒，收集发出来的事
private func feed(_ r: inout HeatRule, load: Double, thermal: Thermal = .nominal, from t0: Double, seconds: Double) -> [Happening] {
    var out: [Happening] = []
    var t = t0
    while t <= t0 + seconds { out += r.update(load: load, thermal: thermal, now: t); t += 2 }
    return out
}

/// 尖峰不算：高 20 秒又下来，不热
@Test func shortSpikeIsNotHot() {
    var r = HeatRule()
    #expect(feed(&r, load: 0.95, from: 0, seconds: 20).isEmpty)
    #expect(feed(&r, load: 0.2, from: 22, seconds: 10).isEmpty)
    #expect(feed(&r, load: 0.95, from: 34, seconds: 20).isEmpty)
    #expect(!r.hot)
}

/// 持续 30 秒很忙 → 热（只发一次）；闲下来 20 秒 → 凉快了
@Test func sustainedLoadIsHotThenCools() {
    var r = HeatRule()
    #expect(feed(&r, load: 0.85, from: 0, seconds: 60) == [.busy])
    #expect(r.hot)
    // 在门槛中间（不高也不够低）：还算热
    #expect(feed(&r, load: 0.55, from: 62, seconds: 60).isEmpty)
    #expect(feed(&r, load: 0.1, from: 124, seconds: 30) == [.cooled])
    #expect(!r.hot)
}

/// 系统说发热严重：马上过热；系统降温、CPU 不再持续高 → 凉快了
@Test func thermalPressureOverheats() {
    var r = HeatRule()
    #expect(r.update(load: 0.3, thermal: .serious, now: 0) == [.overheated])
    #expect(r.update(load: 0.3, thermal: .critical, now: 2).isEmpty)
    #expect(r.update(load: 0.5, thermal: .fair, now: 4) == [.cooled])
    #expect(!r.hot && !r.overheated)
}

// MARK: - 电量

@Test func batteryWarnsAt20And10ThenPlugIn() {
    var r = BatteryRule()
    #expect(r.update(percent: 35, onAC: false).isEmpty)
    #expect(r.update(percent: 20, onAC: false) == [.batteryLow(20)])
    #expect(r.update(percent: 18, onAC: false).isEmpty)          // 同一档只说一次
    #expect(r.update(percent: 10, onAC: false) == [.batteryLow(10)])
    #expect(r.update(percent: 9, onAC: false).isEmpty)
    #expect(r.update(percent: 9, onAC: true) == [.pluggedIn])
    #expect(r.update(percent: 12, onAC: true).isEmpty)
    // 拔了再掉下去：重新提醒
    #expect(r.update(percent: 12, onAC: false) == [.batteryLow(12)])
}

/// 一下子掉过两档（睡醒只剩 8%）只提醒一次；没提醒过的插电不说话；一直插着电不提醒
@Test func batteryEdgeCases() {
    var r = BatteryRule()
    #expect(r.update(percent: 8, onAC: false) == [.batteryLow(8)])
    #expect(r.update(percent: 7, onAC: false).isEmpty)
    var quiet = BatteryRule()
    #expect(quiet.update(percent: 50, onAC: false).isEmpty)
    #expect(quiet.update(percent: 50, onAC: true).isEmpty)
    var plugged = BatteryRule()
    #expect(plugged.update(percent: 5, onAC: true).isEmpty)
}

// MARK: - 开会

@Test func meetingNeedsAppAndMic() {
    var r = MeetingRule()
    // 只开着 App、没在用麦克风：不算
    for _ in 0..<5 { #expect(r.update(app: "Zoom", micInUse: false) == nil) }
    // 麦克风在用，但没有会议 App（比如语音输入）：不算
    for _ in 0..<5 { #expect(r.update(app: nil, micInUse: true) == nil) }
    #expect(r.update(app: "Zoom", micInUse: true) == nil)
    #expect(r.update(app: "Zoom", micInUse: true) == .meetingStarted("Zoom"))
    #expect(r.update(app: "Zoom", micInUse: true) == nil)
    // 中间断一下（静音、切设备）不算结束
    for _ in 0..<(MeetingRule.endAfter - 1) { #expect(r.update(app: "Zoom", micInUse: false) == nil) }
    #expect(r.update(app: "Zoom", micInUse: true) == nil)
    for _ in 0..<(MeetingRule.endAfter - 1) { #expect(r.update(app: "Zoom", micInUse: false) == nil) }
    #expect(r.update(app: nil, micInUse: false) == .meetingEnded)
    #expect(r.inMeeting == nil)
}

@Test func meetingAppsAndGames() {
    #expect(MeetingRule.meetingApps.contains("us.zoom.xos") && MeetingRule.meetingApps.contains("com.tencent.meeting"))
    #expect(GameRule.isGame(category: "public.app-category.games"))
    #expect(GameRule.isGame(category: "public.app-category.puzzle-games"))
    #expect(!GameRule.isGame(category: "public.app-category.productivity"))
    #expect(!GameRule.isGame(category: nil))
}

// MARK: - 复制

@Test func copyCountsChangesOnly() {
    var r = CopyRule()
    #expect(r.update(changeCount: 36, now: 0) == nil)        // 第一次只记下来
    #expect(r.update(changeCount: 36, now: 1) == nil)
    #expect(r.update(changeCount: 37, now: 2) == .copied(burst: false))
    // 一分钟里第 8 次：搬运
    var last: Happening?
    for k in 0..<7 { last = r.update(changeCount: 38 + k, now: 3 + Double(k)) }
    #expect(last == .copied(burst: true))
    // 过了一分钟又是普通的一次
    #expect(r.update(changeCount: 100, now: 200) == .copied(burst: false))
}

// MARK: - 截图

@Test func screenshotOnlyFreshOnce() {
    var r = ScreenshotRule()
    let now = Date()
    #expect(r.added(path: "/a.png", created: now.addingTimeInterval(-1), now: now) == .screenshot)
    #expect(r.added(path: "/a.png", created: now.addingTimeInterval(-1), now: now) == nil)      // 同一张不再算
    #expect(r.added(path: "/old.png", created: now.addingTimeInterval(-3600), now: now) == nil) // 以前的（被挪过来的）不算
    #expect(r.added(path: "/x.png", created: nil, now: now) == nil)
}

// MARK: - 下载完成

private func item(_ name: String, _ size: Int64 = 1000, q: Bool = true, dir: Bool = false) -> DownloadItem {
    DownloadItem(name: name, size: size, isDirectory: dir, quarantined: q)
}

/// 启动时已经在的不算；Chrome：先是 .crdownload，改名成正式名字、大小 2 秒不变才算
@Test func chromeDownloadCountsAfterRenameAndSettle() {
    var r = DownloadRule()
    #expect(r.update([item("旧的.pdf")], now: 0).isEmpty)
    #expect(r.update([item("旧的.pdf"), item("照片.zip.crdownload", 10)], now: 1).isEmpty)
    #expect(r.update([item("旧的.pdf"), item("照片.zip.crdownload", 5000)], now: 2).isEmpty)
    #expect(r.update([item("旧的.pdf"), item("照片.zip", 9000)], now: 3).isEmpty)   // 刚改名：等一等
    #expect(r.update([item("旧的.pdf"), item("照片.zip", 9000)], now: 4).isEmpty)
    #expect(r.update([item("旧的.pdf"), item("照片.zip", 9000)], now: 5) == ["照片.zip"])
    #expect(r.update([item("旧的.pdf"), item("照片.zip", 9000)], now: 9).isEmpty)  // 只说一次
}

/// Firefox：先放一个 0 字节的正式名字 + .part；.part 还在就不算
@Test func firefoxPlaceholderWaitsForPart() {
    var r = DownloadRule()
    _ = r.update([], now: 0)
    for t in stride(from: 1.0, through: 6, by: 1) {
        #expect(r.update([item("a.dmg", 0), item("a.dmg.part", Int64(t) * 100)], now: t).isEmpty)
    }
    #expect(r.update([item("a.dmg", 600)], now: 7).isEmpty)
    #expect(r.update([item("a.dmg", 600)], now: 9) == ["a.dmg"])
}

/// 还在变大的（拷贝中）不算；大小稳定了才算
@Test func growingFileWaitsUntilStable() {
    var r = DownloadRule()
    _ = r.update([], now: 0)
    #expect(r.update([item("big.mov", 100)], now: 1).isEmpty)
    #expect(r.update([item("big.mov", 200)], now: 2).isEmpty)
    #expect(r.update([item("big.mov", 300)], now: 3.5).isEmpty)
    #expect(r.hasPending)
    #expect(r.update([item("big.mov", 300)], now: 5.5) == ["big.mov"])
    #expect(!r.hasPending)
}

/// 自己拖进来的（没有隔离标记）、隐藏文件、Safari 的 .download 包都不算；同时下好几个合成一件事
@Test func ignoresNonDownloadsAndBatches() {
    var r = DownloadRule()
    _ = r.update([], now: 0)
    let mixed = [item("拖进来的.txt", q: false), item(".DS_Store"), item("x.download", dir: true),
                 item("b.png"), item("a.png")]
    _ = r.update(mixed, now: 1)
    let done = r.update(mixed, now: 3.2)
    #expect(done == ["a.png", "b.png"])
    let h = DownloadRule.happening(done, folder: URL(fileURLWithPath: "/tmp/dl"))
    #expect(h == .downloaded(name: "a.png 等 2 个", path: "/tmp/dl/a.png"))
    #expect(DownloadRule.happening(["c.pdf"], folder: URL(fileURLWithPath: "/tmp/dl"))
            == .downloaded(name: "c.pdf", path: "/tmp/dl/c.pdf"))
}

/// 删掉了再下一个同名的：照样算；没下完就被删掉：不算
@Test func redownloadSameNameCountsAgain() {
    var r = DownloadRule()
    _ = r.update([item("f.pdf")], now: 0)
    _ = r.update([], now: 1)                      // 删掉了
    _ = r.update([item("f.pdf", 50)], now: 2)
    #expect(r.update([item("f.pdf", 50)], now: 4) == ["f.pdf"])
    _ = r.update([item("f.pdf", 50), item("g.pdf", 5)], now: 5)
    #expect(r.update([item("f.pdf", 50)], now: 8).isEmpty)   // g 半路没了
    #expect(!r.hasPending)
}

// MARK: - 会议提醒

private let base = Date(timeIntervalSince1970: 1_800_000_000)
private func ev(_ id: String, in minutes: Double, long: Double = 30, allDay: Bool = false, cal: String = "work",
                declined: Bool = false, canceled: Bool = false, title: String = "周会") -> CalendarEvent {
    let s = base.addingTimeInterval(minutes * 60)
    return CalendarEvent(id: id, title: title, start: s, end: s.addingTimeInterval(long * 60), allDay: allDay,
                         calendarID: cal, declined: declined, canceled: canceled)
}

/// 开始前 5 分钟提醒一次；早了不提醒，提醒过不再提醒
@Test func remindsOnceInsideLead() {
    var r = MeetingReminderRule()
    let e = ev("a", in: 10)
    #expect(r.due([e], now: base, lead: 300).isEmpty)                                  // 还有 10 分钟
    #expect(r.due([e], now: base.addingTimeInterval(5 * 60 - 1), lead: 300).isEmpty)  // 还有 5 分 1 秒
    #expect(r.due([e], now: base.addingTimeInterval(5 * 60), lead: 300) == [e])        // 正好 5 分钟
    #expect(r.due([e], now: base.addingTimeInterval(6 * 60), lead: 300).isEmpty)      // 不重复
    // 改了时间：算新的，到时候再提醒
    let moved = ev("a", in: 20)
    #expect(r.due([moved], now: base.addingTimeInterval(16 * 60), lead: 300) == [moved])
}

/// 全天的、跨一整天的、拒绝了的、取消了的、不看的日历：都不提醒；已经开始的不补
@Test func skipsWhatShouldNotRemind() {
    var r = MeetingReminderRule()
    let now = base
    let events = [ev("allday", in: 3, allDay: true), ev("long", in: 3, long: 24 * 60), ev("no", in: 3, declined: true),
                  ev("gone", in: 3, canceled: true), ev("home", in: 3, cal: "life"), ev("started", in: -1),
                  ev("ok", in: 3)]
    #expect(r.due(events, now: now, lead: 300, calendarsOff: ["life"]).map(\.id) == ["ok"])
}

/// 提前几分钟可以改；同一时间两个会举一块牌子；标题太长截断、没标题有个说法
@Test func leadAndSignText() {
    var r = MeetingReminderRule()
    let a = ev("a", in: 9, title: "产品评审"), b = ev("b", in: 9, title: "1:1")
    #expect(r.due([a, b], now: base, lead: 300).isEmpty)
    let due = r.due([a, b], now: base, lead: 600)
    #expect(due.count == 2)
    var cal = Calendar(identifier: .gregorian); cal.timeZone = TimeZone(identifier: "Asia/Shanghai")!
    let h = MeetingReminderRule.happening(due, calendar: cal)
    let hm = cal.dateComponents([.hour, .minute], from: a.start)
    #expect(h == .meetingSoon(title: "产品评审 等 2 个", time: String(format: "%d:%02d", hm.hour!, hm.minute!)))
    let long = ev("l", in: 1, title: String(repeating: "很长的标题", count: 10))
    if case .meetingSoon(let t, _)? = MeetingReminderRule.happening([long]) { #expect(t.count == 24) }
    if case .meetingSoon(let t, _)? = MeetingReminderRule.happening([ev("x", in: 1, title: "  ")]) { #expect(t == "（没有标题的日程）") }
    #expect(MeetingReminderRule.happening([]) == nil)
}
