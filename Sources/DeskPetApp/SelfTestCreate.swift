import AppKit
import PetCore
import PetStudio
import PetUI

/// `Tufty --self-test-create --photo <照片> [--shots <目录>]`：自动走一遍新建向导、重新修图、取消、换性格，逐项检查。
///
/// 和「我的桌宠」的自测一样：界面上的按钮、笔刷、拖框最后都是调 `DPCreateModel` 的方法，这里直接调，
/// 不模拟鼠标键盘、不抢焦点。只能在数据副本上跑
@MainActor final class CreateSelfTest {
    private let app: AppDelegate
    private let photo: URL
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0

    init(app: AppDelegate, photo: URL, shotsDir: String?) {
        self.app = app
        self.photo = photo
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-create --photo <照片>")
            exit(2)
        }
        SelfTestWatchdog.arm("create")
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

    /// 等到条件成立（最多 seconds 秒）
    @discardableResult
    private func until(_ seconds: Double = 20, _ cond: () -> Bool) async -> Bool {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            if cond() { return true }
            await wait(50)
        }
        return cond()
    }

    private var window: DPCreateWindow? { app.createWindow }
    private var model: DPCreateModel? { app.createWindow?.model }

    private func shot(_ name: String) async {
        guard let dir = shotsDir, let w = window, w.isShown else { return }
        await wait(450)   // 等动画、全身照出来
        capture(w.nsWindow, name, dir)
    }

    private func capture(_ window: NSWindow, _ name: String, _ dir: String) {
        shotIndex += 1
        let file = "\(dir)/c\(String(format: "%02d", shotIndex))-\(name).png"
        if PetStore.offscreenTest {
            guard let view = window.contentView,
                  let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return }
            view.cacheDisplay(in: view.bounds, to: bitmap)
            if let image = bitmap.cgImage { _ = Bitmap.writePNG(image, to: URL(fileURLWithPath: file)) }
            return
        }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(window.windowNumber)", file]
        try? p.run()
        p.waitUntilExit()
    }

    /// 在照片上画一笔（归一化坐标）
    private func stroke(_ m: DPCreateModel, erase: Bool, brush: Double = 0.03, _ pts: [CGPoint]) {
        m.erase = erase
        m.brush = brush
        m.strokeBegan(at: pts[0])
        for p in pts.dropFirst() { m.strokeMoved(to: p) }
        m.strokeEnded()
    }

    // MARK: 步骤

    private func run() async {
        await wait(800)
        let before = app.store.listPets()

        section("打开向导")
        app.perform(.newPet)
        await wait(400)
        guard let m = model, let w = window else { check("向导窗口打开了", false); return }
        check("向导窗口打开了", w.isShown)
        check("窗口没有抢焦点", !w.nsWindow.isKeyWindow)
        check("从「照片」开始，一共 5 步", m.step == .photo && m.steps.count == 5)
        check("没选照片不能下一步", !m.canAdvance && m.blocker == "先选一张照片", m.blocker ?? "nil")
        check("默认名字按顺序排", m.name == PetStore.nextDefaultName(taken: before.map(\.name)), m.name)
        app.perform(.newPet)
        await wait(200)
        check("再点「新建」不会开第二个", app.createWindow === w)
        await shot("照片-空")

        section("选照片")
        let junk = FileManager.default.temporaryDirectory.appendingPathComponent("deskpet-selftest-\(UUID().uuidString).jpg")
        try? Data("not a photo".utf8).write(to: junk)
        m.load(junk)
        await until { !m.analyzing }
        check("读不了的文件：留在这一步，说清楚原因", m.step == .photo && m.error == "无法读取这张图片", m.error ?? "nil")
        await shot("照片-出错")
        m.load(photo)
        check("选图后立即进入分析状态", m.analyzing)
        await until { m.thumbnail != nil }
        check("异步显示照片缩略图", m.thumbnail != nil)
        await shot("照片-抠图中")
        await until { !m.analyzing }
        check("抠好自动进入「修图」", m.step == .touchUp, "\(m.step)")
        check("错误提示清掉了", m.error == nil)
        guard let e = m.editor else { check("拿到编辑器", false); return }
        check("找到了脸", m.hasFace)
        check("有脸默认选大头Q版卫衣", m.style == .hoodie)
        await until { m.preview != nil }
        check("修图预览出来了", m.preview != nil)
        await shot("修图")

        section("修图：擦掉 / 补回 / 撤销")
        check("还没修过：不能撤销", !m.canUndo && !m.canRedo)
        stroke(m, erase: true, [CGPoint(x: 0.45, y: 0.6), CGPoint(x: 0.55, y: 0.6), CGPoint(x: 0.55, y: 0.65)])
        check("擦掉一笔：人少了一块", m.remaining < 0.999, "\(m.remaining)")
        check("可以撤销", m.canUndo)
        m.undo()
        check("撤销：回到原样", abs(m.remaining - 1) < 1e-9 && m.canRedo, "\(m.remaining)")
        m.redo()
        check("重做：又擦掉了", m.remaining < 0.999)
        m.resetStrokes()
        check("全部还原", abs(m.remaining - 1) < 1e-9)
        m.undo()
        check("全部还原也能撤销", m.remaining < 0.999)
        m.resetStrokes()
        stroke(m, erase: false, [CGPoint(x: 0.03, y: 0.03), CGPoint(x: 0.08, y: 0.03)])
        check("补回背景：人「多」了一块", m.remaining > 1.0001, "\(m.remaining)")
        let zigzag = stride(from: 0.0, through: 1.0, by: 0.1).flatMap { y in [CGPoint(x: -0.1, y: y), CGPoint(x: 1.1, y: y + 0.05)] }
        stroke(m, erase: true, brush: DPCreateModel.brushRange.upperBound, zigzag)
        check("全擦光：不让下一步，说明原因", !m.canAdvance && m.blocker == "人都被擦光了，补回来一点吧", m.blocker ?? "nil")
        await shot("修图-擦光了")
        m.undo()
        check("撤销后又能下一步", m.canAdvance)
        stroke(m, erase: true, [CGPoint(x: 0.5, y: 0.97), CGPoint(x: 0.6, y: 0.97)])
        let strokesKept = e.edits.strokes.count
        check("现在一共 2 笔", strokesKept == 2, "\(strokesKept)")
        m.ghost = false
        await shot("修图-不显示去掉的部分")
        m.ghost = true
        m.nudgeBrush(true)
        let b1 = m.brush
        for _ in 0..<30 { m.nudgeBrush(true) }
        check("笔刷大小：] 变大，有上限", b1 > 0.03 && m.brush == DPCreateModel.brushRange.upperBound)
        for _ in 0..<30 { m.nudgeBrush(false) }
        check("笔刷大小：[ 变小，有下限", m.brush == DPCreateModel.brushRange.lowerBound)
        m.brush = 0.025

        section("头部")
        m.next()
        check("进入「头部」", m.step == .head)
        check("有脸：自动框好了", m.headBox != nil && !m.headBoxIsCustom)
        await until { !m.rendering }
        check("头部页只出当前造型", m.portraits.count == 1 && m.portraits[.hoodie] != nil)
        await shot("头部-自动框")
        guard let auto = m.headBox else { return }
        let moved = auto.offsetBy(dx: 0.03, dy: -0.02).insetBy(dx: -0.02, dy: -0.02)
        m.setHeadBox(moved, final: false)
        check("拖动中使用小图，不展示旧全身照", m.headImage != nil && m.portraits.isEmpty && m.assets == nil)
        m.setHeadBox(moved, final: true)
        check("手动调过框", m.headBoxIsCustom && e.headBox == DPCreateModel.clamp(moved))
        await until { !m.rendering }
        await shot("头部-手动框")
        m.setHeadBox(CGRect(x: 0.98, y: -0.5, width: 0.001, height: 3), final: true)
        let c = e.headBox ?? .zero
        check("框不会跑出照片、不会太小", c.minX >= 0 && c.maxX <= 1.0001 && c.minY >= 0 && c.maxY <= 1.0001
              && c.width >= DPCreateModel.minHeadSide, "\(c)")
        m.resetHeadBox()
        check("恢复自动框", !m.headBoxIsCustom && m.headBox == auto)
        m.setHeadBox(moved, final: true)
        await until { !m.rendering }

        section("造型")
        m.next()
        check("进入「造型」", m.step == .outfit)
        await until { !m.rendering }
        check("每种造型都有全身照（\(BodyCatalog.all.count) 种）", BodyCatalog.all.allSatisfy { m.portraits[$0.id] != nil },
              BodyCatalog.all.filter { m.portraits[$0.id] == nil }.map(\.name).joined(separator: "、"))
        await shot("造型")
        m.style = .cat

        section("名字和性格")
        m.next()
        check("进入「名字和性格」", m.step == .identity)
        m.name = "   "
        check("名字是空的：不让完成", !m.canAdvance && m.blocker == "给它起个名字吧", m.blocker ?? "nil")
        m.name = "  测试新宠\n"
        m.personality = .tsundere
        check("名字填好能完成", m.canAdvance)
        await shot("名字和性格")
        m.back()
        check("上一步回到「造型」，选的还在", m.step == .outfit && m.style == .cat)
        m.jump(to: .touchUp)
        check("点步骤条跳回「修图」，笔画还在", m.step == .touchUp && e.edits.strokes.count == strokesKept)
        m.jump(to: .identity)
        check("不能跳过中间的步骤", m.step == .touchUp)
        m.next(); m.next(); m.next()
        check("一路下一步回到最后一步", m.step == .identity)

        section("完成")
        m.next()
        check("完成中：按钮变成「正在生成…」", m.finishing)
        let closed = await until(15) { !w.isShown }
        check("完成后窗口关掉了", closed)
        let after = app.store.listPets()
        guard let new = after.first(where: { p in !before.contains { $0.id == p.id } }) else {
            check("多了一只新桌宠", false, "\(before.count) → \(after.count)")
            return
        }
        check("多了一只新桌宠", after.count == before.count + 1)
        check("名字整理过：「测试新宠」", new.name == "测试新宠", new.name)
        check("性格存了：傲娇", new.personality == .tsundere)
        check("造型存了：猫猫", new.style == .cat)
        check("用的是现在的抠图算法", new.algo == Matting.version)
        let saved = app.store.loadEdits(new.id)
        check("修图记录存了（2 笔 + 手动头部框）", saved.strokes.count == strokesKept && saved.headBox != nil,
              "\(saved.strokes.count) 笔, 框 \(String(describing: saved.headBox))")
        check("原图留了一份（以后能重新修图）", app.store.sourcePhotoURL(new.id) != nil)
        let actor = app.stage.actor(id: new.id)
        check("放到桌面上了", actor != nil)
        check("桌面上那只是傲娇的", actor?.personality == .tsundere)
        check("记住了在桌面上", app.store.loadSettings().activePetIDs.contains(new.id))
        let info = app.petInfos().first { $0.id == new.id }
        check("界面信息：能重新修图、性格是傲娇", info?.canEditCutout == true && info?.personality == .tsundere)

        // 存下来的笔画重放出来和向导里看到的一样
        if let draft = try? Matting.analyze(url: photo) {
            let replayed = CutoutEditor(draft: draft, edits: saved)
            check("存档里的修改能原样重放", abs(replayed.remainingFraction - e.remainingFraction) < 1e-9,
                  "\(replayed.remainingFraction) vs \(e.remainingFraction)")
        }

        section("重新修图")
        let headBefore = app.portrait(new.id, style: .hoodie)
        app.perform(.showPets(new.id))
        await wait(400)
        app.perform(.editCutout(new.id))
        await wait(300)
        guard let em = model, let ew = window, em.isEditing else { check("修图窗口打开了", false); return }
        check("修图窗口打开了：只有「修图」「头部」两步", ew.isShown && em.steps == [.touchUp, .head])
        check("「我的桌宠」窗口还开着", app.petsWindow.isShown)
        await until { !em.analyzing }
        check("读回了上次的修改（能撤销）", em.canUndo && em.editor?.edits.strokes.count == strokesKept)
        check("上次的头部框也在", em.headBoxIsCustom)
        check("没改过：取消不用问", !em.hasWork)
        await shot("重新修图")
        stroke(em, erase: true, [CGPoint(x: 0.1, y: 0.9), CGPoint(x: 0.2, y: 0.9)])
        check("改过：取消要先问", em.hasWork)
        em.next()
        check("进入「头部」", em.step == .head)
        await until { !em.rendering }
        await shot("重新修图-头部")
        check("最后一步的按钮是「保存」", em.isLast)
        let finalBox = DPCreateModel.clamp(moved.insetBy(dx: -0.03, dy: -0.03))
        for i in 0..<20 {
            em.setHeadBox(moved.offsetBy(dx: Double(i) / 500, dy: 0), final: i % 4 == 0)
            await Task.yield()
        }
        em.setHeadBox(finalBox, final: true)
        let finalEdits = em.editor?.edits
        em.next()
        let savedClosed = await until(15) { !ew.isShown }
        check("保存后窗口关掉了", savedClosed)
        check("连续改框后立即保存，重读为最后一次编辑",
              app.store.loadEdits(new.id) == finalEdits && finalEdits?.headBox == finalBox)
        if let editor = em.editor, let expected = await editor.makeAssets(),
           let profile = app.store.profile(new.id), let saved = app.store.loadAssets(profile) {
            // 存档经过 PNG 编解码，核对裁切尺寸和透明度，避开预乘颜色舍入误差。
            func alpha(_ image: CGImage) -> Data {
                let c = Bitmap.context(image.width, image.height)
                c.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
                let bytes = c.data!.assumingMemoryBound(to: UInt8.self)
                return Data(stride(from: 3, to: c.bytesPerRow * image.height, by: 4).map { bytes[$0] })
            }
            check("重开的高清头像轮廓与最后一帧一致",
                  expected.head.width == saved.head.width && expected.head.height == saved.head.height
                  && alpha(expected.head) == alpha(saved.head))
        } else { check("重新读取高清素材", false) }
        check("修改多了一笔", app.store.loadEdits(new.id).strokes.count == strokesKept + 1)
        let headAfter = app.portrait(new.id, style: .hoodie)
        check("全身照重新生成了（缓存清掉了）", headAfter != nil && headAfter !== headBefore)
        check("还在桌面上", app.stage.actor(id: new.id) != nil)

        section("取消")
        app.perform(.newPet)
        await wait(300)
        if let cm = model, let cw = window {
            check("没做什么就取消：直接关", { cm.requestCancel(); return !cw.isShown }())
        }
        app.showCreate(photo: photo)
        await wait(300)
        if let cm = model, let cw = window {
            await until { !cm.analyzing }
            cm.requestCancel()
            check("选了照片再取消：先问一句，窗口还在", cm.confirmingCancel && cw.isShown)
            await shot("取消-确认")
            cm.confirmingCancel = false
            _ = cw.windowShouldClose(cw.nsWindow)
            check("点红色关闭按钮也一样先问", cm.confirmingCancel && cw.isShown)
            cm.onClose()   // = 点了「放弃」
            check("放弃：窗口关掉", !cw.isShown)
            check("放弃：没有多出桌宠", app.store.listPets().count == after.count)
        }

        section("换性格")
        app.perform(.setPersonality(new.id, .lazy))
        await wait()
        check("存档里换成慵懒", app.store.profile(new.id)?.personality == .lazy)
        check("桌面上那只马上变慵懒", app.stage.actor(id: new.id)?.personality == .lazy)
        check("界面上也是慵懒", app.petInfos().first { $0.id == new.id }?.personality == .lazy)
        app.petsModel.update(pets: app.petInfos(), concealed: app.stage.isConcealed)
        app.petsModel.open(new.id)
        await wait(400)
        if let dir = shotsDir, app.petsWindow.isShown {
            capture(app.petsWindow.nsWindow, "详情-性格", dir)
        }
        let legacy = app.petInfos().first { $0.id != new.id && app.store.sourcePhotoURL($0.id) == nil && !$0.isDefault }
        if let legacy { check("没有原图的老桌宠：不显示「调整抠图」", !legacy.canEditCutout) }
        try? FileManager.default.removeItem(at: junk)
    }
}
