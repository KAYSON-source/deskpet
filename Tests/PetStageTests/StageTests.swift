import AppKit
import Testing
import PetCore
@testable import PetStage

@MainActor private func tinyAssets() -> PetAssets {
    let px = Bitmap.render(8, 8) { $0.setFillColor(.white); $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    return PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)
}

/// 隐藏：所有窗口都拿走，隐藏期间新上场的也藏着；显示：全部回来
@MainActor @Test func concealHidesAllPetsAndRevealBringsThemBack() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { for x in stage.actors { stage.remove(x) } }
    #expect(a.panel.isVisible)

    stage.setConcealed(true)
    #expect(stage.isConcealed && a.isConcealed && !a.panel.isVisible)

    let b = stage.add(id: nil, name: "二号", assets: tinyAssets(), style: .paper)
    #expect(b.isConcealed && !b.panel.isVisible)

    stage.setConcealed(false)
    #expect(!stage.isConcealed && a.panel.isVisible && b.panel.isVisible)
}

/// 隐藏期间不按在桌面上的速度饿，而是按离线补算（每小时 25）
@MainActor @Test func concealedTimeCountsAsOffline() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    a.stats = PetStats(hunger: 80)
    stage.setConcealed(true)
    var s = a.stats
    s.updatedAt = Date().addingTimeInterval(-2 * 3600)     // 假装已经藏了 2 小时
    a.stats = s
    stage.setConcealed(false)
    #expect(abs(a.stats.hunger - 30) < 0.1)
}

/// 隐藏时不掉食物（没人能看见、也没人去吃）
@MainActor @Test func noFoodWhileConcealed() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    stage.setConcealed(true)
    stage.spawnFood()
    #expect(stage.foods.isEmpty)
}

/// Mac 睡着（合盖）那段时间按离线算：每小时饿 25，最多饿到 20；醒来后接着正常饿
@MainActor @Test func systemSleepCountsAsOffline() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    a.stats = PetStats(hunger: 80)
    stage.willSleep()
    #expect(stage.systemAsleep)
    var s = a.stats
    s.updatedAt = Date().addingTimeInterval(-8 * 3600)     // 假装睡了一整晚
    a.stats = s
    stage.didWake()
    #expect(!stage.systemAsleep)
    #expect(abs(a.stats.hunger - 20) < 0.1)                 // 饿到下限为止，没饿坏
}

/// 隐藏着的时候 Mac 睡了又醒：不重复补算（隐藏本身已经按离线算了）
@MainActor @Test func sleepWhileConcealedDoesNotDoubleCount() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    a.stats = PetStats(hunger: 80)
    stage.setConcealed(true)
    var s = a.stats
    s.updatedAt = Date().addingTimeInterval(-3600)          // 藏了 1 小时
    a.stats = s
    stage.willSleep(); stage.didWake()
    #expect(a.stats.updatedAt < Date().addingTimeInterval(-3000))   // 睡眠没有动它的时间
    stage.setConcealed(false)
    #expect(abs(a.stats.hunger - 55) < 0.1)
}

/// 藏着的时候你离开又回来了：显示出来后它们知道你在（不会一直睡）
@MainActor @Test func presenceChangesWhileConcealedAreDeliveredOnReveal() {
    _ = NSApplication.shared
    let bus = EventBus()
    let stage = Stage(bus: bus)
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    bus.publish(.userAway)
    #expect(a.userAway)
    stage.setConcealed(true)
    bus.publish(.userBack)
    #expect(a.userAway)                                     // 藏着：先不打扰
    stage.setConcealed(false)
    #expect(!a.userAway)

    stage.setConcealed(true)                                // 反过来：藏着时你走了
    bus.publish(.userAway)
    bus.publish(.lateNight)                                 // 过时的催睡不补
    stage.setConcealed(false)
    #expect(a.userAway)
}

/// 拔掉显示器：窗口所在的屏幕没了 → 算看不见；躲边只露一半 → 还算看得见
@Test func windowVisibilityAcrossScreens() {
    let main = CGRect(x: 0, y: 0, width: 1440, height: 875)
    let side = CGRect(x: 1440, y: 0, width: 1920, height: 1055)
    let onSide = CGRect(x: 2000, y: 100, width: 320, height: 300)
    #expect(Stage.visibleScreen(for: onSide, on: [main, side], docked: false) == 1)
    #expect(Stage.visibleScreen(for: onSide, on: [main], docked: false) == nil)           // 右边那块被拔了
    let dockedLeft = CGRect(x: -160, y: 100, width: 320, height: 300)
    #expect(Stage.visibleScreen(for: dockedLeft, on: [main], docked: true) == 0)
    let sliver = CGRect(x: -310, y: 100, width: 320, height: 300)
    #expect(Stage.visibleScreen(for: sliver, on: [main], docked: false) == nil)           // 只剩 10 点宽：等于看不见
}

/// 屏幕布局变了、桌宠已经看不见：叫回主屏幕
@MainActor @Test func lostPetIsRecalledWhenScreensChange() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    a.recall(to: CGPoint(x: -50_000, y: -50_000))           // 假装它在一块已经拔掉的屏幕上
    stage.recoverPositions(in: [CGRect(x: 0, y: 0, width: 1400, height: 820)])
    a.update(1.0 / 60, now: 0)
    #expect(abs(a.windowFrame.midX - 700) < 5)
}

/// 真的接上了系统通知：系统说「要睡了 / 醒了」「屏幕变了」，舞台都会处理
@MainActor @Test func stageListensToSystemNotifications() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    let ws = NSWorkspace.shared.notificationCenter
    ws.post(name: NSWorkspace.willSleepNotification, object: NSWorkspace.shared)
    #expect(stage.systemAsleep)
    ws.post(name: NSWorkspace.didWakeNotification, object: NSWorkspace.shared)
    #expect(!stage.systemAsleep)

    a.recall(to: CGPoint(x: -50_000, y: -50_000))           // 在一块「不存在」的屏幕上
    a.update(1.0 / 60, now: 0)
    NotificationCenter.default.post(name: NSApplication.didChangeScreenParametersNotification, object: NSApp)
    a.update(1.0 / 60, now: 0)
    #expect(Stage.visibleScreen(for: a.bodyFrame, on: NSScreen.screens.map(\.visibleFrame), docked: false) != nil)
}

/// 设置页改大小：所有桌宠马上变，脚底不动；之后上场的也是这个大小。窗口只放大、不缩小
@MainActor @Test func petScaleAppliesToEveryPetAndKeepsFeetInPlace() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { for x in stage.actors { stage.remove(x) } }
    let f0 = a.windowFrame
    #expect(a.scale == 1 && f0.width == 320 && f0.height == 330)

    stage.petScale = 1.5
    let f1 = a.windowFrame
    #expect(a.scale == 1.5)
    #expect(f1.width == 480 && f1.height == 495)
    #expect(abs(f1.midX - f0.midX) < 0.5 && f1.minY == f0.minY)   // 脚底中心没动

    stage.petScale = 0.7
    #expect(a.scale == 0.7 && a.windowFrame.width == 320)          // 小一点时窗口还是标准大小（气泡要地方放）
    let b = stage.add(id: nil, name: "二号", assets: tinyAssets(), style: .paper)
    #expect(b.scale == 0.7)

    stage.petScale = 9                                              // 超出范围：夹住
    #expect(a.scale == 1.5 && b.scale == 1.5)
}

@MainActor @Test func reminderFrequencyReachesEveryPet() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .hoodie)
    defer { for x in stage.actors { stage.remove(x) } }
    #expect(a.reminders == .normal)
    stage.reminders = .more
    #expect(a.reminders == .more)
    let b = stage.add(id: nil, name: "二号", assets: tinyAssets(), style: .hoodie)
    #expect(b.reminders == .more)
}

@MainActor @Test func previewDoesNotAffectLiveState() {
    let stage = Stage(bus: EventBus())
    var count = 0
    stage.onTally = { _, n in count += n }
    stage.preview(.downloads)
    stage.preview(.screenshot)
    #expect(count == 0)
    stage.dispatch(.downloaded(name: "two", path: "/tmp/example", count: 2), force: true)
    #expect(count == 2)
    stage.preview(.pomodoro)
    #expect(!stage.quiet.reasons.contains(.focus))
    stage.dispatch(.focusStarted, force: true)
    stage.preview(.pomodoro)
    #expect(stage.quiet.reasons.contains(.focus))
    stage.dispatch(.focusEnded, force: true)
    #expect(!stage.quiet.reasons.contains(.focus))
}

@MainActor @Test func wakeRechecksLostBodyEvenWithoutScreenNotification() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(a) }
    a.recall(to: CGPoint(x: -50_000, y: -50_000))
    stage.willSleep()
    stage.didWake()
    #expect(NSScreen.screens.contains { $0.visibleFrame.contains(a.feet) })
}

@Test func dockSliverAndLargestVisibleBody() {
    let main = CGRect(x: 0, y: 0, width: 1440, height: 900)
    let left = main.offsetBy(dx: -1440, dy: 0)
    let body = CGRect(x: -79, y: 20, width: 100, height: 160)
    #expect(Stage.visibleScreen(for: body, on: [main], docked: false) == nil)
    #expect(Stage.visibleScreen(for: body, on: [main], docked: true) == 0)
    #expect(Stage.visibleScreen(for: body, on: [main, left], docked: true) == 1)
    #expect(Stage.visibleScreen(for: body, on: [main, left], docked: true, preferred: 0) == 0)
    #expect(Stage.visibleScreen(for: body, on: [main, left], docked: false, preferred: 0) == 1)
    #expect(Stage.visibleScreen(for: body.offsetBy(dx: -21, dy: 0), on: [main], docked: true) == nil)
    #expect(Stage.visibleScreen(for: body.offsetBy(dx: 9, dy: 0), on: [main], docked: false) == 0)
}

@MainActor @Test func unplugIgnoresTransparentPaddingAndReconnectKeepsPosition() {
    _ = NSApplication.shared
    let main = CGRect(x: 0, y: 0, width: 1440, height: 900)
    let left = main.offsetBy(dx: -1440, dy: 0)
    let stage = Stage(bus: EventBus())
    let styles: [PetStyle] = [.hoodie, .suit, .uniform, .cat, .mochi, .paper]
    for style in styles {
        let a = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: style)
        defer { stage.remove(a) }
        for k in [0.7, 1.0, 1.5] {
            a.setScale(k)
            let from = CGPoint(x: -95, y: 200)
            a.recall(to: from)
            #expect(a.windowFrame.width / 2 + from.x >= 30)
            #expect(a.bodyFrame.maxX < 30)
            stage.recoverPositions(in: [main, left])
            #expect(a.feet == from)
            stage.recoverPositions(in: [])
            #expect(a.feet == from)
            stage.recoverPositions(in: [main])
            #expect(main.contains(a.feet))
            let restored = a.feet
            stage.recoverPositions(in: [main, left])
            #expect(a.feet == restored)
        }
    }
}

@MainActor @Test func resizeAndSleepDoNotRevealOrReplaceFollower() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: UUID(), name: "A", assets: tinyAssets(), style: .cat)
    let b = stage.add(id: UUID(), name: "B", assets: tinyAssets(), style: .suit)
    let f = stage.add(id: UUID(), name: "F", assets: tinyAssets(), style: .mochi)
    defer { for actor in stage.actors { stage.remove(actor) } }
    stage.setFollower(f)
    stage.setConcealed(true)
    a.recall(to: CGPoint(x: 1200, y: 600))
    b.recall(to: CGPoint(x: 100, y: -500))
    let smaller = CGRect(x: 0, y: 0, width: 800, height: 600)
    stage.willSleep()
    stage.recoverPositions(in: [smaller])
    #expect(a.feet.x == 1200 && b.feet.y == -500)
    stage.didWake()
    stage.recoverPositions(in: [.zero, smaller])
    #expect(smaller.contains(a.feet) && smaller.contains(b.feet))
    #expect(stage.isConcealed && stage.follower === f)
    #expect(stage.actors.allSatisfy { !$0.panel.isVisible })
}


@MainActor @Test func monitorWakeRevalidatesBodyAndKeepsOtherPetsInPlace() throws {
    _ = NSApplication.shared
    let home = try #require(NSScreen.screens.first?.visibleFrame)
    let stage = Stage(bus: EventBus())
    let stable = stage.add(id: UUID(), name: "A", assets: tinyAssets(), style: .cat)
    let lost = stage.add(id: UUID(), name: "B", assets: tinyAssets(), style: .hoodie)
    defer { for a in stage.actors { stage.remove(a) } }
    stable.recall(to: CGPoint(x: home.midX, y: home.midY))
    let keep = stable.feet
    lost.recall(to: CGPoint(x: -50_000, y: -50_000))
    NSWorkspace.shared.notificationCenter.post(name: NSWorkspace.screensDidWakeNotification, object: NSWorkspace.shared)
    #expect(home.contains(lost.feet))
    #expect(stable.feet == keep)
    let returned = lost.feet
    stage.recoverDisplayPositions()
    #expect(lost.feet == returned)
}

@MainActor @Test func rapidFeedingBoundsWindowsAndProtectsHeldFood() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let pet = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: .hoodie)
    defer { stage.setConcealed(true); stage.remove(pet) }
    stage.spawnFood(near: pet)
    let held = stage.foods[0]
    held.held = true
    stage.spawnFood(near: pet)
    let oldest = stage.foods[1]
    for _ in 0..<30 { stage.spawnFood(near: pet) }
    #expect(stage.foodCount == 12)
    #expect(stage.foods.first === held && held.panel.isVisible)
    #expect(!oldest.panel.isVisible)
    stage.setConcealed(true)
    #expect(stage.foodCount == 0 && !held.panel.isVisible)
    stage.spawnFood(near: pet)
    #expect(stage.foodCount == 0)
}

@MainActor @Test func foodLeavesWithLastPet() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "A", assets: tinyAssets(), style: .hoodie)
    let b = stage.add(id: UUID(), name: "B", assets: tinyAssets(), style: .cat)
    defer { stage.setConcealed(true) }
    stage.spawnFood(near: a)
    stage.remove(a)
    #expect(stage.foodCount == 1)
    stage.remove(b)
    #expect(stage.foodCount == 0)
}

@MainActor @Test func lateFeedingCannotCreateAnOrphanWindow() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let old = stage.add(id: nil, name: "A", assets: tinyAssets(), style: .hoodie)
    stage.remove(old)
    let new = stage.add(id: nil, name: "B", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(new) }
    stage.spawnFood(near: old)
    #expect(stage.foodCount == 0)
    stage.spawnFood(near: new)
    #expect(stage.foodCount == 1)
}

@MainActor @Test func stationaryWindowStillFollowsAfterSystemMovesIt() throws {
    _ = NSApplication.shared
    let area = try #require(NSScreen.screens.first?.visibleFrame)
    let stage = Stage(bus: EventBus())
    let pet = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(pet) }
    let home = CGPoint(x: area.midX + 0.25, y: area.midY)
    pet.recoverOnScreen(at: home)
    let original = pet.windowFrame.origin
    pet.panel.setFrameOrigin(CGPoint(x: original.x + 60, y: original.y))
    #expect(abs(pet.windowFrame.minX - original.x) > 30)
    pet.recoverOnScreen(at: home)
    #expect(abs(pet.windowFrame.minX - original.x) < 1)
}

@MainActor @Test func displaySleepDoesNotOverrideConcealmentOrSystemSleep() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let ws = NSWorkspace.shared.notificationCenter
    func screen(_ asleep: Bool) {
        ws.post(name: asleep ? NSWorkspace.screensDidSleepNotification : NSWorkspace.screensDidWakeNotification,
                object: NSWorkspace.shared)
    }
    screen(true)
    #expect(stage.renderingPaused && !stage.systemAsleep)
    stage.screensDidChange()
    #expect(stage.renderingPaused)
    stage.setConcealed(true)
    screen(false)
    #expect(stage.renderingPaused && stage.isConcealed)
    stage.setConcealed(false)
    #expect(!stage.renderingPaused)

    stage.willSleep()
    screen(true)
    stage.didWake()
    #expect(stage.renderingPaused)
    screen(false)
    #expect(!stage.renderingPaused)
    screen(true)
    stage.willSleep()
    screen(false)
    #expect(stage.renderingPaused)
    stage.didWake()
    #expect(!stage.renderingPaused)
}

@MainActor @Test func calmPetStillRespondsToMotion() throws {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let pet = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: .hoodie)
    defer { stage.remove(pet) }
    let area = try #require(NSScreen.screens.first?.visibleFrame)
    let origin = CGPoint(x: area.midX, y: area.minY)
    pet.recoverOnScreen(at: origin)
    pet.force(.idle)
    pet.update(1.0/30, now: 1, pointer: .init(x: area.maxX, y: area.maxY))
    #expect(pet.isCalm)
    pet.force(.walking, walkTo: area.maxX - 70)
    pet.update(1.0/60, now: 1.017, pointer: .init(x: area.maxX, y: area.maxY))
    #expect(!pet.isCalm && pet.feet.x > origin.x)
    stage.setConcealed(true)
    stage.requestMotion()
    #expect(stage.renderingPaused)
}

@Test func upperScreenOwnsLandedFeetRegardlessOfOrder() throws {
    let lower = CGRect(x: 0, y: 0, width: 1920, height: 1080)
    let upper = lower.offsetBy(dx: 0, dy: lower.height)
    for screens in [[lower, upper], [upper, lower]] {
        for scale in [0.7, 1, 1.5] {
            let body = PetBody()
            body.scale = scale
            body.place(at: CGPoint(x: upper.midX, y: upper.maxY - 220 * scale))
            var mode = PetMode.falling
            let shape = CGRect(x: -50, y: 0, width: 100, height: 150)
            for frame in 1...300 {
                let area = try #require(screenAtPoint(body.feet, on: screens, frame: { $0 }))
                let events = body.step(dt: 1.0/60, now: Double(frame)/60, mode: mode, area: area, shape: shape)
                for event in events {
                    if case .landed(_, true) = event { mode = .idle }
                    if case .lostGround = event { mode = .falling }
                }
                if body.feet.y < upper.minY { Issue.record("穿过接缝"); break }
                if frame >= 240 { #expect(body.feet.y == upper.minY) }
            }
            #expect(mode == .idle)
        }
    }
}

@MainActor @Test func paperHatFitsOnRecallAndWhenLeavingFollower() throws {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let pet = stage.add(id: nil, name: "QA", assets: tinyAssets(), style: .paper)
    defer { stage.remove(pet) }
    let area = try #require(NSScreen.screens.first?.visibleFrame)
    for k in [0.7, 1.0, 1.5] {
        pet.setScale(k)
        let p = CGPoint(x: area.midX, y: area.maxY - 220 * k)
        pet.setOutfit(Outfit(hat: .party))
        let height = try #require(pet.rig.fallingHeight) * k
        pet.recall(to: p)
        #expect(pet.feet.y + height <= area.maxY)
        #expect(pet.windowFrame.height >= height + 44)
        stage.setFollower(pet)
        stage.tagalong?.place(at: p)
        stage.setFollower(nil)
        #expect(pet.feet.y + height <= area.maxY)
        pet.setOutfit(Outfit())
        pet.recall(to: p)
        #expect(pet.feet == p)
    }
}
