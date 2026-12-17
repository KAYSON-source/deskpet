import AppKit
import PetCore
import PetRender
import PetStage
import PetUI
import PetVoice

/// `Tufty --self-test-chat [--shots <目录>]`：跟桌宠聊一遍（4.3）。
///
/// 全程假模型（测试副本里 `voiceEngine()` 只给假的）、内存里的假 Key，不联网、不花钱。
/// 输入框直接调 `DPChatModel`，不模拟键盘、不抢焦点。只能在数据副本上跑
@MainActor final class ChatSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0
    private var stage: Stage { app.stage }

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-chat")
            exit(2)
        }
        SelfTestWatchdog.arm("chat", seconds: 180)
        Task { @MainActor in
            await run()
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    // MARK: 工具

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }
    private func wait(_ ms: Int = 300) async { try? await Task.sleep(for: .milliseconds(ms)) }

    private func waitUntil(_ seconds: Double, _ cond: () -> Bool) async -> Bool {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            if cond() { return true }
            await wait(30)
        }
        return cond()
    }

    private var box: DPChatModel? { app.chatWindow?.model }

    /// 桌宠窗口和输入框各截一张（只截这两个窗口），按屏幕上的位置拼在一起
    private func shot(_ name: String, _ a: PetController) async {
        guard let dir = shotsDir else { return }
        shotIndex += 1
        func capture(_ win: Int, _ path: String) -> CGImage? {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = ["-x", "-o", "-l", "\(win)", path]
            try? p.run()
            p.waitUntilExit()
            return Bitmap.loadCG(URL(fileURLWithPath: path))
        }
        let tmp = NSTemporaryDirectory()
        guard let pet = capture(a.windowNumber, tmp + "chat-pet.png") else { return }
        let w = app.chatWindow
        let chat = w.flatMap { capture($0.windowNumber, tmp + "chat-box.png") }
        let pf = a.windowFrame, cf = w?.frame ?? pf
        let area = pf.union(cf).insetBy(dx: -16, dy: -16)
        let s = CGFloat(pet.width) / pf.width
        let c = Bitmap.context(Int(area.width * s), Int(area.height * s))
        c.setFillColor(CGColor(srgbRed: 0.42, green: 0.52, blue: 0.62, alpha: 1))   // 像一张深一点的壁纸
        c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height))
        func put(_ img: CGImage, _ f: CGRect) {
            c.draw(img, in: CGRect(x: (f.minX - area.minX) * s, y: (f.minY - area.minY) * s, width: f.width * s, height: f.height * s))
        }
        put(pet, pf)
        if let chat { put(chat, cf) }
        Bitmap.writePNG(c.makeImage()!, to: URL(fileURLWithPath: "\(dir)/c\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    /// 发一句，等它回完
    @discardableResult
    private func say(_ text: String) async -> Bool {
        guard let m = box else { return false }
        m.text = text
        m.send()
        return await waitUntil(8) { box?.waiting == false }
    }

    // MARK: 步骤

    private func run() async {
        app.booksAuto = false          // 台词本有自己的自测；这里不让后台去写（会记账、打乱检查）
        await wait(800)
        guard let a = stage.actors.first(where: { $0.petID != nil }) ?? stage.actors.first else {
            check("数据副本里有桌宠在桌面上", false); return
        }
        // 数据副本的抠图版本旧的话，启动时会在后台重新抠，抠完说「换好新造型啦」：等它说完再开始
        if a.lastSaid.hasPrefix("抠图算法升级了") {
            _ = await waitUntil(60) { !a.lastSaid.hasPrefix("抠图算法升级了") }
            await wait(500)
        }
        let original = app.settings
        app.chatIdleOverride = 0           // 跑自测时你多半不在电脑前：先当你一直在
        stage.autoHide = false
        a.handle(.userBack)
        app.settings.today = DayTally()
        app.settings.voiceSpend = VoiceLedger()
        app.settings.voice = VoiceSettings()
        app.saveSettings()
        app.store.deleteAllChats()
        // 内置台词：有话、不是「…」、不是假模型的回答
        let fallbackSay = { (s: String) in !s.isEmpty && s != "…" && !s.hasPrefix("（假") }

        section("打开输入框")
        let menu = stage.menuProvider?(a)
        check("右键菜单里有「跟它说话…」", menu?.items.contains { $0.title == "跟它说话…" } == true)
        app.showPanel()
        app.panelModel.perform(.chat(a.petID ?? AppDelegate.defaultPetID))
        check("面板聊天入口收起面板", !app.panelWindow.isShown)
        await wait(300)
        check("输入框出来了", app.chatWindow?.isShown == true)
        check("没有抢焦点（数据副本）", app.chatWindow?.isKey == false && !NSApp.isActive)
        check("它在听", a.chatting && app.chatPet === a)
        check("名字在输入框里", box?.petName == a.name)
        check("输入框里有能放光标的地方（打开时光标直接放进去）", app.chatWindow?.hasTextField == true)
        if let f = app.chatWindow?.frame {
            let b = a.bodyFrame
            let pad: CGFloat = 16      // 窗口四周留给阴影的透明边
            check("输入框在它旁边、不挡住它", (f.minX + pad >= b.maxX - 1 || f.maxX - pad <= b.minX + 1)
                  && f.maxY > b.minY && f.minY < b.maxY,
                  "框 \(f) 身体 \(b)")
        }
        check("没开「会说话」：说明用内置台词，给「去设置」", box?.note?.contains("内置台词") == true && box?.noteAction == "去设置")
        await shot("打开-没开会说话", a)
        app.openChat(a)
        check("再打开同一只：还是那个框", app.chatWindow?.isShown == true && a.chatting)

        section("没开「会说话」：内置台词")
        box?.text = "今天好累"
        box?.send()
        check("发出去：清空输入、在等", box?.text.isEmpty == true && box?.waiting == true)
        check("它先「…」", a.lastSaid == "…", a.lastSaid)
        var ok = await waitUntil(3) { box?.waiting == false }
        check("内置台词回了一句", ok && fallbackSay(a.lastSaid), a.lastSaid)
        let comfort = ["辛苦啦，歇会儿吧", "抱抱你", "我陪着你呢"]
        check("按话里的意思挑（累了 → 安慰）", comfort.contains { a.lastSaid.hasPrefix(String($0.prefix(3))) }, a.lastSaid)
        var log = app.store.loadChat(a.petID)
        check("没开「会说话」：你说的、它回的都不记（以后打开也不会被发出去）", log.isEmpty, "\(log.lines)")
        await shot("内置台词回答", a)

        section("站着听你说")
        let x0 = a.feet.x
        var moved = false, walking = false
        for _ in 0..<40 {
            await wait(150)
            if abs(a.feet.x - x0) > 2 { moved = true }
            if a.mode == .walking || a.mode == .rolling || a.mode == .sleeping { walking = true }
        }
        check("聊天框开着的 6 秒里没走开、没睡", !moved && !walking, "x \(x0) → \(a.feet.x)，\(a.mode)")
        let before = a.lastSaid
        a.perform(.screenshot, cue: Cue())
        check("别的事想让它说话：先不说（气泡留给聊天）", a.lastSaid == before, a.lastSaid)
        stage.dispatch(.screenshot, force: true)
        await wait(200)
        check("今天的小事记了一次截图", app.settings.today.count(.screenshot, now: Date()) == 1)

        section("会说话：本机模型（假）一个字一个字地出来")
        app.performVoiceSetting(.setVoiceOn(true))
        app.chatNote()
        check("开了以后小字收起", box?.note == nil)
        box?.text = "在吗"
        box?.send()
        check("它先「…」", a.lastSaid == "…")
        ok = await waitUntil(3) { a.lastSaid.hasPrefix("（假") && a.lastSaid.count < 10 }
        check("说到一半：气泡里只有前几个字", ok, a.lastSaid)
        await shot("说到一半", a)
        ok = await waitUntil(6) { box?.waiting == false }
        let want = "（假模型）收到：在吗"
        check("说完：整句话", ok && a.lastSaid == want, a.lastSaid)
        check("模型的话不加口头禅", a.lastSaid == want)
        log = app.store.loadChat(a.petID)
        check("记下这一问一答", log.lines.suffix(2).map(\.text) == ["在吗", want], "\(log.lines.suffix(2))")
        let sent = app.lastChatTurns
        check("发给模型的：今天的小事在你这句前面（时间、截图次数）",
              sent.last?.text.contains("今天截了 1 次图") == true && sent.last?.text.contains("现在是") == true
              && sent.last?.text.hasSuffix("在吗") == true, sent.last?.text ?? "")
        check("没开时说的「今天好累」不发给模型", !sent.contains { $0.text.contains("今天好累") } && sent.count == 1, "\(sent)")
        check("本机模型免费：不记账", app.settings.voiceSpend.requestsToday(now: Date()) == 0)
        await shot("说完", a)
        await say("你喜欢吃什么")
        let second = app.lastChatTurns
        check("第二句：带着上一问一答", second.count == 3 && second[1] == VoiceTurn(.pet, want), "\(second)")

        section("会说话：Claude（假）")
        app.performVoiceSetting(.setVoiceEngine(.claude))
        app.chatNote()
        check("没 Key：小字说明，给「去设置」", box?.note?.contains("API Key") == true && box?.noteAction == "去设置", box?.note ?? "nil")
        await say("你好")
        check("没 Key：内置台词回", fallbackSay(a.lastSaid) && !a.lastSaid.hasPrefix("（假"), a.lastSaid)
        app.performVoiceSetting(.saveVoiceKey("sk-ant-api03-selftest-000000000000-wxyz"))
        app.chatNote()
        check("有 Key 了：小字收起", box?.note == nil)
        await say("今天天气不错")
        check("Claude（假）回了", a.lastSaid == "（假模型）收到：今天天气不错", a.lastSaid)
        check("记账：1 次", app.settings.voiceSpend.requestsToday(now: Date()) == 1)
        app.voiceFakeFailure = .overloaded
        await say("还在吗")
        check("中途出错：换内置台词", fallbackSay(a.lastSaid) && !a.lastSaid.hasPrefix("（假"), a.lastSaid)
        check("中途出错：小字说原因", box?.note?.contains("太忙") == true, box?.note ?? "nil")
        await shot("出错退回内置", a)
        app.voiceFakeFailure = nil
        app.performVoiceSetting(.setVoiceCap(0.000001))
        app.chatNote()
        check("到上限：小字说明", box?.note?.contains("上限") == true, box?.note ?? "nil")
        await say("再说一句")
        check("到上限：不再记账", app.settings.voiceSpend.requestsToday(now: Date()) == 1)
        app.performVoiceSetting(.setVoiceCap(1))

        section("跟着它、收起")
        let f0 = app.chatWindow?.frame ?? .zero
        // 输入框靠边会翻到宠物另一侧。按框的位置选远端，留在宠物所在的屏幕。
        let vf = (NSScreen.screens.first { $0.frame.contains(a.feet) } ?? NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        let targetX = f0.midX > vf.midX ? vf.minX + 125 : vf.maxX - 125
        a.recall(to: CGPoint(x: targetX, y: vf.minY))
        ok = await waitUntil(2) {
            guard let f = app.chatWindow?.frame else { return false }
            let b = a.bodyFrame
            let gap = max(f.minX + 16 - b.maxX, b.minX - (f.maxX - 16))
            return abs(f.minX - f0.minX) > 50 && (-1...32).contains(gap)
                && f.maxY > b.minY && f.minY < b.maxY
        }
        check("它被挪走：输入框跟过去", ok, "\(f0) → \(app.chatWindow?.frame ?? .zero)")
        app.chatIdleOverride = AppDelegate.chatAwayAfter + 20
        ok = await waitUntil(1) { app.chatWindow == nil }
        check("你离开电脑 3 分钟：自己收起，它接着自己玩", ok && !a.chatting)
        app.chatIdleOverride = 0
        app.openChat(a)
        box?.onClose()
        check("Esc / 点别处：收起，它接着自己玩", app.chatWindow == nil && !a.chatting)
        check("双击它：打开", a.doubleClicked() && app.chatWindow?.isShown == true && app.chatPet === a)
        if let other = stage.actors.first(where: { $0 !== a }) {
            app.openChat(other)
            check("换一只聊：前一只不再听", app.chatPet === other && !a.chatting && other.chatting)
            app.openChat(a)
        }
        app.setPetsHidden(true)
        ok = await waitUntil(1) { app.chatWindow == nil }
        check("桌宠藏起来：输入框收起", ok && !a.chatting)
        app.setPetsHidden(false)
        await wait(300)
        app.openChat(a)
        app.performVoiceSetting(.setVoiceOn(false))
        app.chatNote()
        box?.onNoteAction()
        await wait(300)
        check("小字旁的「去设置」：收起输入框，打开设置", app.chatWindow == nil && app.settingsWindow.isShown)

        section("设置里的聊天记录")
        app.refreshSettings(force: true)
        let n = app.settingsModel.state.voice.chatCount
        check("设置页显示一共几句（只有跟模型聊的）", n == app.store.chatCount() && n == 7, "\(n)")
        app.settingsModel.send(.clearChats)
        check("清空", app.store.chatCount() == 0 && app.settingsModel.state.voice.chatCount == 0)
        app.settingsWindow.close()

        section("生成期间清空和切换")
        app.performVoiceSetting(.setVoiceEngine(.apple))
        app.performVoiceSetting(.setVoiceOn(true))
        app.openChat(a)
        app.sendChat("audit-clear", to: a)
        await wait(120)
        app.performVoiceSetting(.clearChats)
        await wait(1200)
        check("清空后旧回复不再写回", app.store.chatCount() == 0 && box?.waiting == false)
        if let p = app.store.listPets().first(where: { $0.id != a.petID }) {
            if stage.actor(id: p.id) == nil { app.putOnDesk(p) }
            if let b = stage.actor(id: p.id) {
                app.sendChat("audit-a", to: a)
                await wait(120)
                app.openChat(b)
                app.sendChat("audit-b", to: b)
                let done = await waitUntil(6) { app.chatTasks.isEmpty }
                check("两只各自完成一问一答", done && app.store.loadChat(a.petID).count == 2 && app.store.loadChat(b.petID).count == 2)
            }
        }
        app.performVoiceSetting(.clearChats)
        app.closeChat()
        app.performVoiceSetting(.setVoiceEngine(.claude))
        app.performVoiceSetting(.setVoiceCap(0.07))
        app.settings.voiceSpend = VoiceLedger()
        if case .success(let pending) = app.reserveVoice(bytes: 100) {
            if case .success(let other) = app.reserveVoice(bytes: 100) {
                check("并发预算受限", false)
                app.settleVoice(other, usage: VoiceUsage())
            } else { check("并发预算受限", true) }
            pending.meter.add(VoiceUsage(input: 100))
            app.settleVoice(pending, usage: VoiceUsage())
            app.settleVoice(pending, usage: VoiceUsage())
            check("取消后结算已知用量且只记一次", app.settings.voiceSpend.requestsToday(now: Date()) == 1 && app.voiceReservations.isEmpty)
        } else { check("首次预算预留", false) }

        section("收尾")
        app.performVoiceSetting(.deleteVoiceKey)
        app.settings.voice = original.voice
        app.settings.voiceSpend = original.voiceSpend
        app.saveSettings()
        check("设置回到原样", app.store.loadSettings().voice == original.voice)
        check("Key 不在数据文件夹里", !app.store.root.path.isEmpty && !dataContains("sk-ant-api03"))
    }

    private func dataContains(_ needle: String) -> Bool {
        guard let e = FileManager.default.enumerator(at: app.store.root, includingPropertiesForKeys: nil) else { return false }
        for case let u as URL in e where u.pathExtension == "json" {
            if let t = try? String(contentsOf: u, encoding: .utf8), t.contains(needle) { return true }
        }
        return false
    }
}
