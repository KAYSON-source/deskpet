import AppKit
import PetCore
import PetStage
import PetUI

/// 电脑联动 ↔ App：设置里的开关、「演示」按钮、免打扰
extension AppDelegate {
    /// 已经接上真感官的联动（其余的现在只能演示，开关是灰的）
    static let readyLinks: Set<PetLink> = []

    /// 启动时调用：把设置里的开关、免打扰交给舞台
    func setUpLinks() {
        stage.linkEnabled = { [weak self] l in self?.settings.isOn(l) ?? false }
        stage.quietInFullscreen = settings.quietInFullscreen
        stage.onQuietChange = { [weak self] _ in self?.refreshSettings() }
    }

    func setLink(_ id: String, _ on: Bool) {
        guard let l = PetLink(rawValue: id), Self.readyLinks.contains(l) else { return }
        settings.linkSwitches[id] = on
        if !on { stage.forget(l) }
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
        PetLink.allCases.map { l in
            let ready = Self.readyLinks.contains(l)
            return DPLinkInfo(l, isOn: ready && settings.isOn(l), ready: ready)
        }
    }
}
