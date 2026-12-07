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
    static let width: CGFloat = 300

    package init(model: DPMenuModel) { self.model = model }

    package var body: some View {
        let pet = model.selected
        VStack(alignment: .leading, spacing: 14) {
            header(pet)
            if let pet {
                VStack(spacing: 10) {
                    DPStatBar(.hunger, value: pet.hunger)
                    DPStatBar(.affection, value: pet.affection)
                }
            }
            content(pet)
            if let p = model.pomodoro {
                DPDivider()
                DPPomodoroCard(info: p) { model.perform(.pomodoro($0)) }
            }
            DPDivider()
            footer
        }
        .padding(DP.Space.l)
        .frame(width: Self.width)
        .dpGlass(cornerRadius: DP.Radius.xl)
    }

    // MARK: 顶部：选中的那只

    private func header(_ pet: DPPetInfo?) -> some View {
        HStack(spacing: 10) {
            // 点头像、名字：去「我的桌宠」看这只的详情
            HStack(spacing: 10) {
                DPAvatar(pet?.head, size: 44, status: pet?.status)
                VStack(alignment: .leading, spacing: 3) {
                    HStack(spacing: 6) {
                        Text(pet?.name ?? "还没有桌宠").font(DP.name).foregroundStyle(DP.ink).lineLimit(1)
                        // 状态标签永远完整显示，名字太长就让名字省略
                        if let pet, pet.status != .onDesk { DPStatusChip(pet.status).fixedSize() }
                    }
                    Text(pet?.moodLine ?? "上传一张朋友的照片吧").font(DP.callout).foregroundStyle(DP.ink2).lineLimit(1)
                }
            }
            .contentShape(Rectangle())
            .onTapGesture { if let pet { model.perform(.showPets(pet.id)) } }
            .help(pet.map { "查看「\($0.name)」的详情" } ?? "")
            // 读屏：头像 + 名字 + 心情读成一句，能当按钮按
            .accessibilityElement(children: .combine)
            .accessibilityAddTraits(pet == nil ? [] : .isButton)
            .accessibilityHint(pet == nil ? "" : "打开详情")
            .accessibilityAction { if let pet { model.perform(.showPets(pet.id)) } }
            Spacer(minLength: 4)
            DPIconButton("square.grid.2x2", help: "我的桌宠", size: 28) { model.perform(.showPets(nil)) }
            DPIconButton("gearshape", help: "设置（⌘,）：风格、大小、提醒、快捷键…", size: 28) { model.perform(.settings) }
        }
    }

    // MARK: 中间：能做的事

    @ViewBuilder private func content(_ pet: DPPetInfo?) -> some View {
        switch DPMenuModel.body(for: pet, concealed: model.concealed) {
        case .stored:
            VStack(alignment: .leading, spacing: 8) {
                Button { if let pet { model.perform(.putOnDesk(pet.id)) } } label: {
                    Label("放到桌面上", systemImage: "arrow.down.to.line").frame(maxWidth: .infinity)
                }
                .dpButton(.primary)
                Text("它会从屏幕上方掉下来，和桌面上的一起玩").font(DP.caption).foregroundStyle(DP.ink3)
            }
        case .concealed, .actions:
            // 全部隐藏时按钮照样摆着，只是灰掉（不整块换掉）；显示 / 隐藏在下面那一行
            if let pet {
                DPPetActionGrid(pet: pet, pets: model.pets, disabled: model.concealed, perform: model.perform)
                DPFollowRow(pet: pet, follower: model.followerName, disabled: model.concealed, perform: model.perform)
            }
        }
        if !model.pets.isEmpty {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("全部桌宠").font(DP.text(12, .medium)).foregroundStyle(DP.ink)
                    Text(model.concealed ? "隐藏中，不动也不说话" : "在桌面上陪着你")
                        .font(DP.caption).foregroundStyle(DP.ink3).lineLimit(1)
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
            Button { model.perform(.newPet) } label: { Label("新建一只", systemImage: "plus") }
                .dpButton(.primary, size: .small)
                .fixedSize()
        }
    }

    private func avatarButton(_ p: DPPetInfo) -> some View {
        let selected = p.id == model.selectedID
        return Button { model.select(p.id) } label: {
            DPAvatar(p.head, size: 28)
                .grayscale(p.status == .stored ? 0.9 : 0)          // 收起来的：灰掉，一眼能看出不在桌面上
                .opacity(p.status == .stored ? 0.6 : 1)
                .overlay { Circle().strokeBorder(DP.accent, lineWidth: selected ? 2 : 0).padding(-3) }
        }
        .buttonStyle(DPPressStyle())
        .help(p.status == .stored ? "\(p.name)（收起来了）" : p.name)
        .accessibilityLabel(p.status == .stored ? "\(p.name)，收起来了" : p.name)
        .accessibilityAddTraits(selected ? .isSelected : [])
        .contextMenu { avatarMenu(p) }
    }

    @ViewBuilder private func avatarMenu(_ p: DPPetInfo) -> some View {
        Text(p.name)
        Button("详情…") { model.perform(.showPets(p.id)) }
        if p.status == .stored {
            Button("放到桌面上") { model.perform(.putOnDesk(p.id)) }
        } else if !p.isDefault {
            Button("收起（从桌面拿走）") { model.perform(.putAway(p.id)) }
                .disabled(model.onDeskCount <= 1)
        }
        if p.status != .stored {
            Divider()
            DPStyleMenu(current: p.style) { model.perform(.setStyle(p.id, $0)) }
        }
        if !p.isDefault {
            Divider()
            Button("删除「\(p.name)」…", role: .destructive) { model.perform(.delete(p.id)) }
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

    package init(pet: DPPetInfo, pets: [DPPetInfo], disabled: Bool, perform: @escaping (DPPetAction) -> Void) {
        self.pet = pet; self.pets = pets; self.disabled = disabled; self.perform = perform
    }

    package var body: some View {
        let sleeping = pet.status == .sleeping
        let following = pet.status == .following
        LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
            DPActionTile("投喂", symbol: "fork.knife", tint: DP.amber) { perform(.feed(pet.id)) }
            DPActionTile(sleeping ? "叫醒" : "哄睡", symbol: sleeping ? "sun.max.fill" : "moon.fill", tint: DP.ink2) {
                perform(.toggleSleep(pet.id))
            }
            .disabled(following)
            .opacity(following && !disabled ? 0.45 : 1)
            .help(following ? "它在跟着鼠标，鼠标停久了自己会睡" : sleeping ? "它在睡觉，点一下叫醒" : "哄它睡一会儿")
            DPActionTile("叫回来", symbol: "arrow.down.to.line", tint: DP.accentText) { perform(.recall(pet.id)) }
                .disabled(following)
                .opacity(following && !disabled ? 0.45 : 1)
                .help(following ? "它在跟着鼠标；下面切回「在桌面」就回来了" : "回到屏幕中间（找不到它的时候用）")
            if pet.isDefault {
                DPActionTile("换成朋友", symbol: "photo.badge.plus", tint: DP.sage) { perform(.newPet) }
                    .help("上传一张朋友的照片，团子把位置让给新朋友")
            } else {
                let can = DPPetsModel.canPutAway(pet, in: pets)
                DPActionTile("收起", symbol: "archivebox", tint: DP.ink2) { perform(.putAway(pet.id)) }
                    .disabled(!can)
                    .opacity(can || disabled ? 1 : 0.45)
                    .help(can ? "从桌面上拿走，在「我的桌宠」里还能找到它" : "桌面上至少要留一只")
            }
        }
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
        .help(disabled ? "全部桌宠隐藏中，切回「显示」才能用" : "")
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
        Menu("装扮：\(pet.outfit.summary)") {
            slot("帽子", HatKind.allCases, pet.outfit.hat, \.name) { var o = pet.outfit; o.hat = $0; pick(o) }
            slot("眼镜", GlassesKind.allCases, pet.outfit.glasses, \.name) { var o = pet.outfit; o.glasses = $0; pick(o) }
                .disabled(!pet.canWearGlasses)
            slot("脖子", NeckKind.allCases, pet.outfit.neck, \.name) { var o = pet.outfit; o.neck = $0; pick(o) }
            if !pet.outfit.isEmpty {
                Divider()
                Button("全部摘掉") { pick(Outfit()) }
            }
        }
    }

    private func slot<T: Hashable>(_ title: String, _ all: [T], _ current: T?, _ name: KeyPath<T, String>,
                                   _ set: @escaping (T?) -> Void) -> some View {
        Menu("\(title)：\(current.map { $0[keyPath: name] } ?? "不戴")") {
            Button { set(nil) } label: { Text("不戴" + (current == nil ? "  ✓" : "")) }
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
        Menu("造型：\(current.template.name)") {
            ForEach(BodyCatalog.all) { t in
                Button { pick(t.id) } label: { Text(t.name + (t.id == current ? "  ✓" : "")) }
            }
        }
    }
}
