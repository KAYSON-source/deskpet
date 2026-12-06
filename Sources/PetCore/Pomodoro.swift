import Foundation

// 番茄钟：纯规则，只吃「现在几点」、吐要发的事。计时、暂停、跳过、休息衔接、App 重开后接着算都在这里。
// 存盘（AppSettings.pomodoro）和每秒的 tick 在 DeskPetApp/PomodoroClock.swift

package struct Pomodoro: Codable, Equatable, Sendable {
    package enum Phase: String, Codable, Sendable {
        case idle, focus, shortBreak, longBreak
        package var isBreak: Bool { self == .shortBreak || self == .longBreak }
        package var title: String {
            switch self {
            case .idle: return "番茄钟"
            case .focus: return "专注中"
            case .shortBreak: return "休息中"
            case .longBreak: return "长休息"
            }
        }
    }

    /// 每段多长（秒）。默认 25 / 5 / 15，自测缩短成几秒
    package struct Lengths: Codable, Equatable, Sendable {
        package var focus: Double, shortBreak: Double, longBreak: Double
        package init(focus: Double = 25 * 60, shortBreak: Double = 5 * 60, longBreak: Double = 15 * 60) {
            self.focus = focus; self.shortBreak = shortBreak; self.longBreak = longBreak
        }
        package static let standard = Lengths()
        package func of(_ p: Phase) -> Double {
            switch p {
            case .idle: return 0
            case .focus: return focus
            case .shortBreak: return shortBreak
            case .longBreak: return longBreak
            }
        }
    }

    /// 几个番茄之后休息长一点（长休息完这一整轮就结束，不会一直转下去）
    package static let roundsPerCycle = 4
    /// 一段结束时如果已经过了这么久都没人管（电脑睡着了、App 没开），就不接着下一段，直接停
    package static let staleAfter = 5 * 60.0

    package var lengths: Lengths
    package private(set) var phase: Phase = .idle
    /// 在走：这一段几点结束
    package private(set) var endsAt: Date?
    /// 暂停了：这一段还剩多少秒
    package private(set) var pausedLeft: Double?
    /// 这一轮已经完成了几个（到 4 个就长休息）
    package private(set) var round = 0
    /// 今天完成了几个（跨天清零）
    private var doneCount = 0
    private var doneDay = ""

    package init(lengths: Lengths = .standard) { self.lengths = lengths }

    package var isRunning: Bool { endsAt != nil }
    package var isPaused: Bool { pausedLeft != nil }
    package var isActive: Bool { phase != .idle }

    /// 这一段还剩几秒
    package func remaining(now: Date) -> Double {
        if let p = pausedLeft { return p }
        guard let e = endsAt else { return 0 }
        return max(0, e.timeIntervalSince(now))
    }

    /// 今天完成了几个
    package func doneToday(now: Date, calendar: Calendar = .current) -> Int {
        doneDay == Self.day(now, calendar) ? doneCount : 0
    }

    // MARK: 你按的

    /// 开始专注（正在休息时按 = 提前结束休息）
    package mutating func start(now: Date) -> [Happening] {
        if phase == .focus { return resume(now: now) }
        if phase == .idle { round = 0 }
        begin(.focus, now: now)
        return [.focusStarted]
    }

    package mutating func pause(now: Date) -> [Happening] {
        guard let e = endsAt else { return [] }
        pausedLeft = max(0, e.timeIntervalSince(now))
        endsAt = nil
        // 专注暂停：桌宠先放下书（免打扰也解除），继续时再拿起来
        return phase == .focus ? [.focusEnded] : []
    }

    package mutating func resume(now: Date) -> [Happening] {
        guard let p = pausedLeft else { return [] }
        pausedLeft = nil
        endsAt = now.addingTimeInterval(p)
        return phase == .focus ? [.focusStarted] : []
    }

    /// 跳过这一段：专注跳过不算完成，直接去休息；休息跳过直接开始下一个专注
    package mutating func skip(now: Date) -> [Happening] {
        switch phase {
        case .idle: return []
        case .focus:
            let long = round + 1 >= Self.roundsPerCycle
            round += 1
            begin(long ? .longBreak : .shortBreak, now: now)
            return [.breakStarted]
        case .shortBreak, .longBreak:
            if phase == .longBreak { round = 0 }
            begin(.focus, now: now)
            return [.focusStarted]
        }
    }

    package mutating func stop() -> [Happening] {
        guard phase != .idle else { return [] }
        let wasFocus = phase == .focus && !isPaused
        reset()
        return wasFocus ? [.focusEnded] : []
    }

    // MARK: 时间到了

    /// 每秒（或者 App 刚打开、电脑刚醒）调一次
    package mutating func tick(now: Date, calendar: Calendar = .current) -> [Happening] {
        guard let e = endsAt, now >= e else { return [] }
        let late = now.timeIntervalSince(e) > Self.staleAfter
        switch phase {
        case .idle:
            return []
        case .focus:
            // 专注满了：记一个（算在结束那天）
            let d = Self.day(e, calendar)
            if doneDay != d { doneDay = d; doneCount = 0 }
            doneCount += 1
            round += 1
            if late { reset(); return [.focusEnded] }
            begin(round >= Self.roundsPerCycle ? .longBreak : .shortBreak, now: now)
            return [.breakStarted]
        case .shortBreak:
            if late { reset(); return [] }
            begin(.focus, now: now)
            return [.focusStarted]
        case .longBreak:
            // 一整轮完了，停下来（不然人走了它还一直转）
            reset()
            return []
        }
    }

    // MARK: -

    private mutating func begin(_ p: Phase, now: Date) {
        phase = p
        pausedLeft = nil
        endsAt = now.addingTimeInterval(lengths.of(p))
    }

    private mutating func reset() {
        phase = .idle
        endsAt = nil
        pausedLeft = nil
        round = 0
    }

    private static func day(_ d: Date, _ c: Calendar) -> String {
        let x = c.dateComponents([.year, .month, .day], from: d)
        return "\(x.year ?? 0)-\(x.month ?? 0)-\(x.day ?? 0)"
    }

    /// 「12:05」这样的剩余时间
    package static func clock(_ seconds: Double) -> String {
        let s = Int(seconds.rounded(.up))
        return String(format: "%d:%02d", s / 60, s % 60)
    }

    private enum CodingKeys: String, CodingKey { case lengths, phase, endsAt, pausedLeft, round, doneCount, doneDay }

    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        lengths = try c.decodeIfPresent(Lengths.self, forKey: .lengths) ?? .standard
        phase = try c.decodeIfPresent(Phase.self, forKey: .phase) ?? .idle
        // 结束时间存成秒数（设置文件的日期只精确到秒，会差出零点几秒）
        endsAt = (try? c.decodeIfPresent(Double.self, forKey: .endsAt)).flatMap { $0 }.map { Date(timeIntervalSinceReferenceDate: $0) }
        pausedLeft = try c.decodeIfPresent(Double.self, forKey: .pausedLeft)
        round = try c.decodeIfPresent(Int.self, forKey: .round) ?? 0
        doneCount = try c.decodeIfPresent(Int.self, forKey: .doneCount) ?? 0
        doneDay = try c.decodeIfPresent(String.self, forKey: .doneDay) ?? ""
    }

    package func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(lengths, forKey: .lengths)
        try c.encode(phase, forKey: .phase)
        try c.encodeIfPresent(endsAt?.timeIntervalSinceReferenceDate, forKey: .endsAt)   // 和 Date 内部一样的数，读回来一点不差
        try c.encodeIfPresent(pausedLeft, forKey: .pausedLeft)
        try c.encode(round, forKey: .round)
        try c.encode(doneCount, forKey: .doneCount)
        try c.encode(doneDay, forKey: .doneDay)
    }
}
