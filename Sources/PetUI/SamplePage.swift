import SwiftUI

/// 样板页和以后的页面用到的一只桌宠的信息（界面层不直接碰存储）
package struct DPPetInfo: Identifiable, Sendable {
    package let id: UUID
    package var name: String
    package var head: CGImage?
    package var hunger: Double
    package var affection: Double
    package var status: DPPetStatus

    package init(id: UUID = UUID(), name: String, head: CGImage?, hunger: Double, affection: Double, status: DPPetStatus) {
        self.id = id; self.name = name; self.head = head
        self.hunger = hunger; self.affection = affection; self.status = status
    }

    /// 一句话心情（和桌面上桌宠说话的口吻一致）
    package var moodLine: String {
        switch status {
        case .sleeping: return "呼呼大睡中"
        case .hidden: return "躲在菜单栏里"
        case .stored: return "在小窝里休息"
        case .onDesk: return hunger < 25 ? "肚子咕咕叫" : affection > 60 ? "黏着你不放" : "心情不错"
        }
    }
}

/// 1.0 视觉风格样板页：颜色、字体、组件，以及用这些组件拼出来的「菜单栏面板」「桌宠卡片」预览
package struct DesignSamplePage: View {
    package enum Appearance: Hashable { case system, light, dark }

    let pets: [DPPetInfo]
    /// 切换浅色 / 深色时通知窗口（窗口的外观变了，系统控件和玻璃才会一起变）
    let onAppearance: (Appearance) -> Void
    /// 切换玻璃效果时通知外面（换风格整页重建后还能保持原来的选择）
    let onFrosted: (Bool) -> Void
    let staticRender: Bool
    /// 有的话，顶部显示「主题」选择（切换后整页用新主题重建）
    let themeID: Binding<String>?

    @ViewState private var appearance: Appearance = .system
    @ViewState private var frosted = !DP.hasLiquidGlass
    @Environment(\.colorScheme) private var scheme

    /// staticRender = 离屏截图用：不画系统控件（离屏渲染画不出来），玻璃换成纸面
    package init(pets: [DPPetInfo], staticRender: Bool = false, appearance: Appearance = .system, frosted: Bool = false,
                 themeID: Binding<String>? = nil, onAppearance: @escaping (Appearance) -> Void = { _ in },
                 onFrosted: @escaping (Bool) -> Void = { _ in }) {
        self.pets = pets
        self.onFrosted = onFrosted
        self.themeID = themeID
        self.staticRender = staticRender
        self.onAppearance = onAppearance
        _appearance = ViewState(wrappedValue: appearance)
        _frosted = ViewState(wrappedValue: frosted || !DP.hasLiquidGlass)
    }

    private var glassMode: DPGlassMode { staticRender ? .flat : frosted ? .frosted : .automatic }

    package var body: some View {
        VStack(alignment: .leading, spacing: DP.Space.xl) {
            header
            HStack(alignment: .top, spacing: DP.Space.xl) {
                VStack(alignment: .leading, spacing: DP.Space.xl) {
                    colors
                    type
                }
                .frame(width: 250)
                VStack(alignment: .leading, spacing: DP.Space.xl) {
                    components
                }
                .frame(width: 300)
                VStack(alignment: .leading, spacing: DP.Space.xl) {
                    menuPanelPreview
                    petCardsPreview
                }
                .frame(width: 340)
            }
        }
        .padding(DP.Space.xxl)
        .background { Backdrop() }
        .fontDesign(DP.theme.bodyDesign)
        .environment(\.dpGlassMode, glassMode)
    }

    // MARK: 顶部

    private var header: some View {
        HStack(alignment: .bottom) {
            VStack(alignment: .leading, spacing: 6) {
                Text("界面样板 · \(DP.theme.name)").font(DP.display).foregroundStyle(DP.ink)
                (Text("\(DP.theme.summary)。菜单栏 ") + Text(Image(systemName: "pawprint.fill"))
                    + Text(" → 风格 里也能换，选了会一直记住。"))
                    .font(DP.body).foregroundStyle(DP.ink2)
            }
            Spacer(minLength: DP.Space.xl)
            if !staticRender {
                HStack(spacing: DP.Space.m) {
                    if let themeID {
                        Picker("主题", selection: themeID) {
                            ForEach(DPTheme.all) { Text($0.name).tag($0.id) }
                        }
                        .labelsHidden()
                        .frame(width: 90)
                    }
                    Picker("外观", selection: $appearance) {
                        Text("跟随系统").tag(Appearance.system)
                        Text("浅色").tag(Appearance.light)
                        Text("深色").tag(Appearance.dark)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .frame(width: 190)
                    .onChange(of: appearance) { _, v in onAppearance(v) }

                    Picker("玻璃", selection: $frosted) {
                        Text("液态玻璃").tag(false)
                        Text("旧系统效果").tag(true)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .frame(width: 170)
                    .disabled(!DP.hasLiquidGlass)
                    .onChange(of: frosted) { _, v in onFrosted(v) }
                    .help(DP.hasLiquidGlass ? "macOS 14–15 上会显示成磨砂玻璃" : "这台 Mac 的系统不支持液态玻璃，显示的是磨砂玻璃")
                }
            }
        }
    }

    // MARK: 颜色

    private var colors: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            DPSectionHeader("颜色", detail: "\(DP.theme.palette)，属性色每套风格都一样")
            LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                Swatch("纸面", "窗口背景", DP.canvas, outlined: true)
                Swatch("卡片", "卡片、面板", DP.surface, outlined: true)
                Swatch("墨色", "正文", DP.ink)
                Swatch("强调色", "主要操作", DP.accent)
                Swatch("琥珀", "饱食", DP.amber)
                Swatch("玫瑰", "亲密", DP.rose)
                Swatch("鼠尾草", "心情、在线", DP.sage)
                Swatch("砖红", "警告、删除", DP.brick)
            }
        }
    }

    // MARK: 字体

    private var type: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            DPSectionHeader("字体", detail: DP.theme.titleDesign == DP.theme.bodyDesign
                            ? "标题、正文都用\(DPTheme.label(DP.theme.titleDesign))"
                            : "标题用\(DPTheme.label(DP.theme.titleDesign))，正文和数字用\(DPTheme.label(DP.theme.bodyDesign))")
            DPCard {
                VStack(alignment: .leading, spacing: 10) {
                    TypeRow(spec: "大标题 26 · \(DPTheme.label(DP.theme.titleDesign, short: true))") { Text("我的桌宠").font(DP.display) }
                    TypeRow(spec: "标题 19 · \(DPTheme.label(DP.theme.titleDesign, short: true))") { Text("今天也很乖").font(DP.title) }
                    TypeRow(spec: "名字 14 · 粗") { Text("小明").font(DP.headline) }
                    TypeRow(spec: "正文 13") { Text("把照片变成会走会吃的小家伙").font(DP.body) }
                    TypeRow(spec: "说明 12") { Text("照片只在这台 Mac 上处理").font(DP.callout).foregroundStyle(DP.ink2) }
                    TypeRow(spec: "数值 · 等宽") { Text("72 · 38 · 100").font(DP.number) }
                }
            }
        }
    }

    // MARK: 组件

    @ViewState private var demoToggle1 = true
    @ViewState private var demoToggle2 = false

    private var components: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            DPSectionHeader("组件", detail: "每个页面都从这里拼")
            DPCard {
                VStack(alignment: .leading, spacing: DP.Space.l) {
                    Group {
                        groupLabel("按钮")
                        HStack(spacing: 8) {
                            Button("上传照片") {}.dpButton(.primary)
                            Button("稍后") {}.dpButton(.secondary)
                            Button("了解更多") {}.dpButton(.ghost)
                        }
                        HStack(spacing: 8) {
                            Button("投喂") {}.dpButton(.secondary, size: .small)
                            Button("删除…") {}.dpButton(.destructive, size: .small)
                            Button("不可用") {}.dpButton(.secondary, size: .small).disabled(true)
                        }
                    }
                    DPDivider()
                    Group {
                        groupLabel("状态标签")
                        HStack(spacing: 6) {
                            DPStatusChip(.onDesk)
                            DPStatusChip(.sleeping)
                            DPStatusChip(.hidden)
                        }
                        HStack(spacing: 6) {
                            DPChip("Lv 3", symbol: "star.fill", tone: .accent)
                            DPChip("饿了", symbol: "exclamationmark", tone: .bad)
                            DPChip("新", tone: .warn)
                        }
                    }
                    DPDivider()
                    Group {
                        groupLabel("属性条")
                        DPStatBar(.hunger, value: 72)
                        DPStatBar(.affection, value: 38)
                        DPStatBar(.hunger, value: 16)
                    }
                    DPDivider()
                    Group {
                        groupLabel("头像")
                        HStack(spacing: 14) {
                            DPAvatar(pets.first?.head, size: 56, status: .onDesk)
                            DPAvatar(pets.dropFirst().first?.head ?? pets.first?.head, size: 44, status: .sleeping)
                            DPAvatar(nil, size: 32)
                            Spacer()
                            DPIconButton("gearshape", help: "设置") {}
                            DPIconButton("plus", help: "新建") {}
                        }
                    }
                    DPDivider()
                    Group {
                        groupLabel("设置行")
                        VStack(spacing: 0) {
                            DPSettingRow("不用时自动躲到侧边", detail: "25 秒没理它就去边上待着", symbol: "rectangle.righthalf.inset.filled",
                                         tint: DP.accentText) {
                                toggle($demoToggle1)
                            }
                            DPDivider().padding(.leading, 40)
                            DPSettingRow("隐藏桌宠", detail: "任何时候都能按", symbol: "eye.slash", tint: DP.sage) {
                                DPKeyCaps(["⌃", "⌥", "P"])
                            }
                            DPDivider().padding(.leading, 40)
                            DPSettingRow("深夜催你睡觉", symbol: "moon.stars", tint: DP.amber) {
                                toggle($demoToggle2)
                            }
                        }
                    }
                }
            }
        }
    }

    @ViewBuilder private func toggle(_ b: Binding<Bool>) -> some View {
        if staticRender {
            // 离屏渲染画不出系统开关：画一个样子一样的
            Capsule().fill(b.wrappedValue ? DP.accent.color(scheme) : DP.ink.color(scheme).opacity(0.15))
                .frame(width: 32, height: 18)
                .overlay(alignment: b.wrappedValue ? .trailing : .leading) {
                    Circle().fill(.white).padding(2).shadow(color: .black.opacity(0.15), radius: 1, y: 0.5)
                }
        } else {
            DPToggle("开关", isOn: b)
        }
    }

    // MARK: 预览：菜单栏面板（1.1 会做成真的）

    private var menuPanelPreview: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            DPSectionHeader("预览 · 菜单栏面板", detail: "点菜单栏的小爪子弹出来的玻璃面板（1.1）")
            ZStack(alignment: .top) {
                DesktopScene()
                MenuPanelMock(pets: pets)
                    .padding(.top, 26)
                    .padding(.horizontal, 22)
            }
            .frame(height: 420)
            .clipShape(RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
        }
    }

    // MARK: 预览：桌宠卡片（1.2 会做成真的）

    private var petCardsPreview: some View {
        VStack(alignment: .leading, spacing: DP.Space.m) {
            DPSectionHeader("预览 · 我的桌宠", detail: "卡片墙里的一张（1.2）")
            HStack(alignment: .top, spacing: DP.Space.m) {
                ForEach(pets.prefix(2)) { PetCardMock(pet: $0) }
            }
        }
    }

    private func groupLabel(_ s: String) -> some View {
        Text(s).font(DP.caption).foregroundStyle(DP.ink3).textCase(.uppercase)
    }
}

// MARK: - 样板页里的小部件

private struct Swatch: View {
    let name: String
    let use: String
    let color: DPColor
    let outlined: Bool
    @Environment(\.colorScheme) private var scheme

    init(_ name: String, _ use: String, _ color: DPColor, outlined: Bool = false) {
        self.name = name; self.use = use; self.color = color; self.outlined = outlined
    }

    var body: some View {
        HStack(spacing: 8) {
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(color)
                .frame(width: 30, height: 30)
                .overlay { RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(DP.hairline, lineWidth: outlined ? 1 : 0.5) }
            VStack(alignment: .leading, spacing: 1) {
                Text(name).font(.system(size: 12, weight: .medium)).foregroundStyle(DP.ink)
                Text(use).font(.system(size: 10)).foregroundStyle(DP.ink3)
            }
            Spacer(minLength: 0)
        }
        .padding(7)
        .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
        .overlay { RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
    }
}

private struct TypeRow<Sample: View>: View {
    let spec: String
    let sample: Sample
    init(spec: String, @ViewBuilder sample: () -> Sample) {
        self.spec = spec
        self.sample = sample()
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 1) {
            sample.foregroundStyle(DP.ink).lineLimit(1)
            Text(spec).font(.system(size: 10)).foregroundStyle(DP.ink3)
        }
    }
}

/// 整页背景：纸面 + 两团很淡的暖色光，让玻璃有东西可以透
struct Backdrop: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        ZStack {
            Rectangle().fill(DP.canvas)
            Circle().fill(DP.accent.color(scheme).opacity(scheme == .dark ? 0.16 : 0.10))
                .frame(width: 520, height: 520).blur(radius: 120).offset(x: 380, y: -260)
            Circle().fill(DP.amber.color(scheme).opacity(scheme == .dark ? 0.10 : 0.10))
                .frame(width: 460, height: 460).blur(radius: 120).offset(x: -420, y: 300)
        }
    }
}

/// 一小块「桌面」：暖色渐变壁纸 + 几个模糊的窗口影子，菜单栏面板浮在上面
struct DesktopScene: View {
    @Environment(\.colorScheme) private var scheme
    var body: some View {
        let dark = scheme == .dark
        ZStack(alignment: .top) {
            LinearGradient(colors: dark ? [Color(hex: 0x3A2A22), Color(hex: 0x23303A)] : [Color(hex: 0xF2C79B), Color(hex: 0xE58F6E), Color(hex: 0x9FB7C9)],
                           startPoint: .topLeading, endPoint: .bottomTrailing)
            // 远处的几块「窗口」，让玻璃下面有形状可以透
            RoundedRectangle(cornerRadius: 10).fill(Color.white.opacity(dark ? 0.08 : 0.35))
                .frame(width: 170, height: 120).offset(x: -110, y: 150).rotationEffect(.degrees(-4))
            RoundedRectangle(cornerRadius: 10).fill(Color.white.opacity(dark ? 0.06 : 0.25))
                .frame(width: 140, height: 160).offset(x: 120, y: 210).rotationEffect(.degrees(5))
            Circle().fill(Color(hex: 0xFFE2A8).opacity(dark ? 0.15 : 0.55)).frame(width: 120).blur(radius: 8).offset(x: 110, y: 40)
            // 菜单栏
            HStack(spacing: 10) {
                Spacer()
                Image(systemName: "pawprint.fill").font(.system(size: 11))
                    .padding(.horizontal, 6).padding(.vertical, 1)
                    .background(Color.white.opacity(dark ? 0.15 : 0.35), in: RoundedRectangle(cornerRadius: 4))
                Image(systemName: "wifi").font(.system(size: 11))
                Text("周五 21:30").font(.system(size: 11, weight: .medium))
            }
            .foregroundStyle(dark ? Color.white.opacity(0.85) : Color.black.opacity(0.75))
            .padding(.horizontal, 12)
            .frame(height: 20)
            .background(dark ? Color.black.opacity(0.25) : Color.white.opacity(0.30))
        }
    }
}

/// 菜单栏面板的样子（1.1 会把它做成真的）
struct MenuPanelMock: View {
    let pets: [DPPetInfo]
    @ViewState private var selected = 0

    var body: some View {
        let pet = pets.indices.contains(selected) ? pets[selected] : pets.first
        VStack(alignment: .leading, spacing: 14) {
            if let pet {
                HStack(spacing: 10) {
                    DPAvatar(pet.head, size: 42, status: pet.status)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(pet.name).font(DP.headline).foregroundStyle(DP.ink)
                        Text(pet.moodLine).font(DP.callout).foregroundStyle(DP.ink2)
                    }
                    Spacer()
                    DPIconButton("gearshape", help: "设置", size: 26) {}
                }
                VStack(spacing: 10) {
                    DPStatBar(.hunger, value: pet.hunger)
                    DPStatBar(.affection, value: pet.affection)
                }
            }
            LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                DPActionTile("投喂", symbol: "fork.knife", tint: DP.amber)
                DPActionTile("哄睡", symbol: "moon.fill", tint: DP.ink2)
                DPActionTile("隐藏", symbol: "eye.slash", tint: DP.sage, keys: ["⌃", "⌥", "P"])
                DPActionTile("叫回来", symbol: "arrow.down.to.line", tint: DP.accentText)
            }
            DPDivider()
            HStack(spacing: 6) {
                ForEach(Array(pets.prefix(4).enumerated()), id: \.offset) { i, p in
                    Button { selected = i } label: {
                        DPAvatar(p.head, size: 26)
                            .overlay { Circle().strokeBorder(DP.accent, lineWidth: i == selected ? 2 : 0).padding(-2) }
                    }
                    .buttonStyle(DPPressStyle())
                    .help(p.name)
                }
                Spacer()
                Button("新建一只") {}.dpButton(.primary, size: .small)
            }
        }
        .padding(DP.Space.l)
        .frame(width: 290)
        .dpGlass(cornerRadius: DP.Radius.xl)
    }
}

/// 「我的桌宠」里的一张卡片（1.2 会做成真的）
struct PetCardMock: View {
    let pet: DPPetInfo
    var body: some View {
        DPCard(padding: DP.Space.m + 2) {
            VStack(alignment: .leading, spacing: 10) {
                HStack(alignment: .top) {
                    DPAvatar(pet.head, size: 52, status: pet.status)
                    Spacer()
                    DPChip("Lv \(1 + Int(pet.affection) / 20)", symbol: "star.fill", tone: .accent)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text(pet.name).font(DP.name).foregroundStyle(DP.ink)
                    Text(pet.moodLine).font(DP.callout).foregroundStyle(DP.ink3)
                }
                DPStatBar(.hunger, value: pet.hunger, compact: true)
                DPStatBar(.affection, value: pet.affection, compact: true)
                HStack(spacing: 6) {
                    Button(pet.status == .stored ? "放到桌面" : "收起") {}.dpButton(.secondary, size: .small)
                    Spacer(minLength: 0)
                    Button("详情") {}.dpButton(.ghost, size: .small)
                }
            }
        }
    }
}

// MARK: - 风格对比卡片

/// 一张紧凑的「风格卡片」：菜单栏面板 + 桌宠卡片 + 按钮、标签、设置行。几种主题各截一张并排比较
package struct StylePreviewCard: View {
    let pets: [DPPetInfo]
    @Environment(\.colorScheme) private var scheme

    package init(pets: [DPPetInfo]) { self.pets = pets }

    package var body: some View {
        HStack(alignment: .top, spacing: DP.Space.xl) {
            ZStack(alignment: .top) {
                DesktopScene()
                MenuPanelMock(pets: pets).padding(.top, 26).padding(.horizontal, 18)
            }
            .frame(width: 326, height: 438)
            .clipShape(RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }

            VStack(alignment: .leading, spacing: DP.Space.l) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(DP.theme.name).font(DP.display).foregroundStyle(DP.ink)
                    Text(DP.theme.summary).font(DP.callout).foregroundStyle(DP.ink2)
                }
                HStack(spacing: 8) {
                    Button("上传照片") {}.dpButton(.primary)
                    Button("稍后") {}.dpButton(.secondary)
                    Button("了解更多") {}.dpButton(.ghost)
                }
                HStack(spacing: 6) {
                    DPStatusChip(.onDesk)
                    DPChip("Lv 3", symbol: "star.fill", tone: .accent)
                    DPChip("饿了", symbol: "exclamationmark", tone: .bad)
                }
                if let pet = pets.first { PetCardMock(pet: pet).frame(width: 200) }
                DPCard(padding: DP.Space.m) {
                    DPSettingRow("不用时自动躲到侧边", symbol: "rectangle.righthalf.inset.filled") {
                        Capsule().fill(DP.accent.color(scheme))
                            .frame(width: 32, height: 18)
                            .overlay(alignment: .trailing) {
                                Circle().fill(.white).padding(2).shadow(color: .black.opacity(0.15), radius: 1, y: 0.5)
                            }
                    }
                }
            }
            .frame(width: 290, alignment: .leading)
        }
        .padding(DP.Space.xl)
        .background { Backdrop() }
        .fontDesign(DP.theme.bodyDesign)
    }
}
