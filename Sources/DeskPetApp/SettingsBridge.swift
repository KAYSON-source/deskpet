import AppKit
import PetCore
import PetUI

/// 设置页 ↔ App：设置页发 `DPSettingsAction`，这里去改真正的设置、存盘，再把最新状态填回设置页
extension AppDelegate {
    @objc func showSettingsItem() { showSettings() }

    /// 打开设置；带 section 时先选中目标页，避免打开时闪过上一页
    func showSettings(_ section: DPSettingsSection? = nil) {
        if settingsModel.preview == nil {
            settingsModel.preview = portrait(Self.defaultPetID, style: .hoodie)
        }
        refreshSettings(force: true)
        if let section { settingsModel.select(section) }
        settingsWindow.show(focus: !isTestCopy)
    }

    /// 设置页开着就把最新状态填回去（菜单里改了自动躲边、风格……也会同步过来）
    func refreshSettings(force: Bool = false) {
        guard let m = settingsModel, force || settingsWindow?.isShown == true else { return }
        let s = settingsState()
        if m.state != s { m.state = s }
    }

    func settingsState() -> DPSettingsState {
        let hotKeyState: DPHotKeyState
        if !settings.hideHotKeyOn {
            hotKeyState = .off
        } else if isTestCopy {
            hotKeyState = .unavailable(Tr.s("app.settings.hot_key.test_copy"))
        } else if hideKey == nil && !hotKeyPaused {
            hotKeyState = .unavailable(Tr.s("app.settings.hot_key.taken", ["快捷键": settings.hideHotKey.display]))
        } else {
            hotKeyState = .active
        }
        let login: DPLoginItemState = !LoginItem.available ? .unavailable
            : LoginItem.needsApproval ? .needsApproval : LoginItem.isOn ? .on : .off
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        var path = store.root.path
        if path.hasPrefix(home) { path = "~" + path.dropFirst(home.count) }
        var state = DPSettingsState(
            themeID: DP.theme.id, petScale: settings.petScale, autoHide: settings.autoHide, windowPlay: settings.windowPlay,
            reminders: settings.reminders,
            sensors: sensors.sensors.map {
                DPSensorInfo(id: $0.id, name: $0.name, detail: $0.title, symbol: $0.symbol, permission: $0.permission,
                             isOn: sensors.isEnabled($0.id))
            },
            links: linkInfos(), quietInFullscreen: settings.quietInFullscreen, quietNow: stage.quiet.reason?.title,
            calendarLead: settings.calendarLead, calendars: calendarInfos(),
            hotKey: settings.hideHotKey, hotKeyOn: settings.hideHotKeyOn, hotKeyState: hotKeyState, hotKeyNote: hotKeyNote,
            loginItem: login, dataPath: path,
            version: Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "")
        state.voice = voiceInfo()
        state.tagalongID = stage.follower.map { $0.petID ?? Self.defaultPetID }
        state.tagalongOptions = stage.actors.map { DPTagalongOption(id: $0.petID ?? Self.defaultPetID, name: $0.name) }
        state.tagalongSize = settings.tagalongSize
        state.language = settings.language
        return state
    }

    func performSetting(_ a: DPSettingsAction) {
        switch a {
        case .setTheme(let id):
            DPThemeStore.shared.select(id)          // 存盘、换气泡在 themeChanged 里
        case .setPetScale(let v, let done):
            let s = PetSize.clamp(v)
            stage.petScale = s
            if done && s != settings.petScale {
                settings.petScale = s
                saveSettings()
                if !stage.isConcealed, let p = stage.actors.first(where: { !$0.isHidden }) {
                    p.say(s > 1.05 ? Tr.s("app.say.scale.bigger") : s < 0.95 ? Tr.s("app.say.scale.smaller") : Tr.s("app.say.scale.normal"))
                }
            }
        case .setTagalong(let id):
            if let id, actor(for: id) == nil { refreshSettings(); return }
            setFollower(id.flatMap(actor(for:)))
        case .setTagalongSize(let s):
            guard s != settings.tagalongSize else { break }
            settings.tagalongSize = s
            stage.tagalongSize = s
            saveSettings()
        case .setAutoHide(let on):
            setAutoHide(on)
        case .setWindowPlay(let on):
            setWindowPlay(on)
        case .setReminders(let f):
            guard f != settings.reminders else { break }
            settings.reminders = f
            stage.reminders = f
            sensors.setReminders(f)
            saveSettings()
        case .setSensor(let id, let on):
            setSensor(id, on)
        case .setLink(let id, let on):
            setLink(id, on)
        case .demoLink(let id):
            demoLink(id)
        case .openLinkPermission(let id):
            openLinkPermission(id)
        case .setCalendarLead(let m):
            setCalendarLead(m)
        case .setCalendarOn(let id, let on):
            setCalendarOn(id, on)
        case .setQuietInFullscreen(let on):
            setQuietInFullscreen(on)
        case .setVoiceOn, .setVoiceEngine, .setVoiceModel, .setVoiceCap, .setVoiceShare, .saveVoiceKey, .deleteVoiceKey,
             .tryVoice, .toggleVoicePreview, .openAppleIntelligenceSettings, .openClaudeConsole, .clearChats,
             .rewriteBooks:
            performVoiceSetting(a)
        case .setLoginItem(let on):
            setLoginItem(on)
        case .openLoginItemSettings:
            LoginItem.openSystemSettings()
        case .setHotKey(let k):
            changeHotKey(to: k)
        case .resetHotKey:
            changeHotKey(to: .hidePetsDefault)
        case .setHotKeyOn(let on):
            hotKeyNote = nil
            settings.hideHotKeyOn = on
            saveSettings()
            applyHotKey()
        case .recordingHotKey(let on):
            hotKeyPaused = on
            applyHotKey()
        case .showOnboarding:
            showOnboarding()
        case .exportDiagnostics:
            exportDiagnostics()
        case .revealData:
            NSWorkspace.shared.activateFileViewerSelecting([store.root])
        case .quit:
            NSApp.terminate(nil)
        case .setLanguage(let l):
            guard l != settings.language else { break }
            settings.language = l
            saveSettings()
            LanguageSetup.syncSystemLanguage(l)
            logDiag("界面语言：\(l ?? "跟随系统")（重开后生效）")
        case .relaunch:
            LanguageSetup.relaunch()
        }
        refreshSettings()
    }

    /// 换快捷键：先试着注册新的；被占用就留着原来的，并在设置页里说一声
    private func changeHotKey(to k: HotKeySpec) {
        hotKeyNote = nil
        guard k.problem == nil else { return }
        let old = settings.hideHotKey
        settings.hideHotKey = k
        settings.hideHotKeyOn = true
        applyHotKey()
        if !isTestCopy && hideKey == nil && k != old {
            hotKeyNote = Tr.s("app.settings.hot_key.taken_kept", ["快捷键": k.display, "原来的快捷键": old.display])
            settings.hideHotKey = old
            applyHotKey()
        }
        saveSettings()
    }

    /// 按设置注册（或放开）全局快捷键，再更新面板、菜单里显示的键
    func applyHotKey() {
        hideKey?.unregister()
        hideKey = nil
        if settings.hideHotKeyOn && !hotKeyPaused && !isTestCopy {
            hideKey = GlobalHotKey(settings.hideHotKey) { [weak self] in self?.togglePetsHidden() }
        }
        hotKeyTaken = settings.hideHotKeyOn && !hotKeyPaused && !isTestCopy && hideKey == nil
        if hotKeyTaken { logDiag("隐藏快捷键 \(settings.hideHotKey.display) 注册不上（被别的 App 占用了？）") }
        let caps = hideKey?.spec.caps
        panelModel?.hideKeys = caps
        petsModel?.hideKeys = caps
        updateStatusIcon()
        refreshUI()
    }
}
