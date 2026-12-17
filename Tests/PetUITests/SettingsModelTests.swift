import AppKit
import Testing
import PetCore
@testable import PetUI

@MainActor private func model() -> (DPSettingsModel, Box) {
    let box = Box()
    let m = DPSettingsModel(state: .sample) { box.sent.append($0) }
    return (m, box)
}

@MainActor private final class Box { var sent: [DPSettingsAction] = [] }

@MainActor @Test func sendUpdatesStateRightAwayAndForwards() {
    let (m, box) = model()
    m.send(.setPetScale(1.33, done: false))
    #expect(m.state.petScale == 1.35)                       // 夹住、对齐
    m.send(.setAutoHide(false))
    m.send(.setReminders(.more))
    m.send(.setSensor("idle", false))
    m.send(.setTheme("mint"))
    #expect(!m.state.autoHide && m.state.reminders == .more && m.state.themeID == "mint")
    #expect(m.state.sensors.first { $0.id == "idle" }?.isOn == false)
    #expect(box.sent == [.setPetScale(1.33, done: false), .setAutoHide(false), .setReminders(.more),
                         .setSensor("idle", false), .setTheme("mint")])
}

@MainActor @Test func recordingRejectsBadKeysAndAcceptsGoodOne() {
    let (m, box) = model()
    m.startRecording()
    #expect(m.recording && box.sent == [.recordingHotKey(true)])
    #expect(!m.record(HotKeySpec(keyCode: 8, key: "C", command: true)))
    #expect(m.recording && m.recordProblem?.contains("⌘C") == true)
    let k = HotKeySpec(keyCode: 40, key: "K", control: true, option: true)
    #expect(m.record(k))
    #expect(!m.recording && m.recordProblem == nil && m.state.hotKey == k)
    #expect(box.sent.suffix(2) == [.recordingHotKey(false), .setHotKey(k)])
    m.cancelRecording()                                       // 没在录：什么都不做
    #expect(box.sent.count == 3)
}

@MainActor @Test func cancelOrSwitchingOffEndsRecording() {
    let (m, box) = model()
    m.startRecording()
    m.cancelRecording()
    #expect(!m.recording && box.sent == [.recordingHotKey(true), .recordingHotKey(false)])
    m.startRecording()
    m.send(.setHotKeyOn(false))
    #expect(!m.recording && !m.state.hotKeyOn)
    #expect(box.sent.suffix(2) == [.recordingHotKey(false), .setHotKeyOn(false)])
}

@MainActor @Test func recordingSameKeyAgainDoesNotResend() {
    let (m, box) = model()
    m.startRecording()
    #expect(m.record(.hidePetsDefault))
    #expect(!box.sent.contains(.setHotKey(.hidePetsDefault)))
}

@Test func recorderNamesKeysLikeTheKeyboard() {
    func k(_ code: Int, _ ch: String?, ctrl: Bool = true) -> String? {
        DPHotKeyRecorder.spec(keyCode: code, characters: ch, control: ctrl, option: false, shift: false, command: false)?.key
    }
    #expect(k(35, "p") == "P")
    #expect(k(18, "1") == "1")
    #expect(k(96, "\u{F708}") == "F5")
    #expect(k(49, " ") == "空格")
    #expect(k(123, "\u{F702}") == "←")
    #expect(k(53, "\u{1B}") == nil)          // Esc
    #expect(k(56, nil) == nil)               // 只按了 ⇧
    #expect(k(58, "") == nil)                // 只按了 ⌥
    let s = DPHotKeyRecorder.spec(keyCode: 2, characters: "d", control: true, option: false, shift: true, command: false)
    #expect(s == HotKeySpec(keyCode: 2, key: "D", control: true, shift: true))
}

@Test func recorderReadsRealKeyEvents() {
    // 构造一个按键事件对象来翻译（只是 NSEvent 对象，不发给系统）
    let e = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [.control, .option], timestamp: 0,
                             windowNumber: 0, context: nil, characters: "π", charactersIgnoringModifiers: "p",
                             isARepeat: false, keyCode: 35)!
    #expect(DPHotKeyRecorder.held([.control, .shift]) == ["⌃", "⇧"])
    let s = DPHotKeyRecorder.spec(e)
    #expect(s?.keyCode == 35 && s?.control == true && s?.option == true && s?.shift == false)
}

@Test func hotKeyDetailExplainsEachState() {
    var s = DPSettingsState.sample
    #expect(s.hotKeyDetail.contains("⌃⌥P"))
    s.hotKeyState = .off
    #expect(s.hotKeyDetail.contains("菜单栏"))
    s.hotKeyState = .unavailable("被占用了")
    #expect(s.hotKeyDetail == "被占用了")
}

@MainActor @Test func tagalongChoicesUpdateRightAway() {
    let (m, box) = model()
    let id = UUID()
    m.send(.setTagalong(id))
    m.send(.setTagalongSize(.small))
    #expect(m.state.tagalongID == id && m.state.tagalongSize == .small)
    m.send(.setTagalong(nil))
    #expect(m.state.tagalongID == nil)
    #expect(box.sent == [.setTagalong(id), .setTagalongSize(.small), .setTagalong(nil)])
}

@MainActor @Test func changingSettingsSectionEndsShortcutCaptureWithoutSaving() {
    let (m, box) = model()
    #expect(m.section == .appearance)
    m.startRecording()
    #expect(m.section == .hotKey && m.recording)
    m.select(.hotKey)
    #expect(m.recording)
    m.select(.appearance)
    #expect(!m.recording && m.section == .appearance)
    #expect(box.sent == [.recordingHotKey(true), .recordingHotKey(false)])
}
