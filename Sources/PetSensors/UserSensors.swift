import CoreGraphics
import Foundation
import PetCore

/// 用户多久没碰键盘鼠标（秒）。读这个不需要任何权限
@MainActor func secondsSinceUserInput() -> Double {
    CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0) ?? .mouseMoved)
}

// MARK: - 用户离开 / 回来

/// 判断规则（纯逻辑，可测试）：超过 awayAfter 秒没操作 → 离开；之后一有操作 → 回来
package struct IdleTracker {
    package static let awayAfter = 180.0
    package private(set) var away = false

    package init() {}

    package mutating func update(idle: Double) -> PetEvent? {
        if !away && idle > Self.awayAfter { away = true; return .userAway }
        if away && idle < 0.5 { away = false; return .userBack }
        return nil
    }
}

/// 你离开电脑时它去睡觉，你回来时它醒来打招呼
@MainActor final class IdleSensor: Sensor {
    let id = "idle"
    let title = "你离开时它会睡觉，回来时醒来"
    let permission: String? = nil
    private var tracker = IdleTracker()
    private let poller = Poller()
    private var publish: ((PetEvent) -> Void)?

    func start(publish: @escaping (PetEvent) -> Void) {
        self.publish = publish
        tracker = IdleTracker()
        poller.start(every: 0.5) { [weak self] in
            guard let self, let e = self.tracker.update(idle: secondsSinceUserInput()) else { return }
            self.publish?(e)
        }
    }

    func stop() {
        poller.stop()
        if tracker.away { publish?(.userBack) }   // 关掉时别让它一直以为你不在
        tracker = IdleTracker()
        publish = nil
    }
}

// MARK: - 深夜催睡觉

/// 判断规则（纯逻辑，可测试）：凌晨 0–5 点、你正在用电脑（30 秒内有操作）→ 催一次；之后至少隔 15 分钟
package struct LateNightRule {
    package static let cooldown = 900.0
    private var nextAllowed: Double

    /// startedAt：启动时间，启动后先等 30 秒再说
    package init(startedAt: Double) { nextAllowed = startedAt + 30 }

    package mutating func check(now: Double, hour: Int, userIdle: Double) -> Bool {
        guard hour < 5, userIdle < 30, now >= nextAllowed else { return false }
        nextAllowed = now + Self.cooldown
        return true
    }
}

@MainActor final class LateNightSensor: Sensor {
    let id = "lateNight"
    let title = "深夜还在用电脑时催你睡觉"
    let permission: String? = nil
    private var rule = LateNightRule(startedAt: 0)
    private let poller = Poller()

    func start(publish: @escaping (PetEvent) -> Void) {
        rule = LateNightRule(startedAt: ProcessInfo.processInfo.systemUptime)
        poller.start(every: 10) { [weak self] in
            guard let self else { return }
            let hour = Calendar.current.component(.hour, from: Date())
            if self.rule.check(now: ProcessInfo.processInfo.systemUptime, hour: hour, userIdle: secondsSinceUserInput()) {
                publish(.lateNight)
            }
        }
    }

    func stop() { poller.stop() }
}
