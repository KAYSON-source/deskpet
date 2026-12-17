import SwiftUI
import PetCore

/// 「我的桌宠」详情里的人设：怎么称呼你、口头禅、说话风格、你们的关系、他会说的话。
/// 改完（回车、点别处、离开这页）自动保存；称呼和口头禅马上混进它说的话里
struct DPPersonaEditor: View {
    let pet: DPPetInfo
    /// 在桌面上（能试听）
    let canTry: Bool
    let save: (PetPersona) -> Void
    let tryIt: () -> Void

    private enum Field: Hashable { case nickname, phrase, style, relationship, examples }

    @ViewState private var draft: PetPersona
    @ViewState private var newPhrase = ""
    @ViewState private var examplesText: String
    @FocusState private var focus: Field?

    init(pet: DPPetInfo, canTry: Bool, save: @escaping (PetPersona) -> Void, tryIt: @escaping () -> Void) {
        self.pet = pet; self.canTry = canTry; self.save = save; self.tryIt = tryIt
        _draft = ViewState(wrappedValue: pet.persona)
        _examplesText = ViewState(wrappedValue: pet.persona.examples.joined(separator: "\n"))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(Tr.s("pets.persona.title")).font(DP.headline).foregroundStyle(StickerPalette.ink)
            VStack(alignment: .leading, spacing: 14) {
                row(Tr.s("pets.persona.nickname")) {
                    TextField("", text: $draft.nickname, prompt: Text(Tr.s("pets.persona.nickname.placeholder")))
                        .textFieldStyle(.plain)
                        .focused($focus, equals: .nickname)
                        .onSubmit(commit)
                        .onChange(of: draft.nickname) { _, v in clip(&draft.nickname, v, PetPersona.maxNickname) }
                        .modifier(FieldBox(focused: focus == .nickname))
                        .frame(maxWidth: .infinity)
                }
                row(Tr.s("pets.persona.catchphrases")) { phrases }
                row(Tr.s("pets.persona.style")) {
                    editor($draft.style, field: .style, height: 52,
                           placeholder: Tr.s("pets.persona.style.placeholder"))
                        .onChange(of: draft.style) { _, v in clip(&draft.style, v, PetPersona.maxStyle) }
                }
                row(Tr.s("pets.persona.relationship")) {
                    TextField("", text: $draft.relationship, prompt: Text(Tr.s("pets.persona.relationship.placeholder")))
                        .textFieldStyle(.plain)
                        .focused($focus, equals: .relationship)
                        .onSubmit(commit)
                        .onChange(of: draft.relationship) { _, v in clip(&draft.relationship, v, PetPersona.maxRelationship) }
                        .modifier(FieldBox(focused: focus == .relationship))
                }
                row(Tr.s("pets.persona.examples")) {
                    editor($examplesText, field: .examples, height: 62,
                           placeholder: Tr.s("pets.persona.examples.placeholder"))
                }
                HStack(spacing: 10) {
                    Button { commit(); tryIt() } label: { Label(Tr.s("pets.persona.try"), systemImage: "text.bubble") }
                        .dpButton(.secondary, size: .small)
                        .disabled(!canTry)
                        .help(canTry ? Tr.s("pets.persona.try.help") : Tr.s("pets.persona.try.help.notOnDesk"))
                    Text(hint).font(DP.caption).foregroundStyle(DP.ink3).fixedSize(horizontal: false, vertical: true)
                }
            }
            .padding(DP.Space.m + 2)
            .background(DP.surface, in: RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: DP.Radius.m, style: .continuous).strokeBorder(DP.hairline, lineWidth: 0.5) }
            .frame(maxWidth: 420)
        }
        .onChange(of: focus) { old, _ in if old != nil { commit() } }
        // 别处改了人设（以后模型帮你写的初稿）：没在输入时跟着显示
        .onChange(of: pet.persona) { _, p in
            guard focus == nil else { return }
            draft = p
            examplesText = p.examples.joined(separator: "\n")
        }
        .onDisappear(perform: commit)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(Tr.s("pets.persona.title"))
    }

    private var hint: String {
        Tr.s("pets.persona.hint")
    }

    // MARK: 口头禅：一个个小标签，点 × 删掉；最后一个输入框回车加一句

    private var phrases: some View {
        DPFlow(spacing: 6) {
            ForEach(draft.catchphrases, id: \.self) { c in
                HStack(spacing: 4) {
                    Text(c).font(DP.text(12, .medium)).foregroundStyle(DP.ink)
                    Button {
                        draft.catchphrases.removeAll { $0 == c }
                        commit()
                    } label: {
                        Image(systemName: "xmark").font(.system(size: 8, weight: .bold)).foregroundStyle(DP.ink3)
                    }
                    .buttonStyle(DPPressStyle(radius: 100))
                    .help(Tr.s("pets.persona.catchphrase.remove.help", ["口头禅": c]))
                    .accessibilityLabel(Tr.s("pets.persona.catchphrase.remove.a11y", ["口头禅": c]))
                }
                .padding(.leading, 9).padding(.trailing, 7)
                .frame(height: 24)
                .background(DP.accentSoft, in: Capsule())
            }
            if draft.catchphrases.count < PetPersona.maxCatchphrases {
                TextField("", text: $newPhrase, prompt: Text(draft.catchphrases.isEmpty ? Tr.s("pets.persona.catchphrase.placeholder.first") : Tr.s("pets.persona.catchphrase.placeholder.more")))
                    .textFieldStyle(.plain)
                    .font(DP.text(12))
                    .focused($focus, equals: .phrase)
                    .onSubmit(addPhrase)
                    .onChange(of: newPhrase) { _, v in clip(&newPhrase, v, PetPersona.maxCatchphrase) }
                    .frame(width: 196, height: 24)
                    .padding(.horizontal, 8)
                    .background(DP.raised, in: Capsule())
                    .overlay { Capsule().strokeBorder(focus == .phrase ? DP.accent : DP.hairline, lineWidth: focus == .phrase ? 1.5 : 0.5) }
            }
        }
    }

    /// 输入框里打了还没回车的那句：收进口头禅
    private func takePendingPhrase() {
        let s = newPhrase.trimmingCharacters(in: .whitespacesAndNewlines)
        newPhrase = ""
        guard !s.isEmpty, !draft.catchphrases.contains(s), draft.catchphrases.count < PetPersona.maxCatchphrases else { return }
        draft.catchphrases.append(s)
    }

    private func addPhrase() {
        takePendingPhrase()
        commit()
        focus = .phrase       // 接着加下一句
    }

    // MARK: -

    private func row<C: View>(_ title: String, @ViewBuilder _ content: () -> C) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(title).font(DP.text(12, .semibold)).foregroundStyle(DP.ink2)
            content()
        }
    }

    private func editor(_ text: Binding<String>, field: Field, height: CGFloat, placeholder: String) -> some View {
        ZStack(alignment: .topLeading) {
            if text.wrappedValue.isEmpty {
                Text(placeholder).font(DP.body).foregroundStyle(DP.ink3)
                    .padding(.vertical, 1)
                    .allowsHitTesting(false)
            }
            // 多行框自带约 5 点的内边距：往回收一点，字和单行框对齐
            TextEditor(text: text)
                .font(DP.body)
                .foregroundStyle(DP.ink)
                .scrollContentBackground(.hidden)
                .focused($focus, equals: field)
                .padding(.horizontal, -5)
        }
        .frame(height: height)
        .modifier(FieldBox(focused: focus == field))
    }

    private func clip(_ target: inout String, _ v: String, _ n: Int) {
        if v.count > n { target = String(v.prefix(n)) }
    }

    /// 存档：整理一下（去空白、截长度），和现在存的一样就不存
    private func commit() {
        if focus != .phrase { takePendingPhrase() }
        var p = draft
        p.examples = PetPersona.lines(examplesText)
        let clean = p.cleaned()
        guard clean != pet.persona.cleaned() else { return }
        save(clean)
    }
}

/// 输入框外面的一圈：凸起的底 + 描边，正在输入时描边变成强调色
struct FieldBox: ViewModifier {
    let focused: Bool
    func body(content: Content) -> some View {
        content
            .font(DP.body)
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
            .background(DP.raised, in: RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous))
            .overlay {
                RoundedRectangle(cornerRadius: DP.Radius.s, style: .continuous)
                    .strokeBorder(focused ? DP.accent : DP.hairline, lineWidth: focused ? 1.5 : 0.5)
            }
    }
}

/// 一排排自动换行的小东西（口头禅标签）
struct DPFlow: Layout {
    var spacing: CGFloat = 6

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width ?? 400
        var x: CGFloat = 0, y: CGFloat = 0, line: CGFloat = 0, widest: CGFloat = 0
        for s in subviews {
            let size = s.sizeThatFits(.unspecified)
            if x > 0 && x + size.width > width { x = 0; y += line + spacing; line = 0 }
            x += size.width + spacing
            widest = max(widest, x - spacing)
            line = max(line, size.height)
        }
        return CGSize(width: proposal.width ?? widest, height: y + line)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var x = bounds.minX, y = bounds.minY, line: CGFloat = 0
        for s in subviews {
            let size = s.sizeThatFits(.unspecified)
            if x > bounds.minX && x + size.width > bounds.maxX { x = bounds.minX; y += line + spacing; line = 0 }
            s.place(at: CGPoint(x: x, y: y), proposal: ProposedViewSize(size))
            x += size.width + spacing
            line = max(line, size.height)
        }
    }
}
