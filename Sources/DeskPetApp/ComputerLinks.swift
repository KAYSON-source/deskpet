import AppKit
import PetCore
import PetSensors
import PetStage
import PetUI

/// 电脑联动 ↔ App：设置里的开关、「演示」按钮、免打扰
extension AppDelegate {
    /// 启动时调用：把设置里的开关、免打扰交给舞台，按开关启动各项感官
    func setUpLinks() {
        stage.linkEnabled = { [weak self] l in self?.settings.isOn(l) ?? false }
        stage.quietInFullscreen = settings.quietInFullscreen
        stage.onQuietChange = { [weak self] _ in self?.refreshSettings() }
        linkHub = LinkHub.standard(bus: bus, downloads: downloadsFolder(), calendar: calendarSource())
        applyCalendarSettings()
        let args = CommandLine.arguments
        let scripted = isTestCopy && (args.contains("--self-test-chat") || args.contains("--self-test-follow")
                                     || args.contains("--self-test-lines"))
        // 两种跟班脚本都隔离真实会议信号。开会和散会由 follow 用例主动注入。
        let scriptedMeeting = isTestCopy && (args.contains("--self-test-follow") || args.contains("--self-test-tagalong"))
        for l in linkHub.ready where settings.isOn(l) {
            if scriptedMeeting && l == .apps { continue }
            if scripted && (l == .screenshot || l == .copy) { continue }
            linkHub.setEnabled(l, true)
        }
    }

    /// 能开关的联动：有感官的 + 番茄钟（App 自己的计时器，不是感官）
    var readyLinks: Set<PetLink> { (linkHub?.ready ?? []).union([.pomodoro]) }

    /// 「下载完成」看哪个文件夹：你的「下载」；数据副本（自测、调试）绝不碰真的，用副本里的假文件夹
    func downloadsFolder() -> URL {
        let env = ProcessInfo.processInfo.environment
        if isTestCopy {
            let u = store.root.appendingPathComponent("假的下载文件夹", isDirectory: true)   // tr:keep 数据副本里的文件夹名（只给自测用）
            try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true)
            return u
        }
        if let d = env["DESKPET_DOWNLOADS_DIR"] { return URL(fileURLWithPath: d, isDirectory: true) }
        return FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Downloads")
    }

    /// 日程从哪来：系统日历；数据副本（自测、调试）绝不碰真的日历，用副本里的假日程（也不会弹权限框）
    func calendarSource() -> CalendarSource {
        guard isTestCopy else { return EventKitSource() }
        let dir = store.root.appendingPathComponent("假日历", isDirectory: true)   // tr:keep 数据副本里的文件夹名（只给自测用）
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return FakeCalendarSource(url: dir.appendingPathComponent("日程.json"))   // tr:keep 数据副本里的文件名（只给自测用）
    }

    func applyCalendarSettings() {
        guard let c = linkHub?.calendar else { return }
        c.leadMinutes = settings.calendarLead
        c.calendarsOff = Set(settings.calendarsOff)
    }

    func setCalendarLead(_ m: Int) {
        settings.calendarLead = max(1, min(60, m))
        applyCalendarSettings()
        saveSettings()
    }

    func setCalendarOn(_ id: String, _ on: Bool) {
        var off = Set(settings.calendarsOff)
        if on { off.remove(id) } else { off.insert(id) }
        settings.calendarsOff = off.sorted()
        applyCalendarSettings()
        saveSettings()
    }

    /// 设置页里的日历清单（拿到权限之后才有）
    func calendarInfos() -> [DPCalendarInfo] {
        guard let c = linkHub?.calendar, settings.isOn(.calendar), c.source.authorized else { return [] }
        let off = Set(settings.calendarsOff)
        return c.source.calendars().map { DPCalendarInfo(id: $0.id, name: $0.name, color: $0.color, isOn: !off.contains($0.id)) }
    }

    func setLink(_ id: String, _ on: Bool) {
        guard let l = PetLink(rawValue: id), readyLinks.contains(l), !askingLinks.contains(l) else { return }
        // 要权限的：先问系统，拿到了才算打开（被拒了开关回到关，设置页给「去系统设置」）
        if on && linkHub.needsPermission(l) {
            askingLinks.insert(l)
            refreshSettings()
            linkHub.requestAndEnable(l) { [weak self] ok in
                guard let self else { return }
                self.askingLinks.remove(l)
                self.settings.linkSwitches[id] = ok
                self.saveSettings()
            }
            return
        }
        settings.linkSwitches[id] = on
        linkHub.setEnabled(l, on)
        if !on { stage.forget(l) }
        if l == .pomodoro && !on { pomodoroTurnedOff() }
        if l == .pomodoro && on { pomodoroChanged() }
        saveSettings()
    }

    func demoLink(_ id: String) {
        guard let l = PetLink(rawValue: id), !stage.isConcealed else { return }
        stage.preview(l)
    }

    func setQuietInFullscreen(_ on: Bool) {
        settings.quietInFullscreen = on
        stage.quietInFullscreen = on
        saveSettings()
    }

    /// 设置页里的联动列表
    func linkInfos() -> [DPLinkInfo] {
        let ready = readyLinks, missing = linkHub?.unavailable ?? []
        let blocked = linkHub?.blocked ?? []
        return PetLink.allCases.filter { !missing.contains($0) }.map { l in
            let off = blocked.contains(l) && !(linkHub?.isEnabled(l) ?? false)
            return DPLinkInfo(l, isOn: ready.contains(l) && settings.isOn(l) && !off, ready: ready.contains(l),
                              blocked: blocked.contains(l), asking: askingLinks.contains(l))
        }
    }

    /// 打开系统设置里「文件和文件夹」的权限页
    func openLinkPermission(_ id: String) {
        let page = id == PetLink.calendar.rawValue ? "Privacy_Calendars" : "Privacy_FilesAndFolders"
        if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(page)") { NSWorkspace.shared.open(u) }
    }
}
