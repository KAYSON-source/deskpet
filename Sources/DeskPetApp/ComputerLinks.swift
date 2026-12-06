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
        linkHub = LinkHub.standard(bus: bus)
        for l in linkHub.ready where settings.isOn(l) { linkHub.setEnabled(l, true) }
    }

    /// 能开关的联动：有感官的 + 番茄钟（App 自己的计时器，不是感官）
    var readyLinks: Set<PetLink> { (linkHub?.ready ?? []).union([.pomodoro]) }

    func setLink(_ id: String, _ on: Bool) {
        guard let l = PetLink(rawValue: id), readyLinks.contains(l) else { return }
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
        return PetLink.allCases.filter { !missing.contains($0) }.map { l in
            DPLinkInfo(l, isOn: ready.contains(l) && settings.isOn(l), ready: ready.contains(l))
        }
    }
}
