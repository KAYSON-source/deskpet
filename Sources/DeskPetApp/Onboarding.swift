import AppKit
import PetCore
import PetUI

/// 新手介绍：第一次打开 DeskPet 时出现；选好照片就接着走新建向导，跳过就留着团子
extension AppDelegate {
    @objc func showOnboardingItem() { showOnboarding() }

    func showOnboarding() {
        if let w = onboardingWindow, w.isShown {
            w.show(focus: !isTestCopy)
            return
        }
        let m = DPOnboardingModel(mascot: portrait(Self.defaultPetID, style: .hoodie), hideKeys: hideKey?.spec.caps)
        m.onPhoto = { [weak self] url in
            self?.finishOnboarding()
            self?.showCreate(photo: url)
        }
        m.onSkip = { [weak self] in
            guard let self else { return }
            self.finishOnboarding()
            // 还是团子陪着：告诉一声以后去哪换
            if self.store.listPets().isEmpty, !self.stage.isConcealed, let t = self.stage.actor(id: nil) {
                t.say(Tr.s("app.say.onboarding.skipped"), duration: 6)
            }
        }
        let w = DPOnboardingWindow(model: m)
        w.onClosed = { [weak self, weak w] in
            if let self, self.onboardingWindow === w { self.onboardingWindow = nil }
        }
        onboardingWindow = w
        w.show(focus: !isTestCopy)
    }

    /// 看完了（选了照片或者跳过）：记下来，以后不再自动打开
    private func finishOnboarding() {
        if !settings.onboarded {
            settings.onboarded = true
            saveSettings()
        }
        onboardingWindow?.close()
    }
}
