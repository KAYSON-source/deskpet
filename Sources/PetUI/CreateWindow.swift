import AppKit
import SwiftUI
import PetCore

/// 新建向导的窗口。每次新建 / 修图都开一个新的，走完或取消就关掉
@MainActor package final class DPCreateWindow: NSObject, NSWindowDelegate {
    package let model: DPCreateModel
    private let window: NSWindow
    package var isShown: Bool { window.isVisible }
    /// 窗口关掉了（不管是走完、取消还是放弃）
    package var onClosed: (() -> Void)?

    private static let frameName = "DeskPet.Create"

    package init(model: DPCreateModel) {
        self.model = model
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 920, height: 680),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                          backing: .buffered, defer: true)
        super.init()
        window.title = model.isEditing ? Tr.s("create.window.title.edit") : Tr.s("create.window.title.new")
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.acceptsMouseMovedEvents = true
        window.isReleasedWhenClosed = false
        window.minSize = NSSize(width: 800, height: 600)
        window.collectionBehavior = [.fullScreenNone]
        window.delegate = self
        // 只记大小，每次都在屏幕正中打开
        window.setContentSize(Self.savedSize ?? NSSize(width: 920, height: 680))
        window.contentView = NSHostingView(rootView: DPCreatePage(model: model).ignoresSafeArea().dpThemedRoot())
        model.pickPhoto = { [weak self] in self?.pickPhoto() }
        let previous = model.onClose
        model.onClose = { [weak self] in
            previous()
            self?.close()
        }
    }

    package func show(focus: Bool = true) {
        if !window.isVisible { window.center() }
        if focus {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate()
        } else {
            if PetStore.offscreenTest { window.alphaValue = 0; window.ignoresMouseEvents = true }
            window.orderFrontRegardless()
        }
    }

    package func close() {
        Self.savedSize = window.contentLayoutRect.size
        model.stopRendering()
        window.delegate = nil
        window.close()
        onClosed?()
    }

    /// 自测用
    package var nsWindow: NSWindow { window }

    // 点左上角红色按钮 / ⌘W：和点「取消」一样（做过东西会先问）
    package func windowShouldClose(_ sender: NSWindow) -> Bool {
        model.requestCancel()
        return false
    }

    private func pickPhoto() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.message = Tr.s("create.photo.panel.message")
        panel.prompt = Tr.s("create.photo.panel.prompt")
        panel.beginSheetModal(for: window) { [weak self] r in
            guard r == .OK, let url = panel.url else { return }
            MainActor.assumeIsolated { self?.model.load(url) }
        }
    }

    private static var savedSize: NSSize? {
        get {
            let s = NSSizeFromString(UserDefaults.standard.string(forKey: frameName) ?? "")
            return s.width >= 800 && s.height >= 600 ? s : nil
        }
        set { UserDefaults.standard.set(newValue.map { NSStringFromSize($0) }, forKey: frameName) }
    }
}
