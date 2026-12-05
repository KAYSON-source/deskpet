import Foundation
import Testing
import PetCore
@testable import PetSensors

// MARK: - 用户离开 / 回来

@Test func userAwayAfterThreeMinutesThenBackOnActivity() {
    var t = IdleTracker()
    func u(_ idle: Double) -> PetEvent? { t.update(idle: idle) }
    #expect(u(10) == nil)
    #expect(u(179) == nil)
    #expect(u(181) == .userAway)
    #expect(u(600) == nil)      // 只报一次
    #expect(u(0.2) == .userBack)
    #expect(u(0.1) == nil)
}

@Test func briefPauseIsNotAway() {
    var t = IdleTracker()
    func u(_ idle: Double) -> PetEvent? { t.update(idle: idle) }
    for idle in stride(from: 0.0, through: 170, by: 0.5) { #expect(u(idle) == nil) }
    #expect(u(0) == nil)        // 没离开过就不算"回来"
}

// MARK: - 深夜

@Test func lateNightOnlyWhenUsingComputerAfterMidnight() {
    var r = LateNightRule(startedAt: 0)
    func c(now: Double, hour: Int, userIdle: Double) -> Bool { r.check(now: now, hour: hour, userIdle: userIdle) }
    #expect(!c(now: 10, hour: 2, userIdle: 1))       // 刚启动 30 秒内不说
    #expect(!c(now: 40, hour: 23, userIdle: 1))      // 还没过午夜
    #expect(!c(now: 40, hour: 2, userIdle: 120))     // 你不在电脑前
    #expect(c(now: 40, hour: 2, userIdle: 1))
}

@Test func lateNightRepeatsAtMostEvery15Minutes() {
    var r = LateNightRule(startedAt: 0)
    func c(now: Double, hour: Int, userIdle: Double) -> Bool { r.check(now: now, hour: hour, userIdle: userIdle) }
    #expect(c(now: 100, hour: 1, userIdle: 0))
    #expect(!c(now: 100 + 899, hour: 1, userIdle: 0))
    #expect(c(now: 100 + 900, hour: 1, userIdle: 0))
    #expect(!c(now: 5000, hour: 7, userIdle: 0))     // 天亮了
}

@Test func lateNightCooldownFollowsReminderFrequency() {
    #expect(LateNightRule(startedAt: 0).cooldown == 900)
    for f in ReminderFrequency.allCases {
        var r = LateNightRule(startedAt: 0, cooldown: f.lateNightCooldown)
        func c(_ now: Double) -> Bool { r.check(now: now, hour: 1, userIdle: 0) }
        #expect(c(100))
        #expect(!c(100 + f.lateNightCooldown - 1))
        #expect(c(100 + f.lateNightCooldown))
    }
    #expect(ReminderFrequency.fewer.lateNightCooldown > ReminderFrequency.normal.lateNightCooldown)
    #expect(ReminderFrequency.more.lateNightCooldown < ReminderFrequency.normal.lateNightCooldown)
}

@Test func lateNightCooldownChangeAppliesImmediately() {
    // 设置里从「少一点」改成「多一点」：不用等完原来的 45 分钟
    var r = LateNightRule(startedAt: 0, cooldown: ReminderFrequency.fewer.lateNightCooldown)
    func c(_ now: Double) -> Bool { r.check(now: now, hour: 1, userIdle: 0) }
    #expect(c(100))
    #expect(!c(100 + 480))
    r.cooldown = ReminderFrequency.more.lateNightCooldown
    #expect(c(100 + 481))
    // 反过来改成少一点：刚催过的要等更久
    r.cooldown = ReminderFrequency.fewer.lateNightCooldown
    #expect(!c(100 + 481 + 900))
    #expect(c(100 + 481 + 2700))
}

// MARK: - 事件总线

@Test func busDeliversInOrderAndUnsubscribes() {
    let bus = EventBus()
    var got: [String] = []
    let a = bus.subscribe { got.append("a:\($0)") }
    bus.subscribe { got.append("b:\($0)") }
    bus.publish(.userAway)
    bus.unsubscribe(a)
    bus.publish(.userBack)
    #expect(got == ["a:userAway", "b:userAway", "b:userBack"])
    #expect(bus.history.map(\.event) == [.userAway, .userBack])
}

@Test func busHistoryIsBounded() {
    let bus = EventBus()
    for _ in 0..<250 { bus.publish(.lateNight) }
    #expect(bus.history.count == 100)
}

// MARK: - 感官管理

@MainActor private final class FakeSensor: Sensor {
    let id: String
    let name = "假"
    let title = "假的"
    let symbol = "questionmark"
    let permission: String? = nil
    var publish: ((PetEvent) -> Void)?
    var stops = 0
    init(_ id: String) { self.id = id }
    func start(publish: @escaping (PetEvent) -> Void) { self.publish = publish }
    func stop() { publish = nil; stops += 1 }
    var reminders: [ReminderFrequency] = []
    func apply(reminders f: ReminderFrequency) { reminders.append(f) }
}

@MainActor @Test func hubStartsEnabledSensorsAndForwardsEvents() {
    let bus = EventBus()
    var got: [PetEvent] = []
    bus.subscribe { got.append($0) }
    let a = FakeSensor("a"), b = FakeSensor("b")
    let hub = SensorHub(bus: bus, sensors: [a, b])
    hub.start(disabled: ["b"])
    #expect(hub.isEnabled("a") && !hub.isEnabled("b"))
    #expect(b.publish == nil)
    a.publish?(.lateNight)
    #expect(got == [.lateNight])

    hub.setEnabled("a", false)
    #expect(a.stops == 1 && a.publish == nil)
    hub.setEnabled("a", false)                              // 重复关不会再 stop 一次
    #expect(a.stops == 1)
    hub.setEnabled("b", true)
    b.publish?(.userAway)
    #expect(got == [.lateNight, .userAway])
}

@Test func standardHubHasStableIDs() async {
    let ids = await MainActor.run { SensorHub.standard(bus: EventBus()).sensors.map(\.id) }
    #expect(ids == ["idle", "lateNight"])      // 存在设置里，不能随便改名
}

@MainActor @Test func hubForwardsReminderFrequencyToEverySensor() {
    let a = FakeSensor("a"), b = FakeSensor("b")
    let hub = SensorHub(bus: EventBus(), sensors: [a, b])
    hub.start(disabled: ["b"])
    #expect(hub.reminders == .normal)
    hub.setReminders(.more)
    #expect(hub.reminders == .more)
    #expect(a.reminders == [.more] && b.reminders == [.more])   // 关着的也要知道，打开时按新的来
}

@Test func standardSensorsDescribeThemselves() async {
    let info = await MainActor.run { SensorHub.standard(bus: EventBus()).sensors.map { ($0.name, $0.title, $0.symbol) } }
    for (n, t, sym) in info {
        #expect(!n.isEmpty && n.count <= 8)      // 设置页一行放得下
        #expect(t.count > n.count)
        #expect(!sym.isEmpty)
    }
}
