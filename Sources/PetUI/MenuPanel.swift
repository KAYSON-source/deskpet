import AppKit
import Combine
import SwiftUI
import PetCore

// MARK: - 数据

/// 界面里（菜单栏面板、我的桌宠）能对桌宠做的事。界面只负责「用户想干什么」，真正去做由 App 处理
package enum DPPetAction: Equatable {
    case feed(UUID)
    case chat(UUID)
    case toggleSleep(UUID)
    case recall(UUID)
    case recallAt(UUID, RecallTarget)
    case detailRecall(UUID, RecallTarget)
    case applyDesk(Set<UUID>)
    case undoDesk
    case putOnDesk(UUID)
    case putAway(UUID)
    case showOnly(UUID)
    case setVisibilityPaused(Bool)
    /// 让这只当鼠标跟班（nil = 不要跟班，原来那只回桌面）
    case setFollower(UUID?)
    /// 换造型（身体模板）
    case setStyle(UUID, PetStyle)
    case delete(UUID)
    /// 改名（已经去掉首尾空格、检查过长度，见 `DPPetsModel.cleanName`）
    case rename(UUID, String)
    /// 打开「我的桌宠」；带 id 就直接进那只的详情
    case showPets(UUID?)
    /// 隐藏 / 显示全部桌宠（⌃⌥P）
    case toggleConcealed
    case newPet
    /// 换性格
    case setPersonality(UUID, PetPersonality)
    /// 重新修图（打开修图向导）
    case editCutout(UUID)
    /// 换装扮（帽子、眼镜、脖子上的）
    case setOutfit(UUID, Outfit)
    /// 改人设（口头禅、称呼、说话风格……）
    case setPersona(UUID, PetPersona)
    /// 让桌面上的它按人设说一句（试听口头禅、称呼）
    case tryPersona(UUID)
    /// 齿轮：打开设置页
    case settings
    /// 番茄钟：开始 / 暂停 / 继续 / 跳过 / 结束
    case pomodoro(DPPomodoroCommand)
    /// 分享一只：打开「我的桌宠」里的分享卡片
    case share(UUID)
    /// 存成桌宠包（App 弹存盘面板）
    case savePack(UUID, note: String, persona: Bool)
    /// 导入：App 弹选文件面板
    case importPack
    /// 导入这个文件（拖进来的、双击打开的）：读出来，弹确认卡片
    case importFile(URL)
    /// 确认导入（consented = 勾了「照片里的人同意」；没勾 App 不导入）
    case confirmImport(UUID, consented: Bool)
    /// 在访达中显示
    case revealFile(URL)
}

/// 菜单栏面板的状态。App 打开面板时、面板开着时定时把最新的桌宠信息填进来
@MainActor package final class DPMenuModel: ObservableObject {
    @Published package private(set) var pets: [DPPetInfo] = []
    @Published package private(set) var concealed = false
    @Published package private(set) var selectedID: UUID?
    @Published package var draft: Set<UUID>?
    @Published package var canUndoDesk = false

    var visibleIDs: Set<UUID> {
        concealed ? [] : Set(pets.filter { $0.status != .stored }.map(\.id))
    }

    package func manage() {
        draft = visibleIDs
    }

    package func mark(_ id: UUID, visible: Bool) {
        guard pets.contains(where: { $0.id == id }) else { return }
        if visible { draft?.insert(id) } else { draft?.remove(id) }
    }

    package func applyDraft() {
        guard let ids = draft else { return }
        draft = nil
        perform(.applyDesk(ids))
    }

    /// 番茄钟（联动里关掉了就是 nil，面板上不显示）
    @Published package var pomodoro: DPPomodoroInfo?
    /// 隐藏的快捷键（注册失败就是 nil，面板上不显示）
    package var hideKeys: [String]?
    /// 用户点了什么
    package var perform: (DPPetAction) -> Void

    package init(hideKeys: [String]? = ["⌃", "⌥", "P"], perform: @escaping (DPPetAction) -> Void = { _ in }) {
        self.hideKeys = hideKeys
        self.perform = perform
    }

    /// 填入最新状态。选中的那只还在就继续选它，不在了（被删掉了）就选桌面上的第一只
    package func update(pets: [DPPetInfo], concealed: Bool, keepOrder: Bool = false) {
        if draft != nil && (self.concealed != concealed || Set(self.pets.map(\.id)) != Set(pets.map(\.id))
            || Set(self.pets.filter { $0.status != .stored }.map(\.id)) != Set(pets.filter { $0.status != .stored }.map(\.id))) {
            draft = nil
        }
        // 收起或放回会改变桌面排序。面板开着时，保留原来的头像位置。
        if keepOrder {
            let byID = Dictionary(pets.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            let previous = Set(self.pets.map(\.id))
            self.pets = self.pets.compactMap { byID[$0.id] } + pets.filter { !previous.contains($0.id) }
        } else {
            self.pets = pets
        }
        self.concealed = concealed
        selectedID = Self.pick(selectedID, in: pets)
    }

    package func select(_ id: UUID) {
        if pets.contains(where: { $0.id == id }) { selectedID = id }
    }

    package var selected: DPPetInfo? { pets.first { $0.id == selectedID } }

    /// 桌面上有几只（最后一只不能收起）
    package var onDeskCount: Int { pets.filter { $0.status.isOnDesk || $0.status == .hidden }.count }
    /// 现在当跟班的那只的名字（没有就是 nil）
    package var followerName: String? { pets.first { $0.status == .following }?.name }

    /// 样板页、风格预览用：放几只示例桌宠，按钮点了什么都不做
    package static func preview(_ pets: [DPPetInfo]) -> DPMenuModel {
        let m = DPMenuModel()
        m.update(pets: pets, concealed: false)
        return m
    }

    nonisolated package static func pick(_ current: UUID?, in pets: [DPPetInfo]) -> UUID? {
        if let current, pets.contains(where: { $0.id == current }) { return current }
        return (pets.first { $0.status.isOnDesk || $0.status == .hidden } ?? pets.first)?.id
    }

    /// 选中的这只下面显示什么
    package enum Body: Equatable {
        /// 全部隐藏了：按钮灰掉，切回「显示」才能用
        case concealed
        /// 收起来了：一个「放到桌面上」
        case stored
        /// 在桌面上：四个快捷按钮
        case actions(sleeping: Bool)
    }

    nonisolated package static func body(for pet: DPPetInfo?, concealed: Bool) -> Body {
        if concealed && pet?.status != .stored { return .concealed }
        guard let pet else { return .concealed }
        if pet.status == .stored { return .stored }
        return .actions(sleeping: pet.status == .sleeping)
    }
}

// MARK: - 界面

extension DPMenuModel {
    nonisolated package static func position(fraction: CGFloat, primary: Bool, walking: Bool) -> String {
        let label: String
        if fraction < 1.0 / 3 {
            label = primary ? Tr.s("panel.sticker.mainLeft") : Tr.s("panel.sticker.otherLeft")
        } else if fraction > 2.0 / 3 {
            label = primary ? Tr.s("panel.sticker.mainRight") : Tr.s("panel.sticker.otherRight")
        } else {
            label = primary ? Tr.s("panel.sticker.mainCenter") : Tr.s("panel.sticker.otherCenter")
        }
        return walking ? Tr.s("panel.sticker.walking", ["位置": label]) : label
    }

    // 三只常驻，第四格在只有四只时直接放头像。切换后保持选中项可见。
    var visiblePets: [DPPetInfo] {
        guard pets.count > 4 else { return pets }
        var first = Array(pets.prefix(3))
        if let selected, !first.contains(where: { $0.id == selected.id }) { first[2] = selected }
        return first
    }

    var morePets: [DPPetInfo] {
        let shown = Set(visiblePets.map(\.id))
        return pets.filter { !shown.contains($0.id) }
    }
}

package struct DPMenuPanel: View {
    @ObservedObject var model: DPMenuModel
    static let width: CGFloat = 352
    static let inset: CGFloat = 20
    package init(model: DPMenuModel) { self.model = model }

    package var body: some View {
        VStack(spacing: 10) {
            if let draft = model.draft {
                DeskManager(model: model, checked: draft)
            } else {
                overview
                if model.canUndoDesk {
                    DeskUndoBar { model.perform(.undoDesk) }
                }
            }
        }
        .padding(.horizontal, Self.inset)
        .padding(.top, 21).padding(.bottom, 20)
        .frame(width: Self.width)
        .foregroundStyle(StickerPalette.ink)
        .background { PanelWash() }
        .dpGlass(cornerRadius: 25, sticker: true)
        .overlay {
            RoundedRectangle(cornerRadius: 25, style: .continuous)
                .strokeBorder(.linearGradient(colors: [.white.opacity(0.8), .white.opacity(0.25)],
                                              startPoint: .topLeading, endPoint: .bottomTrailing), lineWidth: 1)
                .allowsHitTesting(false)
        }
    }

    private var overview: some View {
        let pet = model.selected
        return VStack(alignment: .leading, spacing: 18) {
            header(pet)
            if let pet {
                let low = DPStat.hunger.low.map { pet.hunger < $0 } ?? false
                let layout = low ? AnyLayout(VStackLayout(spacing: 8)) : AnyLayout(HStackLayout(spacing: 18))
                layout {
                    StickerStat(stat: .hunger, value: pet.hunger, food: true)
                    StickerStat(stat: .affection, value: pet.affection, food: false)
                }
                if model.concealed || pet.status == .stored {
                    HStack(spacing: 8) {
                        if !model.concealed {
                            visibilityButton(Tr.s("panel.stored.putOnDesk"), "plus", .putOnDesk(pet.id))
                                .help(Tr.s("panel.stored.hint"))
                        }
                        visibilityButton(Tr.s("panel.visibility.only"), "person.crop.circle", .showOnly(pet.id))
                    }
                } else {
                    VStack(alignment: .leading, spacing: 7) {
                        StickerActions(pet: pet, concealed: false, perform: model.perform)
                        if pet.status == .following {
                            Text(Tr.s("panel.manage.followHint"))
                                .font(DP.caption).foregroundStyle(StickerPalette.muted)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }
                VStack(spacing: 0) {
                    DPDivider().padding(.bottom, 10)
                    if !model.concealed && pet.status != .stored {
                        let following = pet.status == .following
                        StickerChoice(symbol: .pointer, label: Tr.s("panel.sticker.single"),
                                      first: Tr.s("panel.sticker.desk"), second: Tr.s("panel.sticker.follow"),
                                      secondSelected: following) {
                            model.perform(.setFollower(following ? nil : pet.id))
                        }
                        .help(following ? Tr.s("ui.followRow.on") : model.followerName.map {
                            Tr.s("ui.followRow.other", ["名字": $0])
                        } ?? Tr.s("ui.followRow.off"))
                    }
                    if !model.concealed && DPPetsModel.canPutAway(pet, in: model.pets) {
                        HStack(spacing: 8) {
                            visibilityButton(Tr.s("panel.visibility.away"), "eye.slash", .putAway(pet.id))
                            visibilityButton(Tr.s("panel.visibility.only"), "person.crop.circle", .showOnly(pet.id))
                        }.padding(.vertical, 4)
                    }
                    HStack(spacing: 6) {
                        Button { model.manage() } label: {
                            HStack(spacing: 5) {
                                Label(Tr.s("panel.visibility.count", ["数量": String(model.concealed ? 0 : model.onDeskCount),
                                                                     "总数": String(model.pets.count)]),
                                      systemImage: "checklist")
                                Image(systemName: "chevron.right").font(.system(size: 10))
                            }.font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                             .frame(minHeight: 32).contentShape(Rectangle())
                        }.buttonStyle(DPPressStyle(radius: 9))
                        .accessibilityHint(Tr.s("panel.manage.title"))
                        .help(Tr.s("panel.manage.title") + " · " + (model.concealed ? Tr.s("panel.showHide.detail.hidden") : Tr.s("panel.showHide.detail.shown")))
                        Spacer(minLength: 0)
                        Button { model.perform(.setVisibilityPaused(!model.concealed)) } label: {
                            Text(model.concealed
                                 ? Tr.s("panel.visibility.restore", ["数量": String(model.onDeskCount)])
                                 : Tr.s("panel.visibility.pause"))
                                .font(DP.text(13, .semibold)).foregroundStyle(model.concealed ? StickerPalette.key : StickerPalette.muted)
                                .padding(.horizontal, 10).frame(minHeight: 32).contentShape(Rectangle())
                        }
                        .buttonStyle(DPPressStyle(radius: 9))
                        .help(Tr.s("panel.visibility.hint") + (model.hideKeys.map { " · " + $0.joined() } ?? ""))
                        .accessibilityHint(Tr.s("panel.showHide.title"))
                    }.frame(minHeight: 45)
                    .accessibilityElement(children: .contain)
                    .accessibilityLabel(Tr.s("panel.sticker.all"))
                    if let p = model.pomodoro {
                        DPPomodoroCard(info: p) { model.perform(.pomodoro($0)) }
                            .padding(.horizontal, 12).frame(minHeight: 55)
                            .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 18))
                            .padding(.top, 8)
                    }
                }
            }
            footer
        }
    }

    private func header(_ pet: DPPetInfo?) -> some View {
        HStack(spacing: 8) {
            Button { if let pet { model.perform(.showPets(pet.id)) } } label: {
                HStack(spacing: 10) {
                    StickerAvatar(pet: pet, size: 55)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(pet?.name ?? Tr.s("panel.header.noPet"))
                            .font(DP.titleFont(22, .bold)).lineLimit(1)
                        Text(pet?.panelLocation ?? pet?.moodLine ?? Tr.s("panel.header.noPet.detail"))
                            .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.muted)
                            .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                    }
                }.contentShape(Rectangle())
            }
            .buttonStyle(DPPressStyle())
            .disabled(pet == nil)
            .contextMenu { if let pet { avatarMenu(pet) } }
            .help(pet.map { Tr.s("panel.header.help", ["名字": $0.name]) } ?? "")
            .accessibilityHint(pet == nil ? "" : Tr.s("panel.header.a11yHint"))
            Spacer(minLength: 0)
            tool("square.grid.2x2", Tr.s("panel.header.pets"), .showPets(nil))
            tool("gearshape", Tr.s("panel.header.settings"), .settings)
        }.frame(minHeight: 57)
    }

    private func tool(_ symbol: String, _ title: String, _ action: DPPetAction) -> some View {
        Button { model.perform(action) } label: {
            Image(systemName: symbol).font(.system(size: 17, weight: .medium))
                .frame(width: 28, height: 32).foregroundStyle(StickerPalette.muted).contentShape(Rectangle())
        }.buttonStyle(DPPressStyle(radius: 9)).help(title).accessibilityLabel(title)
    }

    private var footer: some View {
        HStack(spacing: 10) {
            ForEach(model.visiblePets) { p in avatarButton(p) }
            let more = model.morePets
            if !more.isEmpty {
                Button { model.manage() } label: {
                    Text("+\(more.count)").font(DP.text(12, .semibold)).minimumScaleFactor(0.7)
                        .frame(width: 34, height: 34)
                }.buttonStyle(.plain)
                .background(StickerPalette.avatar, in: Circle())
                .dpFeedback(radius: 100)
                .accessibilityLabel(Tr.s("panel.sticker.more", ["数量": "\(more.count)"]))
            }
            Spacer(minLength: 0)
            Button { model.perform(.newPet) } label: {
                HStack(spacing: 5) {
                    Image(systemName: "plus")
                    Text(Tr.s("panel.footer.new"))
                }
                .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                .padding(.horizontal, 10).frame(height: 34)
                .background(StickerPalette.soft, in: Capsule())
            }.buttonStyle(DPPressStyle(radius: 100)).fixedSize()
        }
    }

    private func visibilityButton(_ title: String, _ icon: String, _ action: DPPetAction) -> some View {
        Button { model.perform(action) } label: {
            Label(title, systemImage: icon)
                .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                .frame(maxWidth: .infinity, minHeight: 36)
                .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 11))
                .contentShape(Rectangle())
        }.buttonStyle(DPPressStyle(radius: 11))
    }

    private func avatarButton(_ p: DPPetInfo) -> some View {
        let selected = p.id == model.selectedID
        return Button { model.select(p.id) } label: {
            StickerAvatar(pet: p, size: 34)
                .grayscale(p.status == .stored ? 0.9 : 0)          // 收起来的：灰掉，一眼能看出不在桌面上
                .opacity(p.status == .stored ? 0.6 : 1)
                .overlay { Circle().strokeBorder(StickerPalette.key, lineWidth: selected ? 2 : 0).padding(-3) }
        }
        .buttonStyle(DPPressStyle(radius: 100))
        .help(p.status == .stored ? Tr.s("panel.avatar.stored.help", ["名字": p.name]) : p.name)
        .accessibilityLabel(p.status == .stored ? Tr.s("panel.avatar.stored.a11y", ["名字": p.name]) : p.name)
        .accessibilityAddTraits(selected ? .isSelected : [])
        .contextMenu { avatarMenu(p) }
    }

    @ViewBuilder private func avatarMenu(_ p: DPPetInfo) -> some View {
        Text(p.name)
        Button(Tr.s("panel.menu.detail")) { model.perform(.showPets(p.id)) }
        if model.concealed || model.onDeskCount > 1 || p.status == .stored {
            Button(Tr.s("panel.visibility.only")) { model.perform(.showOnly(p.id)) }
        }
        if p.status == .stored {
            if !model.concealed {
                Button(Tr.s("panel.menu.putOnDesk")) { model.perform(.putOnDesk(p.id)) }
            }
        } else if p.isDefault {
            Button(Tr.s("panel.action.replace")) { model.perform(.newPet) }
        } else {
            Button(Tr.s("panel.menu.putAway")) { model.perform(.putAway(p.id)) }
                .disabled(model.onDeskCount <= 1)
        }
        if p.status != .stored {
            Divider()
            if !model.concealed && p.status != .following {
                Menu(Tr.s("panel.sticker.find")) {
                    RecallOptions { model.perform(.recallAt(p.id, $0)) }
                }
            }
            DPStyleMenu(current: p.style) { model.perform(.setStyle(p.id, $0)) }
        }
        if !p.isDefault {
            Divider()
            Button(Tr.s("panel.menu.delete", ["名字": p.name]), role: .destructive) { model.perform(.delete(p.id)) }
        }
    }
}

// MARK: - 一只的快捷按钮

/// 一只桌宠的四个快捷按钮：投喂、哄睡 / 叫醒、叫回来、收起（默认团子是「换成朋友」）。
/// 详情页保留原有操作，菜单栏面板使用 StickerActions。
package struct DPPetActionGrid: View {
    let pet: DPPetInfo
    let pets: [DPPetInfo]
    let disabled: Bool
    let perform: (DPPetAction) -> Void

    package init(pet: DPPetInfo, pets: [DPPetInfo], disabled: Bool, perform: @escaping (DPPetAction) -> Void) {
        self.pet = pet; self.pets = pets; self.disabled = disabled; self.perform = perform
    }

    package var body: some View {
        ViewThatFits(in: .horizontal) {
            grid(columns: 4).frame(minWidth: 356)
            grid(columns: 2)
        }
    }

    private func grid(columns: Int) -> some View {
        let sleeping = pet.status == .sleeping
        let following = pet.status == .following
        return LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: columns), spacing: 8) {
            DPActionTile(Tr.s("panel.action.feed"), symbol: "fork.knife", tint: DPColor(0x99531D, 0xFFCE8E)) { perform(.feed(pet.id)) }
            DPActionTile(sleeping ? Tr.s("panel.action.wake") : Tr.s("panel.action.sleep"), symbol: sleeping ? "sun.max.fill" : "moon.fill", tint: DPColor(0x70509F, 0xD8BEFF)) {
                perform(.toggleSleep(pet.id))
            }
            .disabled(following)
            .opacity(following && !disabled ? 0.45 : 1)
            .help(following ? Tr.s("panel.action.sleep.help.following") : sleeping ? Tr.s("panel.action.wake.help") : Tr.s("panel.action.sleep.help"))
            DPActionTile(Tr.s("panel.action.recall"), symbol: "mappin.and.ellipse", tint: DPColor(0x327255, 0xA1E4BF)) { perform(.detailRecall(pet.id, .current)) }
                .contextMenu {
                    if !following && !disabled { RecallOptions { perform(.detailRecall(pet.id, $0)) } }
                }
                .overlay(alignment: .topTrailing) {
                    if !following && !disabled {
                        Menu {
                            RecallOptions { perform(.detailRecall(pet.id, $0)) }
                        } label: {
                            Image(systemName: "chevron.down").font(.system(size: 10, weight: .bold))
                                .frame(width: 24, height: 24).contentShape(Rectangle())
                        }
                        .menuStyle(.borderlessButton).menuIndicator(.hidden)
                        .frame(width: 24, height: 24).padding(3)
                        .accessibilityLabel(Tr.s("panel.recall.help"))
                    }
                }
                .disabled(following)
                .opacity(following && !disabled ? 0.45 : 1)
                .help(following ? Tr.s("panel.action.recall.help.following") : Tr.s("panel.action.recall.help"))
            if pet.isDefault {
                DPActionTile(Tr.s("panel.action.replace"), symbol: "photo.badge.plus", tint: DP.sage) { perform(.newPet) }
                    .help(Tr.s("panel.action.replace.help"))
            } else {
                let can = DPPetsModel.canPutAway(pet, in: pets)
                DPActionTile(Tr.s("panel.action.putAway"), symbol: "archivebox", tint: StickerPalette.key) { perform(.putAway(pet.id)) }
                    .disabled(!can)
                    .opacity(can || disabled ? 1 : 0.45)
                    .help(can ? Tr.s("panel.action.putAway.help") : Tr.s("panel.action.putAway.lastOne"))
            }
        }
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
        .help(disabled ? Tr.s("panel.action.concealed.help") : "")
    }
}

// MARK: - 窗口

/// 面板的窗口：挂在菜单栏图标下面；点别的地方、按 Esc、再点一次图标都会收起
@MainActor package final class DPMenuPanelWindow {
    /// 面板四周留给阴影的透明边
    static let pad: CGFloat = 22
    private let panel: Panel
    private var monitors: [Any] = []
    private var watch: AnyCancellable?
    package var isShown: Bool { panel.isVisible }
    package var frame: NSRect { panel.frame }
    package var displayID: CGDirectDisplayID? { panel.screen?.tuftyDisplayID }
    /// 自测只截这个窗口用
    package var windowNumber: Int { panel.windowNumber }
    /// 自测用：面板自己画一张（屏幕锁着、显示器睡着也能画）
    package func render() -> NSBitmapImageRep? {
        guard let v = panel.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return nil }
        v.cacheDisplay(in: v.bounds, to: rep)
        return rep
    }
    private var autoClosedAt = Date.distantPast
    /// 刚因为「点了别处」收起来（不到 0.4 秒）。点菜单栏图标时会先触发这个，
    /// 图标自己的点击紧跟着到：这时应该保持收起，而不是又打开
    package var justAutoClosed: Bool { Date().timeIntervalSince(autoClosedAt) < 0.4 }
    /// 收起来了（App 用来停掉定时刷新）
    package var onClose: (() -> Void)?

    private final class Panel: NSPanel {
        var onEscape: (() -> Void)?
        override var canBecomeKey: Bool { true }
        override func cancelOperation(_ sender: Any?) { onEscape?() }
    }

    package init(model: DPMenuModel) {
        panel = Panel(contentRect: NSRect(x: 0, y: 0, width: DPMenuPanel.width, height: 400),
                      styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false   // 系统的窗口阴影是按整个矩形算的，圆角外面会露出一圈直角边；阴影由面板自己画
        panel.level = .popUpMenu
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient, .ignoresCycle]
        panel.acceptsMouseMovedEvents = true
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.isMovable = false
        let host = NSHostingView(rootView: DPMenuPanel(model: model)
            .shadow(color: .black.opacity(0.22), radius: 16, y: 8)
            .padding(Self.pad)          // 给阴影留地方（透明的地方点击会穿过去）
            .dpThemedRoot())
        host.sizingOptions = [.intrinsicContentSize]   // 只要它报自己多大；窗口大小由这里自己摆
        panel.contentView = host
        panel.onEscape = { [weak self, weak model] in
            if model?.draft != nil { model?.draft = nil } else { self?.close() }
        }
        // 内容变了（换了一只、藏起来了）面板高度跟着变
        watch = model.objectWillChange.sink { [weak self] _ in
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.fitHeight() } }
        }
    }

    /// 在菜单栏图标下面弹出来
    /// focus = false：只显示，不变成接收键盘的窗口（数据副本测试用）
    package func show(below button: NSStatusBarButton?, focus: Bool = true) {
        let bw = button?.window
        if let button, let bw, bw.isVisible, let screen = bw.screen, screen.frame.intersects(bw.frame) {
            position(under: bw.convertToScreen(button.convert(button.bounds, to: nil)), on: screen)
        } else if let screen = NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? NSScreen.main {
            // 菜单栏被系统隐藏、图标被挤出或尚未挂载时，面板仍能独立打开。
            let area = screen.visibleFrame
            position(under: NSRect(x: area.midX, y: area.maxY, width: 0, height: 0), on: screen)
        } else { return }
        if PetStore.offscreenTest {
            panel.alphaValue = 0
            panel.ignoresMouseEvents = true
            panel.orderFrontRegardless()
            return
        }
        panel.alphaValue = 0
        if focus { panel.makeKeyAndOrderFront(nil) } else { panel.orderFrontRegardless() }
        NSAnimationContext.runAnimationGroup { c in
            c.duration = 0.12
            panel.animator().alphaValue = 1
        }
        startMonitors(statusButton: bw)
    }

    package func close() {
        guard panel.isVisible else { return }
        stopMonitors()
        panel.orderOut(nil)
        onClose?()
    }

    /// 面板里内容变了（换了一只、藏起来了……）高度会变：顶边贴着菜单栏不动
    package func fitHeight() {
        guard panel.isVisible, let host = panel.contentView else { return }
        host.layoutSubtreeIfNeeded()
        let h = host.fittingSize.height
        var f = panel.frame
        guard abs(f.height - h) > 0.5 else { return }
        f.origin.y += f.height - h
        f.size.height = h
        panel.setFrame(f, display: true)
    }

    private func position(under b: NSRect, on screen: NSScreen) {
        panel.contentView?.layoutSubtreeIfNeeded()
        var size = panel.contentView?.fittingSize ?? .zero
        if size.width < 10 || size.height < 10 { size = NSSize(width: DPMenuPanel.width + 2 * Self.pad, height: 400) }
        let vf = screen.visibleFrame
        let p = Self.pad
        // 面板本身（不算阴影边）：在图标正下方，离菜单栏 6 点，左右不出屏幕
        var x = b.midX - (size.width - 2 * p) / 2
        x = min(max(x, vf.minX + 8), vf.maxX - (size.width - 2 * p) - 8)
        let top = min(b.minY - 6, vf.maxY - 4)
        panel.setFrame(NSRect(x: x - p, y: top + p - size.height, width: size.width, height: size.height), display: true)
    }

    private func startMonitors(statusButton: NSWindow?) {
        stopMonitors()
        // 点了别的 App / 桌面：收起
        if let m = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown], handler: { [weak self] _ in
            MainActor.assumeIsolated {
                self?.autoClosedAt = Date()
                self?.close()
            }
        }) { monitors.append(m) }
        // 点了自己 App 里别的窗口（桌宠、样板页）：收起。点菜单栏图标由 App 自己处理（开关）
        if let m = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown], handler: { [weak self] e in
            MainActor.assumeIsolated {
                guard let self, e.window !== self.panel, e.window !== statusButton else { return }
                self.autoClosedAt = Date()
                self.close()
            }
            return e
        }) { monitors.append(m) }
    }

    private func stopMonitors() {
        for m in monitors { NSEvent.removeMonitor(m) }
        monitors.removeAll()
    }
}

/// 右键菜单里的「造型」子菜单：每种身体模板一项，现在用的打勾
/// 右键菜单里的「装扮」：帽子 / 眼镜 / 脖子上的，各一个子菜单
struct DPOutfitMenu: View {
    let pet: DPPetInfo
    let pick: (Outfit) -> Void

    var body: some View {
        Menu(Tr.s("panel.outfit.title", ["装扮": pet.outfit.summary])) {
            slot(Tr.s("panel.outfit.hat"), HatKind.allCases, pet.outfit.hat, \.name) { var o = pet.outfit; o.hat = $0; pick(o) }
            slot(Tr.s("panel.outfit.glasses"), GlassesKind.allCases, pet.outfit.glasses, \.name) { var o = pet.outfit; o.glasses = $0; pick(o) }
                .disabled(!pet.canWearGlasses)
            slot(Tr.s("panel.outfit.neck"), NeckKind.allCases, pet.outfit.neck, \.name) { var o = pet.outfit; o.neck = $0; pick(o) }
            if !pet.outfit.isEmpty {
                Divider()
                Button(Tr.s("panel.outfit.removeAll")) { pick(Outfit()) }
            }
        }
    }

    private func slot<T: Hashable>(_ title: String, _ all: [T], _ current: T?, _ name: KeyPath<T, String>,
                                   _ set: @escaping (T?) -> Void) -> some View {
        Menu(Tr.s("panel.outfit.slot", ["部位": title, "款式": current.map { $0[keyPath: name] } ?? Tr.s("panel.outfit.none")])) {
            Button { set(nil) } label: { Text(Tr.s("panel.outfit.none") + (current == nil ? "  ✓" : "")) }
            ForEach(all, id: \.self) { k in
                Button { set(k) } label: { Text(k[keyPath: name] + (k == current ? "  ✓" : "")) }
            }
        }
    }
}

struct DPStyleMenu: View {
    let current: PetStyle
    let pick: (PetStyle) -> Void

    var body: some View {
        Menu(Tr.s("panel.style.title", ["造型": current.template.name])) {
            ForEach(BodyCatalog.all) { t in
                Button { pick(t.id) } label: { Text(t.name + (t.id == current ? "  ✓" : "")) }
            }
        }
    }
}
