import SwiftUI
import PetCore

// MARK: - 按钮

/// 按钮的种类：一个页面里通常只有一个 primary
package enum DPButtonKind: Sendable {
    /// 主要操作（陶土橙实心）
    case primary
    /// 次要操作（浅色实心 + 细描边）
    case secondary
    /// 文字按钮（没有底色，鼠标移上去才出现淡淡的底）
    case ghost
    /// 删除等危险操作（砖红色字）
    case destructive
}

package enum DPButtonSize: Sendable { case small, regular, large }

package struct DPButtonStyle: ButtonStyle {
    let kind: DPButtonKind
    let size: DPButtonSize

    package init(_ kind: DPButtonKind = .secondary, size: DPButtonSize = .regular) {
        self.kind = kind
        self.size = size
    }

    package func makeBody(configuration: Configuration) -> some View {
        DPButtonBody(configuration: configuration, kind: kind, size: size)
    }
}

private struct DPButtonBody: View {
    let configuration: ButtonStyleConfiguration
    let kind: DPButtonKind
    let size: DPButtonSize
    @ViewState private var hover = false
    @Environment(\.isEnabled) private var enabled
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let pressed = configuration.isPressed
        configuration.label
            .font(DP.text(size == .small ? 12 : 13, .semibold))
            .lineLimit(1)
            .foregroundStyle(foreground)
            .padding(.horizontal, size == .small ? 10 : size == .large ? 20 : 14)
            .frame(minHeight: size == .small ? 24 : size == .large ? 36 : 30)
            .background { background(pressed: pressed) }
            .contentShape(Capsule())
            .scaleEffect(pressed ? 0.97 : 1)
            .opacity(enabled ? 1 : 0.45)
            .animation(.spring(response: 0.25, dampingFraction: 0.7), value: pressed)
            .animation(.easeOut(duration: 0.15), value: hover)
            .onHover { hover = $0 }
    }

    private var foreground: Color {
        switch kind {
        case .primary: return DP.onAccent.color(scheme)
        case .secondary: return DP.ink.color(scheme)
        case .ghost: return DP.accentText.color(scheme)
        case .destructive: return DP.brick.color(scheme)
        }
    }

    @ViewBuilder private func background(pressed: Bool) -> some View {
        let shape = Capsule(style: .continuous)
        switch kind {
        case .primary:
            shape.fill(pressed ? DP.accentPressed.color(scheme) : DP.accent.color(scheme))
                .overlay { shape.fill(Color.white.opacity(hover && !pressed ? 0.08 : 0)) }
                .shadow(color: DP.accent.color(scheme).opacity(0.28), radius: hover ? 6 : 3, y: 2)
        case .secondary:
            shape.fill(DP.raised.color(scheme))
                .overlay { shape.fill(DP.ink.color(scheme).opacity(pressed ? 0.08 : hover ? 0.04 : 0)) }
                .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
                .shadow(color: .black.opacity(scheme == .dark ? 0.2 : 0.05), radius: 1.5, y: 1)
        case .ghost, .destructive:
            shape.fill(foreground.opacity(pressed ? 0.16 : hover ? 0.09 : 0))
        }
    }
}

extension View {
    package func dpButton(_ kind: DPButtonKind = .secondary, size: DPButtonSize = .regular) -> some View {
        buttonStyle(DPButtonStyle(kind, size: size))
    }
}

/// 圆形图标按钮（浮在内容上的，比如面板右上角的「设置」）。液态玻璃系统上是可以按压的玻璃
package struct DPIconButton: View {
    let symbol: String
    let help: String
    let size: CGFloat
    let action: () -> Void
    @ViewState private var hover = false

    package init(_ symbol: String, help: String, size: CGFloat = 28, action: @escaping () -> Void) {
        self.symbol = symbol
        self.help = help
        self.size = size
        self.action = action
    }

    package var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: size * 0.43, weight: .semibold))
                .foregroundStyle(hover ? DP.ink : DP.ink2)
                .frame(width: size, height: size)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .dpGlass(in: Circle(), interactive: true)
        .onHover { hover = $0 }
        .help(help)
        .accessibilityLabel(help)
    }
}

// MARK: - 卡片

/// 实心卡片：纸面底色 + 细描边 + 柔和阴影
package struct DPCard<Content: View>: View {
    let padding: CGFloat
    let content: Content

    package init(padding: CGFloat = DP.Space.l, @ViewBuilder content: () -> Content) {
        self.padding = padding
        self.content = content()
    }

    package var body: some View {
        let shape = RoundedRectangle(cornerRadius: DP.Radius.l, style: .continuous)
        content
            .padding(padding)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(DP.surface, in: shape)
            .overlay { shape.strokeBorder(DP.hairline, lineWidth: 0.5) }
            .dpShadow(1)
    }
}

/// 玻璃面板：浮在桌面 / 内容上面的一块（菜单栏面板、浮层）
package struct DPGlassPanel<Content: View>: View {
    let padding: CGFloat
    let content: Content

    package init(padding: CGFloat = DP.Space.l, @ViewBuilder content: () -> Content) {
        self.padding = padding
        self.content = content()
    }

    package var body: some View {
        content
            .padding(padding)
            .dpGlass(cornerRadius: DP.Radius.xl)
    }
}

// MARK: - 属性条

/// 一种属性（饱食、亲密……）：图标、名字、颜色、低于多少算「不好」
package struct DPStat: Sendable {
    package let name: String
    package let symbol: String
    package let tint: DPColor
    /// 低于这个值就变成警告色并显示 lowText
    package let low: Double?
    package let lowText: String?

    package init(name: String, symbol: String, tint: DPColor, low: Double? = nil, lowText: String? = nil) {
        self.name = name; self.symbol = symbol; self.tint = tint; self.low = low; self.lowText = lowText
    }

    package static let hunger = DPStat(name: Tr.s("ui.stat.hunger.name"), symbol: "fork.knife", tint: DP.amber, low: 25, lowText: Tr.s("ui.stat.hunger.low"))
    package static let affection = DPStat(name: Tr.s("ui.stat.affection.name"), symbol: "heart.fill", tint: DP.rose)
    package static let mood = DPStat(name: Tr.s("ui.stat.mood.name"), symbol: "face.smiling", tint: DP.sage, low: 25, lowText: Tr.s("ui.stat.mood.low"))
}

/// 属性条：图标 + 名字 …… 数值，下面一根圆头进度条
package struct DPStatBar: View {
    let stat: DPStat
    let value: Double          // 0...100
    let compact: Bool
    @Environment(\.colorScheme) private var scheme

    package init(_ stat: DPStat, value: Double, compact: Bool = false) {
        self.stat = stat
        self.value = value
        self.compact = compact
    }

    private var isLow: Bool { stat.low.map { value < $0 } ?? false }

    package var body: some View {
        let v = min(max(value, 0), 100)
        let tint = (isLow ? DP.brick : stat.tint).color(scheme)
        VStack(alignment: .leading, spacing: compact ? 4 : 6) {
            HStack(spacing: 6) {
                Image(systemName: stat.symbol).accessibilityHidden(true)
                    .font(.system(size: 10, weight: .bold))
                    .foregroundStyle(tint)
                    .frame(width: 14)
                Text(stat.name)
                    .font(DP.callout)
                    .foregroundStyle(DP.ink2)
                if isLow, let t = stat.lowText {
                    Text(t)
                        .font(DP.text(10, .semibold))
                        .foregroundStyle(tint)
                        .padding(.horizontal, 5).padding(.vertical, 1)
                        .background(tint.opacity(0.12), in: Capsule())
                }
                Spacer(minLength: 4)
                Text("\(Int(v.rounded()))")
                    .font(DP.number)
                    .foregroundStyle(DP.ink)
                    .contentTransition(.numericText(value: v))
            }
            GeometryReader { g in
                ZStack(alignment: .leading) {
                    Capsule().fill(DP.ink.color(scheme).opacity(scheme == .dark ? 0.12 : 0.07))
                    Capsule()
                        .fill(LinearGradient(colors: [tint.opacity(0.75), tint], startPoint: .leading, endPoint: .trailing))
                        .frame(width: max(compact ? 5 : 6, g.size.width * v / 100))
                }
            }
            .frame(height: compact ? 5 : 6)
        }
        .animation(.spring(response: 0.45, dampingFraction: 0.85), value: v)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(stat.name) \(Int(v.rounded()))")
    }
}

// MARK: - 标签

package enum DPChipTone: Sendable { case neutral, accent, good, warn, bad }

/// 小标签：状态（在桌面上 / 睡觉中 / 藏起来了）、分类
package struct DPChip: View {
    let text: String
    let symbol: String?
    let tone: DPChipTone
    @Environment(\.colorScheme) private var scheme

    package init(_ text: String, symbol: String? = nil, tone: DPChipTone = .neutral) {
        self.text = text
        self.symbol = symbol
        self.tone = tone
    }

    package var body: some View {
        let c = color
        HStack(spacing: 4) {
            if let symbol { Image(systemName: symbol).font(.system(size: 9, weight: .bold)).accessibilityHidden(true) }
            Text(text).font(DP.text(11, .medium))
        }
        .foregroundStyle(tone == .neutral ? DP.ink2.color(scheme) : c)
        .padding(.horizontal, 8)
        .frame(height: 20)
        .background(c.opacity(tone == .neutral ? 0.08 : 0.13), in: Capsule())
    }

    private var color: Color {
        switch tone {
        case .neutral: return DP.ink.color(scheme)
        case .accent: return DP.accentText.color(scheme)
        case .good: return DP.sage.color(scheme)
        case .warn: return DP.amber.color(scheme)
        case .bad: return DP.brick.color(scheme)
        }
    }
}

// MARK: - 头像

/// 桌宠现在在哪 / 在干嘛（头像右下角的小圆点）
package enum DPPetStatus: Sendable {
    /// 在桌面上 / 睡觉中 / 躲在屏幕边上 / 隐藏中（「隐藏全部桌宠」）/ 收起来了（不在桌面上）
    case onDesk, sleeping, docked, hidden, stored
    /// 在当鼠标跟班（缩小了跟着指针跑）
    case following

    /// 在桌面上（睡觉、躲边、当跟班都算）
    package var isOnDesk: Bool { self == .onDesk || self == .sleeping || self == .docked || self == .following }

    var chip: (String, String, DPChipTone) {
        switch self {
        case .onDesk: return (Tr.s("ui.petStatus.onDesk"), "circle.fill", .good)
        case .sleeping: return (Tr.s("ui.petStatus.sleeping"), "moon.fill", .neutral)
        case .docked: return (Tr.s("ui.petStatus.docked"), "rectangle.righthalf.inset.filled", .neutral)
        case .hidden: return (Tr.s("ui.petStatus.hidden"), "eye.slash.fill", .neutral)
        case .stored: return (Tr.s("ui.petStatus.stored"), "archivebox.fill", .neutral)
        case .following: return (Tr.s("ui.petStatus.following"), "cursorarrow.motionlines", .good)
        }
    }

    var dot: DPColor? {
        switch self {
        case .onDesk, .docked, .following: return DP.sage
        case .sleeping: return DP.ink3
        case .hidden, .stored: return nil
        }
    }
}

package struct DPStatusChip: View {
    let status: DPPetStatus
    package init(_ status: DPPetStatus) { self.status = status }
    package var body: some View {
        let (t, s, tone) = status.chip
        DPChip(t, symbol: s, tone: tone)
    }
}

/// 桌宠头像：照片里抠出的头，放在一个暖色圆底上
package struct DPAvatar: View {
    let image: CGImage?
    let size: CGFloat
    let status: DPPetStatus?
    @Environment(\.colorScheme) private var scheme

    package init(_ image: CGImage?, size: CGFloat = 44, status: DPPetStatus? = nil) {
        self.image = image
        self.size = size
        self.status = status
    }

    package var body: some View {
        ZStack(alignment: .bottomTrailing) {
            ZStack {
                Circle().fill(LinearGradient(colors: [DP.accent.color(scheme).opacity(0.16), DP.amber.color(scheme).opacity(0.10)],
                                             startPoint: .topLeading, endPoint: .bottomTrailing))
                if let image {
                    Image(decorative: image, scale: 1)
                        .resizable()
                        .interpolation(.high)
                        .scaledToFit()
                        .padding(size * 0.07)
                        .offset(y: size * 0.03)
                } else {
                    Image(systemName: "pawprint.fill").accessibilityHidden(true)
                        .font(.system(size: size * 0.38))
                        .foregroundStyle(DP.accentText)
                }
            }
            .frame(width: size, height: size)
            .clipShape(Circle())
            .overlay { Circle().strokeBorder(DP.hairline, lineWidth: 0.5) }

            if let dot = status?.dot {
                Circle()
                    .fill(dot)
                    .frame(width: size * 0.24, height: size * 0.24)
                    .overlay { Circle().strokeBorder(DP.surface, lineWidth: max(1.5, size * 0.045)) }
                    .offset(x: -size * 0.02, y: -size * 0.02)
            }
        }
        .frame(width: size, height: size)
    }
}

// MARK: - 设置行

/// 设置里的一行：带颜色底的图标 + 标题 + 说明 + 右边的控件（开关、按钮……）
package struct DPSettingRow<Accessory: View>: View {
    let symbol: String
    let tint: DPColor
    let title: String
    let detail: String?
    let accessory: Accessory
    /// 有的话用这张图代替符号（比如 App 图标）
    var image: NSImage?

    package init(_ title: String, detail: String? = nil, symbol: String, tint: DPColor = DP.accentText,
                 @ViewBuilder accessory: () -> Accessory) {
        self.title = title
        self.detail = detail
        self.symbol = symbol
        self.tint = tint
        self.accessory = accessory()
    }

    /// 用一张图（App 图标）当左边的图标
    package init(_ title: String, detail: String? = nil, image: NSImage?, fallbackSymbol: String,
                 @ViewBuilder accessory: () -> Accessory) {
        self.init(title, detail: detail, symbol: fallbackSymbol, accessory: accessory)
        self.image = image
    }

    package var body: some View {
        HStack(spacing: DP.Space.m) {
            if let image {
                // 图标本身四周留了阴影的空，放大一点让方块和别的行的小方块一样大
                Image(nsImage: image).resizable().interpolation(.high)
                    .frame(width: 34, height: 34)
                    .frame(width: 28, height: 28)
                    .accessibilityHidden(true)
            } else {
                Image(systemName: symbol).accessibilityHidden(true)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(tint)
                    .frame(width: 28, height: 28)
                    .background(tint.opacity(0.14), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(DP.body).foregroundStyle(DP.ink)
                if let detail { Text(detail).font(DP.callout).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: DP.Space.s)
            accessory
        }
        .padding(.vertical, 6)
    }
}

/// 开关（陶土橙）
package struct DPToggle: View {
    @Binding var isOn: Bool
    let label: String
    @Environment(\.colorScheme) private var scheme
    package init(_ label: String, isOn: Binding<Bool>) {
        self.label = label
        self._isOn = isOn
    }
    package var body: some View {
        Toggle(label, isOn: $isOn)
            .toggleStyle(.switch)
            .labelsHidden()
            .controlSize(.small)
            .tint(DP.accent.color(scheme))
    }
}

// MARK: - 其它

/// 快捷键：⌃ ⌥ P 一个个小键帽
package struct DPKeyCaps: View {
    let keys: [String]
    package init(_ keys: [String]) { self.keys = keys }
    package var body: some View {
        HStack(spacing: 3) {
            ForEach(Array(keys.enumerated()), id: \.offset) { _, k in
                Text(k)
                    .font(.system(size: 11, weight: .medium, design: .rounded))
                    .foregroundStyle(DP.ink2)
                    .frame(minWidth: 18, minHeight: 18)
                    .padding(.horizontal, 2)
                    .background(DP.raised, in: RoundedRectangle(cornerRadius: 5, style: .continuous))
                    .overlay {
                        RoundedRectangle(cornerRadius: 5, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5)
                    }
                    .shadow(color: .black.opacity(0.08), radius: 0, y: 1)
            }
        }
    }
}

/// 区块标题：衬线标题 + 一行灰色说明
package struct DPSectionHeader: View {
    let title: String
    let detail: String?
    package init(_ title: String, detail: String? = nil) {
        self.title = title
        self.detail = detail
    }
    package var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(title).font(DP.title).foregroundStyle(DP.ink)
            if let detail { Text(detail).font(DP.callout).foregroundStyle(DP.ink3) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// 细分隔线
package struct DPDivider: View {
    package init() {}
    package var body: some View {
        Rectangle().fill(DP.hairline).frame(height: 0.5)
    }
}

/// 快捷操作方块（菜单栏面板里的「投喂」「摸摸」「隐藏」……）
package struct DPActionTile: View {
    let symbol: String
    let title: String
    let keys: [String]?
    let tint: DPColor
    let action: () -> Void
    @ViewState private var hover = false
    @Environment(\.colorScheme) private var scheme

    package init(_ title: String, symbol: String, tint: DPColor = DP.accentText, keys: [String]? = nil,
                 action: @escaping () -> Void = {}) {
        self.title = title
        self.symbol = symbol
        self.tint = tint
        self.keys = keys
        self.action = action
    }

    package var body: some View {
        Button(action: action) {
            HStack(spacing: 8) {
                Image(systemName: symbol).accessibilityHidden(true)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(tint)
                    .frame(width: 24, height: 24)
                    .background(tint.opacity(0.14), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                Text(title).font(DP.text(12, .medium)).foregroundStyle(DP.ink)
                    .lineLimit(1).layoutPriority(1)
                Spacer(minLength: 0)
                // 方块里地方小：快捷键用一行淡淡的小字，不用键帽
                if let keys { Text(keys.joined()).font(DP.text(10, .medium)).foregroundStyle(DP.ink3).lineLimit(1) }
            }
            .padding(.horizontal, 8)
            .frame(height: 38)
            .background {
                RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
                    .fill(DP.raised.color(scheme).opacity(scheme == .dark ? 0.55 : hover ? 0.95 : 0.7))
            }
            .overlay {
                RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
                    .strokeBorder(hover ? tint.opacity(0.45) : DP.hairline, lineWidth: hover ? 1 : 0.5)
            }
            .contentShape(RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
        }
        .buttonStyle(DPPressStyle())
        .onHover { hover = $0 }
        .animation(.easeOut(duration: 0.15), value: hover)
    }
}

/// 只有按下时缩一下的按钮样式（自定义外观的按钮用）
package struct DPPressStyle: ButtonStyle {
    package init() {}
    package func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.7), value: configuration.isPressed)
    }
}

// MARK: - 显示 / 隐藏全部桌宠

/// 一只桌宠「在桌面 | 跟鼠标」：两个都摆出来，现在是哪个就高亮，点另一个切换。菜单栏面板和详情页共用
package struct DPFollowSwitch: View {
    let following: Bool
    let toggle: () -> Void

    package init(following: Bool, toggle: @escaping () -> Void) {
        self.following = following
        self.toggle = toggle
    }

    private enum Choice: CaseIterable, Hashable {
        case desk, follow
        var title: String {
            switch self {
            case .desk: Tr.s("ui.followSwitch.desk")
            case .follow: Tr.s("ui.followSwitch.follow")
            }
        }
    }

    package var body: some View {
        DPSegmented(Choice.allCases, selection: following ? .follow : .desk, title: \.title) { c in
            if (c == .follow) != following { toggle() }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(Tr.s("ui.followSwitch.label"))
        .accessibilityValue(following ? Tr.s("ui.followSwitch.value.following") : Tr.s("ui.followSwitch.value.desk"))
    }
}

/// 「鼠标跟班」那一行：说明 + 开关。follower = 现在是谁在当跟班（不是这只的话提一句；切过来原来那只回桌面）
package struct DPFollowRow: View {
    let pet: DPPetInfo
    let follower: String?
    let disabled: Bool
    let perform: (DPPetAction) -> Void

    package init(pet: DPPetInfo, follower: String?, disabled: Bool, perform: @escaping (DPPetAction) -> Void) {
        self.pet = pet; self.follower = follower; self.disabled = disabled; self.perform = perform
    }

    package var body: some View {
        let on = pet.status == .following
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(Tr.s("ui.followRow.title")).font(DP.text(12, .medium)).foregroundStyle(DP.ink)
                Text(on ? Tr.s("ui.followRow.on")
                        : follower.map { Tr.s("ui.followRow.other", ["名字": $0]) } ?? Tr.s("ui.followRow.off"))
                    .font(DP.caption).foregroundStyle(DP.ink3).lineLimit(2).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 4)
            DPFollowSwitch(following: on) { perform(.setFollower(on ? nil : pet.id)) }
                .fixedSize()
        }
        .disabled(disabled)
        .opacity(disabled ? 0.45 : 1)
    }
}

/// 全部桌宠「显示 | 隐藏」：两个都摆出来，现在是哪个就高亮（不靠换字表示状态），点另一个切换。
/// 菜单栏面板、我的桌宠、详情页都用这一个，位置固定，不会隐藏了就不见
package struct DPShowHideSwitch: View {
    let concealed: Bool
    let keys: [String]?
    let toggle: () -> Void

    package init(concealed: Bool, keys: [String]?, toggle: @escaping () -> Void) {
        self.concealed = concealed
        self.keys = keys
        self.toggle = toggle
    }

    private enum Choice: CaseIterable, Hashable {
        case show, hide
        var title: String {
            switch self {
            case .show: Tr.s("ui.showHide.show")
            case .hide: Tr.s("ui.showHide.hide")
            }
        }
    }

    package var body: some View {
        HStack(spacing: 8) {
            DPSegmented(Choice.allCases, selection: concealed ? .hide : .show, title: \.title) { c in
                if (c == .hide) != concealed { toggle() }
            }
            .accessibilityElement(children: .contain)
            .accessibilityLabel(Tr.s("ui.showHide.label"))
            .accessibilityValue(concealed ? Tr.s("ui.showHide.value.hidden") : Tr.s("ui.showHide.value.shown"))
            if let keys {
                Text(keys.joined()).font(DP.text(11, .medium)).foregroundStyle(DP.ink3)
                    .help(Tr.s("ui.showHide.keysHelp"))
                    .accessibilityLabel(Tr.s("ui.showHide.keysLabel", ["按键": keys.joined()]))
            }
        }
        .fixedSize()
    }
}
