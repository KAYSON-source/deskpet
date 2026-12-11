import AppKit
import SwiftUI
import PetCore

// 设置页「会说话」一块：开关、用谁的模型、Claude 的 Key 和档位、每天上限和花费、带不带具体内容、试一试、看看会发什么

struct VoiceSection: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        let s = v.settings
        Section(Tr.s("talk.title"), detail: Tr.s("talk.detail")) {
            SettingToggleRow(title: Tr.s("talk.on.title"),
                      detail: s.on ? Tr.s("talk.on.detailOn")
                                   : Tr.s("talk.on.detailOff"),
                      symbol: "text.bubble.fill", tint: DP.rose,
                      isOn: Binding(get: { s.on }, set: { model.send(.setVoiceOn($0)) }))
            if s.on {
                DPDivider()
                DPSettingRow(Tr.s("talk.engine.title"), detail: engineDetail(s.engine), symbol: s.engine == .apple ? "apple.logo" : "sparkle",
                             tint: DP.accentText) {
                    DPSegmented(VoiceEngineKind.allCases, selection: s.engine, title: \.title) { model.send(.setVoiceEngine($0)) }
                }
                Group {
                    if s.engine == .apple { AppleStatus(model: model) } else { ClaudeOptions(model: model) }
                }
                .padding(.leading, 40)
                DPDivider()
                SettingToggleRow(title: Tr.s("talk.share.title"),
                          detail: s.shareDetails ? Tr.s("talk.share.detailOn")
                                                 : Tr.s("talk.share.detailOff"),
                          symbol: "doc.text.magnifyingglass", tint: DP.amber,
                          isOn: Binding(get: { s.shareDetails }, set: { model.send(.setVoiceShare($0)) }))
                DPDivider()
                BookRow(model: model)
                DPDivider()
                TryRow(model: model)
                DPDivider()
                ChatHistoryRow(model: model)
                if v.fake {
                    Label(Tr.s("talk.fakeNote"), systemImage: "testtube.2")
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
        case .apple: return Tr.s("talk.engine.apple.detail")
        case .claude: return Tr.s("talk.engine.claude.detail")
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
                Button(Tr.s("talk.apple.openSettings")) { model.send(.openAppleIntelligenceSettings) }
                    .dpButton(.secondary, size: .small)
                    .help(Tr.s("talk.apple.openSettingsHelp"))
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
                Text(Tr.s("talk.claude.tier")).font(DP.caption).foregroundStyle(DP.ink3)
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
                    Text(Tr.s("talk.claude.key.saved")).font(DP.body).foregroundStyle(DP.ink)
                    Text(masked).font(DP.body.monospaced()).foregroundStyle(DP.ink2)
                    Spacer(minLength: 0)
                    Button(Tr.s("talk.claude.key.delete")) { model.send(.deleteVoiceKey) }
                        .dpButton(.ghost, size: .small)
                        .help(Tr.s("talk.claude.key.deleteHelp"))
                }
                Text(Tr.s("talk.claude.key.savedNote")).font(DP.caption).foregroundStyle(DP.ink3)
            } else {
                Text("API Key").font(DP.caption).foregroundStyle(DP.ink3)
                HStack(spacing: DP.Space.s) {
                    SecureField("", text: $draft, prompt: Text(Tr.s("talk.claude.key.placeholder")))
                        .textFieldStyle(.plain)
                        .focused($focused)
                        .onSubmit(save)
                        .modifier(FieldBox(focused: focused))
                        .frame(maxWidth: 300)
                        .accessibilityLabel("Claude API Key")
                    Button(Tr.s("talk.claude.key.save"), action: save)
                        .dpButton(.secondary, size: .small)
                        .disabled(draft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    Spacer(minLength: 0)
                }
                HStack(spacing: 4) {
                    Text(Tr.s("talk.claude.key.missingHint"))
                        .font(DP.caption).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true)
                    Button(Tr.s("talk.claude.key.openConsole")) { model.send(.openClaudeConsole) }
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
                Text(Tr.s("talk.claude.cap.label")).font(DP.body).foregroundStyle(DP.ink2)
                Picker(Tr.s("talk.claude.cap.label"), selection: Binding(get: { choices.firstIndex(of: v.settings.dailyCap) ?? 1 },
                                                    set: { model.send(.setVoiceCap(choices[$0])) })) {
                    ForEach(choices.indices, id: \.self) { i in Text(Self.capTitle(choices[i])).tag(i) }
                }
                .labelsHidden()
                .fixedSize()
                Text(Tr.s("talk.claude.cap.hint")).font(DP.caption).foregroundStyle(DP.ink3)
                Spacer(minLength: 0)
            }
            HStack(spacing: 6) {
                Image(systemName: "chart.bar.fill").foregroundStyle(v.overCap ? DP.brick : DP.ink3)
                Text(Tr.s("talk.claude.cap.spent", ["今天花的": v.spentToday, "次数": "\(v.requestsToday)", "这个月花的": v.spentMonth]))
                    .font(DP.number).foregroundStyle(DP.ink2)
                if v.overCap {
                    Text(Tr.s("talk.claude.cap.over")).font(DP.caption).foregroundStyle(DP.brick)
                }
            }
            Text(Tr.s("talk.claude.cap.estimate")).font(DP.caption).foregroundStyle(DP.ink3)
        }
    }

    static func capTitle(_ c: Double?) -> String {
        guard let c else { return Tr.s("talk.claude.cap.none") }
        let usd = c == c.rounded() ? String(format: "$%.0f", c) : String(format: "$%.1f", c)
        return Tr.s("talk.claude.cap.option", ["美元": usd, "人民币": "\(Int((c * 7).rounded()))"])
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
                Text(model == .opus ? Tr.s("talk.claude.model.defaultBlurb", ["说明": model.blurb]) : model.blurb).font(DP.callout).foregroundStyle(DP.ink3)
                Spacer(minLength: DP.Space.s)
                Text(Tr.s("talk.claude.model.perChat", ["价钱": Self.perChat(model)])).font(DP.number).foregroundStyle(DP.ink2)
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
        .accessibilityLabel(Tr.s("talk.claude.model.a11y", ["名字": model.title, "说明": model.blurb, "价钱": Self.perChat(model)]))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// 聊一句大概多少钱：人设 + 最近的聊天约 2000 token 进去，回答 + 思考约 300 token 出来
    static func perChat(_ m: ClaudeModel) -> String {
        let c = m.price.cost(VoiceUsage(input: 2000, output: 300))
        return Tr.s("talk.claude.model.about", ["价钱": c >= 0.001 ? String(format: "$%.3f", c) : String(format: "$%.4f", c)])
    }
}

/// 事件台词本：每只一本，写好了几句、什么时候写的、给你看几句；「现在重写」
private struct BookRow: View {
    @ObservedObject var model: DPSettingsModel

    var body: some View {
        let v = model.state.voice
        VStack(alignment: .leading, spacing: DP.Space.s) {
            DPSettingRow(Tr.s("talk.books.title"),
                         detail: Tr.s("talk.books.detail")
                            + (v.settings.engine == .claude && !v.fake ? Tr.s("talk.books.claudeCost", ["价钱": Self.perBook(v.settings.model)]) : ""),
                         symbol: "book.closed.fill", tint: DP.amber) {
                Button(Tr.s("talk.books.rewrite")) { model.send(.rewriteBooks) }
                    .dpButton(.secondary, size: .small)
                    .disabled(v.books.contains { $0.state == .writing })
                    .help(Tr.s("talk.books.rewriteHelp"))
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
                    Text(Tr.s("talk.books.writing")).font(DP.callout).foregroundStyle(DP.ink2)
                case .failed(let why):
                    Image(systemName: "exclamationmark.circle.fill").foregroundStyle(DP.brick)
                    Text(Tr.s("talk.books.failed", ["原因": why])).font(DP.callout).foregroundStyle(DP.brick).lineLimit(2)
                case .idle:
                    EmptyView()
                }
                if book.state != .writing {
                    Text(status).font(DP.callout).foregroundStyle(DP.ink3)
                }
                Spacer(minLength: 0)
            }
            if !book.sample.isEmpty {
                Text(book.sample.map { Tr.s("talk.books.sampleLine", ["台词": $0]) }.joined(separator: " "))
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
            return book.state == .idle ? Tr.s("talk.books.none") : ""
        }
        if !book.usable { return Tr.s("talk.books.stale", ["个数": "\(book.count)", "时间": w]) }
        if case .failed = book.state { return Tr.s("talk.books.oldInUse", ["个数": "\(book.count)", "时间": w]) }
        return Tr.s("talk.books.count", ["个数": "\(book.count)", "时间": w])
    }
}

/// 聊天记录：一共几句、清空
private struct ChatHistoryRow: View {
    @ObservedObject var model: DPSettingsModel
    @ViewState private var confirming = false

    var body: some View {
        let n = model.state.voice.chatCount
        DPSettingRow(Tr.s("talk.history.title"),
                     detail: n == 0 ? Tr.s("talk.history.detailEmpty", ["上限": "\(VoicePrompt.historyLimit)"])
                                    : Tr.s("talk.history.detail", ["个数": "\(n)", "上限": "\(VoicePrompt.historyLimit)"]),
                     symbol: "text.bubble", tint: DP.ink2) {
            Button(Tr.s("talk.history.clear")) { confirming = true }
                .dpButton(.ghost, size: .small)
                .disabled(n == 0)
                .confirmationDialog(Tr.s("talk.history.confirm.title"), isPresented: $confirming) {
                    Button(Tr.s("talk.history.confirm.clear"), role: .destructive) { model.send(.clearChats) }
                    Button(Tr.s("talk.history.confirm.cancel"), role: .cancel) {}
                } message: {
                    Text(Tr.s("talk.history.confirm.message"))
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
            DPSettingRow(Tr.s("talk.try.title"),
                         detail: Tr.s("talk.try.detail") + (claude && !v.fake ? Tr.s("talk.try.cost", ["模型": v.settings.model.title, "价钱": ModelChoice.perChat(v.settings.model)]) : ""),
                         symbol: "play.circle.fill", tint: DP.sage) {
                HStack(spacing: DP.Space.s) {
                    Button(v.preview == nil ? Tr.s("talk.try.preview") : Tr.s("talk.try.collapse")) { model.send(.toggleVoicePreview) }
                        .dpButton(.ghost, size: .small)
                        .help(Tr.s("talk.try.previewHelp"))
                    Button(Tr.s("talk.try.button")) { model.send(.tryVoice) }
                        .dpButton(.primary, size: .small)
                        .disabled(v.trying)
                }
            }
            if v.trying {
                HStack(spacing: 6) {
                    ProgressView().controlSize(.small)
                    Text(Tr.s("talk.try.waiting")).font(DP.callout).foregroundStyle(DP.ink2)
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
                    Text(Tr.s("talk.try.previewNote"))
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
