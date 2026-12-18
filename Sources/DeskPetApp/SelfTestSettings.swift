import AppKit
import PetCore
import PetRender
import PetSensors
import PetUI

/// `Tufty --self-test-settings [--shots <目录>]`：把设置页的每一项都改一遍，检查桌宠、存档、菜单是不是都跟着变了。
///
/// 和别的自测一样：设置页上的开关、滑块、按键录制最后都是调 `DPSettingsModel` 的方法，这里直接调，
/// 不模拟鼠标键盘、不抢焦点。只能在数据副本上跑（不会注册真正的 ⌃⌥P，也不会碰开机启动）
@MainActor final class SettingsSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-settings")
            exit(2)
        }
        SelfTestWatchdog.arm("settings")
        Task { @MainActor in
            await run()
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    // MARK: 工具

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }
    private func wait(_ ms: Int = 300) async { try? await Task.sleep(for: .milliseconds(ms)) }

    /// 等到条件成立（最多 seconds 秒）
    private func waitUntil(_ seconds: Double, _ cond: () -> Bool) async -> Bool {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            if cond() { return true }
            await wait(50)
        }
        return cond()
    }

    private var model: DPSettingsModel { app.settingsModel }

    /// 数据文件夹里的设置、档案（json）有没有这段字
    private func dataContains(_ needle: String) -> Bool {
        guard let e = FileManager.default.enumerator(at: app.store.root, includingPropertiesForKeys: nil) else { return false }
        for case let u as URL in e where u.pathExtension == "json" {
            if let t = try? String(contentsOf: u, encoding: .utf8), t.contains(needle) { return true }
        }
        return false
    }
    private var saved: AppSettings { app.store.loadSettings() }

    /// 窗口临时拉高，让设置页自己画一整段（看得到一屏放不下的那几行；不碰屏幕、不抢焦点）
    private func tallShot(_ name: String, at section: DPSettingsSection, height: CGFloat = 1900) async {
        guard let dir = shotsDir, app.settingsWindow.isShown else { return }
        let w = app.settingsWindow.nsWindow, old = w.frame
        w.setContentSize(NSSize(width: w.contentLayoutRect.width, height: height))
        model.select(section)
        await wait(900)
        shotIndex += 1
        if let v = w.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) {
            v.cacheDisplay(in: v.bounds, to: rep)
            try? rep.representation(using: .png, properties: [:])?
                .write(to: URL(fileURLWithPath: "\(dir)/s\(String(format: "%02d", shotIndex))-\(name).png"))
        }
        w.setFrame(old, display: false)
    }

    private func shot(_ name: String, at section: DPSettingsSection? = nil) async {
        guard let dir = shotsDir, app.settingsWindow.isShown else { return }
        if let section { model.select(section) }
        await wait(600)
        shotIndex += 1
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(app.settingsWindow.nsWindow.windowNumber)",
                       "\(dir)/s\(String(format: "%02d", shotIndex))-\(name).png"]
        try? p.run()
        p.waitUntilExit()
    }

    private func spec(_ key: String, _ code: Int, ctrl: Bool = false, opt: Bool = false, shift: Bool = false, cmd: Bool = false) -> HotKeySpec {
        HotKeySpec(keyCode: code, key: key, control: ctrl, option: opt, shift: shift, command: cmd)
    }

    // MARK: 步骤

    private func run() async {
        app.booksAuto = false          // 台词本有自己的自测；这里不让后台去写（会记账、打乱检查）
        await wait(800)
        let original = app.settings
        let actors = app.stage.actors

        section("打开设置页")
        app.perform(.settings)
        await wait(400)
        let w = app.settingsWindow!
        check("设置窗口打开了", w.isShown)
        check("没有抢焦点", !w.nsWindow.isKeyWindow)
        check("菜单栏面板收起来了", !app.panelWindow.isShown)
        let st = model.state
        check("显示的是现在的设置", st.themeID == DP.theme.id && st.petScale == original.petScale
              && st.autoHide == original.autoHide && st.windowPlay == original.windowPlay
              && st.reminders == original.reminders && st.hotKey == original.hideHotKey)
        check("每种电脑联动一行，名字、说明、图标都有",
              st.sensors.map(\.id) == ["idle", "lateNight"] && st.sensors.allSatisfy { !$0.name.isEmpty && !$0.detail.isEmpty && !$0.symbol.isEmpty },
              "\(st.sensors.map(\.name))")
        check("数据文件夹是这份副本", app.store.root.path.hasSuffix(st.dataPath.replacingOccurrences(of: "~", with: "")), st.dataPath)
        if case .unavailable(let why) = st.hotKeyState {
            check("测试副本：说明不注册全局快捷键", why.contains("测试"), why)
        } else {
            check("测试副本：说明不注册全局快捷键", false, "\(st.hotKeyState)")
        }
        let loginNow: DPLoginItemState = !LoginItem.available ? .unavailable : LoginItem.needsApproval ? .needsApproval : LoginItem.isOn ? .on : .off
        check("开机启动的状态和系统一致", st.loginItem == loginNow, "\(st.loginItem)")
        app.perform(.settings)
        await wait(200)
        check("再点齿轮还是同一个窗口", app.settingsWindow === w && w.isShown)
        await shot("外观", at: .appearance)

        section("外观：风格")
        let other = DPTheme.all.first { $0.id != DP.theme.id }!
        model.send(.setTheme(other.id))
        await wait(300)
        check("换了风格", DP.theme.id == other.id && model.state.themeID == other.id)
        check("存下来了", saved.themeID == other.id)
        check("桌宠的气泡也换了", Bubble.style == ThemeBubble.style(other))
        await shot("换风格-\(other.id)", at: .appearance)
        model.send(.setTheme(original.themeID))
        await wait(200)
        check("换回来", DP.theme.id == (DPTheme.named(original.themeID) ?? .default).id && saved.themeID == original.themeID)

        section("外观：桌宠大小")
        let frames = actors.map(\.windowFrame)
        model.send(.setPetScale(1.3, done: false))
        check("拖滑块：桌面上的桌宠马上变大", actors.allSatisfy { abs($0.scale - 1.3) < 1e-6 }, "\(actors.map(\.scale))")
        check("窗口跟着变大", actors.allSatisfy { abs($0.windowFrame.width - 416) < 0.5 }, "\(actors.map(\.windowFrame.width))")
        check("脚底的位置没动", zip(actors, frames).allSatisfy { abs($0.windowFrame.midX - $1.midX) < 0.5 && abs($0.windowFrame.minY - $1.minY) < 0.5 })
        check("还没松手：先不存", saved.petScale == original.petScale)
        model.send(.setPetScale(1.3, done: true))
        check("松手：存下来了", saved.petScale == 1.3)
        await shot("大小-130", at: .appearance)
        model.send(.setPetScale(7, done: true))
        check("超出范围：夹到最大", model.state.petScale == PetSize.range.upperBound && saved.petScale == PetSize.range.upperBound
              && actors.allSatisfy { $0.scale == 1.5 })
        model.send(.setPetScale(0.72, done: true))
        check("对齐到 5%：0.72 → 0.7", saved.petScale == 0.7 && actors.allSatisfy { abs($0.scale - 0.7) < 1e-6 })
        check("小一点时窗口不缩（气泡要地方放）", actors.allSatisfy { $0.windowFrame.width == 320 })
        check("标签：小一点 · 70%", PetSize.label(model.state.petScale) == "小一点 · 70%")
        await shot("大小-70", at: .appearance)
        model.send(.setPetScale(PetSize.standard, done: true))
        check("恢复标准", saved.petScale == 1 && actors.allSatisfy { $0.scale == 1 && $0.windowFrame.width == 320 })

        section("桌宠行为")
        model.send(.setAutoHide(!original.autoHide))
        check("自动躲边：改了", app.stage.autoHide == !original.autoHide && saved.autoHide == !original.autoHide)
        model.send(.setAutoHide(original.autoHide))
        check("自动躲边：改回来", app.stage.autoHide == original.autoHide && saved.autoHide == original.autoHide)
        model.send(.setWindowPlay(!original.windowPlay))
        check("在窗口上玩：改了", app.stage.windowPlay == !original.windowPlay && saved.windowPlay == !original.windowPlay
              && model.state.windowPlay == !original.windowPlay)
        if !app.stage.windowPlay { check("关掉后不再读窗口位置", app.stage.platforms.isEmpty) }
        model.send(.setWindowPlay(original.windowPlay))
        check("在窗口上玩：改回来", app.stage.windowPlay == original.windowPlay && saved.windowPlay == original.windowPlay)
        model.send(.setReminders(.more))
        check("提醒多一点：每只桌宠都知道", actors.allSatisfy { $0.reminders == .more })
        check("提醒多一点：深夜提醒也知道", app.sensors.reminders == .more)
        check("提醒多一点：存下来了", saved.reminders == .more)
        check("说明跟着变", model.state.reminders.detail.contains("8 分钟"), model.state.reminders.detail)
        await shot("提醒-多一点", at: .behavior)
        model.send(.setReminders(.fewer))
        check("提醒少一点", saved.reminders == .fewer && app.sensors.reminders == .fewer && actors.allSatisfy { $0.reminders == .fewer })
        model.send(.setReminders(original.reminders))
        check("提醒改回来", saved.reminders == original.reminders)

        section("电脑联动")
        let wasIdle = app.sensors.isEnabled("idle")
        model.send(.setSensor("idle", false))
        check("关掉「离开时睡觉」", !app.sensors.isEnabled("idle") && saved.disabledSensors.contains("idle"))
        check("设置页里那一行也关了", model.state.sensors.first { $0.id == "idle" }?.isOn == false)
        await shot("联动-关一个", at: .links)
        model.send(.setSensor("idle", true))
        check("再打开", app.sensors.isEnabled("idle") && !saved.disabledSensors.contains("idle"))
        model.send(.setSensor("nope", false))
        check("不认识的联动：不理它", !saved.disabledSensors.contains("nope"))
        if !wasIdle { model.send(.setSensor("idle", false)) }
        let hub = app.linkHub!
        check("电脑联动各一行（这台 Mac 用不上的不列）", model.state.links.map(\.id)
              == PetLink.allCases.filter { !hub.unavailable.contains($0) }.map(\.rawValue), "\(model.state.links.map(\.name))")
        check("接上感官的能开关，还没接上的是灰的", model.state.links.allSatisfy { $0.ready == app.readyLinks.contains(PetLink(rawValue: $0.id)!) }
              && model.state.links.filter { !$0.ready }.allSatisfy { !$0.isOn })
        model.send(.setLink("nope", true))
        check("不认识的开关按了不算", saved.linkSwitches["nope"] == nil)
        let wasHeat = app.settings.isOn(.heat)
        model.send(.setLink("heat", !wasHeat))
        check("「电脑热」开关能用", hub.isEnabled(.heat) == !wasHeat && saved.linkSwitches["heat"] == !wasHeat)
        model.send(.setLink("heat", wasHeat))
        check("改回来", hub.isEnabled(.heat) == wasHeat)

        // 要权限的「下载完成」：打开时先问；被拒了开关回到关、给「去系统设置」。
        // 拒绝用「把假下载文件夹设成谁都不能读」来模拟，不碰系统的权限设置
        let folder = app.downloadsFolder().path
        check("数据副本用的是假的下载文件夹", folder.hasPrefix(ProcessInfo.processInfo.environment["DESKPET_DATA_DIR"] ?? "/nowhere"), folder)
        check("「下载完成」要权限", hub.needsPermission(.downloads))
        chmod(folder, 0o000)
        model.send(.setLink("downloads", true))
        let answered = await waitUntil(5) { !app.askingLinks.contains(.downloads) }
        let row = { self.model.state.links.first { $0.id == "downloads" } }
        check("没拿到权限：开关回到关", answered && row()?.isOn == false && !hub.isEnabled(.downloads)
              && saved.linkSwitches["downloads"] == false, "\(String(describing: row()))")
        check("没拿到权限：提示去系统设置", row()?.blocked == true)
        await shot("联动-下载没拿到权限", at: .links)
        chmod(folder, 0o755)
        model.send(.setLink("downloads", true))
        let granted = await waitUntil(5) { hub.isEnabled(.downloads) }
        check("拿到权限：打开了、提示没了", granted && row()?.isOn == true && row()?.blocked == false
              && saved.linkSwitches["downloads"] == true)
        model.send(.setLink("downloads", false))
        check("关掉", !hub.isEnabled(.downloads) && saved.linkSwitches["downloads"] == false)

        // 会议提醒：同样打开时才问（假日程放在副本的「假日历」文件夹，设成不能读 = 被拒）；拿到之后能选提前几分钟、看哪些日历
        guard let fake = hub.calendar?.source as? FakeCalendarSource else { check("用的是假日程", false); return }
        fake.write(.init(calendars: [CalendarInfo(id: "work", name: "工作", color: 0x3478F6),
                                     CalendarInfo(id: "life", name: "生活", color: 0x34C759)], events: []))
        let calDir = fake.url.deletingLastPathComponent().path
        check("用的是假日程", calDir.hasPrefix(ProcessInfo.processInfo.environment["DESKPET_DATA_DIR"] ?? "/nowhere"), calDir)
        let calRow = { self.model.state.links.first { $0.id == "calendar" } }
        check("会议提醒现在能开关了", calRow()?.ready == true && hub.needsPermission(.calendar))
        chmod(calDir, 0o000)
        model.send(.setLink("calendar", true))
        _ = await waitUntil(5) { !app.askingLinks.contains(.calendar) }
        check("日历没给权限：开关回到关、提示去系统设置", calRow()?.isOn == false && calRow()?.blocked == true
              && !hub.isEnabled(.calendar) && model.state.calendars.isEmpty)
        chmod(calDir, 0o755)
        model.send(.setLink("calendar", true))
        let calOn = await waitUntil(5) { hub.isEnabled(.calendar) }
        check("给了权限：打开了，列出两个日历（都勾着）", calOn && calRow()?.isOn == true
              && model.state.calendars.map(\.name) == ["工作", "生活"] && model.state.calendars.allSatisfy(\.isOn),
              "\(model.state.calendars.map(\.name))")
        model.send(.setCalendarLead(10))
        check("提前 10 分钟：存下了、感官也改了", saved.calendarLead == 10 && hub.calendar?.leadMinutes == 10)
        model.send(.setCalendarOn("life", false))
        check("不看「生活」：存下了、感官也改了", saved.calendarsOff == ["life"] && hub.calendar?.calendarsOff == ["life"]
              && model.state.calendars.first { $0.id == "life" }?.isOn == false)
        await tallShot("联动-会议提醒选项", at: .links)
        model.send(.setCalendarOn("life", true))
        model.send(.setCalendarLead(5))
        model.send(.setLink("calendar", false))
        check("关掉会议提醒：选项收起来", !hub.isEnabled(.calendar) && model.state.calendars.isEmpty)
        let tally = app.settings.today
        model.send(.demoLink("screenshot"))
        check("演示不进入聊天统计", app.settings.today == tally)
        let demoed = app.stage.lastDispatch.count == 1
        check("点「演示」派一只去反应", demoed || app.stage.isConcealed)
        await wait(600)
        await shot("联动-演示和开关", at: .links)
        model.send(.setQuietInFullscreen(false))
        check("关掉「全屏时安静」", !saved.quietInFullscreen && !app.stage.quietInFullscreen)
        model.send(.setQuietInFullscreen(true))
        check("再打开", saved.quietInFullscreen && app.stage.quietInFullscreen)

        section("快捷键：录新的")
        model.startRecording()
        check("开始录：先放开旧的", model.recording && app.hotKeyPaused)
        await shot("录快捷键", at: .hotKey)
        check("⌘C 不行，说明原因", !model.record(spec("C", 8, cmd: true)) && model.recording
              && model.recordProblem?.contains("⌘C") == true, model.recordProblem ?? "nil")
        check("不带修饰键不行", !model.record(spec("P", 35)) && model.recording && model.recordProblem != nil)
        await shot("录快捷键-不行", at: .hotKey)
        model.cancelRecording()
        check("取消：什么都没改", !model.recording && !app.hotKeyPaused && saved.hideHotKey == original.hideHotKey)

        model.startRecording()
        let newKey = spec("D", 2, ctrl: true, shift: true)
        check("⌃⇧D 可以", model.record(newKey) && !model.recording && !app.hotKeyPaused)
        check("存下来了", saved.hideHotKey == newKey && saved.hideHotKeyOn)
        check("设置页显示新的键帽", model.state.hotKey.caps == ["⌃", "⇧", "D"])
        await shot("新快捷键", at: .hotKey)
        model.send(.resetHotKey)
        check("恢复默认 ⌃⌥P", saved.hideHotKey == .hidePetsDefault && model.state.hotKey == .hidePetsDefault)
        model.send(.setHotKeyOn(false))
        check("关掉快捷键", !saved.hideHotKeyOn && model.state.hotKeyState == .off && app.hideKey == nil)
        check("关掉时说明怎么藏", model.state.hotKeyDetail.contains("菜单栏"))
        await shot("快捷键-关", at: .hotKey)
        model.startRecording()
        model.send(.setHotKeyOn(true))
        check("录到一半关掉再打开：不会卡在录制里", !model.recording && !app.hotKeyPaused && saved.hideHotKeyOn)
        model.startRecording()
        w.close()
        await wait(200)
        check("录到一半关窗口：放回原来的", !model.recording && !app.hotKeyPaused)
        app.showSettings()
        await wait(300)

        section("快捷键：注册 / 被占用 / 放开")
        // 用一个没人会用的组合试真正的注册（不是 ⌃⌥P，不和正在用的 DeskPet 抢）
        let odd = spec("F19", 80, ctrl: true, opt: true, shift: true, cmd: true)
        let a = GlobalHotKey(odd) {}
        check("能注册", a != nil)
        let b = GlobalHotKey(odd) {}
        check("同一个组合再注册：认出被占用了", b == nil)
        a?.unregister()
        let c = GlobalHotKey(odd) {}
        check("放开以后又能注册", c != nil)
        c?.unregister()
        check("菜单里的键：⌃⌥P → p", HotKeySpec.hidePetsDefault.menuKeyEquivalent == "p")
        check("菜单里的键：F5", spec("F5", 96, ctrl: true).menuKeyEquivalent == String(UnicodeScalar(UInt32(NSF5FunctionKey))!))
        check("菜单里的键：空格", spec("空格", 49, opt: true).menuKeyEquivalent == " ")

        section("会说话（假模型，不联网、不花钱）")
        let v0 = model.state.voice
        check("默认关", !v0.settings.on && !saved.voice.on)
        check("测试副本标明用假模型", v0.fake)
        check("默认：Apple、Opus、每天 $1、不带具体内容",
              v0.settings.engine == .apple && v0.settings.model == .opus && v0.settings.dailyCap == 1 && !v0.settings.shareDetails)
        model.send(.setVoiceOn(true))
        check("打开：存下来", saved.voice.on && model.state.voice.settings.on)
        check("本机模型的状态有说明", !model.state.voice.appleWhy.isEmpty, model.state.voice.appleWhy)
        let spent0 = saved.voiceSpend.requestsToday(now: Date())
        let pet = app.voiceActor()
        if let pet { pet.handle(.userBack); pet.recall(to: pet.feet) }
        _ = await waitUntil(3) { pet?.mode == .idle }
        model.send(.tryVoice)
        check("试一试：马上显示在等", model.state.voice.trying)
        var ok = await waitUntil(5) { !model.state.voice.trying && model.state.voice.tryResult != nil }
        var r = model.state.voice.tryResult
        check("本机模型（假）回了一句", ok && r?.ok == true && r?.text.contains("（假模型）收到：") == true, "\(String(describing: r))")
        check("桌宠说出来了（不加口头禅）", pet?.lastSaid.hasPrefix("（假模型）收到：") == true, pet?.lastSaid ?? "")
        let reply = pet?.lastSaid
        pet?.handle(.userAway)
        let asleep = await waitUntil(3) { pet?.mode == .sleeping }
        check("离开入睡保留试说气泡", asleep && pet?.lastSaid == reply && pet?.desktopBubbleVisible == true)
        pet?.handle(.userBack)
        check("本机模型免费：不记账", r?.detail.contains("免费") == true && saved.voiceSpend.requestsToday(now: Date()) == spent0)
        await tallShot("会说话-本机", at: .voice, height: 1400)

        model.send(.setVoiceEngine(.claude))
        check("换成 Claude：存下来，旧结果清掉", saved.voice.engine == .claude && model.state.voice.tryResult == nil)
        check("还没有 Key", model.state.voice.keyMasked == nil)
        model.send(.tryVoice)
        r = model.state.voice.tryResult
        check("没 Key 试一试：马上说缺 Key", !model.state.voice.trying && r?.ok == false && r?.text.contains("API Key") == true,
              "\(String(describing: r))")
        model.send(.saveVoiceKey("短"))
        check("不像 Key 的不收", model.state.voice.keyMasked == nil && model.state.voice.keyNote?.contains("不像") == true)
        let fakeKey = "sk-ant-api03-selftest-000000000000-abcd"
        model.send(.saveVoiceKey("  \(fakeKey)\n"))
        check("存好 Key：只露头尾", model.state.voice.keyMasked == "sk-ant-…abcd" && model.state.voice.keyNote == nil,
              model.state.voice.keyMasked ?? "nil")
        check("Key 不在数据文件夹的任何文件里", !dataContains("sk-ant-api03"))
        model.send(.tryVoice)
        ok = await waitUntil(5) { !model.state.voice.trying && model.state.voice.tryResult != nil }
        r = model.state.voice.tryResult
        check("Claude（假）回了一句", ok && r?.ok == true, "\(String(describing: r))")
        check("记账：今天 1 次、花了钱", saved.voiceSpend.requestsToday(now: Date()) == spent0 + 1
              && model.state.voice.spentToday != "$0", model.state.voice.spentToday)
        check("结果写了 token 和钱", r?.detail.contains("token") == true && r?.detail.contains("$") == true, r?.detail ?? "")
        model.send(.toggleVoicePreview)
        let pv = model.state.voice.preview ?? ""
        check("看看会发什么：发给谁、人设、规则、这句话", pv.contains("Claude Opus 5.5") && pv.contains(pet?.name ?? "?")
              && pv.contains("不超过 40 个字") && pv.contains(AppDelegate.voiceTryMessage), pv)
        check("发的文字里没有 Key", !pv.contains("sk-ant"))
        await tallShot("会说话-Claude", at: .voice, height: 1900)
        model.send(.toggleVoicePreview)
        check("收起预览", model.state.voice.preview == nil)

        model.send(.setVoiceModel(.haiku))
        check("换 Haiku：存下来", saved.voice.model == .haiku && model.state.voice.tryResult == nil)
        model.send(.setVoiceCap(0.000001))
        check("到上限了：设置页标出来", model.state.voice.overCap)
        model.send(.tryVoice)
        r = model.state.voice.tryResult
        check("到上限了：不发，说明原因", r?.ok == false && r?.text.contains("上限") == true, "\(String(describing: r))")
        await tallShot("会说话-到上限", at: .voice, height: 1400)
        model.send(.setVoiceCap(nil))
        check("不设上限：存得下来", saved.voice.dailyCap == nil && !model.state.voice.overCap)
        model.send(.setVoiceCap(1))
        model.send(.setVoiceShare(true))
        check("带具体内容：存下来", saved.voice.shareDetails)
        model.send(.setVoiceShare(false))
        model.send(.openClaudeConsole)
        check("打开 Claude 控制台（测试副本只记下）", app.lastOpenedURL?.host == "console.anthropic.com")
        model.send(.openAppleIntelligenceSettings)
        check("打开 Apple 智能设置（测试副本只记下）", app.lastOpenedURL?.scheme == "x-apple.systempreferences")
        model.send(.deleteVoiceKey)
        check("删掉 Key", model.state.voice.keyMasked == nil)
        model.send(.setVoiceModel(.opus))
        model.send(.setVoiceEngine(.apple))
        model.send(.setVoiceOn(false))
        check("关掉：回到默认", saved.voice.on == false && saved.voice.engine == .apple && saved.voice.model == .opus
              && saved.voice.dailyCap == 1)

        section("和菜单同步")
        app.setAutoHide(!app.stage.autoHide)
        check("菜单里改了自动躲边：设置页跟着变", model.state.autoHide == app.stage.autoHide)
        app.setAutoHide(original.autoHide)
        DPThemeStore.shared.select(other.id)
        check("菜单里换了风格：设置页跟着变", model.state.themeID == other.id)
        DPThemeStore.shared.select(original.themeID)
        await shot("通用", at: .general)

        section("收尾")
        let end = saved
        check("设置都回到原样", end.themeID == original.themeID && end.petScale == original.petScale
              && end.autoHide == original.autoHide && end.windowPlay == original.windowPlay && end.reminders == original.reminders
              && end.hideHotKey == original.hideHotKey && end.hideHotKeyOn == original.hideHotKeyOn
              && Set(end.disabledSensors) == Set(original.disabledSensors) && end.voice == original.voice)
        w.close()
        await wait(200)
        check("窗口关了", !w.isShown)
    }
}
