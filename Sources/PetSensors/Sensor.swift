import Foundation
import PetCore

/// 一个"感官"：感知电脑上的某一类事情，把它变成 PetEvent 发出去。
///
/// 加一种电脑联动 = 新写一个 Sensor，在 SensorHub.standard() 里登记。核心代码不用动。
/// 每个感官都能在设置里单独关掉；需要系统权限的要在 permission 里说明用途。
@MainActor package protocol Sensor: AnyObject {
    /// 稳定的英文 id，存在设置里（关掉了哪些）
    var id: String { get }
    /// 给用户看的名字，比如"你离开时它会睡觉"
    var title: String { get }
    /// 需要什么系统权限、为什么要；nil = 不需要任何权限
    var permission: String? { get }
    /// 开始感知；有事就调用 publish
    func start(publish: @escaping (PetEvent) -> Void)
    /// 停止感知（被用户关掉时）。如果有"进行中"的状态，应该发一个收尾事件
    func stop()
}

/// 管理所有感官：统一开关，把它们的事件发到同一条 EventBus 上
@MainActor package final class SensorHub {
    package let bus: EventBus
    package private(set) var sensors: [Sensor]
    private var running: Set<String> = []

    package init(bus: EventBus, sensors: [Sensor]) {
        self.bus = bus
        self.sensors = sensors
    }

    /// 现在有的全部感官
    package static func standard(bus: EventBus) -> SensorHub {
        SensorHub(bus: bus, sensors: [IdleSensor(), LateNightSensor()])
    }

    /// 启动除了 disabled 以外的所有感官
    package func start(disabled: [String]) {
        for s in sensors where !disabled.contains(s.id) { setEnabled(s.id, true) }
    }

    package func isEnabled(_ id: String) -> Bool { running.contains(id) }

    package func setEnabled(_ id: String, _ on: Bool) {
        guard let s = sensors.first(where: { $0.id == id }), on != running.contains(id) else { return }
        if on {
            running.insert(id)
            s.start { [weak self] e in self?.bus.publish(e) }
        } else {
            running.remove(id)
            s.stop()
        }
    }
}

/// 隔一段时间调用一次的小工具（感官大多是轮询系统状态）
@MainActor final class Poller {
    private var timer: Timer?

    func start(every interval: TimeInterval, _ fn: @escaping @MainActor () -> Void) {
        stop()
        let t = Timer(timeInterval: interval, repeats: true) { _ in MainActor.assumeIsolated { fn() } }
        t.tolerance = interval * 0.2
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }
}
