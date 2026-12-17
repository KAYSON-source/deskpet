import AppKit
import PetCore
import PetUI

/// `DESKPET_DATA_DIR=<空目录> Tufty --self-test-onboarding --photo <照片> [--shots <目录>]`：
/// 模拟第一次打开 DeskPet：介绍自己弹出来、翻页、跳过、再打开、选照片接着做出第一只。
///
/// 按钮最后都是调 `DPOnboardingModel` 的方法，这里直接调；不模拟鼠标键盘、不抢焦点
@MainActor final class OnboardingSelfTest {
    private let app: AppDelegate
    private let photo: URL?
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        let args = CommandLine.arguments
        photo = args.firstIndex(of: "--photo").flatMap { $0 + 1 < args.count ? URL(fileURLWithPath: args[$0 + 1]) : nil }
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<空目录> Tufty --self-test-onboarding --photo <照片>")
            exit(2)
        }
        SelfTestWatchdog.arm("onboarding")
        Task { @MainActor in
            await run()
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }
    private func wait(_ ms: Int = 300) async { try? await Task.sleep(for: .milliseconds(ms)) }

    @discardableResult
    private func until(_ seconds: Double = 20, _ cond: () -> Bool) async -> Bool {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            if cond() { return true }
            await wait(50)
        }
        return cond()
    }

    private var saved: AppSettings { app.store.loadSettings() }

    private func shot(_ name: String) async {
        guard let dir = shotsDir, let w = app.onboardingWindow, w.isShown else { return }
        await wait(700)
        shotIndex += 1
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(w.nsWindow.windowNumber)", "\(dir)/o\(String(format: "%02d", shotIndex))-\(name).png"]
        try? p.run()
        p.waitUntilExit()
    }

    private func run() async {
        await wait(800)

        section("第一次打开")
        check("数据是空的（这个自测要用空目录）", app.store.listPets().isEmpty)
        guard let w = app.onboardingWindow else { check("介绍自己打开了", false); return }
        let m = w.model
        check("介绍自己打开了", w.isShown)
        check("没有抢焦点（测试副本）", !w.nsWindow.isKeyWindow)
        check("桌面上是默认团子", app.stage.actors.count == 1 && app.stage.actors[0].petID == nil)
        check("还没看完：先不记", !saved.onboarded)
        check("第一页，有团子的全身照", m.page == 0 && m.isFirst && m.mascot != nil)
        await shot("1-欢迎")

        section("翻页")
        m.next()
        check("下一步 → 第二页", m.page == 1 && !m.isFirst && !m.isLast)
        await shot("2-和它玩")
        m.next()
        check("下一步 → 第三页（最后一页）", m.page == 2 && m.isLast)
        await shot("3-第一只")
        m.next()
        check("最后一页再按下一步：不会翻出去", m.page == 2)
        m.back()
        check("上一步", m.page == 1)
        m.go(9); let hi = m.page
        m.go(-3)
        check("跳页夹在范围里", hi == 2 && m.page == 0)

        section("跳过")
        m.skip()
        await wait(200)
        check("跳过：窗口关了", !w.isShown && app.onboardingWindow == nil)
        check("记下来了，以后不再自动打开", saved.onboarded)
        check("团子还在", app.stage.actors.count == 1 && app.stage.actors[0].petID == nil)
        for template in BodyCatalog.all {
            let id = AppDelegate.defaultPetID
            app.perform(.setStyle(id, template.id))
            let actor = app.actor(for: id)
            check("默认造型切换、存盘和预览 \(template.id.rawValue)",
                  actor?.style == template.id && actor?.currentAssets.isDango == true &&
                  saved.defaultPetStyle == template.id && app.portrait(id, style: template.id) != nil)
        }
        app.perform(.setStyle(AppDelegate.defaultPetID, .hoodie))
        check("下次启动不会再弹", !AppSettings.needsOnboarding(saved, petCount: app.store.listPets().count))

        section("从菜单再看一遍")
        app.showOnboardingItem()
        await wait(300)
        guard let w2 = app.onboardingWindow else { check("又打开了", false); return }
        check("又打开了，从第一页开始", w2.isShown && w2.model.page == 0 && w2 !== w)
        app.showOnboarding()
        check("再点一次不会开第二个", app.onboardingWindow === w2)
        w2.nsWindow.performClose(nil)
        await wait(200)
        check("点红色按钮 = 跳过：关了", !w2.isShown && app.onboardingWindow == nil)

        app.settingsModel.send(.showOnboarding)
        await wait(300)
        guard let w3 = app.onboardingWindow else { check("设置页的「再看一遍」", false); return }
        check("设置页的「再看一遍」", w3.isShown)
        w3.nsWindow.cancelOperation(nil)
        await wait(200)
        check("Esc = 跳过：关了", !w3.isShown && app.onboardingWindow == nil)

        section("选照片做第一只")
        guard let photo else { check("有测试照片（--photo）", false); return }
        app.showOnboarding()
        await wait(300)
        guard let w4 = app.onboardingWindow else { check("打开", false); return }
        w4.model.go(2)
        w4.model.choose(photo)
        await wait(300)
        check("选好照片：介绍关了", !w4.isShown && app.onboardingWindow == nil)
        guard let cw = app.createWindow else { check("新建向导打开了", false); return }
        let cm = cw.model
        check("新建向导打开了，照片已经在抠", cw.isShown && (cm.analyzing || cm.editor != nil))
        await until { !cm.analyzing }
        check("抠好直接到「修图」", cm.step == .touchUp, "\(cm.step)")
        while app.createWindow != nil && cm.canAdvance {
            cm.next()
            await wait(150)
        }
        await until(30) { app.createWindow == nil }
        let pets = app.store.listPets()
        check("原图已独立保存", pets.first.flatMap { app.store.sourcePhotoURL($0.id) }.flatMap(Bitmap.loadCG) != nil)
        check("做好了第一只", pets.count == 1, "\(pets.count)")
        check("照片桌宠继续使用原图", app.stage.actors.first?.currentAssets.isDango == false)
        check("团子让位：桌面上是新的那只", app.stage.actors.count == 1 && app.stage.actors[0].petID == pets.first?.id)
        check("以后启动不会再弹介绍", !AppSettings.needsOnboarding(saved, petCount: pets.count) && saved.onboarded)
    }
}
