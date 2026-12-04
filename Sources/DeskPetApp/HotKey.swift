import AppKit
import Carbon.HIToolbox

/// 全局快捷键（在任何 App 里按都有效）。用的是系统的 RegisterEventHotKey，不需要「辅助功能」权限。
@MainActor final class GlobalHotKey {
    /// 菜单里显示用
    let keyEquivalent: String
    let modifierMask: NSEvent.ModifierFlags

    private let action: @MainActor () -> Void
    private var hotKey: EventHotKeyRef?
    private var handler: EventHandlerRef?

    /// 注册失败（比如别的 App 已经占用了这个组合键）就返回 nil
    init?(keyCode: Int, key: String, modifiers: NSEvent.ModifierFlags, action: @escaping @MainActor () -> Void) {
        self.action = action
        self.keyEquivalent = key
        self.modifierMask = modifiers

        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let me = Unmanaged.passUnretained(self).toOpaque()
        let installed = InstallEventHandler(GetApplicationEventTarget(), { _, _, userData in
            guard let userData else { return OSStatus(eventNotHandledErr) }
            let hk = Unmanaged<GlobalHotKey>.fromOpaque(userData).takeUnretainedValue()
            MainActor.assumeIsolated { hk.action() }
            return noErr
        }, 1, &spec, me, &handler)
        guard installed == noErr else { return nil }

        var carbonMods: UInt32 = 0
        if modifiers.contains(.control) { carbonMods |= UInt32(controlKey) }
        if modifiers.contains(.option) { carbonMods |= UInt32(optionKey) }
        if modifiers.contains(.command) { carbonMods |= UInt32(cmdKey) }
        if modifiers.contains(.shift) { carbonMods |= UInt32(shiftKey) }
        let id = EventHotKeyID(signature: OSType(0x4450_4554), id: 1)   // 'DPET'
        let st = RegisterEventHotKey(UInt32(keyCode), carbonMods, id, GetApplicationEventTarget(), 0, &hotKey)
        guard st == noErr else {
            NSLog("DeskPet: 全局快捷键注册失败（\(st)），可能被别的 App 占用了；菜单里依然可以隐藏 / 显示")
            RemoveEventHandler(handler)
            return nil
        }
    }

    /// ⌃⌥P：隐藏 / 显示桌宠
    static func hidePets(_ action: @escaping @MainActor () -> Void) -> GlobalHotKey? {
        GlobalHotKey(keyCode: kVK_ANSI_P, key: "p", modifiers: [.control, .option], action: action)
    }
}
