import AppKit
import PetCore
import PetStage
import PetUI
import PetVoice

// 跟它聊天（第 4 阶段 4.3）：右键「跟它说话…」或者双击它，身边冒出输入框；
// 它先冒「…」，回答一个字一个字地出现在头顶的气泡里。
// 没开「会说话」、没网、出错、到上限时用内置台词回你（输入框下面说明为什么）

extension AppDelegate {
    /// 聊天框开着、你多久没碰键盘鼠标就收起
    static let chatAwayAfter: Double = 180

    /// 多久没碰键盘鼠标了（秒）。自测换成假的
    func chatIdleSeconds() -> Double {
        if let fake = chatIdleOverride { return fake }
        return CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0)!)
    }

    @objc func chatItem(_ sender: NSMenuItem) {
        guard let a = sender.representedObject as? PetController else { return }
        openChat(a)
    }

    /// 打开（或者换到）和这只的聊天
    func openChat(_ a: PetController) {
        if chatPet === a, let w = chatWindow, w.isShown { return }
        closeChat()
        guard !a.isConcealed, stage.actors.contains(where: { $0 === a }) else { return }
        let m = DPChatModel()
        m.petName = a.name
        m.head = a.headImage
        m.waiting = chatTasks[a.petID ?? Self.defaultPetID] != nil
        m.onSend = { [weak self, weak a] t in
            guard let self, let a else { return }
            self.sendChat(t, to: a)
        }
        m.onClose = { [weak self] in self?.closeChat() }
        m.onNoteAction = { [weak self] in
            self?.closeChat()
            self?.showSettings(.voice)
        }
        let w = DPChatWindow(model: m)
        chatWindow = w
        chatPet = a
        chatNote()
        a.listen(true)
        w.show(near: a.bodyFrame, focus: !isTestCopy)
        // 跟着它（被拖走、掉下来）；它被收起、藏起来就关掉
        let t = Timer(timeInterval: 0.1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, let w = self.chatWindow else { return }
                guard let a = self.chatPet, !a.isConcealed, self.stage.actors.contains(where: { $0 === a }) else {
                    self.closeChat(); return
                }
                // 你离开电脑一阵了（没在等它回话）：收起来，它接着自己玩、该睡就睡
                if w.model.waiting == false, self.chatIdleSeconds() > Self.chatAwayAfter {
                    self.closeChat(); return
                }
                w.follow(a.bodyFrame)
            }
        }
        RunLoop.main.add(t, forMode: .common)
        chatFollow = t
    }

    /// 收起输入框（正在说的话照样说完）
    func closeChat() {
        chatFollow?.invalidate()
        chatFollow = nil
        chatWindow?.close()
        chatWindow = nil
        chatPet?.listen(false)
        chatPet = nil
    }

    /// 输入框下面那行小字：现在会用什么回你
    func chatNote(error: VoiceError? = nil) {
        guard let m = chatWindow?.model else { return }
        if !settings.voice.on {
            m.note = Tr.s("app.chat.note.voice_off")
            m.noteAction = Tr.s("app.chat.note.go_settings")
            return
        }
        let e: VoiceError?
        if let error { e = error } else if case .failure(let f) = voiceEngine() { e = f } else { e = nil }
        guard let e else { m.note = nil; m.noteAction = nil; return }
        m.note = Tr.s("app.chat.note.error", ["原因": e.message])
        switch e {
        case .noKey, .badKey, .noCredit, .unavailable: m.noteAction = Tr.s("app.chat.note.go_settings")
        default: m.noteAction = nil
        }
    }

    /// 你说了一句：记下来，让它回
    func sendChat(_ text: String, to a: PetController) {
        guard let text = ChatLog.clean(text) else { return }
        let key = a.petID ?? Self.defaultPetID
        guard chatTasks[key] == nil else { return }
        let now = Date()
        if chatPet === a { chatWindow?.model.waiting = true }
        var log = store.loadChat(a.petID)
        let history = log.recent(now: now)
        let system = voiceSystem(for: a)
        let turns = VoicePrompt.chat(history: history, message: text, today: voiceToday(now: now))
        let bytes = system.utf8.count + turns.reduce(0) { $0 + $1.text.utf8.count }
        let selection = settings.voice.on ? reserveVoice(bytes: bytes) : nil
        guard case .success(let picked) = selection else {
            if case .failure(let error) = selection, chatPet === a { chatNote(error: error) }
            a.say("…", duration: 3, flavored: false)
            chatTasks[key] = Task { [weak self, weak a] in
                defer { if !Task.isCancelled { self?.finishChat(key) } }
                try? await Task.sleep(for: .milliseconds(Int.random(in: 500...900)))
                guard let self, let a, !Task.isCancelled else { return }
                self.fallbackReply(text, a)
            }
            return
        }

        log.add(.you, text, at: now)
        try? store.saveChat(a.petID, log)
        lastChatTurns = turns
        a.say("…", duration: 60, flavored: false)
        chatTasks[key] = Task { [weak self, weak a] in
            var shown = "", usage = VoiceUsage()
            defer {
                self?.settleVoice(picked, usage: usage)
                if !Task.isCancelled { self?.finishChat(key) }
            }
            do {
                try Task.checkCancellation()
                for try await e in picked.engine.reply(system: system, turns: turns) {
                    switch e {
                    case .usage(let u): usage = usage + u
                    case .text(let t):
                        // 一个字一个字地出来（模型一次给一小段，这里再拆开）
                        for ch in t {
                            if Task.isCancelled { return }
                            shown.append(ch)
                            a?.say(VoicePrompt.tidy(shown), duration: 60, flavored: false)
                            try? await Task.sleep(for: .milliseconds(35))
                        }
                    }
                }
                guard let self, let a, !Task.isCancelled else { return }
                let reply = VoicePrompt.tidy(shown)
                a.say(reply, duration: min(14, 3 + 0.2 * Double(reply.count)), flavored: false)
                var log = self.store.loadChat(a.petID)
                log.add(.pet, reply, at: Date())
                try? self.store.saveChat(a.petID, log)
                if self.chatPet === a { self.chatNote() }
            } catch {
                guard let self, let a, !Task.isCancelled else { return }
                let e = error as? VoiceError ?? .server(0, error.localizedDescription)
                self.fallbackReply(text, a)            // 说了一半的不算，换内置台词
                if self.chatPet === a { self.chatNote(error: e) }
            }
        }
    }

    /// 内置台词回一句（带人设的称呼、口头禅）。不记进聊天记录：下次不让模型接着这种话说
    private func fallbackReply(_ text: String, _ a: PetController) {
        var rng = SystemRandomNumberGenerator()
        a.say(ChatFallback.reply(to: text, personality: a.personality, using: &rng), duration: 4)
    }

    private func finishChat(_ key: UUID) {
        chatTasks[key] = nil
        if let a = chatPet, (a.petID ?? Self.defaultPetID) == key { chatWindow?.model.waiting = false }
    }

    /// Claude 的话记账（本机模型、假模型的本机那条免费）
    func charge(_ model: ClaudeModel?, _ usage: VoiceUsage) {
        guard let model, usage != VoiceUsage() else { return }
        settings.voiceSpend.add(model.price.cost(usage), now: Date())
        saveSettings()
        refreshSettings()
    }
}
