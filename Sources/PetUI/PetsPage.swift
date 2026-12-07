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
        guard n > 0 else { return "还没有桌宠" }
        if concealed { return "\(n) 只 · 都藏起来了" }
        let desk = onDeskCount(pets)
        if desk == n { return n == 1 ? "1 只，在桌面上" : "\(n) 只，都在桌面上" }
        return "\(n) 只 · \(desk) 只在桌面上"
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
        .background(DP.canvas)
        .overlay { if dropping { DPDropHint() } }
        .overlay {
            if let d = model.importing {
                DPImportCard(model: model, draft: d).id(d.id).transition(.opacity)
            } else if let d = model.share {
                DPShareCard(model: model, draft: d).id(d.petID).transition(.opacity)
            }
        }
        .overlay(alignment: .bottom) {
            if let n = model.notice { DPNoticeBar(model: model, notice: n).id(n.id).transition(.move(edge: .bottom).combined(with: .opacity)) }
        }
        .animation(.easeOut(duration: 0.18), value: model.share)
        .animation(.easeOut(duration: 0.18), value: model.importing?.id)
        .animation(.easeOut(duration: 0.2), value: model.notice)
        .onDrop(of: [.fileURL], isTargeted: $dropping) { providers in
            // 拖进来的桌宠包：只认 .deskpet，别的不接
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
            VStack(alignment: .leading, spacing: DP.Space.l + 4) {
                HStack(alignment: .lastTextBaseline) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("我的桌宠").font(DP.display).foregroundStyle(DP.ink)
                        Text(DPPetsModel.summary(model.pets, concealed: model.concealed))
                            .font(DP.callout).foregroundStyle(DP.ink2)
                    }
                    Spacer()
                    Button { model.perform(.importPack) } label: { Label("导入…", systemImage: "tray.and.arrow.down") }
                        .dpButton(.secondary)
                        .help("导入朋友发来的桌宠（.deskpet 文件），也可以直接拖进这个窗口")
                    Button { model.perform(.newPet) } label: { Label("新建一只", systemImage: "plus") }
                        .dpButton(.primary)
                }
                if model.concealed { concealedBanner }
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 200, maximum: 280), spacing: DP.Space.l)],
                          alignment: .leading, spacing: DP.Space.l) {
                    ForEach(model.pets) { p in DPPetCard(model: model, pet: p) }
                    NewPetCard { model.perform(.newPet) }
                }
            }
            .padding(.horizontal, 28)
            .padding(.top, 40)       // 标题栏（红绿灯）的位置
            .padding(.bottom, 28)
        }
    }

    private var concealedBanner: some View {
        HStack(spacing: 10) {
            Image(systemName: "eye.slash.fill").foregroundStyle(DP.ink2).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text("桌宠都藏起来了").font(DP.headline).foregroundStyle(DP.ink)
                Text("藏着的时候它们不动、不说话，也饿得很慢").font(DP.caption).foregroundStyle(DP.ink3)
            }
            Spacer()
            Button { model.perform(.toggleConcealed) } label: {
                HStack(spacing: 6) {
                    Text("显示桌宠")
                    if let k = model.hideKeys { Text(k.joined()).opacity(0.7) }
                }
            }
            .dpButton(.secondary, size: .small)
        }
        .padding(DP.Space.m)
        .background(DP.ink.opacity(0.05), in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
    }
}

/// 卡片墙里的一张：头像、等级、名字、心情、两条属性；点卡片进详情
private struct DPPetCard: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    @ViewState private var hover = false
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        let stored = pet.status == .stored
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top) {
                DPAvatar(pet.head, size: 52, status: pet.status)
                    .grayscale(stored ? 0.8 : 0)
                    .opacity(stored ? 0.75 : 1)
                Spacer()
                DPChip("Lv \(pet.level)", symbol: "star.fill", tone: .accent)
                    .help("亲密等级：\(pet.bondTitle)")
                    .accessibilityRepresentation { Text("亲密等级 \(pet.level) 级，\(pet.bondTitle)") }
            }
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 6) {
                    Text(pet.name).font(DP.name).foregroundStyle(DP.ink).lineLimit(1)
                    if pet.status != .onDesk { DPStatusChip(pet.status).fixedSize() }
                }
                Text(pet.moodLine).font(DP.callout).foregroundStyle(DP.ink3).lineLimit(1)
            }
            DPStatBar(.hunger, value: pet.hunger, compact: true)
            DPStatBar(.affection, value: pet.affection, compact: true)
            HStack(spacing: 6) {
                primaryButton
                Spacer(minLength: 0)
                Button { model.open(pet.id) } label: {
                    HStack(spacing: 2) { Text("详情"); Image(systemName: "chevron.right").font(.system(size: 9, weight: .bold)).accessibilityHidden(true) }
                }
                .dpButton(.ghost, size: .small)
            }
            .padding(.top, 2)
        }
        .padding(DP.Space.m + 2)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(DP.surface, in: shape)
        .overlay { shape.strokeBorder(hover ? DP.accent.color(scheme).opacity(0.45) : DP.hairline.color(scheme), lineWidth: hover ? 1 : 0.5) }
        .dpShadow(hover ? 2 : 1)
        .offset(y: hover ? -1 : 0)
        .contentShape(shape)
        .onTapGesture { model.open(pet.id) }   // 读屏 / 键盘用卡片里的「详情」按钮
        .onHover { hover = $0 }
        .animation(.easeOut(duration: 0.15), value: hover)
        .contextMenu { DPPetMenuItems(model: model, pet: pet, showDetail: true) }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("\(pet.name)，\(pet.moodLine)")
    }

    @ViewBuilder private var primaryButton: some View {
        if pet.isDefault {
            Button { model.perform(.newPet) } label: { Text("换成朋友") }
                .dpButton(.secondary, size: .small)
                .help("上传一张朋友的照片，做一只属于你的桌宠")
        } else if pet.status == .stored {
            Button { model.perform(.putOnDesk(pet.id)) } label: { Text("放到桌面上") }
                .dpButton(.secondary, size: .small)
        } else {
            Button { model.perform(.putAway(pet.id)) } label: { Text("收起") }
                .dpButton(.secondary, size: .small)
                .disabled(!DPPetsModel.canPutAway(pet, in: model.pets))
                .help(DPPetsModel.canPutAway(pet, in: model.pets) ? "从桌面上拿走，在这里还能找到它" : "桌面上至少要留一只")
        }
    }
}

/// 卡片墙最后一张：新建一只
private struct NewPetCard: View {
    let action: () -> Void
    @ViewState private var hover = false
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
                Text("新建一只").font(DP.headline).foregroundStyle(DP.ink)
                Text("上传一张朋友的照片").font(DP.caption).foregroundStyle(DP.ink3)
            }
            .frame(maxWidth: .infinity, minHeight: 208)
            .background(DP.ink.color(scheme).opacity(hover ? 0.05 : 0.025), in: shape)
            .overlay {
                shape.strokeBorder(hover ? DP.accent.color(scheme).opacity(0.6) : DP.ink3.color(scheme).opacity(0.45),
                                   style: StrokeStyle(lineWidth: 1.2, dash: [5, 4]))
            }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .onHover { hover = $0 }
        .animation(.easeOut(duration: 0.15), value: hover)
    }
}

/// 右键一只（卡片、详情页的全身照）的菜单：和菜单栏面板头像的右键一致
private struct DPPetMenuItems: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    var showDetail = false

    var body: some View {
        Text(pet.name)
        if showDetail { Button("详情") { model.open(pet.id) } }
        if pet.status == .stored {
            Button("放到桌面上") { model.perform(.putOnDesk(pet.id)) }
        } else if !pet.isDefault {
            Button("收起（从桌面拿走）") { model.perform(.putAway(pet.id)) }
                .disabled(!DPPetsModel.canPutAway(pet, in: model.pets))
        }
        Divider()
        DPStyleMenu(current: pet.style) { model.perform(.setStyle(pet.id, $0)) }
        if !pet.isDefault {
            DPOutfitMenu(pet: pet) { model.perform(.setOutfit(pet.id, $0)) }
            Divider()
            Button("分享…") { model.startShare(pet.id) }
            Divider()
            Button("删除「\(pet.name)」…", role: .destructive) { model.perform(.delete(pet.id)) }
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
                    Label("全部桌宠", systemImage: "chevron.left")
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
                        if !pet.isDefault { dressUp }
                    }
                    .frame(width: 236)

                    VStack(alignment: .leading, spacing: DP.Space.l + 2) {
                        identity
                        bond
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
            // 上面是纸面，往下渐渐有一点暖色，像站在地上
            shape.fill(LinearGradient(colors: [DP.amber.color(scheme).opacity(0), DP.amber.color(scheme).opacity(scheme == .dark ? 0.10 : 0.12)],
                                      startPoint: .top, endPoint: .bottom))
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
            if pet.status != .onDesk { DPStatusChip(pet.status).padding(10) }
        }
        .contextMenu { DPPetMenuItems(model: model, pet: pet) }
    }

    private var outfits: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("造型").font(DP.caption).foregroundStyle(DP.ink3)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) {
                ForEach(BodyCatalog.all) { t in
                    OutfitTile(title: t.name, image: model.portrait(pet.id, t.id), selected: pet.style == t.id) {
                        model.perform(.setStyle(pet.id, t.id))
                    }
                }
            }
            if pet.canEditCutout {
                Button { model.perform(.editCutout(pet.id)) } label: { Label("调整抠图…", systemImage: "scissors") }
                    .dpButton(.ghost, size: .small)
                    .padding(.leading, -8)
                    .help("擦掉抠多的背景、补回抠少的头发，重新框头")
            }
        }
    }

    /// 装扮：帽子 / 眼镜 / 脖子上的，每样一排小按钮，第一个是「不戴」
    private var dressUp: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("装扮").font(DP.caption).foregroundStyle(DP.ink3)
            DressRow(title: "帽子", all: HatKind.allCases, current: pet.outfit.hat, name: \.name) {
                var o = pet.outfit; o.hat = $0; model.perform(.setOutfit(pet.id, o))
            }
            DressRow(title: "眼镜", all: GlassesKind.allCases, current: pet.outfit.glasses, name: \.name,
                     disabledHint: pet.canWearGlasses ? nil : "照片上没找到眼睛，戴不上眼镜") {
                var o = pet.outfit; o.glasses = $0; model.perform(.setOutfit(pet.id, o))
            }
            DressRow(title: "脖子", all: NeckKind.allCases, current: pet.outfit.neck, name: \.name) {
                var o = pet.outfit; o.neck = $0; model.perform(.setOutfit(pet.id, o))
            }
        }
    }

    // MARK: 右边

    private var identity: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: 8) {
                if editing {
                    TextField("名字", text: $draft)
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
                    Button("好") { commitName() }.dpButton(.primary, size: .small)
                } else {
                    Text(pet.name).font(DP.display).foregroundStyle(DP.ink).lineLimit(1)
                        .onTapGesture(count: 2) { startEditing() }
                    if !pet.isDefault {
                        DPIconButton("pencil", help: "改名", size: 26) { startEditing() }
                        Spacer(minLength: 8)
                        Button { model.startShare(pet.id) } label: { Label("分享…", systemImage: "square.and.arrow.up") }
                            .dpButton(.secondary, size: .small)
                            .help("存成 .deskpet 文件发给朋友")
                    }
                }
            }
            Text(pet.isDefault ? "还没有上传照片时陪着你的团子" : pet.moodLine)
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
                if let d = pet.dayCount() { DPChip("认识第 \(d) 天", symbol: "calendar") }
                if !pet.isDefault { PersonalityMenu(model: model, pet: pet) }
            }
            VStack(alignment: .leading, spacing: 10) {
                DPStatBar(.hunger, value: pet.hunger)
                DPStatBar(.affection, value: pet.affection)
            }
            .frame(maxWidth: 360)
            Text(bondHint).font(DP.caption).foregroundStyle(DP.ink3)
        }
    }

    private var bondHint: String {
        guard let n = DPBond.toNext(pet.affection) else { return "已经是最高等级「\(DPBond.title(DPBond.maxLevel))」啦" }
        return "再亲近 \(n) 点升到 Lv \(pet.level + 1)「\(DPBond.title(pet.level + 1))」· 摸摸头、喂它吃东西都会涨"
    }

    @ViewBuilder private var actions: some View {
        switch DPMenuModel.body(for: pet, concealed: model.concealed) {
        case .concealed:
            HStack(spacing: 10) {
                Button { model.perform(.toggleConcealed) } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "eye").accessibilityHidden(true)
                        Text("显示桌宠")
                        if let k = model.hideKeys { Text(k.joined()).opacity(0.7) }
                    }
                }
                .dpButton(.primary)
                Text("现在全部藏起来了").font(DP.caption).foregroundStyle(DP.ink3)
            }
        case .stored:
            HStack(spacing: 10) {
                Button { model.perform(.putOnDesk(pet.id)) } label: { Label("放到桌面上", systemImage: "arrow.down.to.line") }
                    .dpButton(.primary)
                Text("它会从屏幕上方掉下来").font(DP.caption).foregroundStyle(DP.ink3)
            }
        case .actions(let sleeping):
            LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                DPActionTile("投喂", symbol: "fork.knife", tint: DP.amber) { model.perform(.feed(pet.id)) }
                DPActionTile(sleeping ? "叫醒" : "哄睡", symbol: sleeping ? "sun.max.fill" : "moon.fill", tint: DP.ink2) {
                    model.perform(.toggleSleep(pet.id))
                }
                DPActionTile("叫回来", symbol: "arrow.down.to.line", tint: DP.accentText) { model.perform(.recall(pet.id)) }
                if pet.isDefault {
                    DPActionTile("换成朋友", symbol: "photo.badge.plus", tint: DP.sage) { model.perform(.newPet) }
                } else {
                    let can = DPPetsModel.canPutAway(pet, in: model.pets)
                    DPActionTile("收起", symbol: "archivebox", tint: DP.ink2) { model.perform(.putAway(pet.id)) }
                        .disabled(!can)
                        .opacity(can ? 1 : 0.45)
                        .help(can ? "从桌面上拿走，在这里还能找到它" : "桌面上至少要留一只")
                }
            }
            .frame(maxWidth: 360)
        }
    }

    private var record: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("小档案").font(DP.caption).foregroundStyle(DP.ink3)
            HStack(spacing: 0) {
                RecordItem(value: "\(pet.timesPetted)", unit: "次", label: "摸头")
                RecordItem(value: "\(pet.foodsEaten)", unit: "份", label: "吃零食")
                RecordItem(value: "\(pet.filesEaten)", unit: "个", label: "吃文件")
                RecordItem(value: pet.createdAt.map { Self.dateText($0) } ?? "—", unit: "", label: "来的那天")
            }
            .padding(.vertical, DP.Space.m)
            .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
            .frame(maxWidth: 420)
        }
    }

    static func dateText(_ d: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "zh_CN")
        // 不是今年的写成 2025.3.4：小档案一格放不下「2025年3月4日」
        f.dateFormat = Calendar.current.isDate(d, equalTo: Date(), toGranularity: .year) ? "M月d日" : "yyyy.M.d"
        return f.string(from: d)
    }

    @ViewBuilder private var footer: some View {
        if pet.isDefault {
            // 上面已经有「换成朋友」了，这里只说一句会发生什么
            Label("上传一张朋友的照片，团子就会把位置让给新朋友", systemImage: "info.circle")
                .font(DP.caption).foregroundStyle(DP.ink3)
        } else {
            Button { model.perform(.delete(pet.id)) } label: { Label("删除「\(pet.name)」…", systemImage: "trash") }
                .dpButton(.destructive, size: .small)
                .padding(.leading, -8)
                .help("照片和素材会移到废纸篓，可以找回")
        }
    }
}

/// 性格小标签，点开换性格
private struct PersonalityMenu: View {
    @ObservedObject var model: DPPetsModel
    let pet: DPPetInfo
    @ViewState private var hover = false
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
            .background(tint.opacity(hover ? 0.2 : 0.13), in: Capsule())
            .contentShape(Capsule())
        }
        .menuStyle(.button)
        .buttonStyle(.plain)
        .menuIndicator(.hidden)
        .fixedSize()
        .onHover { hover = $0 }
        .help("性格：\(pet.personality.blurb)。点一下可以换")
        .accessibilityLabel("性格：\(pet.personality.title)")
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
                DressChip(title: "不戴", selected: current == nil) { pick(nil) }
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
    @ViewState private var hover = false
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
                    shape.strokeBorder(selected ? DP.accent.color(scheme) : hover ? DP.ink3.color(scheme).opacity(0.6) : DP.hairline.color(scheme),
                                       lineWidth: selected ? 1.5 : hover ? 1 : 0.5)
                }
                .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .onHover { hover = $0 }
        .animation(.easeOut(duration: 0.15), value: hover)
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
    @ViewState private var hover = false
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
                shape.strokeBorder(selected ? DP.accent.color(scheme) : hover ? DP.ink3.color(scheme).opacity(0.6) : DP.hairline.color(scheme),
                                   lineWidth: selected ? 2 : hover ? 1 : 0.5)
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
        .onHover { hover = $0 }
        .animation(.easeOut(duration: 0.15), value: hover)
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
        window = Window(contentRect: NSRect(x: 0, y: 0, width: 760, height: 600),
                        styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                        backing: .buffered, defer: true)
        window.title = "我的桌宠"
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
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
            window.orderFrontRegardless()
        }
    }

    package func close() { window.close() }

    /// 自测用：窗口本身（截图、发按键事件、找菜单命令的目标）
    package var nsWindow: NSWindow { window }
}
