import AppKit
import SwiftUI

/// 「界面样板」窗口（菜单栏 🐾 → 界面样板…）
@MainActor package final class DesignSampleWindow {
    private static var current: NSWindow?

    package static func show(pets: [DPPetInfo], appearance: DesignSamplePage.Appearance = .system, frosted: Bool = false) {
        if let w = current {
            w.makeKeyAndOrderFront(nil)
            NSApp.activate()
            return
        }
        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1060, height: 760),
                         styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                         backing: .buffered, defer: false)
        w.title = "界面样板"
        w.titlebarAppearsTransparent = true
        w.isReleasedWhenClosed = false
        w.minSize = NSSize(width: 720, height: 480)
        let apply: (DesignSamplePage.Appearance) -> Void = { [weak w] a in
            switch a {
            case .system: w?.appearance = nil
            case .light: w?.appearance = NSAppearance(named: .aqua)
            case .dark: w?.appearance = NSAppearance(named: .darkAqua)
            }
        }
        apply(appearance)
        w.contentView = NSHostingView(rootView: SampleRoot(pets: pets, appearance: appearance, frosted: frosted, apply: apply))
        w.center()
        current = w
        NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: w, queue: .main) { _ in
            MainActor.assumeIsolated { current = nil }
        }
        w.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    /// 只显示一张风格卡片的小窗口（截图比较几种主题用）
    package static func showStylePreview(pets: [DPPetInfo], appearance: DesignSamplePage.Appearance) {
        let card = StylePreviewCard(pets: pets).dpThemedRoot()
        let host = NSHostingView(rootView: card)
        let w = NSWindow(contentRect: NSRect(origin: .zero, size: host.fittingSize),
                         styleMask: [.titled, .closable, .fullSizeContentView], backing: .buffered, defer: false)
        w.title = "风格 · \(DP.theme.name)"
        w.titlebarAppearsTransparent = true
        w.isReleasedWhenClosed = false
        w.appearance = appearance == .dark ? NSAppearance(named: .darkAqua) : appearance == .light ? NSAppearance(named: .aqua) : nil
        w.contentView = host
        w.center()
        current = w
        w.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    /// 离屏渲染样板页（浅色、深色各一张），用来不开窗口就检查外观
    package static func render(pets: [DPPetInfo], dark: Bool) -> CGImage? {
        let page = DesignSamplePage(pets: pets, staticRender: true)
            .environment(\.colorScheme, dark ? .dark : .light)
        let r = ImageRenderer(content: page)
        r.scale = 2
        return r.cgImage
    }
}

/// 样板页的根：页面里的风格选择和菜单里的「风格」是同一个设置，选了就会被记住
private struct SampleRoot: View {
    let pets: [DPPetInfo]
    let apply: (DesignSamplePage.Appearance) -> Void
    @ObservedObject private var store = DPThemeStore.shared
    // 放在页面外面：换风格时页面整个重建，这两个选择不能跟着丢
    @ViewState private var appearance: DesignSamplePage.Appearance
    @ViewState private var frosted: Bool

    init(pets: [DPPetInfo], appearance: DesignSamplePage.Appearance, frosted: Bool,
         apply: @escaping (DesignSamplePage.Appearance) -> Void) {
        self.pets = pets
        self.apply = apply
        _appearance = ViewState(wrappedValue: appearance)
        _frosted = ViewState(wrappedValue: frosted)
    }

    var body: some View {
        let binding = Binding<String>(get: { store.theme.id }, set: { store.select($0) })
        ScrollView([.vertical, .horizontal]) {
            // 只重建页面本身，滚动位置不丢
            DesignSamplePage(pets: pets, appearance: appearance, frosted: frosted, themeID: binding,
                             onAppearance: { appearance = $0; apply($0) }, onFrosted: { frosted = $0 })
                .dpThemedRoot()
        }
        .background(DP.canvas)
        .ignoresSafeArea()
    }
}
