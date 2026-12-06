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
        linkHub = LinkHub.standard(bus: bus, downloads: downloadsFolder())
        for l in linkHub.ready where settings.isOn(l) { linkHub.setEnabled(l, true) }
    }

    /// 能开关的联动：有感官的 + 番茄钟（App 自己的计时器，不是感官）
    var readyLinks: Set<PetLink> { (linkHub?.ready ?? []).union([.pomodoro]) }

    /// 「下载完成」看哪个文件夹：你的「下载」；数据副本（自测、调试）绝不碰真的，用副本里的假文件夹
    func downloadsFolder() -> URL {
        let env = ProcessInfo.processInfo.environment
        if let d = env["DESKPET_DOWNLOADS_DIR"] { return URL(fileURLWithPath: d, isDirectory: true) }
        if isTestCopy, let data = env["DESKPET_DATA_DIR"] {
            let u = URL(fileURLWithPath: data, isDirectory: true).appendingPathComponent("假的下载文件夹", isDirectory: true)
            try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true)
            return u
        }
        return FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Downloads")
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

    /// 让桌宠演示一下：不管开关、不管冷却，马上派一只（或大家）去；状态类的过几秒自己收尾
    func demoLink(_ id: String) {
        guard let l = PetLink(rawValue: id), !stage.isConcealed else { return }
        stage.resetLinkCooldowns()
        for h in Happening.demo(l) { stage.dispatch(h, force: true) }
        if let (after, end) = Happening.demoEnd(l) {
            DispatchQueue.main.asyncAfter(deadline: .now() + after) { [weak self] in self?.stage.dispatch(end, force: true) }
        }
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
