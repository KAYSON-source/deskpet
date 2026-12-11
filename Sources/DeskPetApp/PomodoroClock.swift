import AppKit
import PetCore
import PetStage
import PetUI

/// 番茄钟 ↔ App：每秒走一下表、存盘、菜单栏上显示剩余时间、把专注 / 休息派给桌宠。
/// 规则全在 PetCore/Pomodoro.swift
extension AppDelegate {
    /// 启动时：上次没走完的接着算（中间过了太久就停掉），专注中的话桌宠接着看书
    func setUpPomodoro() {
        guard settings.isOn(.pomodoro) else {
            if settings.pomodoro.isActive { _ = settings.pomodoro.stop(); saveSettings() }
            return
        }
        let caught = settings.pomodoro.tick(now: Date())
        if !caught.isEmpty { saveSettings() }
        if settings.pomodoro.phase == .focus && settings.pomodoro.isRunning {
            stage.dispatch(.focusStarted)
        } else {
            for h in caught where h != .focusEnded { stage.dispatch(h) }
        }
        pomodoroChanged()
    }

    func pomodoro(_ c: DPPomodoroCommand) {
        guard settings.isOn(.pomodoro) else { return }
        let now = Date()
        let hs: [Happening]
        switch c {
        case .start: hs = settings.pomodoro.start(now: now)
        case .pause: hs = settings.pomodoro.pause(now: now)
        case .resume: hs = settings.pomodoro.resume(now: now)
        case .skip: hs = settings.pomodoro.skip(now: now)
        case .stop: hs = settings.pomodoro.stop()
        }
        for h in hs { stage.dispatch(h) }
        saveSettings()
        pomodoroChanged()
    }

    /// 番茄钟这项联动被关掉：停下来，桌宠放下书
    func pomodoroTurnedOff() {
        if settings.pomodoro.isActive { _ = settings.pomodoro.stop() }
        pomodoroChanged()
    }

    /// 每秒一次（只在番茄钟开着的时候走）
    func pomodoroTick() {
        let hs = settings.pomodoro.tick(now: Date())
        guard !hs.isEmpty || !settings.pomodoro.isRunning else { showPomodoroTime(); return }
        for h in hs { stage.dispatch(h) }
        saveSettings()
        pomodoroChanged()
    }

    /// 状态变了：开 / 停每秒的表、刷新菜单栏和面板
    func pomodoroChanged() {
        let ticking = settings.isOn(.pomodoro) && settings.pomodoro.isRunning
        if ticking && pomodoroTimer == nil {
            let t = Timer(timeInterval: 1, repeats: true) { _ in MainActor.assumeIsolated { self.pomodoroTick() } }
            RunLoop.main.add(t, forMode: .common)
            pomodoroTimer = t
        } else if !ticking {
            pomodoroTimer?.invalidate()
            pomodoroTimer = nil
        }
        showPomodoroTime()
    }

    /// 面板、菜单里显示的那份；番茄钟关掉了是 nil
    func pomodoroInfo() -> DPPomodoroInfo? {
        settings.isOn(.pomodoro) ? DPPomodoroInfo(settings.pomodoro, now: Date()) : nil
    }

    /// 菜单栏图标旁边显示剩余时间（只在番茄钟开着时）
    func showPomodoroTime() {
        guard let b = statusItem?.button else { return }
        let info = pomodoroInfo()
        if let info, info.phase != .idle {
            let text = (info.paused ? "⏸ " : "") + info.clock
            b.attributedTitle = NSAttributedString(string: " " + text, attributes: [
                .font: NSFont.monospacedDigitSystemFont(ofSize: 12, weight: .medium),
            ])
            b.imagePosition = .imageLeading
        } else if !b.title.isEmpty {
            b.title = ""
            b.imagePosition = .imageOnly
        }
        panelModel?.pomodoro = info
    }

    /// 右键菜单（菜单栏图标、桌宠身上）里的「番茄钟」
    func pomodoroMenuItem() -> NSMenuItem? {
        guard let info = pomodoroInfo() else { return nil }
        let sub = NSMenu()
        sub.autoenablesItems = false
        func add(_ title: String, _ c: DPPomodoroCommand?) {
            let i = NSMenuItem(title: title, action: c == nil ? nil : #selector(pomodoroMenu(_:)), keyEquivalent: "")
            i.target = self
            i.representedObject = c.map { "\($0)" }
            i.isEnabled = c != nil
            sub.addItem(i)
        }
        if info.phase == .idle {
            add(Tr.s("menu.pomodoro.start", ["分钟": "\(info.focusMinutes)"]), .start)   // tr:keep 填空
        } else {
            add(info.paused ? Tr.s("menu.pomodoro.resume") : Tr.s("menu.pomodoro.pause"), info.paused ? .resume : .pause)
            add(info.phase == .focus ? Tr.s("menu.pomodoro.skip.focus") : Tr.s("menu.pomodoro.skip.rest"), .skip)
            add(Tr.s("menu.pomodoro.stop"), .stop)
        }
        sub.addItem(.separator())
        add(info.doneText, nil)
        let top = NSMenuItem(title: info.phase == .idle ? Tr.s("menu.pomodoro.title") : Tr.s("menu.pomodoro.title.running", ["状态": info.summary]),   // tr:keep 填空
                             action: nil, keyEquivalent: "")
        top.submenu = sub
        return top
    }

    @objc private func pomodoroMenu(_ sender: NSMenuItem) {
        let all: [DPPomodoroCommand] = [.start, .pause, .resume, .skip, .stop]
        guard let s = sender.representedObject as? String, let c = all.first(where: { "\($0)" == s }) else { return }
        pomodoro(c)
    }
}
