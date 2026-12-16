import AppKit
import Combine
import SwiftUI
import PetCore

// MARK: - 数据

/// 界面里（菜单栏面板、我的桌宠）能对桌宠做的事。界面只负责「用户想干什么」，真正去做由 App 处理
package enum DPPetAction: Equatable {
    case feed(UUID)
    case toggleSleep(UUID)
    case recall(UUID)
    case putOnDesk(UUID)
    case putAway(UUID)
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
    package func update(pets: [DPPetInfo], concealed: Bool) {
        self.pets = pets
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

/// 点菜单栏 🐾 弹出来的玻璃面板：选中那只的头像、属性、快捷按钮；底部切换桌宠、新建一只
package struct DPMenuPanel: View {
    @ObservedObject var model: DPMenuModel
    static let width: CGFloat = 340
    static let inset: CGFloat = 18

    package init(model: DPMenuModel) { self.model = model }

    package var body: some View {
        let pet = model.selected
        VStack(alignment: .leading, spacing: 14) {
            header(pet)
            if let pet {
                // 低饱食时多一个本地化的警示标签，给它完整一行。
                let low = DPStat.hunger.low.map { pet.hunger < $0 } ?? false
                let layout = low ? AnyLayout(VStackLayout(spacing: 8)) : AnyLayout(HStackLayout(spacing: 16))
                layout {
                    DPStatBar(.hunger, value: pet.hunger, compact: true)
                    DPStatBar(.affection, value: pet.affection, compact: true)
                }
            }
            content(pet)
            if let p = model.pomodoro {
                DPPomodoroCard(info: p) { model.perform(.pomodoro($0)) }
                    .padding(10)
                    .background(DP.accentSoft, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            }
            DPDivider()
            footer
        }
        .padding(Self.inset)
        .frame(width: Self.width)
        .dpGlass(cornerRadius: 25, sticker: true)
    }

    // MARK: 顶部：选中的那只

    private func header(_ pet: DPPetInfo?) -> some View {
        HStack(spacing: 10) {
            // 点头像、名字：去「我的桌宠」看这只的详情
            HStack(spacing: 10) {
                DPAvatar(pet?.head, size: 50, status: pet?.status)
                VStack(alignment: .leading, spacing: 3) {
                    Text(pet?.name ?? Tr.s("panel.header.noPet"))
                        .font(DP.titleFont(18, .semibold)).foregroundStyle(DP.ink).lineLimit(1)
                    if let pet, pet.status != .onDesk {
                        DPStatusChip(pet.status).fixedSize()
                    } else {
                        Text(pet?.moodLine ?? Tr.s("panel.header.noPet.detail"))
                            .font(DP.callout).foregroundStyle(DP.ink2).lineLimit(2)
                    }
                }
            }
            .contentShape(Rectangle())
            .onTapGesture { if let pet { model.perform(.showPets(pet.id)) } }
            .help(pet.map { Tr.s("panel.header.help", ["名字": $0.name]) } ?? "")
            // 读屏：头像 + 名字 + 心情读成一句，能当按钮按
            .accessibilityElement(children: .combine)
            .accessibilityAddTraits(pet == nil ? [] : .isButton)
            .accessibilityHint(pet == nil ? "" : Tr.s("panel.header.a11yHint"))
            .accessibilityAction { if let pet { model.perform(.showPets(pet.id)) } }
            Spacer(minLength: 4)
            DPIconButton("square.grid.2x2", help: Tr.s("panel.header.pets"), size: 28) { model.perform(.showPets(nil)) }
            DPIconButton("gearshape", help: Tr.s("panel.header.settings"), size: 28) { model.perform(.settings) }
        }
    }

    // MARK: 中间：能做的事

    @ViewBuilder private func content(_ pet: DPPetInfo?) -> some View {
        switch DPMenuModel.body(for: pet, concealed: model.concealed) {
        case .stored:
            VStack(alignment: .leading, spacing: 8) {
                Button { if let pet { model.perform(.putOnDesk(pet.id)) } } label: {
                    Label(Tr.s("panel.stored.putOnDesk"), systemImage: "arrow.down.to.line").frame(maxWidth: .infinity)
                }
                .dpButton(.primary)
                Text(Tr.s("panel.stored.hint")).font(DP.caption).foregroundStyle(DP.ink3)
            }
        case .concealed, .actions:
            // 全部隐藏时按钮照样摆着，只是灰掉（不整块换掉）；显示 / 隐藏在下面那一行
            if let pet {
                DPPetActionGrid(pet: pet, pets: model.pets, disabled: model.concealed, panel: true, perform: model.perform)
                DPDivider()
                DPFollowRow(pet: pet, follower: model.followerName, disabled: model.concealed, perform: model.perform)
            }
        }
        if !model.pets.isEmpty {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(Tr.s("panel.showHide.title")).font(DP.text(13, .semibold)).foregroundStyle(DP.ink)
                    Text(model.concealed ? Tr.s("panel.showHide.detail.hidden") : Tr.s("panel.showHide.detail.shown"))
                        .font(DP.caption).foregroundStyle(DP.ink2).lineLimit(2).fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 4)
                DPShowHideSwitch(concealed: model.concealed, keys: model.hideKeys) { model.perform(.toggleConcealed) }
            }
        }
    }

    // MARK: 底部：所有桌宠 + 新建

    private var footer: some View {
        HStack(spacing: 8) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    ForEach(model.pets) { p in avatarButton(p) }
                }
                .padding(3)   // 给选中的圈留地方
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Button { model.perform(.newPet) } label: { Label(Tr.s("panel.footer.new"), systemImage: "plus") }
                .dpButton(.secondary, size: .small)
                .fixedSize()
        }
    }

    private func avatarButton(_ p: DPPetInfo) -> some View {
        let selected = p.id == model.selectedID
        return Button { model.select(p.id) } label: {
            DPAvatar(p.head, size: 32)
                .grayscale(p.status == .stored ? 0.9 : 0)          // 收起来的：灰掉，一眼能看出不在桌面上
                .opacity(p.status == .stored ? 0.6 : 1)
                .overlay { Circle().strokeBorder(DP.accent, lineWidth: selected ? 2 : 0).padding(-3) }
        }
        .buttonStyle(DPPressStyle())
        .help(p.status == .stored ? Tr.s("panel.avatar.stored.help", ["名字": p.name]) : p.name)
        .accessibilityLabel(p.status == .stored ? Tr.s("panel.avatar.stored.a11y", ["名字": p.name]) : p.name)
        .accessibilityAddTraits(selected ? .isSelected : [])
        .contextMenu { avatarMenu(p) }
    }

    @ViewBuilder private func avatarMenu(_ p: DPPetInfo) -> some View {
        Text(p.name)
        Button(Tr.s("panel.menu.detail")) { model.perform(.showPets(p.id)) }
        if p.status == .stored {
            Button(Tr.s("panel.menu.putOnDesk")) { model.perform(.putOnDesk(p.id)) }
        } else if !p.isDefault {
            Button(Tr.s("panel.menu.putAway")) { model.perform(.putAway(p.id)) }
                .disabled(model.onDeskCount <= 1)
        }
        if p.status != .stored {
            Divider()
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
/// 菜单栏面板和详情页共用，两边一样；全部隐藏时也摆着，只是灰掉
package struct DPPetActionGrid: View {
    let pet: DPPetInfo
    let pets: [DPPetInfo]
    let disabled: Bool
    let perform: (DPPetAction) -> Void

    private let panel: Bool

    package init(pet: DPPetInfo, pets: [DPPetInfo], disabled: Bool, panel: Bool = false, perform: @escaping (DPPetAction) -> Void) {
        self.panel = panel
        self.pet = pet; self.pets = pets; self.disabled = disabled; self.perform = perform
    }

    package var body: some View {
        let sleeping = pet.status == .sleeping
        let following = pet.status == .following
        let labels = [Tr.s("panel.action.feed"), sleeping ? Tr.s("panel.action.wake") : Tr.s("panel.action.sleep"),
                      Tr.s("panel.action.recall"), pet.isDefault ? Tr.s("panel.action.replace") : Tr.s("panel.action.putAway")]
        let columns = panel ? Self.columnCount(labels: labels, width: DPMenuPanel.width - 2 * DPMenuPanel.inset) : 2
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: columns), spacing: 8) {
            tile(labels[0], symbol: "fork.knife", tint: DP.amber) { perform(.feed(pet.id)) }
            tile(labels[1], symbol: sleeping ? "sun.max.fill" : "moon.fill", tint: panel ? DPColor(0x855BB9, 0xCEACFF) : DP.ink2) {
                perform(.toggleSleep(pet.id))
            }
            .disabled(following)
            .opacity(following && !disabled ? 0.45 : 1)
            .help(following ? Tr.s("panel.action.sleep.help.following") : sleeping ? Tr.s("panel.action.wake.help") : Tr.s("panel.action.sleep.help"))
            tile(labels[2], symbol: "arrow.down.to.line", tint: DP.accentText) { perform(.recall(pet.id)) }
                .disabled(following)
                .opacity(following && !disabled ? 0.45 : 1)
                .help(following ? Tr.s("panel.action.recall.help.following") : Tr.s("panel.action.recall.help"))
            if pet.isDefault {
                tile(labels[3], symbol: "photo.badge.plus", tint: DP.sage) { perform(.newPet) }
                    .help(Tr.s("panel.action.replace.help"))
            } else {
                let can = DPPetsModel.canPutAway(pet, in: pets)
                tile(labels[3], symbol: "archivebox", tint: panel ? DP.sage : DP.ink2) { perform(.putAway(pet.id)) }
                    .disabled(!can)
                    .opacity(can || disabled ? 1 : 0.45)
                    .help(can ? Tr.s("panel.action.putAway.help") : Tr.s("panel.action.putAway.lastOne"))
            }
        }
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
        .help(disabled ? Tr.s("panel.action.concealed.help") : "")
    }

    static func columnCount(labels: [String], width: CGFloat) -> Int {
        let font = DPFonts.nsFont(12, .semibold, design: DP.theme.bodyDesign)
        let widest = labels.map { ceil(($0 as NSString).size(withAttributes: [.font: font]).width) }.max() ?? 0
        return 4 * (widest + 8) + 3 * 8 <= width ? 4 : 2
    }

    @ViewBuilder private func tile(_ title: String, symbol: String, tint: DPColor,
                                   action: @escaping () -> Void) -> some View {
        if panel {
            DPStickerTile(title: title, symbol: symbol, tint: tint, action: action)
        } else {
            DPActionTile(title, symbol: symbol, tint: tint, action: action)
        }
    }
}

private struct DPStickerTile: View {
    let title: String
    let symbol: String
    let tint: DPColor
    let action: () -> Void
    @ViewState private var hover = false
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: 17, style: .continuous)
        Button(action: action) {
            VStack(spacing: 7) {
                Image(systemName: symbol).font(.system(size: 18, weight: .medium))
                    .foregroundStyle(tint).accessibilityHidden(true)
                Text(title).font(DP.text(12, .semibold)).foregroundStyle(DP.ink)
                    .multilineTextAlignment(.center).fixedSize(horizontal: false, vertical: true)
            }
            .padding(.horizontal, 4)
            .frame(maxWidth: .infinity, minHeight: 68)
            .background {
                shape.fill(DP.raised)
                shape.fill(tint.opacity(scheme == .dark ? 0.22 : 0.16))
            }
            .overlay { shape.strokeBorder(hover ? tint.opacity(0.65) : DP.hairline, lineWidth: hover ? 1.5 : 0.5) }
            .contentShape(shape)
        }
        .buttonStyle(DPPressStyle())
        .onHover { hover = $0 }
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
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.isMovable = false
        let host = NSHostingView(rootView: DPMenuPanel(model: model)
            .shadow(color: .black.opacity(0.22), radius: 16, y: 8)
            .padding(Self.pad)          // 给阴影留地方（透明的地方点击会穿过去）
            .dpThemedRoot())
        host.sizingOptions = [.intrinsicContentSize]   // 只要它报自己多大；窗口大小由这里自己摆
        panel.contentView = host
        panel.onEscape = { [weak self] in self?.close() }
        // 内容变了（换了一只、藏起来了）面板高度跟着变
        watch = model.objectWillChange.sink { [weak self] _ in
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.fitHeight() } }
        }
    }

    /// 在菜单栏图标下面弹出来
    /// focus = false：只显示，不变成接收键盘的窗口（数据副本测试用）
    package func show(below button: NSStatusBarButton, focus: Bool = true) {
        guard let bw = button.window, let screen = bw.screen ?? NSScreen.main else { return }
        let b = bw.convertToScreen(button.convert(button.bounds, to: nil))
        position(under: b, on: screen)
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

    private func startMonitors(statusButton: NSWindow) {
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
