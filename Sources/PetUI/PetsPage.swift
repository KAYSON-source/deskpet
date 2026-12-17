import AppKit
import SwiftUI
import PetCore

// MARK: - 数据

/// 「我的桌宠」窗口的状态：所有桌宠、现在看的是卡片墙还是某一只的详情。
/// 和菜单栏面板一样：界面只发 `DPPetAction`，App 做完再把最新的桌宠列表 `update` 回来
@MainActor package final class DPPetsModel: ObservableObject {
    @Published package private(set) var pets: [DPPetInfo] = []
    @Published package private(set) var concealed = false
    /// 正在看哪一只的详情；nil = 卡片墙
    @Published package private(set) var openID: UUID?
    package var hideKeys: [String]?
    package var perform: (DPPetAction) -> Void
    /// 全身照（id, 造型）。App 负责缓存，这里每次重建都会问
    package var portrait: (UUID, PetStyle) -> CGImage?
    /// 分享卡片（nil = 没开）
    @Published package var share: DPShareDraft?
    /// 导入确认卡片（nil = 没开）
    @Published package var importing: DPImportDraft?
    /// 窗口底部的提示
    @Published package var notice: DPNotice?
    @Published package var canUndoDesk = false
    /// 「发送…」用的文件：App 把桌宠包写到临时文件夹（id, 留言, 带不带人设）
    package var packFile: (UUID, String, Bool) -> URL? = { _, _, _ in nil }

    package init(hideKeys: [String]? = ["⌃", "⌥", "P"], perform: @escaping (DPPetAction) -> Void = { _ in },
                 portrait: @escaping (UUID, PetStyle) -> CGImage? = { _, _ in nil }) {
        self.hideKeys = hideKeys
        self.perform = perform
        self.portrait = portrait
    }

    /// 填入最新状态。正在看的那只不在了（被删掉了）就回到卡片墙
    package func update(pets: [DPPetInfo], concealed: Bool) {
        self.pets = pets
        self.concealed = concealed
        if let id = openID, !pets.contains(where: { $0.id == id }) { openID = nil }
    }

    /// 进某一只的详情；nil = 回卡片墙
    package func open(_ id: UUID?) {
        openID = id.flatMap { id in pets.contains { $0.id == id } ? id : nil }
    }

    package var opened: DPPetInfo? { pets.first { $0.id == openID } }

    /// 打开分享卡片（默认团子不能分享）
    package func startShare(_ id: UUID) {
        guard let p = pets.first(where: { $0.id == id }), !p.isDefault else { return }
        importing = nil
        share = DPShareDraft(petID: id, name: p.name, style: p.style,
                             canShareVoice: PetPack.sharedPersona(p.persona) != nil)
    }

    /// 能不能分享（默认团子不行）
    nonisolated package static func canShare(_ p: DPPetInfo) -> Bool { !p.isDefault }

    /// 桌面上有几只（藏起来的也算：它们只是暂时看不见）。最后一只不能收起
    package var onDeskCount: Int { Self.onDeskCount(pets) }

    nonisolated package static func onDeskCount(_ pets: [DPPetInfo]) -> Int {
        pets.filter { $0.status.isOnDesk || $0.status == .hidden }.count
    }

    /// 这只能不能收起：默认团子不行，桌面上最后一只也不行
    nonisolated package static func canPutAway(_ p: DPPetInfo, in pets: [DPPetInfo]) -> Bool {
        !p.isDefault && p.status != .stored && onDeskCount(pets) > 1
    }

    /// 卡片墙标题下面那行：「3 只 · 2 只在桌面上」
    nonisolated package static func summary(_ pets: [DPPetInfo], concealed: Bool) -> String {
        let n = pets.count
        guard n > 0 else { return Tr.s("pets.summary.none") }
        if concealed { return Tr.s("pets.summary.concealed", ["个数": "\(n)"]) }
        let desk = onDeskCount(pets)
        if desk == n { return n == 1 ? Tr.s("pets.summary.one") : Tr.s("pets.summary.allOnDesk", ["个数": "\(n)"]) }
        return Tr.s("pets.summary.someOnDesk", ["个数": "\(n)", "桌面上个数": "\(desk)"])
    }

    /// 名字最长几个字（气泡里会说「换 XX 上场啦」，太长不好看）
    nonisolated package static let maxNameLength = 12

    /// 整理用户输入的名字：去掉首尾空白、换行变空格、太长截断。整理完是空的返回 nil（不改名）
    nonisolated package static func cleanName(_ raw: String) -> String? {
        let one = raw.components(separatedBy: .newlines).joined(separator: " ")
        let t = one.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty else { return nil }
        return String(t.prefix(maxNameLength))
    }

    /// 样板页、截图检查用
    package static func preview(_ pets: [DPPetInfo]) -> DPPetsModel {
        let m = DPPetsModel()
        m.update(pets: pets, concealed: false)
        return m
    }
}

// MARK: - 页面

/// 「我的桌宠」：卡片墙，点一张进详情
package struct DPPetsPage: View {
    @ObservedObject var model: DPPetsModel

    package init(model: DPPetsModel) { self.model = model }

    package var body: some View {
        ZStack {
            if let pet = model.opened {
                DPPetDetail(model: model, pet: pet)
                    .id(pet.id)
                    .transition(.asymmetric(insertion: .move(edge: .trailing).combined(with: .opacity),
                                            removal: .move(edge: .trailing).combined(with: .opacity)))
            } else {
                DPPetsGrid(model: model)
                    .transition(.asymmetric(insertion: .move(edge: .leading).combined(with: .opacity),
                                            removal: .move(edge: .leading).combined(with: .opacity)))
            }
        }
        .animation(.spring(response: 0.38, dampingFraction: 0.9), value: model.openID)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background { StickerPaper() }
        .overlay { if dropping { DPDropHint() } }
        .overlay {
            if let d = model.importing {
                DPImportCard(model: model, draft: d).id(d.id).transition(.opacity)
            } else if let d = model.share {
                DPShareCard(model: model, draft: d).id(d.petID).transition(.opacity)
            }
        }
        .overlay(alignment: .bottom) {
            if model.canUndoDesk && model.share == nil && model.importing == nil && model.notice == nil {
                DeskUndoBar { model.perform(.undoDesk) }.frame(maxWidth: 320).padding(14)
            }
            if let n = model.notice { DPNoticeBar(model: model, notice: n).id(n.id).transition(.move(edge: .bottom).combined(with: .opacity)) }
        }
        .animation(.easeOut(duration: 0.18), value: model.share)
        .animation(.easeOut(duration: 0.18), value: model.importing?.id)
        .animation(.easeOut(duration: 0.2), value: model.notice)
        .onDrop(of: [.fileURL], isTargeted: $dropping) { providers in
            // 拖进来的桌宠包：只认 .tufty（和以前的 .deskpet），别的不接
            guard let item = providers.first else { return false }
            _ = item.loadObject(ofClass: URL.self) { url, _ in
                guard let url, DPShare.isPackFile(url) else { return }
                DispatchQueue.main.async { model.perform(.importFile(url)) }
            }
            return true
        }
    }

    @ViewState private var dropping = false
}

// MARK: 卡片墙

private struct DPPetsGrid: View {
    @ObservedObject var model: DPPetsModel

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HStack(spacing: 12) {
                    HStack(spacing: 10) {
                        Image(systemName: "pawprint.fill").font(.system(size: 20)).rotationEffect(.degrees(-12))
                            .foregroundStyle(DPColor(0x99531D, 0xFFCE8E)).frame(width: 42, height: 42)
                            .background(DPColor(0xFFEDCF, 0x503C29), in: Circle()).accessibilityHidden(true)
                        Text(Tr.s("pets.grid.title")).font(DP.display).foregroundStyle(StickerPalette.ink)
                    }
                    Spacer()
                    Button { model.perform(.importPack) } label: { Label(Tr.s("pets.grid.import"), systemImage: "tray.and.arrow.down") }
                        .dpButton(.secondary)
                        .help(Tr.s("pets.grid.import.help"))
                    Button { model.perform(.newPet) } label: { Label(Tr.s("pets.grid.new"), systemImage: "plus") }
                        .dpButton(.primary)
                }
                showHideBar
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 200, maximum: 280), spacing: DP.Space.l)],
                          alignment: .leading, spacing: DP.Space.l) {
                    ForEach(model.pets) { p in DPPetCard(model: model, pet: p) }
                    if model.pets.count < 3 { NewPetCard { model.perform(.newPet) } }
                }
            }
            .padding(.horizontal, 28)
            .padding(.top, 35)       // 标题栏（红绿灯）的位置
            .padding(.bottom, 28)
        }
    }

    /// 「全部桌宠 显示 | 隐藏」：一直在这里（隐藏了才冒出个「显示」按钮的话，平时就找不到隐藏在哪）
    private var visibilityTitle: String {
        if model.concealed { return Tr.s("pets.showHide.title.hidden") }
        if !model.pets.isEmpty && DPPetsModel.onDeskCount(model.pets) == model.pets.count {
            return Tr.s("pets.showHide.title.shown")
        }
        return DPPetsModel.summary(model.pets, concealed: false)
    }

    private var showHideBar: some View {
        HStack(spacing: 10) {
            Image(systemName: model.concealed ? "eye.slash" : "eye").font(.system(size: 18)).foregroundStyle(StickerPalette.key).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(visibilityTitle).font(DP.headline).foregroundStyle(DP.ink)
                Text(Tr.s("panel.visibility.hint")).font(DP.caption).foregroundStyle(StickerPalette.muted)
                    .help(model.concealed ? Tr.s("pets.showHide.detail.hidden") : Tr.s("pets.showHide.detail.shown"))
            }
            Spacer()
            DPShowHideSwitch(concealed: model.concealed, keys: model.hideKeys) { model.perform(.toggleConcealed) }
        }
        .padding(DP.Space.m)
        .dpGlass(cornerRadius: 18, sticker: true)
    }
}

/// 饱食度和心情变化时复用全身照，换图、造型和装扮时刷新。
struct DPCardPreviewKey: Equatable {
    let id: UUID
    let head: ObjectIdentifier?
    let style: PetStyle
    let outfit: Outfit

    init(_ pet: DPPetInfo) {
        id = pet.id
        head = pet.head.map { ObjectIdentifier($0) }
        style = pet.style
        outfit = pet.outfit
    }
}

/// 卡片墙里的一张：全身照、等级、名字、心情、两条属性；点卡片进详情
private struct DPPetCard: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    @ViewState private var portrait: CGImage?
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        let stored = pet.status == .stored
        VStack(alignment: .leading, spacing: 10) {
            ZStack(alignment: .topTrailing) {
                StickerScenery(style: pet.style)
                Group {
                    if let portrait {
                        Image(decorative: portrait, scale: 2).resizable().interpolation(.high).scaledToFit()
                            .padding(.vertical, 8)
                    } else {
                        DPAvatar(pet.head, size: 66)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .saturation(stored ? 0.93 : 1)
                .opacity(stored ? 0.97 : 1)
                .shadow(color: .black.opacity(0.08), radius: 3, y: 3)
                DPChip("Lv \(pet.level)", symbol: "star.fill", tone: .accent)
                    .help(Tr.s("pets.card.level.help", ["等级": pet.bondTitle]))
                    .accessibilityRepresentation { Text(Tr.s("pets.card.level.a11y", ["级数": "\(pet.level)", "等级": pet.bondTitle])) }
                    .padding(8)
            }
            .frame(height: 126)
            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
            .task(id: DPCardPreviewKey(pet)) {
                await Task.yield()
                guard !Task.isCancelled else { return }
                portrait = model.portrait(pet.id, pet.style)
            }
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 6) {
                    Text(pet.name).font(DP.name).foregroundStyle(StickerPalette.ink).lineLimit(1).help(pet.name)
                    Spacer(minLength: 0)
                    DPStatusChip(pet.status).fixedSize()
                }
                Text(pet.moodLine).font(DP.callout).foregroundStyle(StickerPalette.muted).lineLimit(1)
            }
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 14) {
                    StickerStat(stat: .hunger, value: pet.hunger, food: true)
                    StickerStat(stat: .affection, value: pet.affection, food: false)
                }
                VStack(spacing: 6) {
                    DPStatBar(.hunger, value: pet.hunger, compact: true)
                    DPStatBar(.affection, value: pet.affection, compact: true)
                }
            }
            HStack(spacing: 6) {
                primaryButton
                Spacer(minLength: 0)
                Button { model.open(pet.id) } label: {
                    HStack(spacing: 2) { Text(Tr.s("pets.card.detail")); Image(systemName: "chevron.right").font(.system(size: 9, weight: .bold)).accessibilityHidden(true) }
                }
                .dpButton(.ghost, size: .small)
            }
            .padding(.top, 2)
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(pet.status.isOnDesk ? StickerPalette.key.opacity(0.42) : DP.hairline.opacity(0.6), lineWidth: pet.status.isOnDesk ? 1.2 : 0.7) }
        .dpShadow(1)
        .contentShape(shape)
        .dpFeedback(radius: DP.Radius.l, lift: 1)
        .onTapGesture { model.open(pet.id) }   // 读屏 / 键盘用卡片里的「详情」按钮
        .contextMenu { DPPetMenuItems(model: model, pet: pet, showDetail: true) }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(Tr.s("pets.card.a11y", ["名字": pet.name, "心情": pet.moodLine]))
    }

    @ViewBuilder private var primaryButton: some View {
        if model.concealed {
            Button { model.perform(.showOnly(pet.id)) } label: { Text(Tr.s("panel.visibility.only")) }
                .dpButton(.secondary, size: .small)
        } else if pet.isDefault {
            Button { model.perform(.newPet) } label: { Text(Tr.s("pets.card.replace")) }
                .dpButton(.secondary, size: .small)
                .help(Tr.s("pets.card.replace.help"))
        } else if pet.status == .stored {
            Button { model.perform(.putOnDesk(pet.id)) } label: { Text(Tr.s("pets.card.putOnDesk")) }
                .dpButton(.secondary, size: .small)
        } else {
            Button { model.perform(.putAway(pet.id)) } label: { Text(Tr.s("pets.card.putAway")) }
                .dpButton(.secondary, size: .small)
                .disabled(!DPPetsModel.canPutAway(pet, in: model.pets))
                .help(DPPetsModel.canPutAway(pet, in: model.pets) ? Tr.s("pets.card.putAway.help") : Tr.s("pets.card.putAway.lastOne"))
        }
    }
}

/// 卡片墙最后一张：新建一只
private struct NewPetCard: View {
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        Button(action: action) {
            VStack(spacing: 10) {
                Image(systemName: "plus").accessibilityHidden(true)
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundStyle(DP.accentText)
                    .frame(width: 44, height: 44)
                    .background(DP.accentSoft, in: Circle())
                Text(Tr.s("pets.newCard.title")).font(DP.headline).foregroundStyle(DP.ink)
                Text(Tr.s("pets.newCard.detail")).font(DP.caption).foregroundStyle(DP.ink3)
            }
            .frame(maxWidth: .infinity, minHeight: 284)
            .background(DP.ink.color(scheme).opacity(0.025), in: shape)
            .overlay {
                shape.strokeBorder(DP.ink3.color(scheme).opacity(0.45),
                                   style: StrokeStyle(lineWidth: 1.2, dash: [5, 4]))
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
    }
}

/// 右键一只（卡片、详情页的全身照）的菜单：和菜单栏面板头像的右键一致
private struct DPPetMenuItems: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    var showDetail = false

    var body: some View {
        Text(pet.name)
        if showDetail { Button(Tr.s("pets.menu.detail")) { model.open(pet.id) } }
        if model.concealed {
            Button(Tr.s("panel.visibility.only")) { model.perform(.showOnly(pet.id)) }
        } else if pet.status == .stored {
            Button(Tr.s("pets.menu.putOnDesk")) { model.perform(.putOnDesk(pet.id)) }
        } else if !pet.isDefault {
            Button(Tr.s("pets.menu.putAway")) { model.perform(.putAway(pet.id)) }
                .disabled(!DPPetsModel.canPutAway(pet, in: model.pets))
        }
        Divider()
        DPStyleMenu(current: pet.style) { model.perform(.setStyle(pet.id, $0)) }
        if !pet.isDefault {
            DPOutfitMenu(pet: pet) { model.perform(.setOutfit(pet.id, $0)) }
            Divider()
            Button(Tr.s("pets.menu.share")) { model.startShare(pet.id) }
            Divider()
            Button(Tr.s("pets.menu.delete", ["名字": pet.name]), role: .destructive) { model.perform(.delete(pet.id)) }
        }
    }
}

// MARK: 详情

private struct DPPetDetail: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    @ViewState private var editing = false
    @ViewState private var draft = ""
    @FocusState private var nameFocused: Bool
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: DP.Space.l) {
                Button { model.open(nil) } label: {
                    Label(Tr.s("pets.detail.back"), systemImage: "chevron.left")
                }
                .dpButton(.ghost, size: .small)
                .padding(.leading, -8)
                .keyboardShortcut("[", modifiers: .command)
                .background {
                    // Esc 也是返回。正在改名、开着分享 / 导入卡片时不挂：那时 Esc 只关那个
                    if !editing && model.share == nil && model.importing == nil {
                        Button("") { model.open(nil) }
                            .keyboardShortcut(.cancelAction)
                            .opacity(0)
                            .frame(width: 0, height: 0)
                            .accessibilityHidden(true)
                    }
                }

                HStack(alignment: .top, spacing: DP.Space.xl) {
                    VStack(alignment: .leading, spacing: DP.Space.l) {
                        stage
                        outfits
                        if !pet.isDefault {
                            DisclosureGroup(Tr.s("pets.detail.dressUp")) { dressUp.padding(.top, 10) }
                                .font(DP.headline).padding(14)
                                .background(DP.surface, in: RoundedRectangle(cornerRadius: 18))
                        }
                    }
                    .frame(width: 226)

                    VStack(alignment: .leading, spacing: DP.Space.l + 2) {
                        VStack(alignment: .leading, spacing: 15) {
                            identity
                            bond
                        }
                        .padding(18)
                        .dpGlass(cornerRadius: 22, sticker: true)
                        actions
                        record
                        if !pet.isDefault {
                            DPPersonaEditor(pet: pet, canTry: pet.status != .stored && pet.status != .hidden,
                                            save: { model.perform(.setPersona(pet.id, $0)) },
                                            tryIt: { model.perform(.tryPersona(pet.id)) })
                                .id(pet.id)
                        }
                        footer
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
            }
            .padding(.horizontal, 28)
            .padding(.top, 36)
            .padding(.bottom, 28)
        }
    }

    // MARK: 左边：全身照 + 造型

    private var stage: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        return ZStack(alignment: .bottom) {
            StickerScenery(style: pet.style).clipShape(shape)
            // 地上的影子
            Ellipse().fill(DP.ink.opacity(0.10)).frame(width: 120, height: 14).blur(radius: 4).padding(.bottom, 22)
            if let img = model.portrait(pet.id, pet.style) {
                Image(decorative: img, scale: 3)
                    .resizable()
                    .interpolation(.high)
                    .scaledToFit()
                    .frame(maxWidth: 200, maxHeight: 220)
                    .padding(.bottom, 24)
                    .saturation(pet.status == .stored ? 0.4 : 1)
                    .opacity(pet.status == .stored ? 0.8 : 1)
            } else {
                DPAvatar(pet.head, size: 120).padding(.bottom, 60)
            }
        }
        .frame(height: 272)
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
        .overlay(alignment: .topLeading) {
            DPStatusChip(pet.status).padding(10)
        }
        .contextMenu { DPPetMenuItems(model: model, pet: pet) }
    }

    private var outfits: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(Tr.s("pets.detail.style")).font(DP.caption).foregroundStyle(DP.ink3)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) {
                ForEach(BodyCatalog.all) { t in
                    OutfitTile(title: t.name, image: model.portrait(pet.id, t.id), selected: pet.style == t.id) {
                        model.perform(.setStyle(pet.id, t.id))
                    }
                }
            }
            if pet.canEditCutout {
                Button { model.perform(.editCutout(pet.id)) } label: { Label(Tr.s("pets.detail.editCutout"), systemImage: "scissors") }
                    .dpButton(.ghost, size: .small)
                    .padding(.leading, -8)
                    .help(Tr.s("pets.detail.editCutout.help"))
            }
        }
    }

    /// 装扮：帽子 / 眼镜 / 脖子上的，每样一排小按钮，第一个是「不戴」
    private var dressUp: some View {
        VStack(alignment: .leading, spacing: 10) {
            DressRow(title: Tr.s("pets.detail.dressUp.hat"), all: HatKind.allCases, current: pet.outfit.hat, name: \.name) {
                var o = pet.outfit; o.hat = $0; model.perform(.setOutfit(pet.id, o))
            }
            DressRow(title: Tr.s("pets.detail.dressUp.glasses"), all: GlassesKind.allCases, current: pet.outfit.glasses, name: \.name,
                     disabledHint: pet.canWearGlasses ? nil : Tr.s("pets.detail.dressUp.glasses.noEyes")) {
                var o = pet.outfit; o.glasses = $0; model.perform(.setOutfit(pet.id, o))
            }
            DressRow(title: Tr.s("pets.detail.dressUp.neck"), all: NeckKind.allCases, current: pet.outfit.neck, name: \.name) {
                var o = pet.outfit; o.neck = $0; model.perform(.setOutfit(pet.id, o))
            }
        }
    }

    // MARK: 右边

    private var identity: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: 8) {
                if editing {
                    TextField(Tr.s("pets.detail.name.placeholder"), text: $draft)
                        .textFieldStyle(.plain)
                        .font(DP.display)
                        .foregroundStyle(DP.ink)
                        .focused($nameFocused)
                        .onSubmit { commitName() }
                        .onExitCommand { editing = false }
                        .onChange(of: draft) { _, v in
                            if v.count > DPPetsModel.maxNameLength { draft = String(v.prefix(DPPetsModel.maxNameLength)) }
                        }
                        .onChange(of: nameFocused) { _, f in if !f && editing { commitName() } }
                        .padding(.horizontal, 8)
                        .padding(.vertical, 2)
                        .background(DP.raised, in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
                        .overlay {
                            RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous).strokeBorder(DP.accent, lineWidth: 1.5)
                        }
                        .frame(maxWidth: 320)
                    Button(Tr.s("pets.detail.name.ok")) { commitName() }.dpButton(.primary, size: .small)
                } else {
                    Text(pet.name).font(DP.display).foregroundStyle(DP.ink).lineLimit(1)
                        .dpFeedback(radius: 5)
                        .onTapGesture(count: 2) { startEditing() }
                    if !pet.isDefault {
                        DPIconButton("pencil", help: Tr.s("pets.detail.rename"), size: 26) { startEditing() }
                        Spacer(minLength: 8)
                        Button { model.startShare(pet.id) } label: { Label(Tr.s("pets.detail.share"), systemImage: "square.and.arrow.up") }
                            .dpButton(.secondary, size: .small)
                            .help(Tr.s("pets.detail.share.help"))
                    }
                }
            }
            Text(pet.isDefault ? Tr.s("pets.detail.defaultMood") : pet.moodLine)
                .font(DP.body).foregroundStyle(DP.ink2)
        }
    }

    private func startEditing() {
        guard !pet.isDefault else { return }
        draft = pet.name
        editing = true
        DispatchQueue.main.async { nameFocused = true }
    }

    private func commitName() {
        guard editing else { return }
        editing = false
        if let n = DPPetsModel.cleanName(draft), n != pet.name { model.perform(.rename(pet.id, n)) }
    }

    private var bond: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 6) {
                DPChip("Lv \(pet.level) · \(pet.bondTitle)", symbol: "star.fill", tone: .accent)
                if let d = pet.dayCount() { DPChip(Tr.s("pets.detail.dayCount", ["天数": "\(d)"]), symbol: "calendar") }
                if !pet.isDefault { PersonalityMenu(model: model, pet: pet) }
            }
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 24) {
                    StickerStat(stat: .hunger, value: pet.hunger, food: true)
                    StickerStat(stat: .affection, value: pet.affection, food: false)
                }
                VStack {
                    StickerStat(stat: .hunger, value: pet.hunger, food: true)
                    StickerStat(stat: .affection, value: pet.affection, food: false)
                }
            }
            Text(bondHint).font(DP.caption).foregroundStyle(DP.ink3)
        }
    }

    private var bondHint: String {
        guard let n = DPBond.toNext(pet.affection) else { return Tr.s("pets.detail.bond.max", ["等级": DPBond.title(DPBond.maxLevel)]) }
        return Tr.s("pets.detail.bond.next", ["点数": "\(n)", "级数": "\(pet.level + 1)", "等级": DPBond.title(pet.level + 1)])
    }

    @ViewBuilder private var actions: some View {
        if model.concealed {
            VStack(alignment: .leading, spacing: 8) {
                ViewThatFits(in: .horizontal) {
                    HStack { hiddenChoices }
                    VStack(alignment: .leading) { hiddenChoices }
                }
                Text(Tr.s("panel.visibility.hint")).font(DP.caption).foregroundStyle(StickerPalette.muted)
            }
        } else if pet.status == .stored {
            HStack(spacing: 10) {
                Button { model.perform(.putOnDesk(pet.id)) } label: { Label(Tr.s("pets.detail.putOnDesk"), systemImage: "arrow.down.to.line") }
                    .dpButton(.primary)
                Text(Tr.s("pets.detail.putOnDesk.hint")).font(DP.caption).foregroundStyle(DP.ink3)
            }
        } else {
            VStack(alignment: .leading, spacing: 10) {
                DPPetActionGrid(pet: pet, pets: model.pets, disabled: false, perform: model.perform)
                    .frame(maxWidth: .infinity)
                if pet.status == .following {
                    Text(Tr.s("panel.manage.followHint")).font(DP.caption).foregroundStyle(StickerPalette.muted)
                }
                DPFollowRow(pet: pet, follower: model.pets.first { $0.status == .following }?.name,
                            disabled: false, perform: model.perform)
                    .frame(maxWidth: .infinity)
            }
        }
    }

    @ViewBuilder private var hiddenChoices: some View {
        Button(Tr.s("panel.visibility.only")) { model.perform(.showOnly(pet.id)) }
            .dpButton(.primary, size: .small)
        Button(Tr.s("panel.visibility.restore", ["数量": String(DPPetsModel.onDeskCount(model.pets))])) {
            model.perform(.setVisibilityPaused(false))
        }
        .dpButton(.secondary, size: .small)
        .help(Tr.s("pets.detail.concealedHint"))
        .accessibilityHint(Tr.s("pets.detail.concealedHint"))
    }

    private var record: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(Tr.s("pets.record.title")).font(DP.headline).foregroundStyle(StickerPalette.ink)
            HStack(spacing: 0) {
                RecordItem(value: "\(pet.timesPetted)", unit: Tr.s("pets.record.petted.unit"), label: Tr.s("pets.record.petted"))
                RecordItem(value: "\(pet.foodsEaten)", unit: Tr.s("pets.record.foods.unit"), label: Tr.s("pets.record.foods"))
                RecordItem(value: "\(pet.filesEaten)", unit: Tr.s("pets.record.files.unit"), label: Tr.s("pets.record.files"))
                RecordItem(value: pet.createdAt.map { Self.dateText($0) } ?? "—", unit: "", label: Tr.s("pets.record.arrived"))
            }
            .padding(.vertical, DP.Space.m)
            .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
            .frame(maxWidth: .infinity)
        }
    }

    static func dateText(_ d: Date) -> String {
        let f = DateFormatter()
        f.locale = Tr.locale
        // 不是今年的写成 2025.3.4：小档案一格放不下「2025年3月4日」
        f.dateFormat = Calendar.current.isDate(d, equalTo: Date(), toGranularity: .year) ? Tr.s("pets.record.arrived.dateFormat.thisYear") : Tr.s("pets.record.arrived.dateFormat.otherYear")
        return f.string(from: d)
    }

    @ViewBuilder private var footer: some View {
        if pet.isDefault {
            // 上面已经有「换成朋友」了，这里只说一句会发生什么
            Label(Tr.s("pets.detail.defaultFooter"), systemImage: "info.circle")
                .font(DP.caption).foregroundStyle(DP.ink3)
        } else {
            Button { model.perform(.delete(pet.id)) } label: { Label(Tr.s("pets.detail.delete", ["名字": pet.name]), systemImage: "trash") }
                .dpButton(.destructive, size: .small)
                .padding(.leading, -8)
                .help(Tr.s("pets.detail.delete.help"))
        }
    }
}

/// 性格小标签，点开换性格
private struct PersonalityMenu: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let tint = DPPersonalityStyle.tint(pet.personality).color(scheme)
        Menu {
            ForEach(PetPersonality.allCases, id: \.self) { p in
                Button { model.perform(.setPersonality(pet.id, p)) } label: {
                    if p == pet.personality { Label(p.title, systemImage: "checkmark") } else { Text(p.title) }
                }
            }
        } label: {
            HStack(spacing: 4) {
                Image(systemName: pet.personality.symbol).font(.system(size: 9, weight: .bold)).accessibilityHidden(true)
                Text(pet.personality.title).font(DP.text(11, .medium))
                Image(systemName: "chevron.down").font(.system(size: 7, weight: .bold)).opacity(0.7).accessibilityHidden(true)
            }
            .foregroundStyle(tint)
            .padding(.horizontal, 8)
            .frame(height: 20)
            .background(tint.opacity(0.13), in: Capsule())
            .contentShape(Capsule())
        }
        .menuStyle(.button)
        .buttonStyle(.plain)
        .dpFeedback(radius: 100)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(Tr.s("pets.personality.help", ["说明": pet.personality.blurb]))
        .accessibilityLabel(Tr.s("pets.personality.a11y", ["性格": pet.personality.title]))
    }
}

/// 小档案里的一格：大数字 + 单位，下面一行说明
private struct RecordItem: View {
    let value: String
    let unit: String
    let label: String

    var body: some View {
        VStack(spacing: 3) {
            HStack(alignment: .firstTextBaseline, spacing: 2) {
                Text(value).font(DP.titleFont(17, .semibold)).foregroundStyle(DP.ink).monospacedDigit()
                if !unit.isEmpty { Text(unit).font(DP.caption).foregroundStyle(DP.ink3) }
            }
            .lineLimit(1)
            .minimumScaleFactor(0.7)
            Text(label).font(DP.caption).foregroundStyle(DP.ink3)
        }
        .frame(maxWidth: .infinity)
    }
}

/// 装扮的一排：「帽子」+ 不戴 / 各个款式的小按钮，选中的是强调色
private struct DressRow<T: Hashable>: View {
    let title: String
    let all: [T]
    let current: T?
    let name: KeyPath<T, String>
    var disabledHint: String? = nil
    let pick: (T?) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(title).font(DP.text(11, .medium)).foregroundStyle(DP.ink2)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 6), count: 3), alignment: .leading, spacing: 6) {
                DressChip(title: Tr.s("pets.detail.dressUp.none"), selected: current == nil) { pick(nil) }
                ForEach(all, id: \.self) { k in
                    DressChip(title: k[keyPath: name], selected: k == current) { pick(k) }
                }
            }
            .disabled(disabledHint != nil)
            .opacity(disabledHint != nil ? 0.45 : 1)
            if let disabledHint {
                Text(disabledHint).font(DP.caption).foregroundStyle(DP.ink3)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(title)
    }
}

private struct DressChip: View {
    let title: String
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous)
        Button(action: action) {
            Text(title)
                .font(DP.text(11, selected ? .semibold : .medium))
                .foregroundStyle(selected ? DP.accentText : DP.ink2)
                .lineLimit(1)
                .minimumScaleFactor(0.85)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 6)
                .background(selected ? DP.accent.color(scheme).opacity(0.14) : DP.surface.color(scheme), in: shape)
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

/// 造型选择的一格：小全身照 + 名字，选中的有强调色描边和勾
private struct OutfitTile: View {
    let title: String
    let image: CGImage?
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
        Button(action: action) {
            VStack(spacing: 6) {
                Group {
                    if let image {
                        Image(decorative: image, scale: 3).resizable().interpolation(.high).scaledToFit()
                    } else {
                        Image(systemName: "person.fill").font(.system(size: 28)).foregroundStyle(DP.ink3).accessibilityHidden(true)
                    }
                }
                .frame(height: 62)
                Text(title).font(DP.text(11, selected ? .semibold : .medium))
                    .foregroundStyle(selected ? DP.accentText : DP.ink2)
                    .lineLimit(1)
            }
            .padding(.vertical, 8)
            .padding(.horizontal, 4)
            .frame(maxWidth: .infinity)
            .background(DP.surface, in: shape)
            .overlay {
                shape.strokeBorder(selected ? DP.accent.color(scheme) : DP.hairline.color(scheme),
                                   lineWidth: selected ? 2 : 0.5)
            }
            .overlay(alignment: .topTrailing) {
                if selected {
                    Image(systemName: "checkmark.circle.fill").accessibilityHidden(true)
                        .font(.system(size: 15))
                        .foregroundStyle(DP.onAccent.color(scheme), DP.accent.color(scheme))
                        .padding(6)
                }
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .accessibilityLabel(title)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

// MARK: - 窗口

/// 「我的桌宠」窗口：普通窗口（能切到别的 App 再切回来），关掉不销毁，下次打开还是它
@MainActor package final class DPPetsWindow {
    private let window: Window
    private let model: DPPetsModel
    package var isShown: Bool { window.isVisible }
    /// 窗口关了（App 用来停掉定时刷新）
    package var onClose: (() -> Void)?

    private final class Window: NSWindow {
        var onEscape: (() -> Bool)?
        /// Esc：在详情页就回卡片墙（正在改名时 Esc 由输入框自己处理）
        override func cancelOperation(_ sender: Any?) {
            if onEscape?() != true { super.cancelOperation(sender) }
        }
    }

    private static let frameName = "DeskPet.MyPets"
    /// 有没有读到上次的位置（没有就在屏幕正中打开）
    private var restored = false

    package init(model: DPPetsModel) {
        self.model = model
        window = Window(contentRect: NSRect(x: 0, y: 0, width: 872, height: 706),
                        styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                        backing: .buffered, defer: true)
        window.title = Tr.s("pets.window.title")
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.acceptsMouseMovedEvents = true
        window.isReleasedWhenClosed = false
        window.minSize = NSSize(width: 600, height: 480)
        window.collectionBehavior = [.fullScreenNone]
        // 先读上次关掉时的位置，再开自动保存（反过来的话，一开自动保存就把初始的左下角位置存进去了）
        restored = window.setFrameUsingName(Self.frameName)
        window.setFrameAutosaveName(Self.frameName)
        window.contentView = NSHostingView(rootView: DPPetsPage(model: model).ignoresSafeArea().dpThemedRoot())
        window.onEscape = { [weak model] in
            guard let model else { return false }
            if model.importing != nil { model.importing = nil; return true }
            if model.share != nil { model.share = nil; return true }
            guard model.openID != nil else { return false }
            model.open(nil)
            return true
        }
        NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: window, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.onClose?() }
        }
    }

    /// 打开（已经开着就拿到最前面）。带 id 直接进那只的详情，nil = 卡片墙。
    /// focus = false：只放到最前面，不抢键盘（用数据副本测试时，用户可能正在别的 App 里打字）
    package func show(open id: UUID?, focus: Bool = true) {
        model.open(id)
        if !window.isVisible {
            // 第一次打开、或者上次的位置在已经拔掉的显示器上：放到屏幕正中
            let onScreen = NSScreen.screens.contains { $0.visibleFrame.intersects(window.frame.insetBy(dx: 40, dy: 40)) }
            if !restored || !onScreen { window.center() }
            restored = true
        }
        if focus {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate()
        } else {
            if PetStore.offscreenTest { window.alphaValue = 0; window.ignoresMouseEvents = true }
            window.orderFrontRegardless()
        }
    }

    package func close() { window.close() }

    /// 自测用：窗口本身（截图、发按键事件、找菜单命令的目标）
    package var nsWindow: NSWindow { window }
}
