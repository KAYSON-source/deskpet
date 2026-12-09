import AppKit
import SwiftUI
import PetCore

// MARK: - 页面

/// 设置：一页从上滚到下。改了马上生效、自动保存，没有「确定」按钮
package struct DPSettingsPage: View {
    @ObservedObject var model: DPSettingsModel

    package init(model: DPSettingsModel) { self.model = model }

    package var body: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: DP.Space.xl) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("设置").font(DP.display).foregroundStyle(DP.ink)
                        Text("改了马上生效，会自动保存").font(DP.callout).foregroundStyle(DP.ink2)
                    }
                    .id("top")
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
            .safeAreaInset(edge: .top, spacing: 0) { Color.clear.frame(height: 36) }
            .onChange(of: model.scrollTarget) { _, t in
                guard let t else { return }
                // 第一块直接回到页面最上面（连页面标题一起看到）
                withAnimation(.easeInOut(duration: 0.3)) {
                    if t == .appearance { proxy.scrollTo("top", anchor: .top) } else { proxy.scrollTo(t, anchor: .top) }
                }
                model.scrollTarget = nil
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(DP.canvas)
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
        Section("外观") {
            Text("风格").font(DP.headline).foregroundStyle(DP.ink)
            Text("窗口、面板和桌宠的对话气泡一起换").font(DP.callout).foregroundStyle(DP.ink3)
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
    @ViewState private var hover = false
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        let t = theme
        let r = 12 * t.roundness
        Button(action: action) {
            VStack(alignment: .leading, spacing: 7) {
                ZStack(alignment: .topTrailing) {
                    // 迷你卡片：纸面 + 标题 + 强调色按钮 + 三个属性色
                    VStack(alignment: .leading, spacing: 5) {
                        Text("Aa 桌宠")
                            .font(Font(DPFonts.nsFont(13, .semibold, design: t.titleDesign) as CTFont))
                            .foregroundStyle(t.ink.color(scheme))
                            .lineLimit(1)
                        HStack(spacing: 3) {
                            ForEach([t.amber, t.rose, t.sage].indices, id: \.self) { i in
                                Circle().fill([t.amber, t.rose, t.sage][i].color(scheme)).frame(width: 6, height: 6)
                            }
                        }
                        Capsule().fill(t.accent.color(scheme)).frame(width: 34, height: 9)
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(t.surface.color(scheme), in: RoundedRectangle(cornerRadius: r * 0.7, style: .continuous))
                    .padding(7)
                    .frame(maxWidth: .infinity)
                    .background(t.canvas.color(scheme), in: RoundedRectangle(cornerRadius: r, style: .continuous))
                    .overlay {
                        RoundedRectangle(cornerRadius: r, style: .continuous)
                            .strokeBorder(selected ? DP.accent : (hover ? DP.ink3.opacity(0.6) : DP.hairline),
                                          lineWidth: selected ? 2 : (hover ? 1 : 0.5))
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
                    Text(t.id == DPTheme.default.id ? "\(t.name) · 默认" : t.name)
                        .font(DP.text(12, selected ? .semibold : .medium)).foregroundStyle(DP.ink)
                    Text(t.palette).font(DP.text(10)).foregroundStyle(DP.ink3).lineLimit(1)
                }
                .padding(.horizontal, 2)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(DPPressStyle())
        .onHover { hover = $0 }
        .help(t.summary)
        .accessibilityLabel("风格：\(t.name)")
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
            DPSettingRow("桌宠大小", detail: PetSize.label(v), symbol: "arrow.up.left.and.arrow.down.right") {
                if v != PetSize.standard {
                    Button("恢复标准") { model.send(.setPetScale(PetSize.standard, done: true)) }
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
                    .accessibilityLabel("桌宠大小")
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
        Section("桌宠行为") {
            SettingToggleRow(title: "不用时自动躲到侧边",
                      detail: "一阵子不理它，它就走到屏幕边上探头看你。黏人的不太舍得走",
                      symbol: "arrow.right.to.line",
                      isOn: Binding(get: { model.state.autoHide }, set: { model.send(.setAutoHide($0)) }))
            DPDivider()
            SettingToggleRow(title: "在窗口上玩",
                      detail: "跳到别的窗口顶上走走、坐在边上晃腿。只看窗口在哪，不看内容",
                      symbol: "macwindow",
                      isOn: Binding(get: { model.state.windowPlay }, set: { model.send(.setWindowPlay($0)) }))
            DPDivider()
            TagalongRow(model: model)
            DPDivider()
            DPSettingRow("提醒频率", detail: model.state.reminders.detail, symbol: "bell.fill", tint: DP.amber) {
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
            DPSettingRow("鼠标跟班",
                         detail: who.map { "「\($0.name)」缩小了跟着鼠标跑，点不到、不挡东西。全屏、开视频会议时先不跟" }
                            ?? "挑一只缩小了跟着鼠标跑：鼠标停下它就坐在旁边，停久了会睡着",
                         symbol: "cursorarrow.motionlines") {
                Menu {
                    Button { model.send(.setTagalong(nil)) } label: {
                        if st.tagalongID == nil { Label("不要跟班", systemImage: "checkmark") } else { Text("不要跟班") }
                    }
                    if !st.tagalongOptions.isEmpty { Divider() }
                    ForEach(st.tagalongOptions) { o in
                        Button { model.send(.setTagalong(o.id)) } label: {
                            if o.id == st.tagalongID { Label(o.name, systemImage: "checkmark") } else { Text(o.name) }
                        }
                    }
                } label: {
                    Text(who?.name ?? "不要跟班")
                }
                .menuStyle(.borderlessButton)
                .fixedSize()
                .accessibilityLabel("鼠标跟班")
                .accessibilityValue(who?.name ?? "不要跟班")
            }
            HStack(spacing: DP.Space.m) {
                Text("跟班大小").font(DP.caption).foregroundStyle(DP.ink3)
                DPSegmented(TagalongSize.allCases, selection: st.tagalongSize, title: \.title) {
                    model.send(.setTagalongSize($0))
                }
                .accessibilityLabel("跟班大小")
                Text("中 = 桌宠的三分之一左右").font(DP.caption).foregroundStyle(DP.ink3)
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
                .buttonStyle(.plain)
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
        Section("电脑联动", detail: "桌宠会对你在电脑上做的事有反应。只看「发生了」，不看内容；都在本机判断，要权限的会写明用途。点「演示」马上看它怎么反应") {
            ForEach(Array(st.sensors.enumerated()), id: \.element.id) { i, s in
                if i > 0 { DPDivider() }
                SettingToggleRow(title: s.name, detail: s.permission.map { "\(s.detail)\n需要权限：\($0)" } ?? s.detail,
                          symbol: s.symbol, tint: DP.sage,
                          isOn: Binding(get: { s.isOn }, set: { model.send(.setSensor(s.id, $0)) }))
            }
            ForEach(st.links) { l in
                DPDivider()
                LinkRow(link: l, model: model)
                if l.id == "calendar" && l.isOn { CalendarOptions(model: model).padding(.leading, 40) }
            }
            DPDivider()
            SettingToggleRow(title: "全屏时安静",
                      detail: "全屏看视频、演示、玩全屏游戏时，桌宠不主动说话（你逗它照样回你）。开视频会议、番茄钟专注时也会自动安静"
                        + (st.quietNow.map { "\n现在：\($0)，安静着" } ?? ""),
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
                Text("提前").font(DP.body).foregroundStyle(DP.ink2)
                Picker("提前几分钟", selection: Binding(get: { st.calendarLead }, set: { model.send(.setCalendarLead($0)) })) {
                    ForEach(Self.leads, id: \.self) { Text("\($0) 分钟").tag($0) }
                }
                .labelsHidden()
                .fixedSize()
                Text("提醒").font(DP.body).foregroundStyle(DP.ink2)
                Spacer()
            }
            if st.calendars.isEmpty {
                Text("还没读到日历").font(DP.caption).foregroundStyle(DP.ink3)
            } else {
                Text("看这些日历里的日程（全天的、你拒绝了的不提醒）").font(DP.caption).foregroundStyle(DP.ink3)
                ForEach(st.calendars) { c in
                    Toggle(isOn: Binding(get: { c.isOn }, set: { model.send(.setCalendarOn(c.id, $0)) })) {
                        HStack(spacing: 6) {
                            Circle().fill(Color(red: Double((c.color >> 16) & 0xFF) / 255, green: Double((c.color >> 8) & 0xFF) / 255,
                                                blue: Double(c.color & 0xFF) / 255))
                                .frame(width: 9, height: 9)
                            Text(c.name).font(DP.body).foregroundStyle(DP.ink).lineLimit(1)
                        }
                    }
                    .toggleStyle(.checkbox)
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
        if let p = link.permission { detail += "\n需要权限：\(p)" }
        if !link.ready { detail += "\n还在做，现在可以先点「演示」看看" }
        if link.asking { detail += "\n请在系统弹出的框里点「允许」" }
        if link.blocked { detail += "\n没拿到权限：在「系统设置 → 隐私与安全性 → 文件和文件夹」里给 Tufty 打开，再回来打开这个开关" }
        return DPSettingRow(link.name, detail: detail, symbol: link.symbol, tint: link.blocked ? DP.brick : DP.sage) {
            HStack(spacing: DP.Space.s) {
                if link.blocked {
                    Button("去系统设置") { model.send(.openLinkPermission(link.id)) }
                        .dpButton(.secondary, size: .small)
                        .help("打开系统设置里的权限页面")
                }
                Button("演示") { model.send(.demoLink(link.id)) }
                    .dpButton(.ghost, size: .small)
                    .help("让一只桌宠马上演示这个反应")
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
        Section("快捷键") {
            DPSettingRow("隐藏 / 显示全部桌宠的快捷键", detail: st.hotKeyDetail, symbol: "eye.slash.fill",
                         tint: warn ? DP.brick : DP.accentText) {
                HStack(spacing: DP.Space.m) {
                    DPKeyCaps(st.hotKey.caps).opacity(st.hotKeyOn && !model.recording ? 1 : 0.4)
                    DPToggle("快捷键", isOn: Binding(get: { st.hotKeyOn }, set: { model.send(.setHotKeyOn($0)) }))
                }
            }
            if st.hotKeyOn {
                if model.recording {
                    Recorder(model: model).padding(.leading, 40)
                } else {
                    HStack(spacing: DP.Space.s) {
                        Button("修改…") { model.startRecording() }.dpButton(.secondary, size: .small)
                        if st.hotKey != .hidePetsDefault {
                            Button("恢复默认 \(HotKeySpec.hidePetsDefault.display)") { model.send(.resetHotKey) }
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
                        Text("按下新的组合键…").font(DP.body).foregroundStyle(DP.ink2)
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
                Button("取消") { model.cancelRecording() }.dpButton(.ghost, size: .small)
                Spacer(minLength: 0)
            }
            Text(model.recordProblem ?? "要带上 ⌃、⌥ 或 ⌘，比如 ⌃⌥P。按 Esc 取消")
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
        Section("通用") {
            DPSettingRow("开机自动启动", detail: loginDetail, symbol: "power", tint: DP.sage) {
                HStack(spacing: DP.Space.s) {
                    if st.loginItem == .needsApproval {
                        Button("去允许") { model.send(.openLoginItemSettings) }.dpButton(.secondary, size: .small)
                    }
                    DPToggle("开机自动启动", isOn: Binding(get: { st.loginItem == .on || st.loginItem == .needsApproval },
                                                     set: { model.send(.setLoginItem($0)) }))
                        .disabled(st.loginItem == .unavailable)
                }
            }
            DPDivider()
            DPSettingRow("数据", detail: "桌宠、照片和设置都存在 \(st.dataPath)", symbol: "folder.fill", tint: DP.ink2) {
                Button("在访达中显示") { model.send(.revealData) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow("出问题时", detail: "导出一份诊断报告（版本、设置开关、运行记录、崩溃摘要），打开看过再决定发不发给开发者。里面没有照片、名字、聊天",
                         symbol: "stethoscope", tint: DP.ink2) {
                Button("导出…") { model.send(.exportDiagnostics) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow("新手介绍", detail: "第一次打开时的那几页：能做什么、去哪找它", symbol: "sparkles", tint: DP.amber) {
                Button("再看一遍") { model.send(.showOnboarding) }.dpButton(.secondary, size: .small)
            }
            DPDivider()
            DPSettingRow("Tufty", detail: st.version.isEmpty ? "朋友照片做成的桌宠" : "版本 \(st.version) · 朋友照片做成的桌宠",
                         image: st.version.isEmpty ? nil : NSApplication.shared.applicationIconImage, fallbackSymbol: "pawprint.fill") {
                Button("退出 Tufty") { model.send(.quit) }.dpButton(.ghost, size: .small)
            }
        }
    }

    private var loginDetail: String {
        switch model.state.loginItem {
        case .unavailable: return "要从 Tufty.app 打开才能设置"
        case .off: return "登录 Mac 后桌宠自己出来"
        case .on: return "登录 Mac 后桌宠自己出来"
        case .needsApproval: return "还差一步：在系统设置的「登录项」里允许 Tufty"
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
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 760),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                          backing: .buffered, defer: true)
        window.title = "设置"
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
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
            window.orderFrontRegardless()
        }
    }

    package func close() { window.close() }

    /// 自测用
    package var nsWindow: NSWindow { window }
}
