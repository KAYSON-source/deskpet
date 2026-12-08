import AppKit
import SwiftUI
import PetCore

// 第 5 阶段「分享」的界面：「我的桌宠」窗口里浮起来的两张卡片——
// 分享一只（存成文件 / 系统分享菜单）、导入朋友发来的（看一眼、确认照片主人同意、导入）。
// 和别的页面一样，界面只发 DPPetAction，文件读写、存盘面板都由 App 做

// MARK: - 数据

/// 分享卡片的草稿
package struct DPShareDraft: Equatable, Sendable {
    package let petID: UUID
    package var name: String
    package var style: PetStyle
    /// 有能带的人设（口头禅、说话风格、例句）
    package var canShareVoice: Bool
    package var note = ""
    package var withPersona: Bool

    package init(petID: UUID, name: String, style: PetStyle, canShareVoice: Bool, note: String = "", withPersona: Bool? = nil) {
        self.petID = petID; self.name = name; self.style = style; self.canShareVoice = canShareVoice
        self.note = note; self.withPersona = withPersona ?? canShareVoice
    }
}

/// 导入确认卡片：包里是什么样的一只
package struct DPImportDraft: Identifiable, @unchecked Sendable {   // CGImage 不可变
    package let id: UUID
    package var name: String
    /// 「猫猫 · 活泼 · 毛线帽」
    package var summary: String
    /// 对方的留言
    package var note: String
    /// 包里带了什么
    package var contents: [String]
    package var portrait: CGImage?
    /// 已经有的同一只（名字）；空 = 没有
    package var sameNames: [String]
    /// 从哪个文件来的（只显示文件名）
    package var fileName: String

    package init(id: UUID = UUID(), name: String, summary: String, note: String, contents: [String], portrait: CGImage?,
                 sameNames: [String] = [], fileName: String = "") {
        self.id = id; self.name = name; self.summary = summary; self.note = note; self.contents = contents
        self.portrait = portrait; self.sameNames = sameNames; self.fileName = fileName
    }
}

/// 窗口底部的一条提示（存好了、导入不了……）
package struct DPNotice: Identifiable, Equatable, Sendable {
    package let id = UUID()
    package var text: String
    package var isError: Bool
    /// 「在访达中显示」
    package var reveal: URL?
    package init(_ text: String, isError: Bool = false, reveal: URL? = nil) {
        self.text = text; self.isError = isError; self.reveal = reveal
    }
}

/// 分享相关的规则（纯函数，可以测试）
package enum DPShare {
    /// 存文件时的默认文件名：名字里不能放进文件名的字符换掉
    nonisolated package static func fileName(_ name: String) -> String {
        let bad = CharacterSet(charactersIn: "/:\\?%*|\"<>").union(.controlCharacters).union(.newlines)
        var s = String(name.unicodeScalars.map { bad.contains($0) ? "-" : Character($0) })
            .trimmingCharacters(in: .whitespaces)
        while s.hasPrefix(".") { s.removeFirst() }
        if s.isEmpty { s = "桌宠" }
        return s + "." + PetPack.fileExtension
    }

    /// 是不是桌宠包（按扩展名，拖进来的、选的文件先过一遍）
    nonisolated package static func isPackFile(_ url: URL) -> Bool {
        [PetPack.fileExtension, PetPack.oldFileExtension].contains(url.pathExtension.lowercased())
    }
}

// MARK: - 浮层容器

/// 浮在「我的桌宠」上面的一张卡片：背后压暗，点暗处不关（免得误触丢了写好的留言）
private struct DPOverlayCard<Content: View>: View {
    let content: Content
    @Environment(\.colorScheme) private var scheme

    init(@ViewBuilder content: () -> Content) { self.content = content() }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.xl, style: .continuous)
        ZStack {
            Color.black.opacity(scheme == .dark ? 0.45 : 0.28)
                .ignoresSafeArea()
                .contentShape(Rectangle())
                .onTapGesture {}
                .accessibilityHidden(true)
            content
                .padding(DP.Space.xl)
                .frame(width: 460, alignment: .leading)
                .background(DP.canvas, in: shape)
                .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
                .dpShadow(3)
                .accessibilityElement(children: .contain)
                .accessibilityAddTraits(.isModal)
        }
    }
}

/// 一行小字说明（前面一个图标）
private struct HintLine: View {
    let symbol: String
    let text: String
    var tint: DPColor = DP.ink3
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Image(systemName: symbol).font(.system(size: 10, weight: .semibold)).foregroundStyle(tint).accessibilityHidden(true)
            Text(text).font(DP.caption).foregroundStyle(tint).fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// 卡片左上角的全身照（小舞台）
private struct MiniStage: View {
    let image: CGImage?
    let head: CGImage?
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
        ZStack(alignment: .bottom) {
            shape.fill(LinearGradient(colors: [DP.amber.color(scheme).opacity(0), DP.amber.color(scheme).opacity(0.14)],
                                      startPoint: .top, endPoint: .bottom))
            Ellipse().fill(DP.ink.opacity(0.10)).frame(width: 64, height: 8).blur(radius: 3).padding(.bottom, 10)
            if let image {
                Image(decorative: image, scale: 3).resizable().interpolation(.high).scaledToFit()
                    .frame(maxWidth: 96, maxHeight: 112).padding(.bottom, 12)
            } else {
                DPAvatar(head, size: 64).padding(.bottom, 24)
            }
        }
        .frame(width: 120, height: 132)
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
    }
}

// MARK: - 分享

/// 分享一只：留一句话、带不带人设，存成文件或者用系统的分享菜单发出去
struct DPShareCard: View {
    @ObservedObject var model: DPPetsModel
    let draft: DPShareDraft
    @ViewState private var note = ""
    @ViewState private var withPersona = true
    @ViewState private var anchor = DPAnchorBox()
    @FocusState private var noteFocused: Bool

    var body: some View {
        DPOverlayCard {
            VStack(alignment: .leading, spacing: DP.Space.l) {
                HStack(alignment: .top, spacing: DP.Space.l) {
                    MiniStage(image: model.portrait(draft.petID, draft.style), head: pet?.head)
                    VStack(alignment: .leading, spacing: 6) {
                        Text("分享「\(draft.name)」").font(DP.title).foregroundStyle(DP.ink)
                        Text("存成一个 .tufty 文件发给朋友，对方双击就能把它放到自己的桌面上。")
                            .font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
                    }
                }

                VStack(alignment: .leading, spacing: 6) {
                    HStack {
                        Text("留一句话").font(DP.caption).foregroundStyle(DP.ink3)
                        Spacer()
                        Text("\(note.count)/\(PetPack.maxNote)").font(DP.caption).foregroundStyle(DP.ink3).monospacedDigit()
                    }
                    TextField("比如：这是你！", text: $note)
                        .textFieldStyle(.plain)
                        .font(DP.body)
                        .focused($noteFocused)
                        .onChange(of: note) { _, v in if v.count > PetPack.maxNote { note = String(v.prefix(PetPack.maxNote)) } }
                        .padding(.horizontal, 10)
                        .frame(height: 30)
                        .background(DP.raised, in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
                        .overlay {
                            RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous)
                                .strokeBorder(noteFocused ? DP.accent : DP.hairline, lineWidth: noteFocused ? 1.5 : 0.5)
                        }
                        .accessibilityLabel("留一句话")
                }

                HStack(alignment: .top, spacing: 10) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("带上人设").font(DP.headline).foregroundStyle(draft.canShareVoice ? DP.ink : DP.ink3)
                        Text(draft.canShareVoice ? "口头禅、说话风格、例句。怎么称呼你、你们的关系不带"
                                                 : "还没写人设（在详情页的「人设」里写）")
                            .font(DP.caption).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer()
                    DPToggle("带上人设", isOn: $withPersona).disabled(!draft.canShareVoice)
                }

                VStack(alignment: .leading, spacing: 5) {
                    HintLine(symbol: "person.crop.circle.badge.questionmark", text: "照片里是你的朋友，发之前问问本人愿不愿意", tint: DP.accentText)
                    HintLine(symbol: "lock", text: "不会带上：原照片、聊天记录、饿不饿这些属性")
                }

                HStack(spacing: 8) {
                    Button("取消") { model.share = nil }
                        .dpButton(.ghost)
                        .keyboardShortcut(.cancelAction)
                    Spacer()
                    Button { send() } label: { Label("发送…", systemImage: "square.and.arrow.up") }
                        .dpButton(.secondary)
                        .background(DPAnchorView(box: anchor))
                        .help("隔空投送、信息、邮件……")
                    Button { model.perform(.savePack(draft.petID, note: note, persona: withPersona && draft.canShareVoice)) } label: {
                        Text("存成文件…")
                    }
                    .dpButton(.primary)
                    .keyboardShortcut(.defaultAction)
                }
            }
        }
        .onAppear { note = draft.note; withPersona = draft.withPersona && draft.canShareVoice }
    }

    private var pet: DPPetInfo? { model.pets.first { $0.id == draft.petID } }

    /// 系统分享菜单：App 先把包写到临时文件夹，再从「发送…」按钮下面弹出来
    private func send() {
        guard let url = model.packFile(draft.petID, note, withPersona && draft.canShareVoice), let v = anchor.view else { return }
        let picker = NSSharingServicePicker(items: [url])
        picker.show(relativeTo: v.bounds, of: v, preferredEdge: .minY)
    }
}

/// 记住按钮底下的 NSView（系统分享菜单要从一个 NSView 弹出来）
final class DPAnchorBox {
    weak var view: NSView?
}

private struct DPAnchorView: NSViewRepresentable {
    let box: DPAnchorBox
    func makeNSView(context: Context) -> NSView {
        let v = NSView()
        box.view = v
        return v
    }
    func updateNSView(_ v: NSView, context: Context) { box.view = v }
}

// MARK: - 导入

/// 朋友发来的一只：看一眼、确认照片主人同意，才能导入
struct DPImportCard: View {
    @ObservedObject var model: DPPetsModel
    let draft: DPImportDraft
    @ViewState private var agreed = false

    var body: some View {
        DPOverlayCard {
            VStack(alignment: .leading, spacing: DP.Space.l) {
                Text(draft.sameNames.isEmpty ? "朋友送来一只桌宠" : "又收到一只「\(draft.name)」")
                    .font(DP.title).foregroundStyle(DP.ink)

                HStack(alignment: .top, spacing: DP.Space.l) {
                    MiniStage(image: draft.portrait, head: nil)
                    VStack(alignment: .leading, spacing: 6) {
                        Text(draft.name).font(DP.name).foregroundStyle(DP.ink).lineLimit(1)
                        Text(draft.summary).font(DP.callout).foregroundStyle(DP.ink2)
                        if !draft.note.isEmpty {
                            Text("「\(draft.note)」")
                                .font(DP.body).foregroundStyle(DP.ink)
                                .padding(.horizontal, 10).padding(.vertical, 6)
                                .background(DP.accentSoft, in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
                                .fixedSize(horizontal: false, vertical: true)
                                .accessibilityLabel("对方留言：\(draft.note)")
                        }
                        VStack(alignment: .leading, spacing: 3) {
                            Text("包里有").font(DP.caption).foregroundStyle(DP.ink3)
                            ForEach(draft.contents, id: \.self) { c in
                                HintLine(symbol: "checkmark", text: c, tint: DP.ink2)
                            }
                        }
                        .padding(.top, 2)
                    }
                }

                if !draft.sameNames.isEmpty {
                    HintLine(symbol: "exclamationmark.circle",
                             text: "你已经有" + draft.sameNames.map { "「\($0)」" }.joined(separator: "、")
                                + "了，是同一只。再导入会多一只一样的", tint: DP.brick)
                }

                Toggle(isOn: $agreed) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("我确认照片里的人同意我把 TA 做成桌宠").font(DP.body).foregroundStyle(DP.ink)
                        Text("桌宠是用真人照片做的，导入前请确认本人知道并同意").font(DP.caption).foregroundStyle(DP.ink3)
                    }
                }
                .toggleStyle(.checkbox)
                .tint(DP.accent.color(.light))

                HStack(spacing: 8) {
                    Button("取消") { model.importing = nil }
                        .dpButton(.ghost)
                        .keyboardShortcut(.cancelAction)
                    Spacer()
                    Button(draft.sameNames.isEmpty ? "导入" : "再导入一只") {
                        model.perform(.confirmImport(draft.id, consented: agreed))
                    }
                    .dpButton(.primary)
                    .disabled(!agreed)
                    .keyboardShortcut(.defaultAction)
                }
            }
        }
    }
}

// MARK: - 提示条

/// 窗口底部的提示：几秒后自己消失
struct DPNoticeBar: View {
    @ObservedObject var model: DPPetsModel
    let notice: DPNotice

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: notice.isError ? "exclamationmark.triangle.fill" : "checkmark.circle.fill")
                .foregroundStyle(notice.isError ? DP.brick : DP.sage)
                .accessibilityHidden(true)
            Text(notice.text).font(DP.callout).foregroundStyle(DP.ink).lineLimit(2)
            if let u = notice.reveal {
                Button("在访达中显示") { model.perform(.revealFile(u)) }.dpButton(.ghost, size: .small)
            }
            DPIconButton("xmark", help: "关掉提示", size: 22) { model.notice = nil }
        }
        .padding(.leading, 14).padding(.trailing, 8).padding(.vertical, 8)
        .dpGlass(cornerRadius: DP.Radius.l)
        .dpShadow(2)
        .padding(.bottom, 18)
        .task(id: notice.id) {
            try? await Task.sleep(for: .seconds(notice.isError ? 8 : 6))
            if model.notice?.id == notice.id { model.notice = nil }
        }
    }
}

/// 拖着桌宠包进窗口时盖上的一层
struct DPDropHint: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.xl, style: .continuous)
        ZStack {
            DP.canvas.color(scheme).opacity(0.85)
            VStack(spacing: 10) {
                Image(systemName: "tray.and.arrow.down.fill").font(.system(size: 34, weight: .semibold))
                    .foregroundStyle(DP.accentText).accessibilityHidden(true)
                Text("松手导入桌宠").font(DP.title).foregroundStyle(DP.ink)
                Text(".tufty 文件").font(DP.callout).foregroundStyle(DP.ink3)
            }
        }
        .overlay { shape.strokeBorder(DP.accent.color(scheme), style: StrokeStyle(lineWidth: 2, dash: [8, 6])).padding(12) }
        .allowsHitTesting(false)
    }
}
