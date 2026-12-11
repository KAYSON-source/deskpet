import AppKit
import PetCore

/// App 的主菜单。DeskPet 是菜单栏小工具，屏幕顶上不显示这排菜单，
/// 但窗口里的快捷键要靠它：输入框里 ⌘C / ⌘V / ⌘A / ⌘Z、⌘W 关窗口、⌘Q 退出、⌘, 设置
@MainActor enum MainMenu {
    static func make() -> NSMenu {
        let main = NSMenu()

        let app = NSMenu(title: "Tufty")
        app.addItem(withTitle: Tr.s("menu.common.settings"), action: #selector(AppDelegate.showSettingsItem), keyEquivalent: ",")
        app.addItem(.separator())
        app.addItem(withTitle: Tr.s("menu.main.quit"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        main.addItem(sub(app))

        let edit = NSMenu(title: Tr.s("menu.main.edit"))
        edit.addItem(withTitle: Tr.s("menu.main.edit.undo"), action: Selector(("undo:")), keyEquivalent: "z")
        let redo = edit.addItem(withTitle: Tr.s("menu.main.edit.redo"), action: Selector(("redo:")), keyEquivalent: "z")
        redo.keyEquivalentModifierMask = [.command, .shift]
        edit.addItem(.separator())
        edit.addItem(withTitle: Tr.s("menu.main.edit.cut"), action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: Tr.s("menu.main.edit.copy"), action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: Tr.s("menu.main.edit.paste"), action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: Tr.s("menu.main.edit.select_all"), action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        main.addItem(sub(edit))

        let window = NSMenu(title: Tr.s("menu.main.window"))
        window.addItem(withTitle: Tr.s("menu.main.window.close"), action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        window.addItem(withTitle: Tr.s("menu.main.window.minimize"), action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        main.addItem(sub(window))
        return main
    }

    private static func sub(_ m: NSMenu) -> NSMenuItem {
        let i = NSMenuItem(title: m.title, action: nil, keyEquivalent: "")
        i.submenu = m
        return i
    }
}
