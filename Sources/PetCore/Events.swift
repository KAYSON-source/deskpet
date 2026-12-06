import Foundation

/// 电脑上发生的事。每个感官（PetSensors 里的 Sensor）把自己感知到的东西变成一个 PetEvent，
/// 发到 EventBus；桌宠的大脑订阅这些事件做反应。
///
/// 加一种新联动 = 在这里加一个 case + 写一个 Sensor + 在 PetBrain.react(to:) 里写反应。
package enum PetEvent: Equatable {
    case userAway        // 用户离开电脑（一段时间没碰键盘鼠标）
    case userBack        // 用户回来了
    case lateNight       // 深夜还在用电脑（感官自己控制频率）
    /// 电脑联动的一件事（下载完了、电脑热了……）。舞台按 Dispatcher 的规则派一只或几只去反应，
    /// 不是每只都收到（见 Computer.swift）
    case computer(Happening)
}

/// 事件总线：发布 / 订阅。只在主线程用
package final class EventBus {
    package struct Token: Hashable { fileprivate let id: Int }

    private var handlers: [(id: Int, fn: (PetEvent) -> Void)] = []
    private var nextID = 0
    /// 最近发生过的事件（调试用），最多保留 100 条
    package private(set) var history: [(event: PetEvent, at: Date)] = []

    package init() {}

    @discardableResult
    package func subscribe(_ fn: @escaping (PetEvent) -> Void) -> Token {
        nextID += 1
        handlers.append((nextID, fn))
        return Token(id: nextID)
    }

    package func unsubscribe(_ t: Token) {
        handlers.removeAll { $0.id == t.id }
    }

    /// 按订阅顺序通知所有订阅者
    package func publish(_ e: PetEvent, at date: Date = Date()) {
        history.append((e, date))
        if history.count > 100 { history.removeFirst(history.count - 100) }
        for h in handlers { h.fn(e) }
    }
}
