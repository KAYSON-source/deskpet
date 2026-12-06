import AppKit
import SwiftUI
import PetCore

// 设置页「会说话」一块：开关、用谁的模型、Claude 的 Key 和档位、每天上限和花费、带不带具体内容、试一试、看看会发什么

struct VoiceSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        let s = v.settings
        Section("会说话", detail: "让桌宠用 AI 按它的人设说话。默认关：不打开一个字都不往外发；只发文字，照片永远不发") {
            SettingToggleRow(title: "让它用 AI 说话",
                      detail: s.on ? "开着：用下面选的模型。没网、出错、到了上限时照常用内置台词"
                                   : "关着：桌宠用内置台词（加上人设里的称呼和口头禅）",
                      symbol: "text.bubble.fill", tint: DP.rose,
                      isOn: Binding(get: { s.on }, set: { model.send(.setVoiceOn($0)) }))
            if s.on {
                DPDivider()
                DPSettingRow("用谁的模型", detail: engineDetail(s.engine), symbol: s.engine == .apple ? "apple.logo" : "sparkle",
                             tint: DP.accentText) {
                    DPSegmented(VoiceEngineKind.allCases, selection: s.engine, title: \.title) { model.send(.setVoiceEngine($0)) }
                }
                Group {
                    if s.engine == .apple { AppleStatus(model: model) } else { ClaudeOptions(model: model) }
                }
                .padding(.leading, 40)
                DPDivider()
                SettingToggleRow(title: "台词里带具体内容",
                          detail: s.shareDetails ? "开着：台词本里的话可以说出文件名、会议名、游戏名（在这台 Mac 上填进去，名字不发给模型）"
                                                 : "关着：台词本里只说「下载好了一个文件」「10 点半有个会」，不说名字",
                          symbol: "doc.text.magnifyingglass", tint: DP.amber,
                          isOn: Binding(get: { s.shareDetails }, set: { model.send(.setVoiceShare($0)) }))
                DPDivider()
                BookRow(model: model)
                DPDivider()
                TryRow(model: model)
                DPDivider()
                ChatHistoryRow(model: model)
                if v.fake {
                    Label("这是测试用的数据副本：用假模型，不联网、不花钱", systemImage: "testtube.2")
                        .font(DP.caption).foregroundStyle(DP.ink3)
                        .padding(.leading, 40)
                }
            } else if v.chatCount > 0 {
                DPDivider()
                ChatHistoryRow(model: model)
            }
        }
    }

    private func engineDetail(_ e: VoiceEngineKind) -> String {
        switch e {
        case .apple: return "免费，在这台 Mac 上生成，不联网、不出电脑。短句够用，聊久了语气会平一些"
        case .claude: return "说话更像人。用你自己的 API Key，文字发到 Anthropic 的服务器，按用量付钱"
        }
    }
}

/// 本机模型能不能用
private struct AppleStatus: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        HStack(alignment: .firstTextBaseline, spacing: DP.Space.s) {
            Image(systemName: v.appleOK ? "checkmark.circle.fill" : "exclamationmark.circle.fill")
                .foregroundStyle(v.appleOK ? DP.sage : DP.amber)
            Text(v.appleWhy).font(DP.callout).foregroundStyle(DP.ink2).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
            if !v.appleOK {
                Button("打开系统设置") { model.send(.openAppleIntelligenceSettings) }
                    .dpButton(.secondary, size: .small)
                    .help("系统设置 → Apple 智能与 Siri")
            }
        }
        .padding(.vertical, DP.Space.xs)
    }
}

/// Claude：Key、用哪一档、每天上限和花费
private struct ClaudeOptions: View {
    @ObservedObject var model: DPSettingsModel
    @ViewState private var draft = ""
    @FocusState private var focused: Bool

    var body: some View {
        let v = model.state.voice
        VStack(alignment: .leading, spacing: DP.Space.m) {
            key(v)
            VStack(alignment: .leading, spacing: 6) {
                Text("用哪一档").font(DP.caption).foregroundStyle(DP.ink3)
                ForEach(ClaudeModel.allCases, id: \.self) { m in
                    ModelChoice(model: m, selected: v.settings.model == m) { model.send(.setVoiceModel(m)) }
                }
            }
            spend(v)
        }
        .padding(.vertical, DP.Space.xs)
    }

    @ViewBuilder private func key(_ v: DPVoiceInfo) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            if let masked = v.keyMasked {
                HStack(spacing: DP.Space.s) {
                    Image(systemName: "key.fill").foregroundStyle(DP.sage)
                    Text("API Key 已保存：").font(DP.body).foregroundStyle(DP.ink)
                    Text(masked).font(DP.body.monospaced()).foregroundStyle(DP.ink2)
                    Spacer(minLength: 0)
                    Button("删掉") { model.send(.deleteVoiceKey) }
                        .dpButton(.ghost, size: .small)
                        .help("从钥匙串里删掉这个 Key")
                }
                Text("存在这台 Mac 的钥匙串里，不写进设置文件").font(DP.caption).foregroundStyle(DP.ink3)
            } else {
                Text("API Key").font(DP.caption).foregroundStyle(DP.ink3)
                HStack(spacing: DP.Space.s) {
                    SecureField("", text: $draft, prompt: Text("粘贴 sk-ant- 开头的 Key"))
                        .textFieldStyle(.plain)
                        .focused($focused)
                        .onSubmit(save)
                        .modifier(FieldBox(focused: focused))
                        .frame(maxWidth: 300)
                        .accessibilityLabel("Claude API Key")
                    Button("保存", action: save)
                        .dpButton(.secondary, size: .small)
                        .disabled(draft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    Spacer(minLength: 0)
                }
                HStack(spacing: 4) {
                    Text("还没有？去 Claude 控制台建一个（要先充值）。只存在这台 Mac 的钥匙串里")
                        .font(DP.caption).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true)
                    Button("打开控制台") { model.send(.openClaudeConsole) }
                        .dpButton(.ghost, size: .small)
                }
            }
            if let note = v.keyNote {
                Label(note, systemImage: "exclamationmark.triangle.fill")
                    .font(DP.callout).foregroundStyle(DP.brick)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private func save() {
        let k = draft
        guard !k.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return }
        draft = ""
        model.send(.saveVoiceKey(k))
    }

    @ViewBuilder private func spend(_ v: DPVoiceInfo) -> some View {
        let choices = VoiceSettings.capChoices
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: DP.Space.s) {
                Text("每天最多花").font(DP.body).foregroundStyle(DP.ink2)
                Picker("每天最多花", selection: Binding(get: { choices.firstIndex(of: v.settings.dailyCap) ?? 1 },
                                                    set: { model.send(.setVoiceCap(choices[$0])) })) {
                    ForEach(choices.indices, id: \.self) { i in Text(Self.capTitle(choices[i])).tag(i) }
                }
                .labelsHidden()
                .fixedSize()
                Text("到了就用内置台词，第二天自动恢复").font(DP.caption).foregroundStyle(DP.ink3)
                Spacer(minLength: 0)
            }
            HStack(spacing: 6) {
                Image(systemName: "chart.bar.fill").foregroundStyle(v.overCap ? DP.brick : DP.ink3)
                Text("今天 \(v.spentToday)（\(v.requestsToday) 次）· 这个月 \(v.spentMonth)")
                    .font(DP.number).foregroundStyle(DP.ink2)
                if v.overCap {
                    Text("今天到上限了").font(DP.caption).foregroundStyle(DP.brick)
                }
            }
            Text("按官方价格估算，以 Claude 控制台的账单为准").font(DP.caption).foregroundStyle(DP.ink3)
        }
    }

    static func capTitle(_ c: Double?) -> String {
        guard let c else { return "不设上限" }
        let usd = c == c.rounded() ? String(format: "$%.0f", c) : String(format: "$%.1f", c)
        return "\(usd)（约 \(Int((c * 7).rounded())) 元）"
    }
}

/// 一档模型：单选圆点 + 名字 + 一句话 + 每句大概多少钱
private struct ModelChoice: View {
    let model: ClaudeModel
    let selected: Bool
    let pick: () -> Void
    @ViewState private var hover = false

    var body: some View {
        Button(action: pick) {
            HStack(spacing: DP.Space.s) {
                Image(systemName: selected ? "largecircle.fill.circle" : "circle")
                    .font(.system(size: 13))
                    .foregroundStyle(selected ? DP.accent : DP.ink3)
                Text(model.title).font(DP.text(13, selected ? .semibold : .regular)).foregroundStyle(DP.ink)
                Text(model == .opus ? "\(model.blurb) · 默认" : model.blurb).font(DP.callout).foregroundStyle(DP.ink3)
                Spacer(minLength: DP.Space.s)
                Text("每句\(Self.perChat(model))").font(DP.number).foregroundStyle(DP.ink2)
            }
            .padding(.horizontal, 8)
            .frame(height: 28)
            .background(selected ? DP.accentSoft : DP.ink.opacity(hover ? 0.04 : 0),
                        in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hover = $0 }
        .frame(maxWidth: 440)
        .accessibilityLabel("\(model.title)，\(model.blurb)，每句\(Self.perChat(model))")
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// 聊一句大概多少钱：人设 + 最近的聊天约 2000 token 进去，回答 + 思考约 300 token 出来
    static func perChat(_ m: ClaudeModel) -> String {
        let c = m.price.cost(VoiceUsage(input: 2000, output: 300))
        return c >= 0.001 ? String(format: "约 $%.3f", c) : String(format: "约 $%.4f", c)
    }
}

/// 事件台词本：每只一本，写好了几句、什么时候写的、给你看几句；「现在重写」
private struct BookRow: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        VStack(alignment: .leading, spacing: DP.Space.s) {
            DPSettingRow("事件台词本",
                         detail: "按人设给每只写一本台词（下载好了、要开会、电脑热、打字很久……），平时直接从里面挑：不慢、没网也行。每天重写一次，改了人设马上重写"
                            + (v.settings.engine == .claude && !v.fake ? "（Claude 每只每次约 \(Self.perBook(v.settings.model))）" : ""),
                         symbol: "book.closed.fill", tint: DP.amber) {
                Button("现在重写") { model.send(.rewriteBooks) }
                    .dpButton(.secondary, size: .small)
                    .disabled(v.books.contains { $0.state == .writing })
                    .help("给桌面上的每只马上重写一本")
            }
            ForEach(v.books) { b in BookLine(book: b) }
        }
    }

    /// 写一本大概多少钱：人设 + 请求约 1500 token 进去，台词 + 思考约 2000 token 出来
    static func perBook(_ m: ClaudeModel) -> String {
        let c = m.price.cost(VoiceUsage(input: 1500, output: 2000))
        return c >= 0.001 ? String(format: "$%.3f", c) : String(format: "$%.4f", c)
    }
}

private struct BookLine: View {
    let book: DPBookInfo

    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            HStack(spacing: 6) {
                Text(book.name).font(DP.text(13, .semibold)).foregroundStyle(DP.ink)
                switch book.state {
                case .writing:
                    ProgressView().controlSize(.mini)
                    Text("正在写…").font(DP.callout).foregroundStyle(DP.ink2)
                case .failed(let why):
                    Image(systemName: "exclamationmark.circle.fill").foregroundStyle(DP.brick)
                    Text("没写成：\(why)").font(DP.callout).foregroundStyle(DP.brick).lineLimit(2)
                case .idle:
                    EmptyView()
                }
                if book.state != .writing {
                    Text(status).font(DP.callout).foregroundStyle(DP.ink3)
                }
                Spacer(minLength: 0)
            }
            if !book.sample.isEmpty {
                Text(book.sample.map { "「\($0)」" }.joined(separator: " "))
                    .font(DP.caption).foregroundStyle(DP.ink2)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .textSelection(.enabled)
            }
        }
        .padding(.leading, 40)
    }

    private var status: String {
        guard book.count > 0, let w = book.written else {
            return book.state == .idle ? "还没有，先用内置台词" : ""
        }
        if !book.usable { return "\(book.count) 句 · \(w) · 太旧了，先用内置台词" }
        if case .failed = book.state { return "先用旧的 \(book.count) 句 · \(w)" }
        return "\(book.count) 句 · \(w)"
    }
}

/// 聊天记录：一共几句、清空
private struct ChatHistoryRow: View {
    @ObservedObject var model: DPSettingsModel
    @ViewState private var confirming = false

    var body: some View {
        let n = model.state.voice.chatCount
        DPSettingRow("聊天记录",
                     detail: (n == 0 ? "还没有。" : "一共 \(n) 句，") + "只存在这台 Mac 上；每次只带最近 \(VoicePrompt.historyLimit) 句给模型。右键桌宠「跟它说话…」或者双击它开始聊",
                     symbol: "text.bubble", tint: DP.ink2) {
            Button("清空") { confirming = true }
                .dpButton(.ghost, size: .small)
                .disabled(n == 0)
                .confirmationDialog("清空全部桌宠的聊天记录？", isPresented: $confirming) {
                    Button("清空", role: .destructive) { model.send(.clearChats) }
                    Button("算了", role: .cancel) {}
                } message: {
                    Text("清空后找不回来。它们说话的样子（人设）不受影响")
                }
        }
    }
}

/// 试一试 + 看看会发什么
private struct TryRow: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        let claude = v.settings.engine == .claude
        VStack(alignment: .leading, spacing: DP.Space.s) {
            DPSettingRow("试一试",
                         detail: "桌面上的一只桌宠用现在选的模型回你一句" + (claude && !v.fake ? "（会真的花一点钱，\(v.settings.model.title) 每句\(ModelChoice.perChat(v.settings.model))）" : ""),
                         symbol: "play.circle.fill", tint: DP.sage) {
                HStack(spacing: DP.Space.s) {
                    Button(v.preview == nil ? "看看会发什么" : "收起") { model.send(.toggleVoicePreview) }
                        .dpButton(.ghost, size: .small)
                        .help("把这次会发给模型的完整文字给你看")
                    Button("试一试") { model.send(.tryVoice) }
                        .dpButton(.primary, size: .small)
                        .disabled(v.trying)
                }
            }
            if v.trying {
                HStack(spacing: 6) {
                    ProgressView().controlSize(.small)
                    Text("等它回话…").font(DP.callout).foregroundStyle(DP.ink2)
                }
                .padding(.leading, 40)
            } else if let r = v.tryResult {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    Image(systemName: r.ok ? "checkmark.circle.fill" : "xmark.circle.fill")
                        .foregroundStyle(r.ok ? DP.sage : DP.brick)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(r.text).font(DP.body).foregroundStyle(DP.ink).fixedSize(horizontal: false, vertical: true)
                            .textSelection(.enabled)
                        if !r.detail.isEmpty {
                            Text(r.detail).font(DP.caption).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }
                .padding(.leading, 40)
            }
            if let p = v.preview {
                VStack(alignment: .leading, spacing: 4) {
                    Text("下面是「试一试」会发出去的全部文字（只有这些，没有照片）")
                        .font(DP.caption).foregroundStyle(DP.ink3)
                    ScrollView {
                        Text(p)
                            .font(.system(size: 11, design: .monospaced))
                            .foregroundStyle(DP.ink2)
                            .textSelection(.enabled)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(10)
                    }
                    .frame(height: 220)
                    .background(DP.raised, in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
                    .overlay {
                        RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5)
                    }
                }
                .padding(.leading, 40)
            }
        }
    }
}
