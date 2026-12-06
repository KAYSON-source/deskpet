import AppKit
import PetCore
import PetStage
import PetUI
import PetVoice

/// `DeskPet --self-test-lines [--shots <目录>]`：事件台词本（4.4）。
///
/// 全程假模型（测试副本里 `voiceEngine()` 只给假的）、内存里的假 Key，不联网、不花钱。
/// 事件直接交给桌宠（`perform`），不模拟鼠标键盘、不抢焦点。只能在数据副本上跑
@MainActor final class LinesSelfTest {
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
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> DeskPet --self-test-lines")
            exit(2)
        }
        SelfTestWatchdog.arm("lines", seconds: 180)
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
            await wait(50)
        }
        return cond()
    }

    /// 设置窗口临时拉高，让设置页自己画一整段（不碰屏幕、不抢焦点）
    private func tallShot(_ name: String, height: CGFloat = 1500) async {
        guard let dir = shotsDir, app.settingsWindow.isShown else { return }
        let w = app.settingsWindow.nsWindow, old = w.frame
        w.setContentSize(NSSize(width: w.contentLayoutRect.width, height: height))
        app.settingsModel.scrollTarget = .voice
        await wait(900)
        shotIndex += 1
        if let v = w.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) {
            v.cacheDisplay(in: v.bounds, to: rep)
            try? rep.representation(using: .png, properties: [:])?
                .write(to: URL(fileURLWithPath: "\(dir)/l\(String(format: "%02d", shotIndex))-\(name).png"))
        }
        w.setFrame(old, display: false)
    }

    /// 让桌宠遇到一件事，返回它说的话
    private func said(_ a: PetController, _ h: Happening, cue: Cue = Cue()) -> String {
        a.perform(h, cue: cue)
        return a.lastSaid
    }

    private func bookOK(_ a: PetController) -> Bool { a.lineBook != nil }

    /// 删掉数据副本里的台词本，从头开始
    private func clearBooks() {
        let fm = FileManager.default
        try? fm.removeItem(at: app.store.root.appendingPathComponent("default-lines.json"))
        let pets = app.store.root.appendingPathComponent("pets")
        for d in (try? fm.contentsOfDirectory(at: pets, includingPropertiesForKeys: nil)) ?? [] {
            try? fm.removeItem(at: d.appendingPathComponent("lines.json"))
        }
        app.books = [:]
        app.bookFailed = [:]
        app.applyBooks()
    }

    // MARK: 步骤

    private func run() async {
        app.booksAuto = false
        await wait(800)
        guard let a = stage.actors.first(where: { $0.petID != nil }) ?? stage.actors.first else {
            check("数据副本里有桌宠在桌面上", false); return
        }
        if a.lastSaid.hasPrefix("抠图算法升级了") {                    // 启动时在后台重新抠图：等它抠完
            _ = await waitUntil(60) { !a.lastSaid.hasPrefix("抠图算法升级了") }
        }
        let original = app.settings
        stage.autoHide = false
        a.handle(.userBack)
        app.settings.voice = VoiceSettings()
        app.saveSettings()
        clearBooks()

        section("没开「会说话」")
        app.booksAuto = true
        app.refreshBooks()
        await wait(500)
        check("不写台词本", app.bookWriting == nil && app.books.isEmpty && !bookOK(a))
        let builtin = said(a, .screenshot)
        check("事件照常用内置台词", !builtin.hasPrefix("（假台词本）") && !builtin.isEmpty, builtin)

        section("打开以后：后台给每只写一本")
        app.performVoiceSetting(.setVoiceOn(true))
        var ok = await waitUntil(15) { self.stage.actors.allSatisfy(self.bookOK) && app.bookTask == nil }
        check("桌面上的每只都有了（\(stage.actors.count) 只）", ok, "\(stage.actors.map { ($0.name, $0.lineBook?.count ?? 0) })")
        let saved = app.store.loadBook(a.petID)
        check("存进它自己的文件夹", saved != nil && saved?.lines == a.lineBook?.lines && saved?.fingerprint == a.lineBook?.fingerprint)
        check("写的人记下来了", saved?.author == "假模型")
        check("不合格的句子丢掉了", saved?.lines["batteryLow"] == ["（假台词本）只剩 {电量} 了"], "\(saved?.lines["batteryLow"] ?? [])")
        check("没开「带具体内容」：带文件名的那种没收", saved?.lines["downloaded"] == nil)
        check("本机模型（假）免费：不记账", app.settings.voiceSpend.requestsToday(now: Date()) == 0)
        app.showSettings(.voice)
        await wait(300)
        let infos = app.settingsModel.state.voice.books
        check("设置页：每只一行，几句、什么时候写的、给你看几句",
              infos.count == stage.actors.count && infos.allSatisfy { $0.count > 0 && $0.written?.contains("今天") == true && !$0.sample.isEmpty },
              "\(infos)")
        await tallShot("写好了")

        section("事件发生：从台词本里挑")
        let s1 = said(a, .screenshot)
        check("截图：说台词本里的", s1.hasPrefix("（假台词本）screenshot"), s1)
        let s2 = said(a, .screenshot)
        check("再截一次：换一句", s2.hasPrefix("（假台词本）screenshot") && s2 != s1, "\(s1) / \(s2)")
        check("原样说，不再加口头禅", ["（假台词本）screenshot 一", "（假台词本）screenshot 二"].contains(s1), s1)
        let s3 = said(a, .batteryLow(20))
        check("快没电：{电量} 在本机填好", s3 == "（假台词本）只剩 20% 了", s3)
        let s4 = said(a, .gameOpened("原神"))
        check("开游戏：没开带具体内容，不说游戏名", s4 == "（假台词本）玩游戏呢", s4)
        let s5 = said(a, .typedLong, cue: Cue(quiet: true))
        check("免打扰：不出声", s5 == s4)

        section("改了设置、人设：马上重写")
        let first = a.lineBook?.createdAt ?? .distantPast
        app.performVoiceSetting(.setVoiceShare(true))
        ok = await waitUntil(10) { (a.lineBook?.createdAt ?? .distantPast) > first && app.bookTask == nil }
        check("打开「带具体内容」：重写", ok)
        check("这次有带文件名的了", a.lineBook?.lines["downloaded"] == ["（假台词本）{文件名} 到了"])
        let s6 = said(a, .gameOpened("原神"), cue: Cue(index: 0, seed: 0))
        check("游戏名在本机填进去", s6 == "（假台词本）在玩 原神 呀", s6)
        if let id = a.petID {
            let before = a.lineBook?.fingerprint
            let oldPersona = a.persona
            var p = oldPersona
            p.nickname = p.nickname == "老板" ? "宝" : "老板"
            app.setPersona(id, p)
            ok = await waitUntil(10) { a.lineBook?.fingerprint != before && app.bookTask == nil }
            check("改了人设：重写", ok)
            app.setPersona(id, oldPersona)
            _ = await waitUntil(10) { app.bookTask == nil && a.lineBook?.fingerprint == app.bookFingerprint(a) }
        }
        app.performVoiceSetting(.setVoiceShare(false))
        _ = await waitUntil(10) { app.bookTask == nil && a.lineBook?.fingerprint == app.bookFingerprint(a) }

        section("藏起来时不写")
        app.setPetsHidden(true)
        app.performVoiceSetting(.rewriteBooks)
        await wait(300)
        check("桌宠都藏起来：不写", app.bookTask == nil && app.bookWriting == nil)
        app.setPetsHidden(false)
        ok = await waitUntil(10) { app.bookTask == nil && app.bookForce.isEmpty }
        check("出来以后补上", ok)

        section("写不成：留着旧的，说明原因")
        app.booksAuto = false
        app.performVoiceSetting(.setVoiceEngine(.claude))
        var kept = a.lineBook
        app.performVoiceSetting(.rewriteBooks)
        await wait(300)
        var info = app.settingsModel.state.voice.books.first { $0.id == app.bookKey(a) }
        check("没 Key：说没写成、为什么", { if case .failed(let w) = info?.state { return w.contains("API Key") }; return false }(),
              "\(String(describing: info?.state))")
        check("旧的照样用", a.lineBook == kept && kept != nil)
        await tallShot("没写成")
        // 让它的台词本到了该重写的时候（4 天前写的，还能用），再填 Key：不该等 30 分钟
        if var stale = kept {
            stale.createdAt = Date().addingTimeInterval(-4 * 86_400)
            app.books[app.bookKey(a)] = stale
            app.applyBooks()
            app.booksAuto = true
            app.performVoiceSetting(.saveVoiceKey("sk-ant-api03-selftest-000000000000-lmno"))
            ok = await waitUntil(10) {
                app.bookTask == nil && app.bookFailed.isEmpty && (a.lineBook?.createdAt ?? .distantPast) > Date().addingTimeInterval(-60)
            }
            check("填好 Key：不等 30 分钟，马上写", ok, "\(app.bookFailed)")
            app.booksAuto = false
            kept = a.lineBook
        }
        app.voiceFakeFailure = .overloaded
        app.performVoiceSetting(.rewriteBooks)
        ok = await waitUntil(10) { app.bookTask == nil && app.bookForce.isEmpty }
        info = app.settingsModel.state.voice.books.first { $0.id == app.bookKey(a) }
        check("模型太忙：没写成，旧的照样用", ok && a.lineBook == kept
              && { if case .failed(let w) = info?.state { return w.contains("太忙") }; return false }(), "\(String(describing: info?.state))")
        app.voiceFakeFailure = nil
        let spent = app.settings.voiceSpend.requestsToday(now: Date())
        app.performVoiceSetting(.rewriteBooks)
        ok = await waitUntil(15) { app.bookTask == nil && app.bookForce.isEmpty }
        check("Claude（假）重写成了", ok && (a.lineBook?.createdAt ?? .distantPast) > (kept?.createdAt ?? .distantPast))
        check("Claude 写台词本记账", app.settings.voiceSpend.requestsToday(now: Date()) == spent + stage.actors.count,
              "\(spent) → \(app.settings.voiceSpend.requestsToday(now: Date()))")
        check("设置页：没有「没写成」了", app.settingsModel.state.voice.books.allSatisfy { $0.state == .idle })

        section("过期、关掉：退回内置台词")
        if var old = a.lineBook {
            old.createdAt = Date().addingTimeInterval(-8 * 86_400)
            app.books[app.bookKey(a)] = old
            app.applyBooks()
            check("7 天以前写的：不用了", a.lineBook == nil)
            let s = said(a, .screenshot)
            check("事件用内置台词", !s.hasPrefix("（假台词本）"), s)
            app.books[app.bookKey(a)] = app.store.loadBook(a.petID)
            app.applyBooks()
        }
        app.performVoiceSetting(.setVoiceOn(false))
        check("关掉「会说话」：都不用台词本了", stage.actors.allSatisfy { $0.lineBook == nil })
        let s7 = said(a, .screenshot)
        check("事件用内置台词", !s7.hasPrefix("（假台词本）"), s7)

        section("收尾")
        app.performVoiceSetting(.deleteVoiceKey)
        app.settings.voice = original.voice
        app.settings.voiceSpend = original.voiceSpend
        app.saveSettings()
        app.settingsWindow.close()
        check("设置回到原样", app.store.loadSettings().voice == original.voice)
    }
}
