import AppKit
import SwiftUI
import PetCore

/// 用户选的风格。换风格只走这里：它改全局的 `DP.theme`，再通知打开着的界面整页重建、通知 App 保存设置
@MainActor package final class DPThemeStore: ObservableObject {
    package static let shared = DPThemeStore()

    @Published package private(set) var theme: DPTheme = DP.theme
    /// 字体下载好了等「样子变了但风格没变」的时候 +1，让界面重建
    @Published package private(set) var revision = 0
    /// 用户换了风格（App 用来保存设置、刷新气泡）。启动时 `load` 不会触发
    package var onChange: ((DPTheme) -> Void)?

    private init() {}

    /// 启动时读设置用：认不出的 id 用默认风格
    package func load(_ id: String) {
        let t = DPTheme.named(id) ?? .default
        DP.theme = t
        theme = t
        fetchFonts(for: t)
    }

    /// 用户选了某个风格
    package func select(_ id: String) {
        guard let t = DPTheme.named(id), t.id != theme.id else { return }
        DP.theme = t
        theme = t
        fetchFonts(for: t)
        onChange?(t)
    }

    /// 这套风格的中文字体还没装：后台请系统下载，下好了整页刷新（下载期间先用苹方）
    private func fetchFonts(for t: DPTheme) {
        let missing = DPFonts.missing(for: t)
        guard !missing.isEmpty else { return }
        DPFonts.download(missing) { [weak self] in
            guard let self else { return }
            self.revision += 1   // 气泡不用管：它每说一句话都重新找字体
        }
    }
}

extension DPTheme {
    /// 默认风格
    package static let `default`: DPTheme = .mist

    /// 菜单里那个小圆点：主题的强调色（跟着菜单的浅色 / 深色变）
    package func swatch(diameter d: CGFloat = 12) -> NSImage {
        let accent = accent
        let img = NSImage(size: NSSize(width: d, height: d), flipped: false) { rect in
            let dark = NSAppearance.currentDrawing().bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            let dot = NSBezierPath(ovalIn: rect.insetBy(dx: 0.5, dy: 0.5))
            NSColor(hex: dark ? accent.hex!.dark : accent.hex!.light).setFill()
            dot.fill()
            NSColor(white: dark ? 1 : 0, alpha: 0.15).setStroke()
            dot.lineWidth = 0.5
            dot.stroke()
            return true
        }
        img.accessibilityDescription = name
        return img
    }
}

extension DPThemeStore {
    /// 菜单栏 🐾 → 风格：每一种带一个强调色小圆点和一行简介，当前的打勾。点了调 action（representedObject 是主题 id）
    package func menuItem(target: AnyObject, action: Selector) -> NSMenuItem {
        let sub = NSMenu()
        for t in DPTheme.all {
            let i = NSMenuItem(title: t.id == DPTheme.default.id ? Tr.s("ui.theme.menu.defaultName", ["名字": t.name]) : t.name,
                               action: action, keyEquivalent: "")
            i.target = target
            i.representedObject = t.id
            i.image = t.swatch()
            i.state = t.id == theme.id ? .on : .off
            if #available(macOS 14.4, *) { i.subtitle = t.summary } else { i.toolTip = t.summary }
            sub.addItem(i)
        }
        let top = NSMenuItem(title: Tr.s("ui.theme.menu.title"), action: nil, keyEquivalent: "")
        top.submenu = sub
        return top
    }
}

extension NSColor {
    package convenience init(hex: UInt32) {
        self.init(srgbRed: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
                  blue: CGFloat(hex & 0xFF) / 255, alpha: 1)
    }
}

extension View {
    /// 窗口的根视图用：风格一换，整页用新风格重建（颜色、字体、圆角都是在重建时从 `DP.theme` 取的）
    package func dpThemedRoot() -> some View { DPThemedRoot(content: self) }
}

private struct DPThemedRoot<Content: View>: View {
    let content: Content
    @ObservedObject private var store = DPThemeStore.shared

    var body: some View {
        content
            .fontDesign(store.theme.bodyDesign)
            .id("\(store.theme.id)#\(store.revision)")
    }
}
