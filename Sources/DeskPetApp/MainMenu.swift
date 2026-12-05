import AppKit

/// App 的主菜单。DeskPet 是菜单栏小工具，屏幕顶上不显示这排菜单，
/// 但窗口里的快捷键要靠它：输入框里 ⌘C / ⌘V / ⌘A / ⌘Z、⌘W 关窗口、⌘Q 退出、⌘, 设置
@MainActor enum MainMenu {
    static func make() -> NSMenu {
        let main = NSMenu()

        let app = NSMenu(title: "DeskPet")
        app.addItem(withTitle: "设置…", action: #selector(AppDelegate.showSettingsItem), keyEquivalent: ",")
        app.addItem(.separator())
        app.addItem(withTitle: "退出 DeskPet", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        main.addItem(sub(app))

        let edit = NSMenu(title: "编辑")
        edit.addItem(withTitle: "撤销", action: Selector(("undo:")), keyEquivalent: "z")
        let redo = edit.addItem(withTitle: "重做", action: Selector(("redo:")), keyEquivalent: "z")
        redo.keyEquivalentModifierMask = [.command, .shift]
        edit.addItem(.separator())
        edit.addItem(withTitle: "剪切", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "拷贝", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "粘贴", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "全选", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        main.addItem(sub(edit))

        let window = NSMenu(title: "窗口")
        window.addItem(withTitle: "关闭", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        window.addItem(withTitle: "最小化", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        main.addItem(sub(window))
        return main
    }

    private static func sub(_ m: NSMenu) -> NSMenuItem {
        let i = NSMenuItem(title: m.title, action: nil, keyEquivalent: "")
        i.submenu = m
        return i
    }
}
