import CoreGraphics
import Testing
@testable import PetCore

private let frame = 1.0 / 60

private func lines(_ effects: [PetEffect]) -> [String] {
    effects.compactMap { if case .say(let s, _) = $0 { return s } else { return nil } }
}

private func standing(seed: UInt64 = 1) -> PetBrain {
    let b = PetBrain(rng: PetRandom(seed: seed))
    b.autoHide = false
    b.start()
    b.handle(.landed(impact: 0, settled: true))
    _ = b.drain()
    return b
}

private func tick(_ b: PetBrain, _ seconds: Double, _ input: BrainInput = BrainInput(dt: frame)) -> [PetEffect] {
    var out: [PetEffect] = []
    let end = b.t + seconds
    while b.t < end { b.tick(input); out += b.drain() }
    return out
}

// MARK: - 派谁去

/// 只派一只：离鼠标最近、有空、醒着的那只
@Test func oneGoesNearestToMouse() {
    var d = Dispatcher()
    let pets = [Dispatcher.Pet(id: 0, x: 100), Dispatcher.Pet(id: 1, x: 800), Dispatcher.Pet(id: 2, x: 500)]
    let p = d.plan(.screenshot, pets: pets, mouseX: 700, now: 0, quiet: false, frequency: .normal)
    #expect(p.map(\.id) == [1])
    #expect(p.first?.delay == 0)
}

/// 最近的那只被你拎着 / 睡着：派下一只；全都睡着就叫醒最近的
/// 开始打字只派一只；不打了大家都听（敲键盘那只不一定还离鼠标最近）
@Test func typingStartOneStopEveryone() {
    var d = Dispatcher()
    let pets = [Dispatcher.Pet(id: 0, x: 100), Dispatcher.Pet(id: 1, x: 800)]
    #expect(d.plan(.typingStarted, pets: pets, mouseX: 120, now: 0, quiet: false, frequency: .normal).map(\.id) == [0])
    #expect(d.plan(.typingStopped, pets: pets, mouseX: 790, now: 1, quiet: false, frequency: .normal).map(\.id).sorted() == [0, 1])
}

@Test func oneSkipsBusyAndSleepingPets() {
    var d = Dispatcher()
    var pets = [Dispatcher.Pet(id: 0, x: 100), Dispatcher.Pet(id: 1, x: 800, free: false), Dispatcher.Pet(id: 2, x: 500, awake: false)]
    #expect(d.plan(.downloaded(name: "a", path: "/a"), pets: pets, mouseX: 790, now: 0, quiet: false, frequency: .normal).map(\.id) == [0])
    pets = [Dispatcher.Pet(id: 0, x: 100, awake: false), Dispatcher.Pet(id: 1, x: 800, awake: false)]
    d.reset()
    #expect(d.plan(.downloaded(name: "a", path: "/a"), pets: pets, mouseX: 790, now: 0, quiet: false, frequency: .normal).map(\.id) == [1])
}

/// 大家一起：一只比一只晚一点，台词编号不同（不重样）
@Test func everyoneStaggered() {
    var d = Dispatcher()
    let pets = [Dispatcher.Pet(id: 0, x: 100), Dispatcher.Pet(id: 1, x: 800), Dispatcher.Pet(id: 2, x: 500)]
    let p = d.plan(.busy, pets: pets, mouseX: 750, now: 0, quiet: false, frequency: .normal, seed: 4)
    #expect(p.map(\.id) == [1, 2, 0])
    #expect(p.map(\.delay) == [0, Dispatcher.stagger, 2 * Dispatcher.stagger])
    let ls = ["a", "b", "c", "d"]
    #expect(Set(p.map { $0.cue.line(ls) }).count == 3)
}

/// 冷却：同一类事短时间内不重复；提醒频率「少一点」冷却翻倍、「多一点」减半
@Test func cooldownScalesWithFrequency() {
    let pets = [Dispatcher.Pet(id: 0, x: 0)]
    var d = Dispatcher()
    #expect(!d.plan(.screenshot, pets: pets, mouseX: nil, now: 0, quiet: false, frequency: .normal).isEmpty)
    #expect(d.plan(.screenshot, pets: pets, mouseX: nil, now: 19, quiet: false, frequency: .normal).isEmpty)
    #expect(!d.plan(.screenshot, pets: pets, mouseX: nil, now: 21, quiet: false, frequency: .normal).isEmpty)
    #expect(d.plan(.screenshot, pets: pets, mouseX: nil, now: 50, quiet: false, frequency: .fewer).isEmpty)
    #expect(!d.plan(.screenshot, pets: pets, mouseX: nil, now: 32, quiet: false, frequency: .more).isEmpty)
    // 别的事不受影响
    #expect(!d.plan(.copied(burst: false), pets: pets, mouseX: nil, now: 33, quiet: false, frequency: .normal).isEmpty)
}

/// 免打扰：一次性的小事不反应；状态类照样送到（不出声）；会议提醒照样出声
@Test func quietDropsMomentsKeepsStatesAndUrgent() {
    var d = Dispatcher()
    let pets = [Dispatcher.Pet(id: 0, x: 0), Dispatcher.Pet(id: 1, x: 300)]
    #expect(d.plan(.screenshot, pets: pets, mouseX: nil, now: 0, quiet: true, frequency: .normal).isEmpty)
    let hot = d.plan(.busy, pets: pets, mouseX: nil, now: 0, quiet: true, frequency: .normal)
    #expect(hot.count == 2 && hot.allSatisfy { $0.cue.quiet })
    let meet = d.plan(.meetingSoon(title: "周会", time: "10:00"), pets: pets, mouseX: nil, now: 0, quiet: true, frequency: .normal)
    #expect(meet.count == 1 && meet[0].cue.quiet == false)
    // 状态类不受冷却影响（热了 → 凉了 → 又热了，每次都要送到）
    #expect(d.plan(.busy, pets: pets, mouseX: nil, now: 1, quiet: false, frequency: .normal).count == 2)
}

/// 没有桌宠 / 一只有空的都没有：不派
@Test func nobodyToSend() {
    var d = Dispatcher()
    #expect(d.plan(.screenshot, pets: [], mouseX: nil, now: 0, quiet: false, frequency: .normal).isEmpty)
    let busy = [Dispatcher.Pet(id: 0, x: 0, free: false)]
    #expect(d.plan(.screenshot, pets: busy, mouseX: nil, now: 0, quiet: false, frequency: .normal).isEmpty)
    // 没派出去就不算冷却：马上再来一次能派
    #expect(!d.plan(.screenshot, pets: [Dispatcher.Pet(id: 0, x: 0)], mouseX: nil, now: 1, quiet: false, frequency: .normal).isEmpty)
}

// MARK: - 免打扰

@Test func quietStateReasons() {
    var q = QuietState()
    #expect(!q.isQuiet)
    q.apply(.meetingStarted("Zoom"))
    q.set(.fullscreen, true)
    #expect(q.reason == .meeting)
    q.apply(.meetingEnded)
    #expect(q.reason == .fullscreen)
    q.set(.fullscreen, false)
    q.apply(.focusStarted)
    #expect(q.reason == .focus)
    q.apply(.breakStarted)
    #expect(!q.isQuiet)
}

/// 全屏：窗口盖满整块屏幕（含菜单栏）才算；只是拉到最大（菜单栏下面）不算
@Test func fullscreenDetection() {
    let screens = [CGRect(x: 0, y: 0, width: 1440, height: 900), CGRect(x: 1440, y: 0, width: 1920, height: 1080)]
    #expect(QuietState.isFullscreen(frontWindows: [CGRect(x: 0, y: 0, width: 1440, height: 900)], screens: screens))
    #expect(QuietState.isFullscreen(frontWindows: [CGRect(x: 1440, y: 0, width: 1920, height: 1080)], screens: screens))
    #expect(!QuietState.isFullscreen(frontWindows: [CGRect(x: 0, y: 0, width: 1440, height: 875)], screens: screens))
    #expect(!QuietState.isFullscreen(frontWindows: [CGRect(x: 100, y: 100, width: 800, height: 600)], screens: screens))
    #expect(!QuietState.isFullscreen(frontWindows: [], screens: screens))
}

// MARK: - 联动项

@Test func everyHappeningBelongsToALinkAndHasDemo() {
    for l in PetLink.allCases {
        #expect(!l.name.isEmpty && !l.detail.isEmpty && !l.symbol.isEmpty)
        #expect(Happening.demo(l).allSatisfy { $0.link == l })
        if let end = Happening.demoEnd(l) { #expect(end.1.link == l && end.1.isState) }
    }
    #expect(PetLink.downloads.permission != nil && PetLink.calendar.permission != nil)
    #expect(!PetLink.downloads.defaultOn && !PetLink.calendar.defaultOn && !PetLink.typing.defaultOn)
    #expect(PetLink.heat.defaultOn && PetLink.copy.defaultOn)
}

/// 书和键盘要坐下才拿出来；睡着、被拎着时都收起来
@Test func propVisibility() {
    #expect(PropKind.fan.shown(in: .walking))
    #expect(!PropKind.book.shown(in: .walking))
    #expect(PropKind.book.shown(in: .sitting) && PropKind.keyboard.shown(in: .sitting))
    for k in PropKind.allCases { #expect(!k.shown(in: .sleeping) && !k.shown(in: .dragging)) }
}

// MARK: - 大脑的反应

/// 电脑热：拿扇子、隔几秒冒汗；凉下来放下扇子说一句
@Test func hotHoldsFanAndSweats() {
    let b = standing()
    b.perform(.busy, cue: Cue())
    #expect(b.hot && b.prop == .fan)
    #expect(!lines(b.drain()).isEmpty)
    let e = tick(b, 6)
    #expect(e.contains(.burst("💦", count: 1, size: 18, rise: 40)))
    b.perform(.cooled, cue: Cue())
    #expect(!b.hot && b.prop == nil)
    #expect(["凉快了~", "呼 舒服多了", "活过来了!"].contains(lines(b.drain()).first ?? ""))
    // 没热过就不说「凉快了」
    b.perform(.cooled, cue: Cue())
    #expect(lines(b.drain()).isEmpty)
}

/// 没电走得慢；插上电蹦一下
@Test func lowBatterySlowsDown() {
    let b = standing()
    let normal = b.walkSpeed
    b.perform(.batteryLow(15), cue: Cue())
    #expect(b.lowPower && b.walkSpeed < normal * 0.7)
    b.perform(.pluggedIn, cue: Cue())
    #expect(!b.lowPower)
    let e = b.drain()
    #expect(e.contains(.hop(380)))
}

/// 专注：坐下看书、一直坐着；休息时间到伸懒腰叫你
@Test func focusReadsUntilBreak() {
    // 在屏幕左半边：去左下角（第二只往里排一点）；在右半边：去右下角
    let left = standing()
    _ = tick(left, 0.1, BrainInput(dt: frame, feetX: 300))
    left.perform(.focusStarted, cue: Cue(index: 1, seed: 0, quiet: false))
    guard case .wander(let lx) = left.goal else { Issue.record("没有往左边走"); return }
    #expect(abs(lx - 205) < 0.5)
    let b = standing()
    _ = tick(b, 0.1, BrainInput(dt: frame, feetX: 1000))
    b.perform(.focusStarted, cue: Cue(index: 1, seed: 0, quiet: false))
    #expect(b.mode == .walking && b.prop == .book)
    guard case .wander(let x) = b.goal else { Issue.record("没有往右边走"); return }
    #expect(abs(x - 1235) < 0.5, "x=\(x)")
    b.handle(.arrived)
    _ = tick(b, 1)
    #expect(b.mode == .sitting && b.prop == .book)
    #expect(!b.meet("阿呆"))          // 看书时不起来打招呼
    // 专注中（免打扰）：一直坐着看书，饿了也不念叨
    b.quiet = true
    b.hunger = 10
    let quiet = tick(b, 600)
    #expect(b.mode == .sitting && b.activity == .reading && lines(quiet).isEmpty)
    b.quiet = false
    b.perform(.breakStarted, cue: Cue())
    #expect(b.mode == .stretching && b.prop == nil)
    #expect(["休息一下!", "起来动一动~", "休息时间到!"].contains(lines(b.drain()).last ?? ""))
}

/// 打字：坐下敲键盘，停了就起来
@Test func typingSitsWithKeyboard() {
    let b = standing()
    b.perform(.typingStarted, cue: Cue())
    _ = tick(b, 1)
    #expect(b.mode == .sitting && b.prop == .keyboard)
    b.perform(.typingStopped, cue: Cue())
    #expect(b.prop == nil && b.mode == .idle)
}

/// 叼来的文件：点一下在访达里显示，收起来；不点一分钟后自己收
/// 下载好了：小跑到近的屏幕边，叼起文件，回到原来的地方，说「到啦」
@Test func downloadFetchRunsToEdgeAndBack() {
    let b = standing()
    _ = tick(b, 0.1, BrainInput(dt: frame, feetX: 1000))
    b.perform(.downloaded(name: "a.zip", path: "/tmp/a.zip"), cue: Cue())
    #expect(b.isFetching && b.mode == .walking && b.prop == nil && b.walkSpeed > 90)
    guard case .wander(let edge) = b.goal else { Issue.record("没去屏幕边"); return }
    #expect(abs(edge - (1440 - 45)) < 0.5)
    #expect(!b.meet("阿呆"))                      // 取快递时不停下来打招呼
    b.petted()                                   // 半路被摸：开心一下，脚不停
    #expect(b.isFetching && b.mode == .walking)
    b.handle(.arrived)
    #expect(b.prop == .file(name: "a.zip", path: "/tmp/a.zip") && b.mode == .walking)
    guard case .wander(let back) = b.goal else { Issue.record("没往回走"); return }
    #expect(abs(back - 1000) < 0.5)
    _ = b.drain()
    b.handle(.arrived)
    #expect(!b.isFetching && b.mode == .happy)
    #expect(["你的文件到啦", "下载好了!", "「a.zip」到啦"].contains(lines(b.drain()).last ?? ""))
    // 半路被拖走：落地后直接把文件放在身边
    let c = standing()
    c.perform(.downloaded(name: "b.zip", path: "/tmp/b.zip"), cue: Cue())
    c.beginDrag(); _ = tick(c, 0.5)
    c.handle(.landed(impact: 0, settled: true))
    _ = tick(c, 0.2)
    #expect(!c.isFetching && c.prop == .file(name: "b.zip", path: "/tmp/b.zip"))
    // 饿着的时候：放下文件说完「到啦」，不会马上念叨饿
    c.hunger = 10
    c.perform(.downloaded(name: "d.zip", path: "/tmp/d.zip"), cue: Cue())
    c.handle(.arrived); _ = c.drain(); c.handle(.arrived)
    let said = lines(tick(c, 3))
    #expect(said.count == 1 && said[0].contains("到啦") || said == ["下载好了!"], "\(said)")
}

@Test func downloadedFileRevealOnPoke() {
    let b = standing()
    b.perform(.downloaded(name: "a.zip", path: "/tmp/a.zip"), cue: Cue())
    b.handle(.arrived); b.handle(.arrived)          // 取回来了
    #expect(b.prop == .file(name: "a.zip", path: "/tmp/a.zip"))
    _ = b.drain()
    b.beginDrag(); b.released(.poke)
    #expect(b.drain().contains(.revealFile("/tmp/a.zip")))
    #expect(b.prop == nil)
    b.handle(.landed(impact: 0, settled: true))
    b.perform(.downloaded(name: "b.zip", path: "/tmp/b.zip"), cue: Cue())
    b.handle(.arrived); b.handle(.arrived)
    #expect(b.prop != nil)
    _ = tick(b, PetBrain.fileHoldTime + 1)
    #expect(b.prop == nil)
}

/// 会议提醒：举牌走到屏幕中间；睡着的也叫醒；点一下知道了
@Test func meetingSignWalksToCenter() {
    let b = standing()
    b.toggleSleep(); _ = b.drain()
    b.perform(.meetingSoon(title: "周会", time: "10:00"), cue: Cue())
    #expect(b.prop == .sign("10:00\n周会"))
    #expect(b.mode != .sleeping)
    #expect(!b.meet("阿呆"))          // 举着牌子不停下来打招呼
    _ = tick(b, PetBrain.stretchLength + 0.2, BrainInput(dt: frame, feetX: 200))
    b.handle(.arrived)
    // 到了中间就站着举牌：不乱跑、饿了也不念叨（别把会议提醒盖掉）
    b.hunger = 10
    let held = tick(b, 30, BrainInput(dt: frame, feetX: 720))
    #expect(b.mode == .idle && lines(held).isEmpty)
    b.handle(.landed(impact: 0, settled: true))
    b.beginDrag(); b.released(.poke)
    #expect(b.prop == nil)
}

/// 免打扰：自己不主动说话（饿了不念叨、热了不喊），你摸它照样回你
@Test func quietSilencesChatterButNotReplies() {
    let b = standing()
    b.quiet = true
    b.hunger = 10
    let e = tick(b, 120)
    #expect(lines(e).isEmpty)
    b.perform(.busy, cue: Cue(quiet: true))
    #expect(lines(b.drain()).isEmpty && b.hot)
    b.petted()
    #expect(!lines(b.drain()).isEmpty)
}

/// 联动关掉了：它带来的状态悄悄收起来
@Test func forgetClearsLinkState() {
    let b = standing()
    b.perform(.busy, cue: Cue()); b.perform(.typingStarted, cue: Cue())
    _ = b.drain()
    b.forget(.heat)
    #expect(!b.hot)
    b.forget(.typing)
    #expect(b.activity == nil && b.prop == nil)
    #expect(lines(b.drain()).isEmpty)
}

// MARK: - 被会议提醒、开会打断后接着做

/// 专注看书时来了会议提醒：举牌时不去打字；点一下放下牌子后走回原来的位置接着看书
@Test func readingResumesAfterMeetingSign() {
    let b = standing()
    _ = tick(b, 0.1, BrainInput(dt: frame, feetX: 1000))
    b.perform(.focusStarted, cue: Cue(index: 1, seed: 0, quiet: false))
    b.handle(.arrived)
    _ = tick(b, 1, BrainInput(dt: frame, feetX: 1235))
    #expect(b.mode == .sitting && b.activity == .reading)
    b.perform(.meetingSoon(title: "周会", time: "10:00"), cue: Cue(quiet: true))
    #expect(b.prop == .sign("10:00\n周会") && b.activity == nil)
    b.perform(.typingStarted, cue: Cue())
    #expect(b.activity == nil)                   // 举着牌子不去打字
    b.handle(.arrived)
    _ = tick(b, 2, BrainInput(dt: frame, feetX: 720))
    b.beginDrag(); b.released(.poke)
    #expect(b.prop == .book && b.activity == .reading)
    b.handle(.landed(impact: 0, settled: true))
    _ = tick(b, 0.5, BrainInput(dt: frame, feetX: 720))
    guard b.mode == .walking, case .wander(let x) = b.goal else { Issue.record("没走回去 \(b.mode)"); return }
    #expect(abs(x - 1235) < 0.5)
    b.handle(.arrived)
    _ = tick(b, 1, BrainInput(dt: frame, feetX: 1235))
    #expect(b.mode == .sitting && b.prop == .book)
}

/// 打字时来了会议提醒：牌子自己放下后接着敲键盘；举牌时你已经不打了就不用接着
@Test func typingResumesAfterSignUnlessStopped() {
    let b = standing()
    b.perform(.typingStarted, cue: Cue()); _ = tick(b, 1)
    b.perform(.meetingSoon(title: "周会", time: "10:00"), cue: Cue())
    b.handle(.arrived)
    _ = tick(b, PetBrain.signHoldTime + 1, BrainInput(dt: frame, feetX: 720))
    #expect(b.activity == .typing && b.prop == .keyboard && b.mode == .sitting)

    let c = standing()
    c.perform(.typingStarted, cue: Cue()); _ = tick(c, 1)
    c.perform(.meetingSoon(title: "周会", time: "10:00"), cue: Cue())
    c.perform(.typingStopped, cue: Cue())
    c.handle(.arrived)
    _ = tick(c, PetBrain.signHoldTime + 1, BrainInput(dt: frame, feetX: 720))
    #expect(c.activity == nil && c.prop == nil)
}

/// 开会：看书的先放下躲起来，开完会接着看；躲着的时候打字不出来
@Test func meetingPausesActivityAndHidesFromTyping() {
    let b = standing()
    _ = tick(b, 0.1, BrainInput(dt: frame, feetX: 1000))
    b.perform(.focusStarted, cue: Cue())
    b.handle(.arrived); _ = tick(b, 1, BrainInput(dt: frame, feetX: 1330))
    b.quiet = true
    b.perform(.meetingStarted("腾讯会议"), cue: Cue(quiet: true))
    #expect(b.activity == nil && b.isHidden && b.prop == nil)
    b.perform(.meetingEnded, cue: Cue())
    #expect(b.activity == .reading && b.prop == .book)

    let c = standing()
    c.quiet = true
    c.perform(.meetingStarted("腾讯会议"), cue: Cue(quiet: true))
    c.perform(.typingStarted, cue: Cue(quiet: true))
    #expect(c.activity == nil && c.isHidden)     // 开会躲着：会议里打字不出来
    c.quiet = false
    c.perform(.meetingEnded, cue: Cue())
    #expect(c.activity == nil)                    // 开会前没在做事：开完会也不凭空打字
}

// MARK: - 只有跟班一只时说的那句

@Test func tagalongLines() {
    #expect(Happening.downloaded(name: "报告.pdf", path: "/tmp/x").tagalongLine == "「报告.pdf」下载好了")
    #expect(Happening.meetingSoon(title: "周会", time: "10:30").tagalongLine == "10:30 要开会：周会")
    #expect(Happening.batteryLow(10).tagalongLine == "电量只剩 10% 了")
    // 打字、复制这些不说（跟班就在指针旁边，太吵）
    #expect(Happening.typingStarted.tagalongLine == nil)
    #expect(Happening.copied(burst: true).tagalongLine == nil)
    #expect(Happening.busy.tagalongLine == nil)
}
