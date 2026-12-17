import AppKit
import SwiftUI
import UniformTypeIdentifiers
import PetCore

// MARK: - 整页

/// 新建桌宠向导：照片 → 修图 → 头部 → 造型 → 名字和性格
package struct DPCreatePage: View {
    @ObservedObject var model: DPCreateModel

    package init(model: DPCreateModel) { self.model = model }

    package var body: some View {
        VStack(spacing: 0) {
            header
            Group {
                switch model.step {
                case .photo: PhotoStep(model: model)
                case .touchUp: TouchUpStep(model: model)
                case .head: HeadStep(model: model)
                case .outfit: OutfitStep(model: model)
                case .identity: IdentityStep(model: model)
                }
            }
            .id(model.step)
            .transition(.opacity.combined(with: .offset(x: 12)))
            .padding(.horizontal, 28)
            .padding(.vertical, DP.Space.l)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            CreateFooter(model: model)
        }
        .animation(.easeOut(duration: 0.2), value: model.step)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background { StickerPaper() }
        .confirmationDialog(model.isEditing ? Tr.s("create.cancel.confirm.title.edit") : Tr.s("create.cancel.confirm.title.new"), isPresented: $model.confirmingCancel) {
            Button(model.isEditing ? Tr.s("create.cancel.confirm.discard.edit") : Tr.s("create.cancel.confirm.discard.new"), role: .destructive) { model.onClose() }
            Button(Tr.s("create.cancel.confirm.keep"), role: .cancel) {}
        } message: {
            Text(model.isEditing ? Tr.s("create.cancel.confirm.message.edit") : Tr.s("create.cancel.confirm.message.new"))
        }
    }

    private var header: some View {
        VStack(spacing: DP.Space.m) {
            Text(title).font(DP.titleFont(22, .bold)).foregroundStyle(StickerPalette.ink)
            if model.steps.count > 1 {
                StepBar(model: model)
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .dpGlass(cornerRadius: 20, sticker: true)
            }
        }
        .padding(.top, 34)
        .padding(.horizontal, 28)
    }

    private var title: String {
        if case .edit(_, let name) = model.mode { return Tr.s("create.title.edit", ["名字": name]) }
        return Tr.s("create.title.new")
    }
}

// MARK: - 步骤条

private struct StepBar: View {
    @ObservedObject var model: DPCreateModel

    var body: some View {
        HStack(spacing: 6) {
            ForEach(Array(model.steps.enumerated()), id: \.element) { i, s in
                if i > 0 {
                    Capsule().fill(i <= model.index ? DP.accent.opacity(0.55) : DP.hairline)
                        .frame(minWidth: 6, maxWidth: 22, maxHeight: 2)
                }
                StepPill(number: i + 1, title: s.title, state: i < model.index ? .done : i == model.index ? .current : .todo) {
                    model.jump(to: s)
                }
            }
        }
    }
}

private struct StepPill: View {
    enum State { case done, current, todo }
    let number: Int
    let title: String
    let state: State
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        Button(action: action) {
            HStack(spacing: 6) {
                ZStack {
                    Circle().fill(state == .current ? DP.accent.color(scheme) : state == .done ? DP.accentSoft.color(scheme) : .clear)
                    if state == .todo { Circle().strokeBorder(DP.ink3.color(scheme).opacity(0.6), lineWidth: 1) }
                    if state == .done {
                        Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).foregroundStyle(DP.accentText)
                    } else {
                        Text("\(number)").font(DP.text(11, .semibold)).monospacedDigit()
                            .foregroundStyle(state == .current ? DP.onAccent : DP.ink3)
                    }
                }
                .frame(width: 20, height: 20)
                Text(title).font(DP.text(12, state == .current ? .semibold : .medium))
                    .foregroundStyle(state == .current ? StickerPalette.key : StickerPalette.muted)
            }
            .padding(.vertical, 6)
            .padding(.horizontal, 6)
            .background(Capsule().fill(state == .current ? DP.accentSoft : DP.ink.opacity(0)))
            .contentShape(Capsule())
        }
        .buttonStyle(DPPressStyle(radius: 100))
        .disabled(state != .done)
        .accessibilityLabel(Tr.s("create.stepBar.a11y", ["步数": "\(number)", "步骤": title]))
        .accessibilityAddTraits(state == .current ? .isSelected : [])
    }
}

// MARK: - 页脚

private struct CreateFooter: View {
    @ObservedObject var model: DPCreateModel

    var body: some View {
        HStack(spacing: DP.Space.m) {
            Button(Tr.s("create.footer.cancel")) { model.requestCancel() }
                .dpButton(.ghost)
                .disabled(model.finishing)
            Spacer(minLength: DP.Space.m)
            let problem = model.step == .photo ? nil : (model.blocker ?? model.error)
            Label(problem ?? model.step.hint, systemImage: problem != nil ? "exclamationmark.circle" : model.step == .photo ? "lock" : "lightbulb")
                .font(DP.caption)
                .foregroundStyle(problem == nil ? DP.ink2 : DP.brick)
                .lineLimit(2)
                .help(problem ?? model.step.hint)
                .truncationMode(.tail)
            Spacer(minLength: DP.Space.m)
            if !model.isFirst {
                Button(Tr.s("create.footer.back")) { model.back() }
                    .dpButton(.secondary)
                    .disabled(model.finishing)
            }
            Button { model.next() } label: {
                HStack(spacing: 6) {
                    if model.finishing { ProgressView().controlSize(.small).tint(DP.onAccent) }
                    Text(primaryTitle)
                }
                .frame(minWidth: 64)
            }
            .dpButton(.primary)
            .disabled(!model.canAdvance)
            .modifier(DefaultActionUnlessTyping(on: model.step != .identity))
        }
        .padding(.horizontal, 28)
        .padding(.vertical, DP.Space.m + 2)
        .background(DP.surface.opacity(0.92))
        .overlay(alignment: .top) { DPDivider() }
    }

    private var primaryTitle: String {
        guard model.isLast else { return Tr.s("create.footer.next") }
        if model.finishing { return model.isEditing ? Tr.s("create.footer.saving") : Tr.s("create.footer.generating") }
        return model.isEditing ? Tr.s("create.footer.save") : Tr.s("create.footer.done")
    }
}

/// 回车 = 下一步。起名字那步不挂（输入框自己处理回车）
private struct DefaultActionUnlessTyping: ViewModifier {
    let on: Bool
    func body(content: Content) -> some View {
        if on { content.keyboardShortcut(.defaultAction) } else { content }
    }
}

// MARK: - 1 照片

private struct PhotoStep: View {
    @ObservedObject var model: DPCreateModel
    @ViewState private var targeted = false
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        HStack(alignment: .top, spacing: DP.Space.xl) {
            dropZone
            tips.frame(width: 232)
        }
    }

    private var dropZone: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        return ZStack {
            shape.fill(targeted ? DP.accentSoft.color(scheme) : DP.surface.color(scheme).opacity(0.83))
            shape.strokeBorder(targeted ? DP.accent.color(scheme) : StickerPalette.key.color(scheme).opacity(0.45),
                               style: StrokeStyle(lineWidth: targeted ? 2 : 1.2, dash: [7, 5]))
            if let thumb = model.thumbnail {
                chosen(thumb)
            } else {
                empty
            }
        }
        .onDrop(of: [.fileURL, .image], isTargeted: $targeted) { providers in
            DPPhotoDrop.receive(providers) { url in model.load(url) }
        }
        .animation(.easeOut(duration: 0.15), value: targeted)
    }

    private var empty: some View {
        VStack(spacing: DP.Space.m) {
            ZStack {
                RoundedRectangle(cornerRadius: 20).fill(DPColor(0xFFDF9F, 0x64432C))
                    .frame(width: 90, height: 96).rotationEffect(.degrees(-14)).offset(x: -13)
                Image(systemName: "photo.fill")
                    .font(.system(size: 46, weight: .medium)).foregroundStyle(StickerPalette.key)
                    .frame(width: 94, height: 96)
                    .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 20))
                    .overlay { RoundedRectangle(cornerRadius: 20).strokeBorder(.white.opacity(0.88), lineWidth: 4) }
                    .rotationEffect(.degrees(8)).offset(x: 8)
                Image(systemName: "pawprint.fill").font(.system(size: 19))
                    .foregroundStyle(DPColor(0x99531D, 0xFFCE8E)).frame(width: 40, height: 40)
                    .background(DPColor(0xFFEDCF, 0x503C29), in: Circle())
                    .overlay { Circle().strokeBorder(.white, lineWidth: 2) }
                    .rotationEffect(.degrees(12)).offset(x: 48, y: 34)
            }.padding(.bottom, 15).accessibilityHidden(true)
            Text(Tr.s("create.photo.drop.title")).font(DP.titleFont(19, .bold)).foregroundStyle(DP.ink)
            Text(Tr.s("create.photo.drop.formats")).font(DP.callout).foregroundStyle(DP.ink3)
            Button(Tr.s("create.photo.choose")) { model.pickPhoto() }
                .dpButton(.primary, size: .large)
                .padding(.top, 4)
            if let e = model.error { errorLabel(e) }
        }
        .padding(DP.Space.xl)
    }

    private func chosen(_ thumb: CGImage) -> some View {
        VStack(spacing: DP.Space.m) {
            Image(decorative: thumb, scale: 1)
                .resizable()
                .interpolation(.high)
                .scaledToFit()
                .clipShape(RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
                .overlay {
                    if model.analyzing {
                        ZStack {
                            RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).fill(.black.opacity(0.35))
                            VStack(spacing: 8) {
                                ProgressView().controlSize(.regular).tint(.white)
                                Text(Tr.s("create.photo.analyzing")).font(DP.callout).foregroundStyle(.white)
                            }
                        }
                    }
                }
                .frame(maxHeight: .infinity)
            if let e = model.error { errorLabel(e) }
            Button(Tr.s("create.photo.change")) { model.pickPhoto() }
                .dpButton(.secondary, size: .small)
                .disabled(model.analyzing)
        }
        .padding(DP.Space.l)
    }

    private func errorLabel(_ e: String) -> some View {
        Label(e, systemImage: "exclamationmark.triangle.fill")
            .font(DP.callout)
            .foregroundStyle(DP.brick)
    }

    private var tips: some View {
        DPCard {
            VStack(alignment: .leading, spacing: DP.Space.m) {
                Text(Tr.s("create.photo.tips.title")).font(DP.headline).foregroundStyle(DP.ink)
                Tip(symbol: "face.smiling", text: Tr.s("create.photo.tips.clear"))
                Tip(symbol: "figure.stand", text: Tr.s("create.photo.tips.body"))
                Tip(symbol: "person.2", text: Tr.s("create.photo.tips.group"))
                Divider()
                Tip(symbol: "lock.fill", text: Tr.s("create.photo.tips.local"))
            }
        }
    }

}

/// 拖照片进来（新建向导、新手介绍共用）
package enum DPPhotoDrop {
    /// 拖进来的东西：文件就直接用；图片数据（比如从浏览器拖的）先存成临时文件
    package static func receive(_ providers: [NSItemProvider], open: @escaping @MainActor (URL) -> Void) -> Bool {
        guard let p = providers.first else { return false }
        if p.hasItemConformingToTypeIdentifier(UTType.fileURL.identifier) {
            _ = p.loadObject(ofClass: URL.self) { url, _ in
                guard let url else { return }
                Task { @MainActor in open(url) }
            }
            return true
        }
        if p.hasItemConformingToTypeIdentifier(UTType.image.identifier) {
            p.loadDataRepresentation(forTypeIdentifier: UTType.image.identifier) { data, _ in
                guard let data else { return }
                let u = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPet-drop-\(UUID().uuidString)")
                guard (try? data.write(to: u)) != nil else { return }
                Task { @MainActor in open(u) }
            }
            return true
        }
        return false
    }
}

private struct Tip: View {
    let symbol: String
    let text: String
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Image(systemName: symbol).font(.system(size: 13, weight: .semibold))
                .foregroundStyle(symbol == "lock.fill" ? DPColor(0x307158, 0x9AE4BF) : StickerPalette.key)
                .frame(width: 28, height: 28)
                .background(symbol == "lock.fill" ? DPColor(0xDFF3EA, 0x21463F) : StickerPalette.soft, in: Circle())
                .accessibilityHidden(true)
            Text(text).font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// 操作区单独滚动，缩小窗口或说明换行时，左边的画布和底部的下一步保持可见。
private struct WizardInspector<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        ScrollView {
            VStack(alignment: .leading, spacing: DP.Space.l) { content() }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(18)
        }
        .background(DP.surface.opacity(0.82), in: shape)
        .clipShape(shape)
        .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5).allowsHitTesting(false) }
    }
}

// MARK: - 2 修图

private struct TouchUpStep: View {
    @ObservedObject var model: DPCreateModel

    var body: some View {
        HStack(alignment: .top, spacing: DP.Space.xl) {
            BrushCanvas(model: model)
            WizardInspector { tools }.frame(width: 262)
        }
    }

    private var tools: some View {
        VStack(alignment: .leading, spacing: DP.Space.l) {
            VStack(alignment: .leading, spacing: 8) {
                Text(Tr.s("create.touchUp.tools")).font(DP.caption).foregroundStyle(DP.ink3)
                HStack(spacing: 10) {
                    ToolTile(title: Tr.s("create.touchUp.erase"), symbol: "eraser.fill", selected: model.erase) { model.erase = true }
                    ToolTile(title: Tr.s("create.touchUp.restore"), symbol: "paintbrush.pointed.fill", selected: !model.erase) { model.erase = false }
                }
            }
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text(Tr.s("create.touchUp.brushSize")).font(DP.caption).foregroundStyle(DP.ink3)
                    Spacer()
                    DPKeyCaps(["["]); DPKeyCaps(["]"])
                }
                HStack(spacing: 10) {
                    Slider(value: $model.brush, in: DPCreateModel.brushRange)
                        .tint(DP.accent.color(.light))
                        .controlSize(.small)
                    Circle().fill(DP.ink2)
                        .frame(width: 4 + 18 * brushFraction, height: 4 + 18 * brushFraction)
                        .frame(width: 24, height: 24)
                }
            }
            HStack(spacing: 8) {
                Button { model.undo() } label: { Label(Tr.s("create.touchUp.undo"), systemImage: "arrow.uturn.backward") }
                    .dpButton(.secondary, size: .small)
                    .disabled(!model.canUndo)
                    .keyboardShortcut("z", modifiers: .command)
                Button { model.redo() } label: { Label(Tr.s("create.touchUp.redo"), systemImage: "arrow.uturn.forward") }
                    .dpButton(.secondary, size: .small)
                    .disabled(!model.canRedo)
                    .keyboardShortcut("z", modifiers: [.command, .shift])
            }
            ToggleRow(title: Tr.s("create.touchUp.ghost"), isOn: $model.ghost)
            Spacer(minLength: 0)
            Button { model.resetStrokes() } label: { Label(Tr.s("create.touchUp.reset"), systemImage: "arrow.counterclockwise") }
                .dpButton(.ghost, size: .small)
                .padding(.leading, -8)
                .disabled(!model.canUndo)
        }
        .frame(maxHeight: .infinity, alignment: .top)
        .background {
            // [ ] 调笔刷大小（看不见的按钮，只为了快捷键）
            Group {
                Button("") { model.nudgeBrush(false) }.keyboardShortcut("[", modifiers: [])
                Button("") { model.nudgeBrush(true) }.keyboardShortcut("]", modifiers: [])
            }
            .opacity(0).frame(width: 0, height: 0).accessibilityHidden(true)
        }
    }

    private var brushFraction: CGFloat {
        let r = DPCreateModel.brushRange
        return CGFloat((model.brush - r.lowerBound) / (r.upperBound - r.lowerBound))
    }
}

/// 文字 + 开关
private struct ToggleRow: View {
    let title: String
    @Binding var isOn: Bool
    var body: some View {
        HStack {
            Text(title).font(DP.callout).foregroundStyle(DP.ink)
            Spacer(minLength: 8)
            DPToggle(title, isOn: $isOn)
        }
    }
}

private struct ToolTile: View {
    let title: String
    let symbol: String
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
        Button(action: action) {
            VStack(spacing: 6) {
                Image(systemName: symbol).font(.system(size: 18, weight: .semibold))
                Text(title).font(DP.text(12, selected ? .semibold : .medium))
            }
            .foregroundStyle(selected ? DP.accentText : DP.ink2)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 12)
            .background(selected ? DP.accentSoft.color(scheme) : DP.surface.color(scheme), in: shape)
            .overlay {
                shape.strokeBorder(selected ? DP.accent.color(scheme) : DP.hairline.color(scheme),
                                   lineWidth: selected ? 1.5 : 0.5)
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .accessibilityLabel(title)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// 照片底下的棋盘格（透明的地方看得出来是透明）
private struct Checkerboard: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        Canvas { ctx, size in
            let s: CGFloat = 10
            let a = DP.surface.color(scheme), b = DP.ink.color(scheme).opacity(scheme == .dark ? 0.10 : 0.06)
            ctx.fill(Path(CGRect(origin: .zero, size: size)), with: .color(a))
            var p = Path()
            for y in 0..<Int(ceil(size.height / s)) {
                for x in 0..<Int(ceil(size.width / s)) where (x + y) % 2 == 0 {
                    p.addRect(CGRect(x: CGFloat(x) * s, y: CGFloat(y) * s, width: s, height: s))
                }
            }
            ctx.fill(p, with: .color(b))
        }
    }
}

/// 照片放在一块圆角区域里，按比例缩放、居中。内容（笔刷、头部框）用同一个 fit 坐标
private struct PhotoFrame<Overlay: View>: View {
    let size: CGSize
    let image: CGImage?
    let busy: Bool
    @ViewBuilder let overlay: (CGRect) -> Overlay

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        GeometryReader { geo in
            let inner = CGSize(width: geo.size.width - 24, height: geo.size.height - 24)
            let fit = DPCreateModel.fitRect(size, in: inner).offsetBy(dx: 12, dy: 12)
            ZStack(alignment: .topLeading) {
                Checkerboard()
                    .frame(width: fit.width, height: fit.height)
                    .offset(x: fit.minX, y: fit.minY)
                if let image {
                    Image(decorative: image, scale: 1)
                        .resizable()
                        .interpolation(.medium)
                        .frame(width: fit.width, height: fit.height)
                        .offset(x: fit.minX, y: fit.minY)
                }
                overlay(fit)
                if busy {
                    ProgressView().controlSize(.regular)
                        .frame(width: geo.size.width, height: geo.size.height)
                }
            }
            .frame(width: geo.size.width, height: geo.size.height, alignment: .topLeading)
        }
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
        .clipShape(shape)
    }
}

/// 修图画布：按住拖动就是一笔
private struct BrushCanvas: View {
    @ObservedObject var model: DPCreateModel
    @ViewState private var hover: CGPoint?

    var body: some View {
        let size = model.editor?.imageSize ?? CGSize(width: 3, height: 4)
        PhotoFrame(size: size, image: model.preview, busy: model.preview == nil) { fit in
            ZStack(alignment: .topLeading) {
                Color.clear
                if let h = hover, fit.insetBy(dx: -40, dy: -40).contains(h) {
                    let d = model.brush * Double(max(fit.width, fit.height)) * 2
                    Circle()
                        .strokeBorder(.white, lineWidth: 1.5)
                        .overlay { Circle().strokeBorder(.black.opacity(0.55), lineWidth: 0.5) }
                        .overlay {
                            Image(systemName: model.erase ? "minus" : "plus")
                                .font(.system(size: 8, weight: .bold))
                                .foregroundStyle(.white)
                                .shadow(color: .black.opacity(0.6), radius: 1)
                        }
                        .frame(width: d, height: d)
                        .position(h)
                        .allowsHitTesting(false)
                }
            }
            .contentShape(Rectangle())
            .onContinuousHover { phase in
                if case .active(let p) = phase { hover = p } else { hover = nil }
            }
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { v in
                        hover = v.location
                        let n = DPCreateModel.normalize(v.location, in: fit)
                        if model.stroking { model.strokeMoved(to: n) } else { model.strokeBegan(at: n) }
                    }
                    .onEnded { _ in model.strokeEnded() }
            )
        }
        .onHover { inside in if inside { NSCursor.crosshair.push() } else { NSCursor.pop() } }
    }
}

// MARK: - 3 头部

private struct HeadStep: View {
    @ObservedObject var model: DPCreateModel
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        HStack(alignment: .top, spacing: DP.Space.xl) {
            HeadCanvas(model: model)
            WizardInspector { side }.frame(width: 272)
        }
    }

    private var side: some View {
        VStack(alignment: .leading, spacing: DP.Space.l) {
            if !model.hasFace {
                VStack(alignment: .leading, spacing: 8) {
                    Label(Tr.s("create.head.noFace"), systemImage: "face.dashed").font(DP.headline).foregroundStyle(DP.ink)
                    ToggleRow(title: Tr.s("create.head.useBox"), isOn: Binding(get: { model.headBoxIsCustom }, set: { model.useHeadBox($0) }))
                    Text(model.headBoxIsCustom ? Tr.s("create.head.useBox.on") : Tr.s("create.head.useBox.off"))
                        .font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
                }
            } else {
                Text(Tr.s("create.head.boxHint"))
                    .font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
            }
            VStack(alignment: .leading, spacing: 8) {
                Text(Tr.s("create.head.preview")).font(DP.caption).foregroundStyle(DP.ink3)
                PortraitStage(style: model.headStyle, image: model.portraits[model.headStyle] ?? model.headImage,
                              busy: model.rendering && model.headImage == nil, height: 214)
            }
            if model.hasFace && model.headBoxIsCustom {
                Button { model.resetHeadBox() } label: { Label(Tr.s("create.head.resetBox"), systemImage: "arrow.counterclockwise") }
                    .dpButton(.ghost, size: .small)
                    .padding(.leading, -8)
            }
        }
    }
}

/// 头部框：框外压暗，拖框内部挪位置，拖四个角改大小
private struct HeadCanvas: View {
    @ObservedObject var model: DPCreateModel
    @ViewState private var start: CGRect?

    enum Grip: CaseIterable { case move, tl, tr, bl, br }

    var body: some View {
        let size = model.editor?.imageSize ?? CGSize(width: 3, height: 4)
        PhotoFrame(size: size, image: model.preview, busy: model.preview == nil) { fit in
            if let box = model.headBox {
                let r = CGRect(x: fit.minX + box.minX * fit.width, y: fit.minY + box.minY * fit.height,
                               width: box.width * fit.width, height: box.height * fit.height)
                ZStack(alignment: .topLeading) {
                    // 框外压暗
                    Path { p in
                        p.addRect(fit)
                        p.addRoundedRect(in: r, cornerSize: CGSize(width: 6, height: 6))
                    }
                    .fill(Color.black.opacity(0.38), style: FillStyle(eoFill: true))
                    .allowsHitTesting(false)
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .strokeBorder(DP.accent, lineWidth: 2)
                        .frame(width: r.width, height: r.height)
                        .contentShape(Rectangle())
                        .offset(x: r.minX, y: r.minY)
                        .gesture(drag(.move, box: box, fit: fit))
                        .onHover { inside in if inside { NSCursor.openHand.push() } else { NSCursor.pop() } }
                    Text(Tr.s("create.head.boxLabel")).font(DP.text(11, .semibold)).foregroundStyle(DP.onAccent)
                        .padding(.horizontal, 6).padding(.vertical, 2)
                        .background(DP.accent, in: Capsule())
                        .offset(x: r.minX + 6, y: r.minY - 22 < fit.minY ? r.minY + 6 : r.minY - 22)
                        .allowsHitTesting(false)
                    ForEach([Grip.tl, .tr, .bl, .br], id: \.self) { g in
                        Circle()
                            .fill(.white)
                            .overlay { Circle().strokeBorder(DP.accent, lineWidth: 2) }
                            .shadow(color: .black.opacity(0.25), radius: 2, y: 1)
                            .frame(width: 14, height: 14)
                            .padding(6)                  // 把手周围多留一点好抓
                            .contentShape(Circle())
                            .position(corner(g, of: r))
                            .gesture(drag(g, box: box, fit: fit))
                    }
                }
            }
        }
    }

    private func corner(_ g: Grip, of r: CGRect) -> CGPoint {
        switch g {
        case .tl: return CGPoint(x: r.minX, y: r.minY)
        case .tr: return CGPoint(x: r.maxX, y: r.minY)
        case .bl: return CGPoint(x: r.minX, y: r.maxY)
        case .br, .move: return CGPoint(x: r.maxX, y: r.maxY)
        }
    }

    private func drag(_ g: Grip, box: CGRect, fit: CGRect) -> some Gesture {
        DragGesture(minimumDistance: 1)
            .onChanged { v in
                let s = start ?? box
                if start == nil { start = box }
                model.setHeadBox(Self.moved(s, grip: g, dx: v.translation.width / fit.width, dy: v.translation.height / fit.height),
                                 final: false)
            }
            .onEnded { v in
                let s = start ?? box
                start = nil
                model.setHeadBox(Self.moved(s, grip: g, dx: v.translation.width / fit.width, dy: v.translation.height / fit.height),
                                 final: true)
            }
    }

    /// 按住某个把手拖了 (dx, dy)（归一化）之后框变成什么样
    static func moved(_ r: CGRect, grip: Grip, dx: CGFloat, dy: CGFloat) -> CGRect {
        let m = DPCreateModel.minHeadSide
        switch grip {
        case .move:
            return r.offsetBy(dx: dx, dy: dy)
        case .tl:
            let x = min(r.minX + dx, r.maxX - m), y = min(r.minY + dy, r.maxY - m)
            return CGRect(x: x, y: y, width: r.maxX - x, height: r.maxY - y)
        case .tr:
            let y = min(r.minY + dy, r.maxY - m)
            return CGRect(x: r.minX, y: y, width: max(m, r.width + dx), height: r.maxY - y)
        case .bl:
            let x = min(r.minX + dx, r.maxX - m)
            return CGRect(x: x, y: r.minY, width: r.maxX - x, height: max(m, r.height + dy))
        case .br:
            return CGRect(x: r.minX, y: r.minY, width: max(m, r.width + dx), height: max(m, r.height + dy))
        }
    }
}

/// 全身照小舞台（和详情页一样：上面纸面，下面一点暖色 + 地上的影子）
private struct PortraitStage: View {
    var style: PetStyle = .hoodie
    let image: CGImage?
    let busy: Bool
    let height: CGFloat
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        ZStack(alignment: .bottom) {
            StickerScenery(style: style).clipShape(shape)
            Ellipse().fill(DP.ink.opacity(0.10)).frame(width: 110, height: 13).blur(radius: 4).padding(.bottom, 20)
            if let image {
                Image(decorative: image, scale: 3)
                    .resizable().interpolation(.high).scaledToFit()
                    .padding(.horizontal, 18)
                    .padding(.top, 16)
                    .padding(.bottom, 24)
                    .opacity(busy ? 0.55 : 1)
            }
            if busy && image == nil {
                ProgressView().controlSize(.small).frame(maxHeight: .infinity)
            }
        }
        .frame(height: height)
        .frame(maxWidth: .infinity)
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
        .animation(.easeOut(duration: 0.15), value: busy)
    }
}

// MARK: - 4 造型

private struct OutfitStep: View {
    @ObservedObject var model: DPCreateModel

    var body: some View {
        HStack(spacing: DP.Space.xl) {
            GeometryReader { proxy in
                PortraitStage(style: model.style, image: model.portraits[model.style],
                              busy: model.rendering && model.portraits[model.style] == nil,
                              height: proxy.size.height)
            }
            WizardInspector {
                Text(model.style.template.name).font(DP.name).foregroundStyle(DP.ink)
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
                    ForEach(BodyCatalog.all) { t in
                        StyleCard(title: t.name, detail: t.blurb, image: model.portraits[t.id],
                                  busy: model.rendering && model.portraits[t.id] == nil, selected: model.style == t.id) {
                            model.style = t.id
                        }
                    }
                }
                Text(model.style.template.blurb).font(DP.callout).foregroundStyle(DP.ink2)
                if !model.hasFace && !model.headBoxIsCustom && model.style.template.usesHead {
                    Label(Tr.s("create.outfit.noFace"), systemImage: "info.circle")
                        .font(DP.callout).foregroundStyle(DP.ink3)
                }
            }
            .frame(width: 400)
        }
    }
}

private struct StyleCard: View {
    let title: String
    let detail: String
    let image: CGImage?
    let busy: Bool
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        Button(action: action) {
            VStack(spacing: 6) {
                ZStack {
                    if let image {
                        Image(decorative: image, scale: 3).resizable().interpolation(.high).scaledToFit()
                    } else if busy {
                        ProgressView().controlSize(.small)
                    }
                }
                .frame(maxWidth: .infinity).frame(height: 80)
                Text(title).font(DP.headline).foregroundStyle(selected ? DP.accentText : DP.ink)
                    .lineLimit(2).minimumScaleFactor(0.85)
            }
            .padding(DP.Space.s)
            .background(DP.surface, in: shape)
            .overlay {
                shape.strokeBorder(selected ? DP.accent.color(scheme) : DP.hairline.color(scheme),
                                   lineWidth: selected ? 2 : 0.5)
            }
            .overlay(alignment: .topTrailing) {
                if selected {
                    Image(systemName: "checkmark.circle.fill")
                        .font(.system(size: 20))
                        .foregroundStyle(DP.onAccent.color(scheme), DP.accent.color(scheme))
                        .padding(10)
                }
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .accessibilityLabel(title)
        .help(detail).accessibilityHint(detail)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

// MARK: - 5 名字和性格

private struct IdentityStep: View {
    @ObservedObject var model: DPCreateModel
    @FocusState private var nameFocused: Bool

    var body: some View {
        HStack(alignment: .top, spacing: DP.Space.xl) {
            VStack(spacing: 0) {
                SpeechBubble(text: model.personality.sample)
                    .id(model.personality)
                    .transition(.scale(scale: 0.9).combined(with: .opacity))
                PortraitStage(style: model.style, image: model.portraits[model.style], busy: model.rendering, height: 270)
                    .padding(.top, 6)
            }
            .frame(maxWidth: .infinity)
            .animation(.spring(response: 0.3, dampingFraction: 0.8), value: model.personality)

            WizardInspector {
                VStack(alignment: .leading, spacing: 8) {
                    Text(Tr.s("create.identity.name")).font(DP.caption).foregroundStyle(DP.ink3)
                    TextField(Tr.s("create.identity.name.placeholder"), text: $model.name)
                        .textFieldStyle(.plain)
                        .font(DP.titleFont(20, .semibold))
                        .foregroundStyle(DP.ink)
                        .focused($nameFocused)
                        .onSubmit { model.next() }
                        .onChange(of: model.name) { _, v in
                            if v.count > DPPetsModel.maxNameLength { model.name = String(v.prefix(DPPetsModel.maxNameLength)) }
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background(DP.raised, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
                        .overlay {
                            RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
                                .strokeBorder(nameFocused ? DP.accent : DP.hairline, lineWidth: nameFocused ? 1.5 : 0.5)
                        }
                        .frame(maxWidth: 340)
                }
                VStack(alignment: .leading, spacing: 8) {
                    Text(Tr.s("create.identity.personality")).font(DP.caption).foregroundStyle(DP.ink3)
                    LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                        ForEach(PetPersonality.allCases, id: \.self) { p in
                            PersonalityCard(personality: p, selected: model.personality == p) { model.personality = p }
                        }
                    }
                }
            }
            .frame(width: 406)
        }
        .frame(maxWidth: 860, maxHeight: .infinity, alignment: .top)
        .padding(.top, DP.Space.s)
    }
}

/// 一种性格的选择卡：彩色小图标 + 名字 + 一句话
package struct PersonalityCard: View {
    let personality: PetPersonality
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    package init(personality: PetPersonality, selected: Bool, action: @escaping () -> Void) {
        self.personality = personality
        self.selected = selected
        self.action = action
    }

    package var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
        let tint = DPPersonalityStyle.tint(personality)
        Button(action: action) {
            HStack(alignment: .top, spacing: 10) {
                Image(systemName: personality.symbol)
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(tint)
                    .frame(width: 28, height: 28)
                    .background(tint.opacity(0.16), in: Circle())
                VStack(alignment: .leading, spacing: 2) {
                    Text(personality.title).font(DP.headline).foregroundStyle(selected ? DP.accentText : DP.ink)
                    Text(personality.blurb).font(DP.caption).foregroundStyle(DP.ink2)
                        .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
            }
            .padding(10)
            .frame(maxWidth: .infinity, minHeight: 62, alignment: .topLeading)
            .background(selected ? DP.accentSoft.color(scheme) : DP.surface.color(scheme), in: shape)
            .overlay {
                shape.strokeBorder(selected ? DP.accent.color(scheme) : DP.hairline.color(scheme),
                                   lineWidth: selected ? 1.5 : 0.5)
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .accessibilityLabel(Tr.s("create.personality.a11y", ["性格": personality.title, "说明": personality.blurb]))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// 性格的代表色（跟着主题走）
package enum DPPersonalityStyle {
    package static func tint(_ p: PetPersonality) -> DPColor {
        switch p {
        case .easygoing: return DP.sage
        case .lively: return DP.amber
        case .lazy: return DP.accentText
        case .clingy: return DP.rose
        case .tsundere: return DP.brick
        }
    }
}

/// 说话气泡（示范台词）
private struct SpeechBubble: View {
    let text: String
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        VStack(spacing: 0) {
            Text(text)
                .font(DP.text(13, .medium))
                .foregroundStyle(DP.ink)
                .padding(.horizontal, 14)
                .padding(.vertical, 9)
                .background(DP.raised, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                .overlay { RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
                .shadow(color: .black.opacity(scheme == .dark ? 0.3 : 0.08), radius: 4, y: 2)
            Triangle()
                .fill(DP.raised)
                .frame(width: 14, height: 8)
                .offset(y: -0.5)
        }
    }
}

private struct Triangle: Shape {
    func path(in r: CGRect) -> Path {
        Path { p in
            p.move(to: CGPoint(x: r.minX, y: r.minY))
            p.addLine(to: CGPoint(x: r.maxX, y: r.minY))
            p.addLine(to: CGPoint(x: r.midX, y: r.maxY))
            p.closeSubpath()
        }
    }
}
