import AppKit
import SwiftUI
import PetCore

// MARK: - 页面

/// 设置：一页从上滚到下。改了马上生效、自动保存，没有「确定」按钮
package struct DPSettingsPage: View {
    @ObservedObject var model: DPSettingsModel

    package init(model: DPSettingsModel) { self.model = model }

    private func destination(_ section: DPSettingsSection) -> (String, String) {
        switch section {
        case .appearance: (Tr.s("settings.appearance.title"), "paintpalette")
        case .behavior: (Tr.s("settings.behavior.title"), "pawprint")
        case .links: (Tr.s("settings.links.title"), "link")
        case .voice: (Tr.s("talk.title"), "bubble.left")
        case .hotKey: (Tr.s("settings.hotKey.title"), "keyboard")
        case .general: (Tr.s("settings.general.title"), "gearshape")
        }
    }

    private var shortcuts: some View {
        ForEach(DPSettingsSection.allCases, id: \.self) { section in
            let (title, symbol) = destination(section)
            Button { model.scrollTarget = section } label: {
                HStack(spacing: 10) {
                    Image(systemName: symbol).font(.system(size: 14, weight: .medium))
                        .foregroundStyle(StickerPalette.key).frame(width: 32, height: 32)
                        .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 11))
                        .accessibilityHidden(true)
                    Text(title).font(DP.headline).foregroundStyle(StickerPalette.ink)
                }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.vertical, 4).contentShape(Rectangle())
            }
        }
    }

    package var body: some View {
        GeometryReader { geometry in
            let wide = geometry.size.width >= 760
            HStack(alignment: .top, spacing: 0) {
                if wide {
                    VStack(alignment: .leading, spacing: 6) {
                        Label("Tufty", systemImage: "pawprint.fill").font(DP.display).foregroundStyle(StickerPalette.key)
                        Divider().padding(.vertical, 6)
                        shortcuts.buttonStyle(DPPressStyle(radius: 8, lift: 0))
                    }
                    .padding(18).frame(width: 178)
                    .dpGlass(cornerRadius: 22, sticker: true)
                    .padding(.leading, 20).padding(.top, 40)
                }
                content(wide: wide)
            }
        }
        .background { StickerPaper() }
    }

    private var heading: some View {
        StickerTitle(symbol: "slider.horizontal.3", title: Tr.s("settings.title"),
                     detail: Tr.s("settings.subtitle"))
    }

    private func content(wide: Bool) -> some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: DP.Space.xl) {
                    if wide { heading.id("top") }
                    AppearanceSection(model: model).id(DPSettingsSection.appearance)
                    BehaviorSection(model: model).id(DPSettingsSection.behavior)
                    LinksSection(model: model).id(DPSettingsSection.links)
                    VoiceSection(model: model).id(DPSettingsSection.voice)
                    HotKeySection(model: model).id(DPSettingsSection.hotKey)
                    GeneralSection(model: model).id(DPSettingsSection.general)
                }
                .frame(maxWidth: 620, alignment: .leading)
                .frame(maxWidth: .infinity)
                .padding(.horizontal, 28)
                .padding(.top, DP.Space.xs)
                .padding(.bottom, 32)
            }
            // 标题栏（红绿灯）的位置：内容从它下面开始，往上滚时从它底下穿过；滚到某一块时也停在它下面
            .safeAreaInset(edge: .top, spacing: 0) {
                if wide {
                    Color.clear.frame(height: 36)
                } else {
                    HStack {
                        heading
                        Spacer(minLength: 0)
                        Menu { shortcuts } label: {
                            Label(Tr.s("settings.title"), systemImage: "list.bullet").labelStyle(.iconOnly)
                        }
                        .menuStyle(.borderlessButton).dpFeedback(radius: 7).fixedSize()
                    }
                    .padding(.horizontal, 28).padding(.top, 36).padding(.bottom, 12)
                    .background { StickerPaper() }
                }
            }
            .onChange(of: model.scrollTarget) { _, t in
                guard let t else { return }
                // 第一块直接回到页面最上面（连页面标题一起看到）
                withAnimation(.easeInOut(duration: 0.3)) {
                    if wide && t == .appearance { proxy.scrollTo("top", anchor: .top) } else { proxy.scrollTo(t, anchor: .top) }
                }
                model.scrollTarget = nil
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

}


/// 一个区块：标题 + 一张卡片
struct Section<Content: View>: View {
    let title: String
    let detail: String?
    let content: Content

    init(_ title: String, detail: String? = nil, @ViewBuilder content: () -> Content) {
        self.title = title
        self.detail = detail
        self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: DP.Space.s + 2) {
            DPSectionHeader(title, detail: detail)
            DPCard(padding: DP.Space.l) {
                VStack(alignment: .leading, spacing: DP.Space.s) { content }
            }
        }
    }
}

/// 设置行 + 右边一个开关
struct SettingToggleRow: View {
    let title: String
    let detail: String?
    let symbol: String
    var tint: DPColor = DP.accentText
    @Binding var isOn: Bool
    var disabled = false

    var body: some View {
        DPSettingRow(title, detail: detail, symbol: symbol, tint: tint) {
            DPToggle(title, isOn: $isOn).disabled(disabled)
        }
    }
}

// MARK: 外观

private struct AppearanceSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        Section(Tr.s("settings.appearance.title")) {
            Text(Tr.s("settings.appearance.theme.title")).font(DP.headline).foregroundStyle(DP.ink)
            Text(Tr.s("settings.appearance.theme.detail")).font(DP.callout).foregroundStyle(DP.ink3)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 100, maximum: 140), spacing: DP.Space.s + 2)],
                      alignment: .leading, spacing: DP.Space.s + 2) {
                ForEach(DPTheme.all) { t in
                    ThemeTile(theme: t, selected: model.state.themeID == t.id) { model.send(.setTheme(t.id)) }
                }
            }
            .padding(.top, 4)
            .padding(.bottom, DP.Space.s)
            DPDivider()
            SizeRow(model: model).padding(.top, DP.Space.xs)
        }
    }
}

/// 一种风格的小样：用它自己的颜色和字体画一张迷你卡片
private struct ThemeTile: View {
    let theme: DPTheme
    let selected: Bool
    let action: () -> Void
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let t = theme
        let r = 12 * t.roundness
        Button(action: action) {
            VStack(alignment: .leading, spacing: 7) {
                ZStack(alignment: .topTrailing) {
                    // 迷你卡片：纸面 + 标题 + 强调色按钮 + 三个属性色
                    VStack(alignment: .leading, spacing: 5) {
                        Text(Tr.s("settings.appearance.theme.sample"))
                            .font(Font(DPFonts.nsFont(13, .semibold, design: t.titleDesign) as CTFont))
                            .foregroundStyle(t.ink.color(scheme))
                            .lineLimit(1)
                        HStack(spacing: 3) {
                            ForEach([t.amber, t.rose, t.sage].indices, id: \.self) { i in
                                Circle().fill([t.amber, t.rose, t.sage][i].color(scheme)).frame(width: 6, height: 6)
                            }
                        }
                        HStack(spacing: 5) {
                            Image(systemName: "pawprint.fill").font(.system(size: 11))
                            Capsule().frame(width: 28, height: 6)
                        }.foregroundStyle(t.accent.color(scheme)).accessibilityHidden(true)
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(t.surface.color(scheme), in: RoundedRectangle(cornerRadius: r * 0.7, style: .continuous))
                    .padding(7)
                    .frame(maxWidth: .infinity)
                    .background(t.canvas.color(scheme), in: RoundedRectangle(cornerRadius: r, style: .continuous))
                    .overlay {
                        RoundedRectangle(cornerRadius: r, style: .continuous)
                            .strokeBorder(selected ? DP.accent : DP.hairline,
                                          lineWidth: selected ? 2 : 0.5)
                    }
                    if selected {
                        Image(systemName: "checkmark.circle.fill")
                            .font(.system(size: 15, weight: .semibold))
                            .symbolRenderingMode(.palette)
                            .foregroundStyle(DP.onAccent, DP.accent)
                            .offset(x: 5, y: -5)
                    }
                }
                VStack(alignment: .leading, spacing: 1) {
                    Text(t.id == DPTheme.default.id ? Tr.s("settings.appearance.theme.defaultName", ["名字": t.name]) : t.name)
                        .font(DP.text(12, selected ? .semibold : .medium)).foregroundStyle(DP.ink)
                    Text(t.palette).font(DP.text(10)).foregroundStyle(DP.ink3).lineLimit(1)
                }
                .padding(.horizontal, 2)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(DPPressStyle())
        .help(t.summary)
        .accessibilityLabel(Tr.s("settings.appearance.theme.a11y", ["名字": t.name]))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// 桌宠大小：滑块拖的时候桌面上的桌宠跟着变
private struct SizeRow: View {
    @ObservedObject var model: DPSettingsModel
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let v = model.state.petScale
        VStack(alignment: .leading, spacing: DP.Space.s) {
            DPSettingRow(Tr.s("settings.appearance.size.title"), detail: PetSize.label(v), symbol: "arrow.up.left.and.arrow.down.right") {
                if v != PetSize.standard {
                    Button(Tr.s("settings.appearance.size.reset")) { model.send(.setPetScale(PetSize.standard, done: true)) }
                        .dpButton(.ghost, size: .small)
                }
            }
            HStack(spacing: DP.Space.m) {
                Image(systemName: "figure.stand").font(.system(size: 11)).foregroundStyle(DP.ink3).accessibilityHidden(true)
                    .frame(width: 18)
                Slider(value: Binding(get: { model.state.petScale },
                                      set: { model.send(.setPetScale($0, done: false)) }),
                       in: PetSize.range, step: 0.05,
                       onEditingChanged: { editing in
                           if !editing { model.send(.setPetScale(model.state.petScale, done: true)) }
                       })
                    .tint(DP.accent.color(scheme))
                    .controlSize(.small)
                    .accessibilityLabel(Tr.s("settings.appearance.size.title"))
                    .accessibilityValue(PetSize.label(v))
                Image(systemName: "figure.stand").font(.system(size: 19)).foregroundStyle(DP.ink3).accessibilityHidden(true)
                    .frame(width: 18)
            }
            .padding(.leading, 40)
        }
    }
}

// MARK: 桌宠行为

private struct BehaviorSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        Section(Tr.s("settings.behavior.title")) {
            SettingToggleRow(title: Tr.s("settings.behavior.autoHide.title"),
                      detail: Tr.s("settings.behavior.autoHide.detail"),
                      symbol: "arrow.right.to.line",
                      isOn: Binding(get: { model.state.autoHide }, set: { model.send(.setAutoHide($0)) }))
            DPDivider()
            SettingToggleRow(title: Tr.s("settings.behavior.windowPlay.title"),
                      detail: Tr.s("settings.behavior.windowPlay.detail"),
                      symbol: "macwindow",
                      isOn: Binding(get: { model.state.windowPlay }, set: { model.send(.setWindowPlay($0)) }))
            DPDivider()
            TagalongRow(model: model)
            DPDivider()
            DPSettingRow(Tr.s("settings.behavior.reminders.title"), detail: model.state.reminders.detail, symbol: "bell.fill", tint: DP.amber) {
                DPSegmented(ReminderFrequency.allCases, selection: model.state.reminders, title: \.title) {
                    model.send(.setReminders($0))
                }
            }
        }
    }
}

/// 鼠标跟班：谁来当（下拉），多大（小 / 中 / 大）
private struct TagalongRow: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let st = model.state
        let who = st.tagalongOptions.first { $0.id == st.tagalongID }
        VStack(alignment: .leading, spacing: DP.Space.s) {
            DPSettingRow(Tr.s("settings.behavior.tagalong.title"),
                         detail: who.map { Tr.s("settings.behavior.tagalong.detailWho", ["名字": $0.name]) }
                            ?? Tr.s("settings.behavior.tagalong.detailNone"),
                         symbol: "cursorarrow.motionlines") {
                Menu {
                    Button { model.send(.setTagalong(nil)) } label: {
                        if st.tagalongID == nil { Label(Tr.s("settings.behavior.tagalong.none"), systemImage: "checkmark") } else { Text(Tr.s("settings.behavior.tagalong.none")) }
                    }
                    if !st.tagalongOptions.isEmpty { Divider() }
                    ForEach(st.tagalongOptions) { o in
                        Button { model.send(.setTagalong(o.id)) } label: {
                            if o.id == st.tagalongID { Label(o.name, systemImage: "checkmark") } else { Text(o.name) }
                        }
                    }
                } label: {
                    Text(who?.name ?? Tr.s("settings.behavior.tagalong.none"))
                }
                .menuStyle(.borderlessButton).dpFeedback(radius: 7)
                .fixedSize()
                .accessibilityLabel(Tr.s("settings.behavior.tagalong.title"))
                .accessibilityValue(who?.name ?? Tr.s("settings.behavior.tagalong.none"))
            }
            HStack(spacing: DP.Space.m) {
                Text(Tr.s("settings.behavior.tagalong.size")).font(DP.caption).foregroundStyle(DP.ink3)
                DPSegmented(TagalongSize.allCases, selection: st.tagalongSize, title: \.title) {
                    model.send(.setTagalongSize($0))
                }
                .accessibilityLabel(Tr.s("settings.behavior.tagalong.size"))
                Text(Tr.s("settings.behavior.tagalong.sizeHint")).font(DP.caption).foregroundStyle(DP.ink3)
            }
            .padding(.leading, 40)
        }
    }
}

/// 几个选项选一个（胶囊底 + 浮起来的选中项）
package struct DPSegmented<T: Hashable>: View {
    let options: [T]
    let selection: T
    let title: (T) -> String
    let pick: (T) -> Void
    @Environment(\.colorScheme) private var scheme

    package init(_ options: [T], selection: T, title: KeyPath<T, String>, pick: @escaping (T) -> Void) {
        self.options = options
        self.selection = selection
        self.title = { $0[keyPath: title] }
        self.pick = pick
    }

    package var body: some View {
        HStack(spacing: 2) {
            ForEach(options, id: \.self) { o in
                let on = o == selection
                Button { pick(o) } label: {
                    Text(title(o))
                        .font(DP.text(12, on ? .semibold : .regular))
                        .foregroundStyle(on ? DP.ink : DP.ink2)
                        .padding(.horizontal, 10)
                        .frame(height: 24)
                        .background {
                            if on {
                                RoundedRectangle(cornerRadius: DP.Radius.s - 1, style: .continuous)
                                    .fill(DP.raised.color(scheme))
                                    .shadow(color: .black.opacity(scheme == .dark ? 0.3 : 0.1), radius: 1.5, y: 1)
                            }
                        }
                        .contentShape(Rectangle())
                }
                .buttonStyle(DPPressStyle(radius: 8, lift: 0))
                .accessibilityAddTraits(on ? .isSelected : [])
            }
        }
        .padding(2)
        .background(DP.ink.opacity(0.07), in: RoundedRectangle(cornerRadius: DP.Radius.s + 1, style: .continuous))
        .animation(.easeOut(duration: 0.15), value: selection)
        .fixedSize()
    }
}

// MARK: 电脑联动

private struct LinksSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let st = model.state
        Section(Tr.s("settings.links.title"), detail: Tr.s("settings.links.detail")) {
            ForEach(Array(st.sensors.enumerated()), id: \.element.id) { i, s in
                if i > 0 { DPDivider() }
                SettingToggleRow(title: s.name, detail: s.permission.map { s.detail + "\n" + Tr.s("settings.links.needsPermission", ["权限": $0]) } ?? s.detail,
                          symbol: s.symbol, tint: DP.sage,
                          isOn: Binding(get: { s.isOn }, set: { model.send(.setSensor(s.id, $0)) }))
            }
            ForEach(st.links) { l in
                DPDivider()
                LinkRow(link: l, model: model)
                if l.id == "calendar" && l.isOn { CalendarOptions(model: model).padding(.leading, 40) }
            }
            DPDivider()
            SettingToggleRow(title: Tr.s("settings.links.quiet.title"),
                      detail: Tr.s("settings.links.quiet.detail")
                        + (st.quietNow.map { "\n" + Tr.s("settings.links.quiet.now", ["原因": $0]) } ?? ""),
                      symbol: "moon.zzz.fill", tint: DP.sage,
                      isOn: Binding(get: { st.quietInFullscreen }, set: { model.send(.setQuietInFullscreen($0)) }))
        }
    }
}

/// 会议提醒打开后：提前几分钟、看哪些日历
private struct CalendarOptions: View {
    @ObservedObject var model: DPSettingsModel
    static let leads = [1, 3, 5, 10, 15]

    var body: some View {
        let st = model.state
        VStack(alignment: .leading, spacing: DP.Space.s) {
            HStack(spacing: DP.Space.s) {
                Text(Tr.s("settings.links.calendar.before")).font(DP.body).foregroundStyle(DP.ink2)
                Picker(Tr.s("settings.links.calendar.pickerLabel"), selection: Binding(get: { st.calendarLead }, set: { model.send(.setCalendarLead($0)) })) {
                    ForEach(Self.leads, id: \.self) { Text(Tr.s("settings.links.calendar.minutes", ["分钟": "\($0)"])).tag($0) }
                }
                .labelsHidden()
                .fixedSize()
                Text(Tr.s("settings.links.calendar.after")).font(DP.body).foregroundStyle(DP.ink2)
                Spacer()
            }
            if st.calendars.isEmpty {
                Text(Tr.s("settings.links.calendar.none")).font(DP.caption).foregroundStyle(DP.ink3)
            } else {
                Text(Tr.s("settings.links.calendar.hint")).font(DP.caption).foregroundStyle(DP.ink3)
                ForEach(st.calendars) { c in
                    Toggle(isOn: Binding(get: { c.isOn }, set: { model.send(.setCalendarOn(c.id, $0)) })) {
                        HStack(spacing: 6) {
                            Circle().fill(Color(red: Double((c.color >> 16) & 0xFF) / 255, green: Double((c.color >> 8) & 0xFF) / 255,
                                                blue: Double(c.color & 0xFF) / 255))
                                .frame(width: 9, height: 9)
                            Text(c.name).font(DP.body).foregroundStyle(DP.ink).lineLimit(1)
                        }
                    }
                    .toggleStyle(.checkbox).dpFeedback(radius: 5)
                }
            }
        }
        .padding(.vertical, DP.Space.xs)
    }
}

/// 电脑联动的一行：开关 + 「演示」按钮
private struct LinkRow: View {
    let link: DPLinkInfo
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        var detail = link.detail
        if let p = link.permission { detail += "\n" + Tr.s("settings.links.needsPermission", ["权限": p]) }
        if !link.ready { detail += "\n" + Tr.s("settings.links.notReady") }
        if link.asking { detail += "\n" + Tr.s("settings.links.asking") }
        if link.blocked { detail += "\n" + Tr.s("settings.links.blocked") }
        return DPSettingRow(link.name, detail: detail, symbol: link.symbol, tint: link.blocked ? DP.brick : DP.sage) {
            HStack(spacing: DP.Space.s) {
                if link.blocked {
                    Button(Tr.s("settings.links.openSettings")) { model.send(.openLinkPermission(link.id)) }
                        .dpButton(.secondary, size: .small)
                        .help(Tr.s("settings.links.openSettingsHelp"))
                }
                Button(Tr.s("settings.links.demo")) { model.send(.demoLink(link.id)) }
                    .dpButton(.ghost, size: .small)
                    .help(Tr.s("settings.links.demoHelp"))
                DPToggle(link.name, isOn: Binding(get: { link.isOn }, set: { model.send(.setLink(link.id, $0)) }))
                    .disabled(!link.ready || link.asking)
            }
        }
    }
}

// MARK: 快捷键

private struct HotKeySection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let st = model.state
        Section(Tr.s("settings.hotKey.title")) {
            DPSettingRow(Tr.s("settings.hotKey.row"), detail: st.hotKeyDetail, symbol: "eye.slash.fill",
                         tint: warn ? DP.brick : DP.accentText) {
                HStack(spacing: DP.Space.m) {
                    DPKeyCaps(st.hotKey.caps).opacity(st.hotKeyOn && !model.recording ? 1 : 0.4)
                    DPToggle(Tr.s("settings.hotKey.toggle"), isOn: Binding(get: { st.hotKeyOn }, set: { model.send(.setHotKeyOn($0)) }))
                }
            }
            if st.hotKeyOn {
                if model.recording {
                    Recorder(model: model).padding(.leading, 40)
                } else {
                    HStack(spacing: DP.Space.s) {
                        Button(Tr.s("settings.hotKey.change")) { model.startRecording() }.dpButton(.secondary, size: .small)
                        if st.hotKey != .hidePetsDefault {
                            Button(Tr.s("settings.hotKey.reset", ["快捷键": HotKeySpec.hidePetsDefault.display])) { model.send(.resetHotKey) }
                                .dpButton(.ghost, size: .small)
                        }
                        Spacer()
                    }
                    .padding(.leading, 40)
                }
            }
            if let note = st.hotKeyNote {
                Label(note, systemImage: "exclamationmark.triangle.fill")
                    .font(DP.callout).foregroundStyle(DP.brick)
                    .padding(.leading, 40)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private var warn: Bool {
        if case .unavailable = model.state.hotKeyState { return model.state.hotKeyOn }
        return false
    }
}

/// 录新快捷键：虚线框里显示已经按住的修饰键
private struct Recorder: View {
    @ObservedObject var model: DPSettingsModel
    @ViewState private var pulse = false

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: DP.Space.m) {
                HStack(spacing: 8) {
                    Circle().fill(DP.brick).frame(width: 7, height: 7).opacity(pulse ? 1 : 0.35)
                    if model.heldModifiers.isEmpty {
                        Text(Tr.s("settings.hotKey.recorder.prompt")).font(DP.body).foregroundStyle(DP.ink2)
                    } else {
                        DPKeyCaps(model.heldModifiers + ["…"])
                    }
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 10)
                .frame(height: 32)
                .frame(maxWidth: 260)
                .background(DP.accentSoft, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
                .overlay {
                    RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous)
                        .strokeBorder(DP.accent, style: StrokeStyle(lineWidth: 1, dash: [4, 3]))
                }
                Button(Tr.s("settings.hotKey.recorder.cancel")) { model.cancelRecording() }.dpButton(.ghost, size: .small)
                Spacer(minLength: 0)
            }
            Text(model.recordProblem ?? Tr.s("settings.hotKey.recorder.hint"))
                .font(DP.callout)
                .foregroundStyle(model.recordProblem == nil ? DP.ink3 : DP.brick)
                .fixedSize(horizontal: false, vertical: true)
        }
        .onAppear {
            withAnimation(.easeInOut(duration: 0.7).repeatForever(autoreverses: true)) { pulse = true }
        }
    }
}

// MARK: 通用

private struct GeneralSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let st = model.state
        Section(Tr.s("settings.general.title")) {
            LanguageRow(model: model)
            DPDivider()
            DPSettingRow(Tr.s("settings.general.login.title"), detail: loginDetail, symbol: "power", tint: DP.sage) {
                HStack(spacing: DP.Space.s) {
                    if st.loginItem == .needsApproval {
                        Button(Tr.s("settings.general.login.allow")) { model.send(.openLoginItemSettings) }.dpButton(.secondary, size: .small)
                    }
                    DPToggle(Tr.s("settings.general.login.title"), isOn: Binding(get: { st.loginItem == .on || st.loginItem == .needsApproval },
                                                     set: { model.send(.setLoginItem($0)) }))
                        .disabled(st.loginItem == .unavailable)
                }
            }
            DPDivider()
            DPSettingRow(Tr.s("settings.general.data.title"), detail: Tr.s("settings.general.data.detail", ["路径": st.dataPath]), symbol: "folder.fill", tint: DP.ink2) {
                Button(Tr.s("settings.general.data.reveal")) { model.send(.revealData) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow(Tr.s("settings.general.diagnostics.title"), detail: Tr.s("settings.general.diagnostics.detail"),
                         symbol: "stethoscope", tint: DP.ink2) {
                Button(Tr.s("settings.general.diagnostics.export")) { model.send(.exportDiagnostics) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow(Tr.s("settings.general.onboarding.title"), detail: Tr.s("settings.general.onboarding.detail"), symbol: "sparkles", tint: DP.amber) {
                Button(Tr.s("settings.general.onboarding.again")) { model.send(.showOnboarding) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow("Tufty", detail: st.version.isEmpty ? Tr.s("settings.general.about.detail") : Tr.s("settings.general.about.detailVersion", ["版本": st.version]),
                         image: st.version.isEmpty ? nil : NSApplication.shared.applicationIconImage, fallbackSymbol: "pawprint.fill") {
                Button(Tr.s("settings.general.quit")) { model.send(.quit) }.dpButton(.ghost, size: .small)
            }
        }
    }

    private var loginDetail: String {
        switch model.state.loginItem {
        case .unavailable: return Tr.s("settings.general.login.unavailable")
        case .off: return Tr.s("settings.general.login.off")
        case .on: return Tr.s("settings.general.login.on")
        case .needsApproval: return Tr.s("settings.general.login.needsApproval")
        }
    }
}

/// 界面语言：跟随系统 / 中文 / 한국어 / English。换了以后提示重开
private struct LanguageRow: View {
    @ObservedObject var model: DPSettingsModel

    static func name(_ lang: String?) -> String {
        lang.map { Tr.s("language.name.\($0)") } ?? Tr.s("settings.general.language.system")
    }

    var body: some View {
        let st = model.state
        let detail = st.languageNeedsRelaunch
            ? Tr.s("settings.general.language.pending", ["语言": Self.name(Tr.resolve(st.language))])
            : st.language == nil
                ? Tr.s("settings.general.language.detailSystem", ["语言": Self.name(Tr.language)])
                : Tr.s("settings.general.language.detail")
        DPSettingRow(Tr.s("settings.general.language.title"), detail: detail, symbol: "globe", tint: DP.accent) {
            HStack(spacing: DP.Space.s) {
                if st.languageNeedsRelaunch {
                    Button(Tr.s("settings.general.language.relaunch")) { model.send(.relaunch) }.dpButton(.primary, size: .small)
                }
                Menu {
                    ForEach(st.languageChoices, id: \.self) { l in
                        Button { model.send(.setLanguage(l)) } label: {
                            if l == st.language { Label(Self.name(l), systemImage: "checkmark") } else { Text(Self.name(l)) }
                        }
                        if l == nil { Divider() }
                    }
                } label: {
                    Text(Self.name(st.language))
                }
                .menuStyle(.borderlessButton).dpFeedback(radius: 7)
                .fixedSize()
                .accessibilityLabel(Tr.s("settings.general.language.title"))
                .accessibilityValue(Self.name(st.language))
            }
        }
    }
}

// MARK: - 窗口

/// 设置窗口（只有一个，关了再开还是它）
@MainActor package final class DPSettingsWindow {
    private let window: NSWindow
    package let model: DPSettingsModel
    package var isShown: Bool { window.isVisible }
    /// 窗口关了
    package var onClose: (() -> Void)?

    private static let frameName = "DeskPet.Settings"
    private var restored = false

    package init(model: DPSettingsModel) {
        self.model = model
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 842, height: 760),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                          backing: .buffered, defer: true)
        window.title = Tr.s("settings.title")
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.acceptsMouseMovedEvents = true
        window.isReleasedWhenClosed = false
        window.minSize = NSSize(width: 560, height: 480)
        window.collectionBehavior = [.fullScreenNone]
        restored = window.setFrameUsingName(Self.frameName)
        window.setFrameAutosaveName(Self.frameName)
        window.contentView = NSHostingView(rootView: DPSettingsPage(model: model).ignoresSafeArea().dpThemedRoot())
        NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: window, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.model.cancelRecording()   // 录到一半关窗口：放回原来的快捷键
                self?.onClose?()
            }
        }
    }

    /// 打开（开着就拿到最前面）。focus = false：只放到最前面，不抢键盘（测试副本用）
    package func show(focus: Bool = true) {
        if !window.isVisible {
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

    /// 自测用
    package var nsWindow: NSWindow { window }
}
