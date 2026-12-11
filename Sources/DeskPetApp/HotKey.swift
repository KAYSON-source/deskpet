import AppKit
import Carbon.HIToolbox
import PetCore

/// 全局快捷键（在任何 App 里按都有效）。用的是系统的 RegisterEventHotKey，不需要「辅助功能」权限。
/// 不用了要调 `unregister()`（换快捷键、关掉时）
@MainActor final class GlobalHotKey {
    let spec: HotKeySpec
    private let action: @MainActor () -> Void
    private var hotKey: EventHotKeyRef?
    private var handler: EventHandlerRef?

    /// 注册失败（比如别的 App 已经占用了这个组合键）就返回 nil
    init?(_ spec: HotKeySpec, action: @escaping @MainActor () -> Void) {
        self.spec = spec
        self.action = action

        var evt = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let me = Unmanaged.passUnretained(self).toOpaque()
        let installed = InstallEventHandler(GetApplicationEventTarget(), { _, _, userData in
            guard let userData else { return OSStatus(eventNotHandledErr) }
            let hk = Unmanaged<GlobalHotKey>.fromOpaque(userData).takeUnretainedValue()
            MainActor.assumeIsolated { hk.action() }
            return noErr
        }, 1, &evt, me, &handler)
        guard installed == noErr else { return nil }

        var carbonMods: UInt32 = 0
        if spec.control { carbonMods |= UInt32(controlKey) }
        if spec.option { carbonMods |= UInt32(optionKey) }
        if spec.command { carbonMods |= UInt32(cmdKey) }
        if spec.shift { carbonMods |= UInt32(shiftKey) }
        let id = EventHotKeyID(signature: OSType(0x4450_4554), id: 1)   // 'DPET'
        let st = RegisterEventHotKey(UInt32(spec.keyCode), carbonMods, id, GetApplicationEventTarget(), 0, &hotKey)
        guard st == noErr else {
            NSLog("Tufty: 全局快捷键 \(spec.display) 注册失败（\(st)），可能被别的 App 占用了；菜单里依然可以隐藏 / 显示")
            RemoveEventHandler(handler)
            handler = nil
            return nil
        }
    }

    func unregister() {
        if let hotKey { UnregisterEventHotKey(hotKey) }
        if let handler { RemoveEventHandler(handler) }
        hotKey = nil
        handler = nil
    }

    /// 菜单项右边显示用
    var keyEquivalent: String { spec.menuKeyEquivalent }
    var modifierMask: NSEvent.ModifierFlags { spec.modifierFlags }
}

extension HotKeySpec {
    var modifierFlags: NSEvent.ModifierFlags {
        var f: NSEvent.ModifierFlags = []
        if control { f.insert(.control) }
        if option { f.insert(.option) }
        if shift { f.insert(.shift) }
        if command { f.insert(.command) }
        return f
    }

    /// NSMenuItem.keyEquivalent 要的字：字母小写；功能键、方向键用系统的特殊字符；菜单里显示不了的返回 ""
    var menuKeyEquivalent: String {
        if key.count == 1, let c = key.lowercased().unicodeScalars.first, c.isASCII, c.value > 0x20 { return String(c) }
        func fn(_ k: Int) -> String { String(UnicodeScalar(UInt32(k))!) }
        if key.hasPrefix("F"), let n = Int(key.dropFirst()), (1...20).contains(n) { return fn(NSF1FunctionKey + n - 1) }
        switch key {
        case "空格": return " "   // tr:keep 快捷键的名字是 HotKeySpec 里存的数据
        case "←": return fn(NSLeftArrowFunctionKey)
        case "→": return fn(NSRightArrowFunctionKey)
        case "↑": return fn(NSUpArrowFunctionKey)
        case "↓": return fn(NSDownArrowFunctionKey)
        case "↩": return "\r"
        case "⇥": return "\t"
        case "⌫": return "\u{8}"
        case "⌦": return fn(NSDeleteFunctionKey)
        case "↖": return fn(NSHomeFunctionKey)
        case "↘": return fn(NSEndFunctionKey)
        case "⇞": return fn(NSPageUpFunctionKey)
        case "⇟": return fn(NSPageDownFunctionKey)
        default: return ""
        }
    }
}
