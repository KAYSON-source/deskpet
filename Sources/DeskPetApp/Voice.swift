import AppKit
import PetCore
import PetStage
import PetUI
import PetVoice

// 会说话（第 4 阶段）：选哪张嘴、拼发出去的文字、记账、设置页的「试一试」「看看会发什么」。
// 测试副本一律用假模型（不联网、不花钱），Key 也只放在内存里

extension AppDelegate {
    /// 「试一试」时替你说的那句
    static let voiceTryMessage = "我在设置里试试你，跟我打个招呼吧"

    /// 现在该用哪张嘴；用不了就说为什么。paid = 要记账的 Claude 档位（本机模型免费）
    func voiceEngine() -> Result<(engine: VoiceEngine, paid: ClaudeModel?), VoiceError> {
        let v = settings.voice
        switch v.engine {
        case .claude:
            guard voiceKeys.masked() != nil else { return .failure(.noKey) }
            if settings.voiceSpend.overCap(v.dailyCap, now: Date()) {
                return .failure(.unavailable("今天已经花到上限（\(VoiceLedger.money(v.dailyCap ?? 0))）了，明天自动恢复。也可以在下面调高上限"))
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
        return ["现在是\(f.string(from: now))"]
            + settings.today.lines(now: now, pomodoros: settings.pomodoro.doneToday(now: now))
    }

    /// 试一试 / 预览用哪只：桌面上看得见的第一只
    func voiceActor() -> PetController? {
        stage.actors.first { !$0.isHidden } ?? stage.actors.first
    }

    /// 「看看会发什么」：这次「试一试」会发出去的全部文字
    func voicePreviewText() -> String {
        guard let a = voiceActor() else { return "桌面上没有桌宠" }
        let v = settings.voice
        let to = v.engine == .claude ? "Claude \(v.model.title)（api.anthropic.com，用你的 Key）"
                                     : "Apple 本机模型（在这台 Mac 上，不出电脑）"
        let turns = VoicePrompt.chat(history: [], message: Self.voiceTryMessage, today: voiceToday())
        let chat = turns.map { ($0.who == .you ? "你：" : "\(a.name)：") + $0.text }.joined(separator: "\n")
        return "发给：\(to)\n\n── 人设和说话规则 ──\n\(voiceSystem(for: a))\n\n── 聊天 ──\n\(chat)"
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
            voiceKeyNote = "看起来不像 API Key：应该是 sk-ant- 开头的一长串英文和数字"
            return
        }
        guard voiceKeys.save(k) else {
            voiceKeyNote = "存不进钥匙串，再试一次"
            return
        }
        voiceKeyNote = k.hasPrefix("sk-ant-") ? nil : "已保存。不过 Claude 的 Key 一般是 sk-ant- 开头，点「试一试」看看通不通"
        voiceTry = nil
        retryBooksSoon()
    }

    /// 试一试：桌面上的一只用现在选的模型回一句，告诉你通了没有、多久、花了多少
    func tryVoice() {
        voiceTask?.cancel()
        voiceTry = nil
        guard let a = voiceActor() else {
            voiceTrying = false
            voiceTry = DPVoiceTry(ok: false, text: "桌面上没有桌宠，先从「我的桌宠」里放一只出来")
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
        let engineName = isTestCopy ? "假模型" : settings.voice.engine == .claude ? picked.paid?.title ?? "Claude" : "Apple 本机模型"
        let start = Date()
        if !stage.isConcealed { a.say("…", duration: 40, flavored: false) }
        voiceTask = Task { [weak self] in
            do {
                let r = try await picked.engine.complete(system: system, turns: turns)
                guard let self, !Task.isCancelled else { return }
                let text = VoicePrompt.tidy(r.text)
                let secs = String(format: "%.1f 秒", Date().timeIntervalSince(start))
                var detail = "\(engineName) · \(secs)"
                if let m = picked.paid {
                    let cost = m.price.cost(r.usage)
                    self.settings.voiceSpend.add(cost, now: Date())
                    self.saveSettings()
                    let inTokens = r.usage.input + r.usage.cacheRead + r.usage.cacheWrite
                    detail += " · 进 \(inTokens) / 出 \(r.usage.output) token · \(Self.voiceCost(cost))"
                    if self.isTestCopy { detail += "（测试副本只记账，不花钱）" }
                } else {
                    detail += " · 免费"
                }
                if !self.stage.isConcealed { a.say(text, duration: 6, flavored: false) }
                self.voiceTry = DPVoiceTry(ok: true, text: "\(a.name)：\(text)", detail: detail)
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
        case .noKey: return "先在上面填 Claude 的 API Key，或者换成 Apple 本机模型"
        case .badKey: return "去 Claude 控制台看看这个 Key 还在不在，删掉重新填一个"
        case .noCredit: return "去 Claude 控制台充值后再试"
        case .offline: return "联网后再试；没网时桌宠照常用内置台词"
        case .rateLimited, .overloaded, .timeout: return "过一会儿再试"
        case .refused: return "换一句话、或者换一档模型试试"
        case .unavailable, .server: return ""
        }
    }

    /// 「约 $0.014」
    static func voiceCost(_ usd: Double) -> String {
        usd <= 0 ? "$0" : usd >= 0.001 ? String(format: "约 $%.3f", usd) : String(format: "约 $%.4f", usd)
    }
}
