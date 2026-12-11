import AppKit
import PetCore
import PetStage
import PetUI
import PetVoice

// 会说话（第 4 阶段）：选哪张嘴、拼发出去的文字、记账、设置页的「试一试」「看看会发什么」。
// 测试副本一律用假模型（不联网、不花钱），Key 也只放在内存里

extension AppDelegate {
    /// 「试一试」时替你说的那句
    static let voiceTryMessage = "我在设置里试试你，跟我打个招呼吧"   // tr:keep L4：给模型的提示词

    /// 现在该用哪张嘴；用不了就说为什么。paid = 要记账的 Claude 档位（本机模型免费）
    func voiceEngine() -> Result<(engine: VoiceEngine, paid: ClaudeModel?), VoiceError> {
        let v = settings.voice
        switch v.engine {
        case .claude:
            guard voiceKeys.masked() != nil else { return .failure(.noKey) }
            if settings.voiceSpend.overCap(v.dailyCap, now: Date()) {
                return .failure(.unavailable(Tr.s("app.voice.over_cap", ["金额": VoiceLedger.money(v.dailyCap ?? 0)])))   // tr:keep 填空
            }
            if isTestCopy { return .success((FakeVoiceEngine(failWith: voiceFakeFailure), v.model)) }
            guard let key = voiceKeys.read() else { return .failure(.noKey) }
            return .success((ClaudeVoiceEngine(apiKey: key, model: v.model), v.model))
        case .apple:
            if isTestCopy { return .success((FakeVoiceEngine(failWith: voiceFakeFailure), nil)) }
            guard let e = AppleVoice.engine() else { return .failure(.unavailable(AppleVoice.status().why)) }
            return .success((e, nil))
        }
    }

    /// 这只桌宠的人设和说话规则
    func voiceSystem(for a: PetController) -> String {
        VoicePrompt.system(name: a.name, personality: a.personality, persona: a.persona)
    }

    /// 「今天发生了什么」：只有时间和次数，没有内容
    func voiceToday(now: Date = Date()) -> [String] {
        let f = DateFormatter()
        f.locale = Locale(identifier: "zh_CN")
        f.dateFormat = "EEEE HH:mm"
        return ["现在是\(f.string(from: now))"]   // tr:keep L4：给模型的提示词
            + settings.today.lines(now: now, pomodoros: settings.pomodoro.doneToday(now: now))
    }

    /// 试一试 / 预览用哪只：桌面上看得见的第一只
    func voiceActor() -> PetController? {
        stage.actors.first { !$0.isHidden } ?? stage.actors.first
    }

    /// 「看看会发什么」：这次「试一试」会发出去的全部文字
    func voicePreviewText() -> String {
        guard let a = voiceActor() else { return Tr.s("app.voice.preview.no_pet") }
        let v = settings.voice
        let to = v.engine == .claude ? Tr.s("app.voice.preview.to.claude", ["型号": v.model.title])   // tr:keep 填空
                                     : Tr.s("app.voice.preview.to.apple")
        let turns = VoicePrompt.chat(history: [], message: Self.voiceTryMessage, today: voiceToday())
        let chat = turns.map {
            $0.who == .you ? Tr.s("app.voice.preview.line.you", ["话": $0.text])   // tr:keep 填空
                           : Tr.s("app.voice.preview.line.pet", ["名字": a.name, "话": $0.text])   // tr:keep 填空
        }.joined(separator: "\n")
        return Tr.s("app.voice.preview.text", ["发给": to, "人设": voiceSystem(for: a), "聊天": chat])   // tr:keep 填空
    }

    /// 设置页「会说话」一块
    func voiceInfo() -> DPVoiceInfo {
        let now = Date()
        var v = DPVoiceInfo()
        v.settings = settings.voice
        let apple = AppleVoice.status()
        v.appleOK = apple.ok
        v.appleWhy = apple.why
        v.keyMasked = voiceKeys.masked()
        v.keyNote = voiceKeyNote
        let ledger = settings.voiceSpend
        v.spentToday = VoiceLedger.money(ledger.today(now: now))
        v.spentMonth = VoiceLedger.money(ledger.thisMonth(now: now))
        v.requestsToday = ledger.requestsToday(now: now)
        v.overCap = ledger.overCap(settings.voice.dailyCap, now: now)
        v.trying = voiceTrying
        v.tryResult = voiceTry
        v.preview = voicePreviewShown ? voicePreviewText() : nil
        v.fake = isTestCopy
        v.chatCount = store.chatCount()
        v.books = bookInfos()
        return v
    }

    func performVoiceSetting(_ a: DPSettingsAction) {
        switch a {
        case .setVoiceOn(let on):
            settings.voice.on = on
            if !on { voiceTask?.cancel(); voiceTrying = false }
            applyBooks()
            scheduleBooks()
        case .setVoiceEngine(let e):
            settings.voice.engine = e
            voiceTry = nil
            retryBooksSoon()
        case .setVoiceModel(let m):
            settings.voice.model = m
            voiceTry = nil
            retryBooksSoon()
        case .setVoiceCap(let c):
            settings.voice.dailyCap = c
            retryBooksSoon()
        case .setVoiceShare(let on):
            settings.voice.shareDetails = on
            applyBooks()
            scheduleBooks()
        case .saveVoiceKey(let raw):
            saveVoiceKey(raw)
            return
        case .deleteVoiceKey:
            voiceKeys.delete()
            voiceKeyNote = nil
            voiceTry = nil
            return
        case .tryVoice:
            tryVoice()
            return
        case .toggleVoicePreview:
            voicePreviewShown.toggle()
            return
        case .openAppleIntelligenceSettings:
            open(URL(string: "x-apple.systempreferences:com.apple.Siri-Settings.extension")!)
            return
        case .rewriteBooks:
            rewriteBooks()
            return
        case .clearChats:
            store.deleteAllChats()
            return
        case .openClaudeConsole:
            open(URL(string: "https://console.anthropic.com/settings/keys")!)
            return
        default:
            return
        }
        saveSettings()
    }

    /// 改了 Key、模型、上限：之前没写成的台词本不用等 30 分钟，马上再试
    func retryBooksSoon() {
        bookFailed = [:]
        scheduleBooks()
    }

    /// 打开网页 / 系统设置（测试副本只记下来）
    private func open(_ url: URL) {
        lastOpenedURL = url
        guard !isTestCopy else { return }
        NSWorkspace.shared.open(url)
    }

    /// 存 Key：整理一下（去空白换行），不像 Key 的不收
    private func saveVoiceKey(_ raw: String) {
        guard let k = KeyMask.clean(raw) else {
            voiceKeyNote = Tr.s("app.voice.key.not_a_key")
            return
        }
        guard voiceKeys.save(k) else {
            voiceKeyNote = Tr.s("app.voice.key.save_failed")
            return
        }
        voiceKeyNote = k.hasPrefix("sk-ant-") ? nil : Tr.s("app.voice.key.saved_odd")
        voiceTry = nil
        retryBooksSoon()
    }

    /// 试一试：桌面上的一只用现在选的模型回一句，告诉你通了没有、多久、花了多少
    func tryVoice() {
        voiceTask?.cancel()
        voiceTry = nil
        guard let a = voiceActor() else {
            voiceTrying = false
            voiceTry = DPVoiceTry(ok: false, text: Tr.s("app.voice.try.no_pet"))
            return
        }
        let picked: (engine: VoiceEngine, paid: ClaudeModel?)
        switch voiceEngine() {
        case .failure(let e):
            voiceTrying = false
            voiceTry = DPVoiceTry(ok: false, text: e.message, detail: Self.voiceHint(e))
            return
        case .success(let p):
            picked = p
        }
        voiceTrying = true
        let system = voiceSystem(for: a)
        let turns = VoicePrompt.chat(history: [], message: Self.voiceTryMessage, today: voiceToday())
        let engineName = isTestCopy ? Tr.s("app.voice.engine.fake") : settings.voice.engine == .claude ? picked.paid?.title ?? "Claude" : Tr.s("app.voice.engine.apple")
        let start = Date()
        if !stage.isConcealed { a.say("…", duration: 40, flavored: false) }
        voiceTask = Task { [weak self] in
            do {
                let r = try await picked.engine.complete(system: system, turns: turns)
                guard let self, !Task.isCancelled else { return }
                let text = VoicePrompt.tidy(r.text)
                let secs = Tr.s("app.voice.try.seconds", ["秒数": String(format: "%.1f", Date().timeIntervalSince(start))])   // tr:keep 填空
                var detail = "\(engineName) · \(secs)"
                if let m = picked.paid {
                    let cost = m.price.cost(r.usage)
                    self.settings.voiceSpend.add(cost, now: Date())
                    self.saveSettings()
                    let inTokens = r.usage.input + r.usage.cacheRead + r.usage.cacheWrite
                    detail += Tr.s("app.voice.try.tokens", ["输入": "\(inTokens)", "输出": "\(r.usage.output)", "费用": Self.voiceCost(cost)])   // tr:keep 填空
                    if self.isTestCopy { detail += Tr.s("app.voice.try.test_copy") }
                } else {
                    detail += Tr.s("app.voice.try.free")
                }
                if !self.stage.isConcealed { a.say(text, duration: 6, flavored: false) }
                self.voiceTry = DPVoiceTry(ok: true, text: Tr.s("app.voice.try.reply", ["名字": a.name, "话": text]), detail: detail)   // tr:keep 填空
            } catch {
                guard let self, !Task.isCancelled else { return }
                a.hush()
                let e = error as? VoiceError ?? .server(0, error.localizedDescription)
                self.voiceTry = DPVoiceTry(ok: false, text: e.message, detail: Self.voiceHint(e))
            }
            guard let self else { return }
            self.voiceTrying = false
            self.refreshSettings()
        }
    }

    /// 出错了下一步怎么办
    static func voiceHint(_ e: VoiceError) -> String {
        switch e {
        case .noKey: return Tr.s("app.voice.hint.no_key")
        case .badKey: return Tr.s("app.voice.hint.bad_key")
        case .noCredit: return Tr.s("app.voice.hint.no_credit")
        case .offline: return Tr.s("app.voice.hint.offline")
        case .rateLimited, .overloaded, .timeout: return Tr.s("app.voice.hint.later")
        case .refused: return Tr.s("app.voice.hint.refused")
        case .unavailable, .server: return ""
        }
    }

    /// 「约 $0.014」
    static func voiceCost(_ usd: Double) -> String {
        usd <= 0 ? "$0" : Tr.s("app.voice.cost.about", ["金额": String(format: usd >= 0.001 ? "%.3f" : "%.4f", usd)])   // tr:keep 填空
    }
}
