import AppKit
import Combine
import SwiftUI
import PetCore

// 跟桌宠聊天的小输入框：在它身边冒出来，回车发送，Esc 或点别处收起。
// 它的回答不在这里，在它头顶的气泡里一个字一个字地出来

/// 输入框的状态
@MainActor package final class DPChatModel: ObservableObject {
    @Published package var head: CGImage?
    @Published package var petName = ""
    @Published package var text = ""
    /// 在等它回话（这时不能再发）
    @Published package var waiting = false
    /// 下面一行小字（「用的是内置台词」「还没填 Key」）；nil = 不显示
    @Published package var note: String?
    /// 小字旁边的按钮（「去设置」）；nil = 没有
    @Published package var noteAction: String?
    /// 发出去一句（已经整理过：去空白、截短）
    package var onSend: (String) -> Void = { _ in }
    package var onNoteAction: () -> Void = {}
    package var onClose: () -> Void = {}

    package init() {}

    package var canSend: Bool { !waiting && ChatLog.clean(text) != nil }

    package func send() {
        guard !waiting, let t = ChatLog.clean(text) else { return }
        text = ""
        onSend(t)
    }
}

package struct DPChatBox: View {
    @ObservedObject var model: DPChatModel
    @FocusState private var focused: Bool
    package static let width: CGFloat = 320

    package init(model: DPChatModel) { self.model = model }

    package var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 8) {
                DPAvatar(model.head, size: 36)
                    .overlay { Circle().strokeBorder(.white.opacity(0.85), lineWidth: 1.5) }
                    .accessibilityHidden(true)
                TextField("", text: $model.text, prompt: Text(Tr.s("talk.chatBox.placeholder", ["名字": model.petName])).foregroundStyle(DP.ink2))
                    .textFieldStyle(.plain)
                    .font(DP.body)
                    .foregroundStyle(DP.ink)
                    .focused($focused)
                    .onSubmit { model.send() }
                    .accessibilityLabel(Tr.s("talk.chatBox.fieldLabel", ["名字": model.petName]))
                if model.waiting {
                    ProgressView().controlSize(.small).frame(width: 27, height: 27)
                        .accessibilityLabel(Tr.s("talk.chatBox.thinking", ["名字": model.petName]))
                } else {
                    Button { model.send() } label: {
                        Image(systemName: "arrow.up.circle.fill")
                            .font(.system(size: 27))
                            .symbolRenderingMode(.palette)
                            .foregroundStyle(DP.onAccent, model.canSend ? StickerPalette.key : DP.ink3.opacity(0.5))
                    }
                    .buttonStyle(DPPressStyle(radius: 100))
                    .disabled(!model.canSend)
                    .help(Tr.s("talk.chatBox.sendHelp"))
                    .accessibilityLabel(Tr.s("talk.chatBox.send"))
                }
            }
            .padding(.leading, 8)
            .padding(.trailing, 10)
            .frame(height: 50)
            .background(StickerPalette.soft.opacity(0.55), in: RoundedRectangle(cornerRadius: 20))
            .overlay {
                RoundedRectangle(cornerRadius: 20)
                    .strokeBorder(StickerPalette.key.opacity(focused ? 0.65 : 0.18), lineWidth: focused ? 1.5 : 1)
                    .allowsHitTesting(false)
            }
            if let note = model.note {
                HStack(spacing: 6) {
                    Text(note).font(DP.caption).foregroundStyle(DP.ink2)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: 0)
                    if let a = model.noteAction {
                        Button(a) { model.onNoteAction() }.dpButton(.ghost, size: .small)
                    }
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 8)
            }
        }
        .padding(5)
        .frame(width: Self.width)
        .dpGlass(cornerRadius: 22, sticker: true)
        .onAppear { focused = true }
    }
}

/// 输入框的窗口：不抢别的 App 的激活状态（`.nonactivatingPanel`），但能接收键盘（中文输入法照常用）
@MainActor package final class DPChatWindow {
    /// 四周留给阴影的透明边
    static let pad: CGFloat = 16
    private let panel: Panel
    package let model: DPChatModel
    private var watch: AnyCancellable?
    private var resign: Any?
    /// 上次摆的位置对着的桌宠身体（跟着它动）
    private var anchor: CGRect = .zero
    package var isShown: Bool { panel.isVisible }
    package var isKey: Bool { panel.isKeyWindow }
    package var frame: CGRect { panel.frame }
    package var windowNumber: Int { panel.windowNumber }
    /// 自测用：窗口自己画一张
    package func render() -> NSBitmapImageRep? {
        guard let v = panel.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return nil }
        v.cacheDisplay(in: v.bounds, to: rep)
        return rep
    }

    private final class Panel: NSPanel {
        var onEscape: (() -> Void)?
        override var canBecomeKey: Bool { true }
        override func cancelOperation(_ sender: Any?) { onEscape?() }
    }

    package init(model: DPChatModel) {
        self.model = model
        panel = Panel(contentRect: NSRect(x: 0, y: 0, width: DPChatBox.width + 2 * Self.pad, height: 80),
                      styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        // 比桌宠（.floating）高一层：桌宠走过来也不会盖住输入框
        panel.level = NSWindow.Level(rawValue: NSWindow.Level.floating.rawValue + 1)
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient, .ignoresCycle]
        panel.acceptsMouseMovedEvents = true
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.isMovable = false
        let host = NSHostingView(rootView: DPChatBox(model: model)
            .shadow(color: .black.opacity(0.2), radius: 10, y: 5)
            .padding(Self.pad)
            .dpThemedRoot())
        host.sizingOptions = [.intrinsicContentSize]
        panel.contentView = host
        panel.onEscape = { [weak self] in self?.model.onClose() }
        // 多了一行小字：高度跟着变
        watch = model.objectWillChange.sink { [weak self] _ in
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.place(force: true) } }
        }
        // 点了别处（别的 App、桌面）：收起
        resign = NotificationCenter.default.addObserver(forName: NSWindow.didResignKeyNotification, object: panel,
                                                        queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { if self?.panel.isVisible == true { self?.model.onClose() } }
        }
    }

    /// 在桌宠身边弹出来。focus = false：只显示，不接收键盘（数据副本自测用）
    package func show(near body: CGRect, focus: Bool = true) {
        anchor = body
        place(force: true)
        if PetStore.offscreenTest {
            panel.alphaValue = 0
            panel.ignoresMouseEvents = true
            panel.orderFrontRegardless()
            return
        }
        panel.alphaValue = 0
        if focus {
            panel.makeKeyAndOrderFront(nil)
            // 光标直接放进输入框（不用先点一下）
            DispatchQueue.main.async { [weak self] in
                guard let self, let field = Self.textField(in: self.panel.contentView) else { return }
                self.panel.makeFirstResponder(field)
            }
        } else {
            panel.orderFrontRegardless()
        }
        NSAnimationContext.runAnimationGroup { c in
            c.duration = 0.15
            panel.animator().alphaValue = 1
        }
    }

    /// 输入框背后的 NSTextField（SwiftUI 的 TextField 在 Mac 上就是它）
    static func textField(in v: NSView?) -> NSTextField? {
        guard let v else { return nil }
        if let f = v as? NSTextField, f.isEditable { return f }
        for s in v.subviews { if let f = textField(in: s) { return f } }
        return nil
    }

    /// 自测用：输入框找得到
    package var hasTextField: Bool { Self.textField(in: panel.contentView) != nil }

    /// 桌宠动了（被拖走、掉下来）：跟过去
    package func follow(_ body: CGRect) {
        guard panel.isVisible, abs(body.midX - anchor.midX) > 1 || abs(body.midY - anchor.midY) > 1 else { return }
        anchor = body
        place(force: false)
    }

    /// 收起（这个窗口不再用：下次打开另做一个，输入框重新拿到光标）
    package func close() {
        if let r = resign { NotificationCenter.default.removeObserver(r) }
        resign = nil
        watch = nil
        panel.orderOut(nil)
    }

    /// 摆在桌宠右边（放不下就左边），竖着对准它身子中间，不出屏幕
    private func place(force: Bool) {
        guard let host = panel.contentView else { return }
        let size = host.fittingSize
        let screen = NSScreen.screens.first { $0.frame.contains(CGPoint(x: anchor.midX, y: anchor.midY)) } ?? NSScreen.main
        let vf = screen?.visibleFrame ?? CGRect(x: 0, y: 0, width: 1440, height: 900)
        let f = Self.frame(size: size, near: anchor, in: vf, pad: Self.pad)
        if force || f.origin != panel.frame.origin || f.size != panel.frame.size { panel.setFrame(f, display: true) }
    }

    /// 摆在哪（纯计算，单元测试用）
    nonisolated package static func frame(size: CGSize, near body: CGRect, in vf: CGRect, pad: CGFloat) -> CGRect {
        let gap: CGFloat = 4
        let boxW = size.width - 2 * pad
        var x = body.maxX + gap - pad
        if x + pad + boxW > vf.maxX - 4 { x = body.minX - gap - boxW - pad }      // 右边放不下：放左边
        x = min(max(x, vf.minX + 4 - pad), vf.maxX - 4 - boxW - pad)
        var y = body.midY - size.height / 2
        y = min(max(y, vf.minY + 4 - pad), vf.maxY - 4 - size.height + pad)
        return CGRect(origin: CGPoint(x: x.rounded(), y: y.rounded()), size: size)
    }
}
