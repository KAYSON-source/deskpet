import AppKit
import PetCore
import PetStage
import PetUI

/// `Tufty --self-test-share [--shots <目录>]`：分享（第 5 阶段）。
///
/// 导出写到数据副本里的 share-test/（不碰下载、桌面），导入直接调 App 的入口（和双击、拖进来走同一条路），
/// 不弹存盘面板、不模拟鼠标键盘、不抢焦点。只能在数据副本上跑
@MainActor final class ShareSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0
    private var model: DPPetsModel { app.petsModel }

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-share")
            exit(2)
        }
        SelfTestWatchdog.arm("share", seconds: 150)
        Task { @MainActor in
            await wait(1500)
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
    private func wait(_ ms: Int = 350) async { try? await Task.sleep(for: .milliseconds(ms)) }

    /// 只截「我的桌宠」这一个窗口
    private func shot(_ name: String) async {
        guard let dir = shotsDir, app.petsWindow.isShown else { return }
        await wait(500)
        shotIndex += 1
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(app.petsWindow.nsWindow.windowNumber)", "\(dir)/s\(String(format: "%02d", shotIndex))-\(name).png"]
        try? p.run()
        p.waitUntilExit()
    }

    private func notStealing(_ what: String) {
        check("\(what)：没抢焦点", !app.petsWindow.nsWindow.isKeyWindow && !NSApp.isActive)
    }

    /// 改一改桌宠包里的 JSON
    private func tweak(_ url: URL, to out: URL, _ change: (inout [String: Any]) -> Void) {
        guard let d = try? Data(contentsOf: url), var obj = (try? JSONSerialization.jsonObject(with: d)) as? [String: Any] else { return }
        change(&obj)
        try? JSONSerialization.data(withJSONObject: obj).write(to: out)
    }

    // MARK: 测试

    private func run() async {
        let store = app.store
        guard let p = store.listPets().first(where: { app.stage.actor(id: $0.id) != nil }) else {
            check("数据副本里有一只在桌面上的桌宠", false)
            return
        }
        let dir = store.root.appendingPathComponent("share-test", isDirectory: true)
        try? FileManager.default.removeItem(at: dir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let before = store.listPets().count

        section("发出去")
        app.perform(.setPersona(p.id, PetPersona(nickname: "老板", catchphrases: ["绝了"], style: "说话快", relationship: "大学室友",
                                                 examples: ["走 吃饭去"])))
        app.perform(.share(p.id))
        await wait()
        check("分享：打开「我的桌宠」在这只的详情", app.petsWindow.isShown && model.openID == p.id)
        check("分享卡片开着", model.share?.petID == p.id)
        check("有人设：默认带上", model.share?.canShareVoice == true && model.share?.withPersona == true)
        notStealing("打开分享卡片")
        await shot("分享卡片")

        let out = dir.appendingPathComponent(DPShare.fileName(p.name))
        do { try app.writePack(p.id, note: "这是你！", persona: true, to: out) } catch { check("存成文件", false, "\(error)") }
        let size = (try? out.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0
        check("存成文件：\(out.lastPathComponent)，\(size / 1024) KB", size > 1000 && size < 2_000_000)
        let text = (try? String(contentsOf: out, encoding: .utf8)) ?? ""
        let back = try? PetPack.read(contentsOf: out)
        check("读回来：名字、造型、留言一样", back?.name == p.name && back?.style == BodyCatalog.known(p.style) && back?.note == "这是你！")
        check("人设：带口头禅、风格、例句", back?.persona?.catchphrases == ["绝了"] && back?.persona?.style == "说话快")
        check("人设：不带称呼和关系", !text.contains("老板") && !text.contains("大学室友") && back?.persona?.nickname == "")
        check("不带属性、原图、算法版本", !text.contains("hunger") && !text.contains("affection") && !text.contains("source") && !text.contains("algo"))
        do { try app.writePack(p.id, note: "", persona: false, to: dir.appendingPathComponent("plain.deskpet")) } catch {}
        let plain = try? PetPack.read(contentsOf: dir.appendingPathComponent("plain.deskpet"))
        check("取消「带上人设」：包里没有人设", plain != nil && plain?.persona == nil)

        let earlier = app.packFile(p.id, note: "first", persona: false)
        let sendURL = app.packFile(p.id, note: "嗨", persona: true)
        check("「发送…」的临时文件：名字对、读得出来",
              sendURL?.lastPathComponent == DPShare.fileName(p.name) && sendURL.flatMap { try? PetPack.read(contentsOf: $0) }?.note == "嗨")
        check("新分享不删除上一个临时文件", earlier != sendURL && earlier.flatMap { try? PetPack.read(contentsOf: $0) }?.note == "first")
        check("临时文件不在数据目录里", sendURL.map { !$0.path.hasPrefix(store.root.path) } ?? false)
        model.share = nil
        await wait()

        section("坏文件")
        let junk = dir.appendingPathComponent("坏的.deskpet")
        try? Data("这不是桌宠包".utf8).write(to: junk)
        app.perform(.importFile(junk))
        await wait()
        check("不是桌宠包：不弹确认、说明原因", model.importing == nil && model.notice?.isError == true
              && model.notice?.text.contains("不是桌宠包") == true, model.notice?.text ?? "没有提示")
        await shot("坏文件提示")
        let newer = dir.appendingPathComponent("新版.deskpet")
        tweak(out, to: newer) { $0["version"] = 99 }
        app.perform(.importFile(newer))
        await wait()
        check("新版做的：提示先更新", model.importing == nil && model.notice?.text.contains("更新") == true, model.notice?.text ?? "")
        let fakeImg = dir.appendingPathComponent("假图.deskpet")
        tweak(out, to: fakeImg) { $0["head"] = Data("not png".utf8).base64EncodedString() }
        app.perform(.importFile(fakeImg))
        await wait()
        check("图片坏了：说明原因", model.importing == nil && model.notice?.text.contains("图片") == true, model.notice?.text ?? "")
        check("坏文件什么都没导入", store.listPets().count == before)
        check("拖进来的只认 .deskpet", DPShare.isPackFile(out) && !DPShare.isPackFile(URL(fileURLWithPath: "/a/b.png")))

        section("收进来（同一只）")
        model.notice = nil
        app.perform(.importFile(out))
        await wait()
        let d1 = model.importing
        check("弹出确认卡片", d1 != nil)
        check("卡片：名字、留言、包里有什么", d1?.name == p.name && d1?.note == "这是你！" && d1?.contents.contains("人设（口头禅、说话风格）") == true)
        check("卡片：全身照画出来了", d1?.portrait != nil)
        check("认出是同一只（自己那只）", d1?.sameNames == [p.name], "\(d1?.sameNames ?? [])")
        notStealing("弹出导入卡片")
        await shot("导入确认-同一只")
        if let d1 {
            app.perform(.confirmImport(d1.id, consented: false))
            await wait()
            check("没勾同意：不导入", store.listPets().count == before && model.importing?.id == d1.id)
            app.perform(.confirmImport(d1.id, consented: true))
            await wait(600)
        }
        let all = store.listPets()
        let new = all.first { $0.origin == p.id }
        check("勾了同意：导入一只", all.count == before + 1 && new != nil)
        if let new {
            check("新的 id，记下来源", new.id != p.id && new.origin == p.id)
            check("名字、造型、性格、装扮跟过来", new.name == p.name && new.style == BodyCatalog.known(p.style)
                  && new.personality == p.personality && new.wearing == p.wearing)
            check("人设只有口头禅那些", new.voice.catchphrases == ["绝了"] && new.voice.nickname.isEmpty)
            check("没有原图（不能调整抠图）", store.sourcePhotoURL(new.id) == nil)
            check("放到桌面上了", app.stage.actor(id: new.id) != nil)
            check("卡片关了，打开它的详情", model.importing == nil && model.openID == new.id)
            check("提示「来啦」", model.notice?.text.contains("来啦") == true && model.notice?.isError == false)
            notStealing("导入后")
            await wait(2500)
            await shot("导入后详情")
        }

        section("再导一次、别人的")
        app.perform(.importFile(out))
        await wait()
        check("再导一次：两只都认出来", model.importing?.sameNames.count == 2, "\(model.importing?.sameNames ?? [])")
        model.importing = nil
        let other = dir.appendingPathComponent("别人的.deskpet")
        tweak(out, to: other) { $0["origin"] = UUID().uuidString; $0["name"] = "小美"; $0["note"] = "送你一只我~" }
        app.perform(.importFile(other))
        await wait()
        check("别人的：不提示重复", model.importing?.sameNames.isEmpty == true && model.importing?.name == "小美")
        await shot("导入确认-新的")
        app.perform(.share(p.id))
        await wait()
        check("开分享卡片时导入卡片关掉", model.importing == nil && model.share != nil)
        model.share = nil
        model.open(nil)
        await wait()
        await shot("卡片墙-导入按钮")

        section("藏起来时导入")
        app.setPetsHidden(true)
        app.perform(.importFile(other))
        await wait()
        if let d = model.importing { app.perform(.confirmImport(d.id, consented: true)) }
        await wait(600)
        let mei = store.listPets().first { $0.name == "小美" }
        check("全隐藏时只放出导入的宠物", !app.stage.isConcealed && app.stage.actors.count == 1 && mei.map { app.stage.actor(id: $0.id) != nil } == true)
        check("一共多了两只", store.listPets().count == before + 2)
        try? FileManager.default.removeItem(at: dir)
    }
}
