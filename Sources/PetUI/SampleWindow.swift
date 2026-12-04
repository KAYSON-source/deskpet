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
        let page = DesignSamplePage(pets: pets, appearance: appearance, frosted: frosted, onAppearance: apply)
        apply(appearance)
        w.contentView = NSHostingView(rootView: ScrollView([.vertical, .horizontal]) { page }
            .background(DP.canvas)
            .ignoresSafeArea())
        w.center()
        current = w
        NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: w, queue: .main) { _ in
            MainActor.assumeIsolated { current = nil }
        }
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
