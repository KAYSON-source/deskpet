import AppKit
import SwiftUI
import PetCore

// MARK: - 数据

/// 首次启动的介绍：3 页，最后一页直接选第一张照片。
/// 界面只管翻页；选好照片、跳过都交给 App（`onPhoto` / `onSkip`），由 App 关窗口、打开新建向导
@MainActor package final class DPOnboardingModel: ObservableObject {
    package static let pageCount = 3

    @Published package private(set) var page = 0
    /// 默认团子的全身照（第一页的插图）
    package let mascot: CGImage?
    /// 隐藏全部桌宠的快捷键（没注册就是 nil，不提）
    package let hideKeys: [String]?
    /// 选好了照片
    package var onPhoto: (URL) -> Void
    /// 跳过 / 先用团子玩玩 / 关窗口
    package var onSkip: () -> Void
    /// 打开选照片的面板（窗口来设）
    package var pickPhoto: () -> Void = {}

    package init(mascot: CGImage? = nil, hideKeys: [String]? = ["⌃", "⌥", "P"],
                 onPhoto: @escaping (URL) -> Void = { _ in }, onSkip: @escaping () -> Void = {}) {
        self.mascot = mascot
        self.hideKeys = hideKeys
        self.onPhoto = onPhoto
        self.onSkip = onSkip
    }

    package var isFirst: Bool { page == 0 }
    package var isLast: Bool { page == Self.pageCount - 1 }

    package func next() { go(page + 1) }
    package func back() { go(page - 1) }
    package func go(_ p: Int) { page = min(max(p, 0), Self.pageCount - 1) }

    /// 选好了一张照片（选的、拖进来的都走这里）
    package func choose(_ url: URL) { onPhoto(url) }
    package func skip() { onSkip() }
}

// MARK: - 页面

package struct DPOnboardingPage: View {
    @ObservedObject var model: DPOnboardingModel

    package init(model: DPOnboardingModel) { self.model = model }

    package var body: some View {
        VStack(spacing: 0) {
            ZStack {
                switch model.page {
                case 0: WelcomePage(model: model).transition(slide)
                case 1: PlayPage(model: model).transition(slide)
                default: PhotoPage(model: model).transition(slide)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .clipped()
            footer
        }
        .animation(.spring(response: 0.42, dampingFraction: 0.88), value: model.page)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background { StickerPaper() }
    }

    /// 窗口大小（固定；内容不会把窗口撑大，见 DPOnboardingWindow）
    package static let size = CGSize(width: 760, height: 560)

    private var slide: AnyTransition {
        .asymmetric(insertion: .opacity.combined(with: .offset(x: 24)), removal: .opacity.combined(with: .offset(x: -24)))
    }

    private var footer: some View {
        HStack(spacing: DP.Space.s) {
            if model.isLast {
                Button(Tr.s("onboarding.footer.playFirst")) { model.skip() }.dpButton(.ghost)
                    .help(Tr.s("onboarding.footer.playFirst.help"))
            } else {
                Button(Tr.s("onboarding.footer.skip")) { model.skip() }.dpButton(.ghost)
            }
            Spacer()
            HStack(spacing: 7) {
                ForEach(0..<DPOnboardingModel.pageCount, id: \.self) { i in
                    Capsule()
                        .fill(i == model.page ? DP.accent : DP.ink3.opacity(0.35))
                        .frame(width: i == model.page ? 18 : 7, height: 7)
                        .dpFeedback(radius: 100)
                        .onTapGesture { model.go(i) }
                        .accessibilityLabel(Tr.s("onboarding.footer.page.a11y", ["页数": "\(i + 1)"]))
                        .accessibilityAddTraits(i == model.page ? [.isButton, .isSelected] : .isButton)
                        .accessibilityAction { model.go(i) }
                }
            }
            Spacer()
            if !model.isFirst {
                Button(Tr.s("onboarding.footer.back")) { model.back() }.dpButton(.secondary)
                    .keyboardShortcut(.leftArrow, modifiers: [])
            }
            if model.isLast {
                Button(Tr.s("onboarding.footer.choosePhoto")) { model.pickPhoto() }.dpButton(.primary)
                    .keyboardShortcut(.defaultAction)
            } else {
                Button(Tr.s("onboarding.footer.next")) { model.next() }.dpButton(.primary)
                    .keyboardShortcut(.defaultAction)
                Button("") { model.next() }.keyboardShortcut(.rightArrow, modifiers: []).hidden().frame(width: 0)
            }
        }
        .padding(.horizontal, 28)
        .padding(.vertical, DP.Space.m + 2)
        .background(DP.surface)
        .overlay(alignment: .top) { DPDivider() }
    }
}

/// 每页的标题 + 一段话
private struct Heading: View {
    let title: String
    let text: String
    var body: some View {
        VStack(spacing: DP.Space.s) {
            Text(title).font(DP.display).foregroundStyle(DP.ink)
            Text(text).font(DP.text(14)).foregroundStyle(DP.ink2)
                .multilineTextAlignment(.center)
                .lineSpacing(3)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: 520)
        }
    }
}

// MARK: 1 欢迎

private struct WelcomePage: View {
    @ObservedObject var model: DPOnboardingModel
    @ViewState private var appeared = false

    var body: some View {
        VStack(spacing: DP.Space.xl) {
            Spacer(minLength: 0)
            HStack(alignment: .center, spacing: DP.Space.xl) {
                PhotoCard()
                    .rotationEffect(.degrees(-6))
                    .offset(y: appeared ? 0 : 8)
                VStack(spacing: 4) {
                    Image(systemName: "sparkles").font(.system(size: 18, weight: .semibold)).foregroundStyle(DP.amber)
                    Image(systemName: "arrow.right").font(.system(size: 22, weight: .semibold)).foregroundStyle(DP.accentText)
                }
                .opacity(appeared ? 1 : 0)
                Mascot(image: model.mascot)
                    .scaleEffect(appeared ? 1 : 0.85, anchor: .bottom)
                    .opacity(appeared ? 1 : 0)
            }
            .frame(height: 230)
            .frame(maxWidth: .infinity)
            .background { StickerScenery(style: .hoodie).clipShape(RoundedRectangle(cornerRadius: 30)) }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(Tr.s("onboarding.welcome.art.a11y"))
            Heading(title: Tr.s("onboarding.welcome.title"),
                    text: Tr.s("onboarding.welcome.text"))
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 40)
        .padding(.top, 28)
        .padding(.bottom, DP.Space.l)
        .onAppear { withAnimation(.spring(response: 0.6, dampingFraction: 0.7).delay(0.15)) { appeared = true } }
    }
}

/// 一张「照片」：拍立得白边 + 天空色 + 人的剪影
private struct PhotoCard: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        VStack(spacing: 0) {
            ZStack(alignment: .bottom) {
                LinearGradient(colors: [Color(red: 0.62, green: 0.78, blue: 0.93), Color(red: 0.93, green: 0.86, blue: 0.74)],
                               startPoint: .top, endPoint: .bottom)
                Image(systemName: "person.fill")
                    .font(.system(size: 92, weight: .regular))
                    .foregroundStyle(Color(red: 0.36, green: 0.31, blue: 0.29).opacity(0.85))
                    .offset(y: 14)
            }
            .frame(width: 124, height: 132)
            .clipShape(RoundedRectangle(cornerRadius: 3, style: .continuous))
            Text(Tr.s("onboarding.welcome.art.photo")).font(DP.text(11, .medium)).foregroundStyle(Color(white: 0.35))
                .frame(height: 30)
        }
        .padding([.top, .horizontal], 9)
        .background(Color(white: scheme == .dark ? 0.94 : 1), in: RoundedRectangle(cornerRadius: 6, style: .continuous))
        .shadow(color: .black.opacity(0.16), radius: 10, y: 5)
    }
}

/// 团子站在地上，头上一个气泡
private struct Mascot: View {
    let image: CGImage?
    var body: some View {
        VStack(spacing: 2) {
            Text(Tr.s("onboarding.welcome.art.hi")).font(DP.text(13, .medium)).foregroundStyle(Color(white: 0.15))
                .padding(.horizontal, 12).padding(.vertical, 6)
                .background(.white, in: Capsule())
                .shadow(color: .black.opacity(0.12), radius: 3, y: 1)
            ZStack(alignment: .bottom) {
                Ellipse().fill(.black.opacity(0.14)).frame(width: 90, height: 14).blur(radius: 3).offset(y: 4)
                if let image {
                    Image(decorative: image, scale: 2)
                        .resizable().interpolation(.high).scaledToFit()
                        .frame(height: 170)
                } else {
                    Image(systemName: "pawprint.fill").font(.system(size: 80)).foregroundStyle(DP.accentText)
                        .frame(height: 170)
                }
            }
        }
    }
}

// MARK: 2 和它玩

private struct PlayPage: View {
    @ObservedObject var model: DPOnboardingModel

    private let items: [(String, String, String, DPColor)] = [
        ("hand.point.up.left.fill", Tr.s("onboarding.play.pat"), Tr.s("onboarding.play.pat.detail"), DP.rose),
        ("fork.knife", Tr.s("onboarding.play.feed"), Tr.s("onboarding.play.feed.detail"), DP.amber),
        ("hand.draw.fill", Tr.s("onboarding.play.fling"), Tr.s("onboarding.play.fling.detail"), DP.accentText),
        ("moon.zzz.fill", Tr.s("onboarding.play.rhythm"), Tr.s("onboarding.play.rhythm.detail"), DP.sage),
        ("doc.fill", Tr.s("onboarding.play.eatFiles"), Tr.s("onboarding.play.eatFiles.detail"), DP.ink2),
        ("arrow.right.to.line", Tr.s("onboarding.play.quiet"), Tr.s("onboarding.play.quiet.detail"), DP.accentText),
    ]

    var body: some View {
        VStack(spacing: DP.Space.l + 2) {
            Heading(title: Tr.s("onboarding.play.title"), text: Tr.s("onboarding.play.text"))
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: DP.Space.m), count: 3), spacing: DP.Space.m) {
                ForEach(items, id: \.1) { i in Feature(symbol: i.0, title: i.1, detail: i.2, tint: i.3) }
            }
            .frame(maxWidth: 620)
            MenuBarHint(keys: model.hideKeys)
        }
        .padding(.horizontal, 40)
        .padding(.top, 30)
        .padding(.bottom, DP.Space.m)
        .frame(maxHeight: .infinity)
    }
}

private struct Feature: View {
    let symbol: String
    let title: String
    let detail: String
    let tint: DPColor
    var body: some View {
        HStack(spacing: DP.Space.s + 2) {
            Image(systemName: symbol).accessibilityHidden(true)
                .font(.system(size: 14, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 34, height: 34)
                .background(tint.opacity(0.14), in: RoundedRectangle(cornerRadius: DP.Radius.s + 1, style: .continuous))
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(DP.headline).foregroundStyle(DP.ink)
                Text(detail).font(DP.caption).foregroundStyle(DP.ink3).lineLimit(2).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
        }
        .padding(DP.Space.m)
        .frame(maxWidth: .infinity, minHeight: 70, alignment: .leading)
        .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
        .overlay { RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
    }
}

/// 一小段「菜单栏」：告诉你它住在哪
private struct MenuBarHint: View {
    let keys: [String]?
    @Environment(\.colorScheme) private var scheme
    private var dark: Bool { scheme == .dark }

    var body: some View {
        HStack(spacing: DP.Space.m) {
            // 迷你菜单栏：右上角那排图标，爪印亮着。跟真的菜单栏一样分深浅色（爪印是模板图，系统按菜单栏上色）
            HStack(spacing: 10) {
                Image(systemName: "wifi").font(.system(size: 11, weight: .semibold))
                Image(systemName: "battery.75percent").font(.system(size: 12))
                Image(systemName: "pawprint.fill").font(.system(size: 12, weight: .semibold))
                    .padding(.horizontal, 6).padding(.vertical, 3)
                    .background(DP.accent.opacity(0.18), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
                    .overlay { RoundedRectangle(cornerRadius: 5, style: .continuous).strokeBorder(DP.accent, lineWidth: 1.2) }
                Text("12:30").font(DP.text(11, .medium)).monospacedDigit()
            }
            .foregroundStyle(Color(white: dark ? 0.94 : 0.2))
            .padding(.horizontal, 10)
            .frame(height: 26)
            .background(Color(white: dark ? 0.1 : 0.97), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: 7, style: .continuous).strokeBorder(dark ? .white.opacity(0.12) : .black.opacity(0.08), lineWidth: 0.5) }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(Tr.s("onboarding.menuBar.art.a11y"))
            VStack(alignment: .leading, spacing: 2) {
                Text(Tr.s("onboarding.menuBar.title")).font(DP.text(13, .semibold)).foregroundStyle(DP.ink)
                HStack(spacing: 4) {
                    Text(Tr.s("onboarding.menuBar.click")).font(DP.callout).foregroundStyle(DP.ink3)
                    if let keys {
                        Text("·").foregroundStyle(DP.ink3)
                        DPKeyCaps(keys)
                        Text(Tr.s("onboarding.menuBar.hideKeys")).font(DP.callout).foregroundStyle(DP.ink3)
                    }
                }
            }
        }
        .padding(.horizontal, DP.Space.l)
        .padding(.vertical, DP.Space.s + 2)
        .background(DP.surface.opacity(0.6), in: Capsule())
    }
}

// MARK: 3 做第一只

private struct PhotoPage: View {
    @ObservedObject var model: DPOnboardingModel
    @ViewState private var targeted = false
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        VStack(spacing: DP.Space.l + 2) {
            Heading(title: Tr.s("onboarding.first.title"), text: Tr.s("onboarding.first.text"))
            HStack(alignment: .top, spacing: DP.Space.l) {
                dropZone
                tips.frame(width: 220)
            }
            .frame(maxWidth: 640)
        }
        .padding(.horizontal, 40)
        .padding(.top, 30)
        .padding(.bottom, DP.Space.l)
    }

    private var dropZone: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        return ZStack {
            shape.fill(targeted ? DP.accentSoft.color(scheme) : DP.surface.color(scheme))
            shape.strokeBorder(targeted ? DP.accent.color(scheme) : DP.ink3.color(scheme).opacity(0.5),
                               style: StrokeStyle(lineWidth: targeted ? 2 : 1.2, dash: [7, 5]))
            VStack(spacing: DP.Space.s + 2) {
                Image(systemName: "photo.on.rectangle.angled")
                    .font(.system(size: 40, weight: .light))
                    .foregroundStyle(DP.accentText)
                Text(Tr.s("onboarding.first.drop.title")).font(DP.headline).foregroundStyle(DP.ink)
                Text(Tr.s("onboarding.first.drop.detail")).font(DP.callout).foregroundStyle(DP.ink3)
            }
            .padding(DP.Space.l)
        }
        .frame(height: 210)
        .contentShape(shape)
        .dpFeedback(radius: DP.Radius.l)
        .onTapGesture { model.pickPhoto() }
        .accessibilityAddTraits(.isButton)
        .accessibilityAction { model.pickPhoto() }
        .onDrop(of: [.fileURL, .image], isTargeted: $targeted) { providers in
            DPPhotoDrop.receive(providers) { url in model.choose(url) }
        }
        .animation(.easeOut(duration: 0.15), value: targeted)
        .accessibilityLabel(Tr.s("onboarding.first.drop.a11y"))
    }

    private var tips: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            Text(Tr.s("onboarding.first.tips.title")).font(DP.headline).foregroundStyle(DP.ink)
            TipRow(symbol: "face.smiling", text: Tr.s("onboarding.first.tips.clear"))
            TipRow(symbol: "figure.stand", text: Tr.s("onboarding.first.tips.body"))
            TipRow(symbol: "person.2", text: Tr.s("onboarding.first.tips.group"))
            DPDivider()
            TipRow(symbol: "lock.fill", text: Tr.s("onboarding.first.tips.local"))
        }
        .padding(DP.Space.l)
        .frame(height: 210, alignment: .top)
        .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous))
    }
}

private struct TipRow: View {
    let symbol: String
    let text: String
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(DP.accentText).accessibilityHidden(true).frame(width: 18)
            Text(text).font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
        }
    }
}

// MARK: - 窗口

/// 新手介绍的窗口。关掉（红色按钮、⌘W、Esc）= 跳过
@MainActor package final class DPOnboardingWindow: NSObject, NSWindowDelegate {
    package let model: DPOnboardingModel
    private let window: Window
    package var isShown: Bool { window.isVisible }
    /// 窗口关了（不管是选好照片、跳过还是关窗口）
    package var onClosed: (() -> Void)?

    private final class Window: NSWindow {
        var onEscape: (() -> Void)?
        override func cancelOperation(_ sender: Any?) { onEscape?() }
    }

    package init(model: DPOnboardingModel) {
        self.model = model
        window = Window(contentRect: NSRect(origin: .zero, size: DPOnboardingPage.size),
                        styleMask: [.titled, .closable, .fullSizeContentView],
                        backing: .buffered, defer: true)
        super.init()
        window.title = Tr.s("onboarding.window.title")
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.acceptsMouseMovedEvents = true
        window.isReleasedWhenClosed = false
        window.isMovableByWindowBackground = true
        window.collectionBehavior = [.fullScreenNone]
        window.delegate = self
        let host = NSHostingView(rootView: DPOnboardingPage(model: model).ignoresSafeArea().dpThemedRoot())
        host.sizingOptions = []   // 窗口大小由我们定，不跟着内容变
        window.contentView = host
        window.setContentSize(DPOnboardingPage.size)
        window.onEscape = { [weak model] in model?.skip() }
        model.pickPhoto = { [weak self] in self?.pickPhoto() }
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

    /// App 处理完（选好照片 / 跳过）后关掉
    package func close() {
        window.delegate = nil
        window.close()
        onClosed?()
    }

    /// 点红色按钮 = 跳过（App 会调 close）
    package func windowShouldClose(_ sender: NSWindow) -> Bool {
        model.skip()
        return false
    }

    package var nsWindow: NSWindow { window }

    private func pickPhoto() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.message = Tr.s("onboarding.photo.panel.message")
        panel.prompt = Tr.s("onboarding.photo.panel.prompt")
        panel.beginSheetModal(for: window) { [weak self] r in
            guard r == .OK, let url = panel.url else { return }
            MainActor.assumeIsolated { self?.model.choose(url) }
        }
    }
}
