import AppKit
import EventKit
import PetCore

// 会议前举牌提醒：读日程（只读标题、时间、在哪个日历），按 MeetingReminderRule 判断什么时候提醒

/// 日程从哪来：系统日历，或者（数据副本、自测）一个假日程文件
@MainActor package protocol CalendarSource: AnyObject {
    /// 现在能不能读（第一次会弹系统的权限框）
    func requestAccess(_ done: @escaping @MainActor (Bool) -> Void)
    var authorized: Bool { get }
    func events(from: Date, to: Date) -> [CalendarEvent]
    func calendars() -> [CalendarInfo]
    /// 日程有变化（你加了 / 改了会）
    var onChange: (() -> Void)? { get set }
}

/// 系统日历（只读）
@MainActor package final class EventKitSource: CalendarSource {
    private var store: EKEventStore?
    private var observer: NSObjectProtocol?
    package var onChange: (() -> Void)?

    package init() {}

    package var authorized: Bool { EKEventStore.authorizationStatus(for: .event) == .fullAccess }

    package func requestAccess(_ done: @escaping @MainActor (Bool) -> Void) {
        if authorized { connect(); done(true); return }
        let s = EKEventStore()
        store = s
        s.requestFullAccessToEvents { ok, _ in
            DispatchQueue.main.async { MainActor.assumeIsolated {
                if ok { self.connect() }
                done(ok)
            } }
        }
    }

    private func connect() {
        if store == nil { store = EKEventStore() }
        guard observer == nil, let s = store else { return }
        observer = NotificationCenter.default.addObserver(forName: .EKEventStoreChanged, object: s, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.onChange?() }
        }
    }

    package func events(from: Date, to: Date) -> [CalendarEvent] {
        guard authorized else { return [] }
        connect()
        guard let s = store else { return [] }
        let p = s.predicateForEvents(withStart: from, end: to, calendars: nil)
        return s.events(matching: p).map { e in
            let me = e.attendees?.first { $0.isCurrentUser }
            return CalendarEvent(id: e.eventIdentifier ?? e.calendarItemIdentifier, title: e.title ?? "",
                                 start: e.startDate, end: e.endDate, allDay: e.isAllDay,
                                 calendarID: e.calendar?.calendarIdentifier ?? "",
                                 declined: me?.participantStatus == .declined, canceled: e.status == .canceled)
        }
    }

    package func calendars() -> [CalendarInfo] {
        guard authorized else { return [] }
        connect()
        return (store?.calendars(for: .event) ?? []).map { c in
            let rgb = NSColor(cgColor: c.cgColor)?.usingColorSpace(.sRGB)
            let hex = rgb.map { (Int($0.redComponent * 255) << 16) | (Int($0.greenComponent * 255) << 8) | Int($0.blueComponent * 255) } ?? 0x888888
            return CalendarInfo(id: c.calendarIdentifier, name: c.title, color: hex)
        }.sorted { $0.name < $1.name }
    }
}

/// 假日程（数据副本、自测用）：一个 JSON 文件，每次读都重新读。文件夹不能读 = 「没给权限」
@MainActor package final class FakeCalendarSource: CalendarSource {
    package struct File: Codable {
        package var calendars: [CalendarInfo]
        package var events: [CalendarEvent]
        package init(calendars: [CalendarInfo], events: [CalendarEvent]) { self.calendars = calendars; self.events = events }
    }
    package let url: URL
    package var onChange: (() -> Void)?

    package init(url: URL) { self.url = url }

    package var authorized: Bool { FileManager.default.isReadableFile(atPath: url.deletingLastPathComponent().path) }

    package func requestAccess(_ done: @escaping @MainActor (Bool) -> Void) { done(authorized) }

    private func load() -> File? {
        guard let d = try? Data(contentsOf: url) else { return nil }
        return try? JSONDecoder().decode(File.self, from: d)
    }

    package func events(from: Date, to: Date) -> [CalendarEvent] {
        (load()?.events ?? []).filter { $0.end > from && $0.start < to }
    }

    package func calendars() -> [CalendarInfo] { load()?.calendars ?? [] }

    /// 自测写好新的假日程后调一下（像系统日历的「有变化」通知）
    package func write(_ f: File) {
        try? JSONEncoder().encode(f).write(to: url, options: .atomic)
        onChange?()
    }
}

/// 会议前举牌提醒的感官：每秒对照一下手里的日程清单（便宜），清单每分钟、日程有变化、设置改了时重新读
@MainActor package final class CalendarSensor: PermissionedSensor {
    package let link = PetLink.calendar
    package let source: CalendarSource
    /// 提前几分钟
    package var leadMinutes = 5
    /// 不看的日历
    package var calendarsOff: Set<String> = []
    private var rule = MeetingReminderRule()
    private let poller = Poller()
    private var cache: [CalendarEvent] = []
    private var cachedAt = Date.distantPast
    private var publish: ((Happening) -> Void)?
    package private(set) var blocked = false

    package init(source: CalendarSource) { self.source = source }

    package func requestAccess(_ done: @escaping @MainActor (Bool) -> Void) {
        source.requestAccess { [weak self] ok in
            self?.blocked = !ok
            done(ok)
        }
    }

    package func start(publish: @escaping (Happening) -> Void) {
        self.publish = publish
        rule = MeetingReminderRule()
        source.onChange = { [weak self] in self?.refresh() }
        refresh()
        poller.start(every: 1) { [weak self] in self?.check() }
    }

    package func stop() {
        poller.stop()
        source.onChange = nil
        publish = nil
        cache = []
    }

    /// 重新读日程（设置改了也调这个）
    package func refresh() {
        blocked = !source.authorized
        let now = Date()
        cache = blocked ? [] : source.events(from: now.addingTimeInterval(-60), to: now.addingTimeInterval(36 * 3600))
        cachedAt = now
    }

    private func check() {
        let now = Date()
        if now.timeIntervalSince(cachedAt) > 60 { refresh() }
        let due = rule.due(cache, now: now, lead: Double(leadMinutes) * 60, calendarsOff: calendarsOff)
        if let h = MeetingReminderRule.happening(due) { publish?(h) }
    }
}
