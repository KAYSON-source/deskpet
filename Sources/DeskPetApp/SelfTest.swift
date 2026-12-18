import AppKit
import PetCore
import PetUI

/// `Tufty --self-test-pets [--shots <目录>]`：自动走一遍「我的桌宠」和菜单栏面板的操作，逐项检查，打印结果后退出。
///
/// 为什么要有它：界面上的按钮最终都是发一个 `DPPetAction` 给 `AppDelegate.perform`，
/// 这里直接发同样的动作，再去查存档、桌面上的桌宠、界面状态是不是都对。
/// 不模拟鼠标键盘（用户可能正在用电脑，模拟的按键会打到别的 App 里），窗口也不抢焦点。
/// 只能在数据副本上跑（DESKPET_DATA_DIR），因为它会改名、换造型、删掉一只
@MainActor final class PetsSelfTest {
    private let app: AppDelegate
    private let shotsDir: String?
    private var passed = 0, failed = 0
    private var shotIndex = 0

    init(app: AppDelegate, shotsDir: String?) {
        self.app = app
        self.shotsDir = shotsDir
    }

    func start() {
        guard app.isTestCopy else {
            print("自测会修改数据，只能在数据副本上跑：DESKPET_DATA_DIR=<副本目录> Tufty --self-test-pets")
            exit(2)
        }
        SelfTestWatchdog.arm("pets")
        Task { @MainActor in
            await run()
            print("\n自测结束：\(passed) 项通过，\(failed) 项失败")
            exit(failed == 0 ? 0 : 1)
        }
    }

    // MARK: 检查工具

    private func check(_ name: String, _ ok: Bool, _ detail: @autoclosure () -> String = "") {
        if ok { passed += 1 } else { failed += 1 }
        let d = detail()
        print("\(ok ? "✅" : "❌") \(name)\(ok || d.isEmpty ? "" : "  —  \(d)")")
    }

    private func section(_ s: String) { print("\n【\(s)】") }

    private func wait(_ ms: Int = 350) async {
        try? await Task.sleep(for: .milliseconds(ms))
    }

    /// 只截「我的桌宠」这一个窗口（不截屏幕上别的东西）
    private func shot(_ name: String) {
        guard let dir = shotsDir, app.petsWindow.isShown else { return }
        shotIndex += 1
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        p.arguments = ["-x", "-o", "-l", "\(app.petsWindow.nsWindow.windowNumber)", "\(dir)/\(String(format: "%02d", shotIndex))-\(name).png"]
        try? p.run()
        p.waitUntilExit()
    }

    /// 菜单栏面板让它自己画一张（不抢焦点；锁屏时也能画）
    private func panelShot(_ name: String) async {
        app.showPanel()
        await wait(700)
        defer { app.panelWindow.close() }
        guard let dir = shotsDir else { return }     // 面板被别处的点击收起了也照样画（画的是它的内容）
        shotIndex += 1
        try? app.panelWindow.render()?.representation(using: .png, properties: [:])?
            .write(to: URL(fileURLWithPath: "\(dir)/\(String(format: "%02d", shotIndex))-\(name).png"))
    }

    /// 把窗口临时拉高再截（详情页下面的人设也截进来），截完放回原来的大小
    private func tallShot(_ name: String, height: CGFloat = 1500) async {
        guard let dir = shotsDir, app.petsWindow.isShown else { return }
        let w = app.petsWindow.nsWindow, old = w.frame
        w.setContentSize(NSSize(width: w.contentLayoutRect.width, height: height))
        await wait(900)
        shotIndex += 1
        if let v = w.contentView, let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) {
            v.cacheDisplay(in: v.bounds, to: rep)
            try? rep.representation(using: .png, properties: [:])?
                .write(to: URL(fileURLWithPath: "\(dir)/\(String(format: "%02d", shotIndex))-\(name).png"))
        }
        w.setFrame(old, display: false)
    }

    /// 等它从空中落稳（最多 5 秒）
    private func waitLanded(_ id: UUID) async {
        for _ in 0..<50 {
            if let m = app.stage.actor(id: id)?.mode, m != .falling && m != .dragging { break }
            await wait(100)
        }
        await wait(200)
    }

    private var model: DPPetsModel { app.petsModel }
    private func info(_ id: UUID) -> DPPetInfo? { model.pets.first { $0.id == id } }
    private func savedDesk() -> [UUID] { app.store.loadSettings().activePetIDs }

    // --self-test-pets --visibility-only：只发业务动作，无需键盘和鼠标事件。
    private func visibility(_ first: UUID, _ second: UUID) async {
        func desk(_ ids: Set<UUID>) -> Bool {
            Set(savedDesk()) == ids && Set(app.stage.actors.compactMap(\.petID)) == ids
                && app.stage.actors.count == ids.count
        }
        app.showPanel()
        guard let panel = app.panelModel else { check("面板可用", false); return }
        panel.perform(.showOnly(first))
        panel.perform(.putOnDesk(second))
        panel.select(second)
        check("放出另一只后面板保持打开", app.panelWindow.isShown && desk([first, second]))
        if shotsDir != nil { await panelShot("两只同屏"); app.showPanel() }
        panel.perform(.putAway(second))
        check("只收起选中的一只，保留选中项", desk([first]) && panel.selected?.status == .stored && panel.selectedID == second)
        let food = app.stage.foodCount
        panel.perform(.feed(second))
        check("收起后过期的投喂请求不会随机喂给另一只", app.stage.foodCount == food && app.panelWindow.isShown)
        if shotsDir != nil { await panelShot("单独收起"); app.showPanel() }
        panel.perform(.setVisibilityPaused(true))
        panel.perform(.setVisibilityPaused(true))
        check("连续隐藏不反转，不改变组合", panel.concealed && desk([first]))
        panel.perform(.setVisibilityPaused(false))
        check("恢复时不带出已收起的宠物", !panel.concealed && desk([first]))
        panel.perform(.putOnDesk(second))
        panel.perform(.setVisibilityPaused(true))
        if shotsDir != nil { await panelShot("暂时全隐藏"); app.showPanel() }
        panel.perform(.showOnly(UUID()))
        check("已失效的目标不影响原有组合", panel.concealed && desk([first, second]))
        panel.perform(.showOnly(second))
        check("全隐藏后只显示指定的一只", !panel.concealed && desk([second]))
        panel.perform(.setVisibilityPaused(true))
        panel.perform(.putOnDesk(first))
        check("全隐藏时放出收起的宠物不唤醒其他宠物", !panel.concealed && desk([first]))
        panel.perform(.putOnDesk(second))
        panel.perform(.setFollower(second))
        app.perform(.showOnly(first))
        check("只留一只时清除被收起的跟班", desk([first]) && app.stage.follower == nil && !app.store.loadSettings().tagalongOn)
        app.perform(.putOnDesk(second))
        app.perform(.setVisibilityPaused(true))
        app.perform(.setVisibilityPaused(false))
        check("临时全隐藏后原组合完整恢复", desk([first, second]) && !app.stage.isConcealed)
        app.perform(.showOnly(first))
        check("单只状态仍可恢复", desk([first]) && app.store.profile(second) != nil)
        panel.perform(.undoDesk)
        check("撤销后恢复原组合", desk([first, second]) && !panel.canUndoDesk)
        app.perform(.setFollower(second))
        app.showPanel()
        panel.manage()
        panel.mark(second, visible: false)
        check("仅勾选不影响当前桌面", desk([first, second]))
        if shotsDir != nil {
            await panelShot("勾选管理")
            app.showPanel()
            panel.manage()
            panel.mark(second, visible: false)
        }
        panel.applyDraft()
        check("批量应用不保留已收起的跟班", desk([first]) && app.stage.follower == nil)
        if shotsDir != nil { await panelShot("撤销提示"); app.showPanel() }
        panel.perform(.undoDesk)
        check("撤销还原跟班和存档", desk([first, second]) && app.stage.follower?.petID == second
              && app.store.loadSettings().tagalongID == second)
        if shotsDir != nil {
            panel.select(second)
            await panelShot("跟班操作提示")
            app.showPanel()
            panel.manage()
            panel.mark(first, visible: false)
            panel.mark(second, visible: false)
            await panelShot("空选待确认")
            app.showPanel()
        }
        panel.perform(.applyDesk([]))
        check("空选暂时隐藏，保留原组合", desk([first, second]) && app.stage.isConcealed)
        app.setFollower(app.actor(for: first))
        check("隐藏时切换跟班更换组合并可撤销", !app.stage.isConcealed && desk([first])
              && app.stage.follower?.petID == first && panel.canUndoDesk)
        panel.perform(.undoDesk)
        check("撤销换跟班恢复原隐藏组和持久化跟班", app.stage.isConcealed && desk([first, second])
              && app.stage.follower?.petID == second && app.store.loadSettings().tagalongID == second)
        panel.perform(.setVisibilityPaused(false))
        panel.perform(.setFollower(UUID()))
        check("过期的跟班目标不清除当前跟班", app.stage.follower?.petID == second)
        panel.perform(.setVisibilityPaused(true))
        panel.perform(.applyDesk([first]))
        panel.perform(.undoDesk)
        check("撤销回到全隐藏，跟班仍在", desk([first, second]) && app.stage.isConcealed && app.stage.follower?.petID == second)
        app.setPetsHidden(false)
        panel.perform(.applyDesk([first, UUID()]))
        check("成员无效时整体拒绝", desk([first, second]))
        panel.perform(.applyDesk([first]))
        panel.perform(.applyDesk([second]))
        panel.perform(.undoDesk)
        check("只撤销最近一次，不能反复撤销", desk([first]) && !panel.canUndoDesk)
        panel.manage()
        panel.mark(second, visible: true)
        app.panelWindow.close()
        check("关闭取消未应用的勾选", panel.draft == nil && desk([first]))
        panel.perform(.applyDesk([second]))
        await wait(5300)
        panel.perform(.undoDesk)
        check("超过五秒不可撤销", !panel.canUndoDesk && desk([second]))
        app.showPanel()
        let screens = NSScreen.screens
        for (i, screen) in screens.enumerated() {
            guard let id = screen.tuftyDisplayID else { continue }
            app.perform(.recallAt(second, .display(id)))
            check("指定屏幕 \(i+1) 的工作区", app.actor(for: second).map { screen.visibleFrame.contains($0.feet) } == true)
        }
        app.showPanel()
        let source = app.panelWindow.displayID
        app.perform(.recall(second))
        check("普通召回以面板所在屏幕为准", screens.first(where: { $0.tuftyDisplayID == source }).map {
            $0.visibleFrame.contains(app.actor(for: second)?.feet ?? .zero)
        } == true)
        check("召回后仍能继续操作", app.panelWindow.isShown)
        // 这里模拟一次打开后的连续操作，中间不能用 showPanel 掩盖意外关闭。
        panel.select(second)
        func stillOpen(_ title: String) {
            check(title, app.panelWindow.isShown && panel.selectedID == second && app.panelWindow.displayID == source)
        }
        let previousFood = app.stage.foodCount
        panel.perform(.feed(second))
        check("实际投下一份食物", app.stage.foodCount == previousFood + 1)
        stillOpen("投喂后保留面板、选中项和所在屏幕")
        panel.perform(.setFollower(second))
        check("选中项已变为跟班", app.stage.follower?.petID == second)
        stillOpen("切到跟班不收面板")
        panel.perform(.setFollower(nil))
        check("已回到桌面", app.stage.follower == nil)
        stillOpen("回到桌面不收面板")
        panel.perform(.toggleConcealed)
        check("隐藏后可直接撤销", app.panelWindow.isShown && panel.concealed && panel.canUndoDesk)
        panel.perform(.undoDesk)
        stillOpen("撤销隐藏后仍选中同一只")
        panel.perform(.recallAt(second, .pointer))
        await wait(250)
        stillOpen("鼠标附近召回后不关闭")
        app.panelWindow.close()
    }

    // MARK: 测试步骤

    private func run() async {
        await wait(800)
        let profiles = app.store.listPets()
        guard let deskPet = profiles.first(where: { app.stage.actor(id: $0.id) != nil }),
              let stored = profiles.first(where: { app.stage.actor(id: $0.id) == nil }) else {
            check("准备：数据里至少要有一只在桌面上、一只收起来的", false, "现在有 \(profiles.count) 只")
            return
        }
        print("桌面上的：\(deskPet.name)　收起来的：\(stored.name)")

        if CommandLine.arguments.contains("--visibility-only") {
            await visibility(deskPet.id, stored.id)
            return
        }

        section("打开")
        app.perform(.showPets(nil))
        await wait(600)
        check("「我的桌宠」窗口打开了", app.petsWindow.isShown)
        check("打开的是卡片墙", model.openID == nil)
        check("卡片数 = 桌宠数", model.pets.count == profiles.count, "\(model.pets.count) vs \(profiles.count)")
        check("窗口没有抢焦点", !app.petsWindow.nsWindow.isKeyWindow)
        check("开着时会定时刷新", app.petsRefresh != nil)
        shot("卡片墙")

        app.perform(.showPets(stored.id))
        await wait(600)
        check("进入「\(stored.name)」的详情", model.openID == stored.id)
        check("详情里显示「收起来了」", model.opened?.status == .stored)
        check("每种造型都有全身照", BodyCatalog.all.allSatisfy { app.portrait(stored.id, style: $0.id) != nil })
        shot("详情-收起来的")

        section("改名")
        check("名字整理：去掉首尾空白和换行", DPPetsModel.cleanName("  小胖墩\n") == "小胖墩")
        check("名字整理：全是空白不改名", DPPetsModel.cleanName("  \n ") == nil)
        check("名字整理：太长截到 \(DPPetsModel.maxNameLength) 个字",
              DPPetsModel.cleanName(String(repeating: "长", count: 30))?.count == DPPetsModel.maxNameLength)
        app.perform(.rename(stored.id, "小胖墩"))
        await wait()
        check("收起来的改名后存档里是新名字", app.store.profile(stored.id)?.name == "小胖墩", app.store.profile(stored.id)?.name ?? "nil")
        check("详情页马上显示新名字", model.opened?.name == "小胖墩", model.opened?.name ?? "nil")
        shot("改名后")
        let renamed = app.stage.actor(id: deskPet.id)
        if let renamed { renamed.handle(.userBack); renamed.recall(to: renamed.feet) }
        await waitLanded(deskPet.id)
        app.perform(.rename(deskPet.id, "阿呆"))
        let confirmation = renamed?.lastSaid
        renamed?.handle(.userAway)
        for _ in 0..<25 where renamed?.mode != .sleeping { await wait(60) }
        check("离开入睡保留改名确认", renamed?.mode == .sleeping && confirmation?.contains("阿呆") == true
              && renamed?.lastSaid == confirmation && renamed?.desktopBubbleVisible == true)
        renamed?.handle(.userBack)
        await wait()
        check("桌面上的改名：存档", app.store.profile(deskPet.id)?.name == "阿呆")
        check("桌面上的改名：桌面上那只也改了", app.stage.actor(id: deskPet.id)?.name == "阿呆")

        section("换造型")
        let newStyle: PetStyle = info(stored.id)?.style == .mochi ? .suit : .mochi
        app.perform(.setStyle(stored.id, newStyle))
        await wait()
        check("收起来的也能换造型（存档）", app.store.profile(stored.id)?.style == newStyle)
        check("界面上选中的造型跟着变", info(stored.id)?.style == newStyle)
        shot("换造型后")
        // 桌面上那只把每种造型都换一遍：马上换、存档、界面都跟着变
        var allOK = true, bad: [String] = []
        for t in BodyCatalog.all {
            app.perform(.setStyle(deskPet.id, t.id))
            await wait(120)
            let ok = app.stage.actor(id: deskPet.id)?.style == t.id && app.store.profile(deskPet.id)?.style == t.id
                && info(deskPet.id)?.style == t.id
            if !ok { allOK = false; bad.append(t.name) }
        }
        check("桌面上的把 \(BodyCatalog.all.count) 种造型挨个换一遍：桌面、存档、界面都跟着变", allOK, bad.joined(separator: "、"))
        app.perform(.setStyle(deskPet.id, .hoodie))
        await wait()

        section("人设")
        app.perform(.showPets(deskPet.id))
        await wait(600)
        check("详情里有人设（还是空的）", info(deskPet.id)?.persona.isEmpty == true)
        await tallShot("人设-空的")
        app.perform(.setPersona(deskPet.id, PetPersona(nickname: "  老板 ", catchphrases: ["绝了", "绝了", " 冲冲冲", ""],
                                                       style: "爱抬杠，但很照顾人", relationship: "大学室友",
                                                       examples: ["你又熬夜？明天别喊困啊", ""])))
        await wait()
        let want = PetPersona(nickname: "老板", catchphrases: ["绝了", "冲冲冲"], style: "爱抬杠，但很照顾人",
                              relationship: "大学室友", examples: ["你又熬夜？明天别喊困啊"])
        check("存档：整理过的人设（去空白、去重复）", app.store.profile(deskPet.id)?.persona == want,
              "\(String(describing: app.store.profile(deskPet.id)?.persona))")
        check("桌面上那只马上用上", app.stage.actor(id: deskPet.id)?.persona == want)
        check("界面上显示新的人设", info(deskPet.id)?.persona == want)
        if let a = app.stage.actor(id: deskPet.id) {
            app.perform(.tryPersona(deskPet.id))
            check("「让它说一句」：带上称呼和口头禅", a.lastSaid == "老板，\(a.personality.sample) 绝了", a.lastSaid)
            var nick = false, phrase = false, plain = false
            for _ in 0..<60 {
                a.say("你的文件到啦")
                nick = nick || a.lastSaid.hasPrefix("老板的文件到啦")
                phrase = phrase || a.lastSaid.hasSuffix(" 绝了") || a.lastSaid.hasSuffix(" 冲冲冲")
                plain = plain || a.lastSaid == "你的文件到啦"
            }
            check("平时说话：有时叫「老板」、有时带口头禅、有时原样", nick && phrase && plain)
            a.say("模型写好的话", flavored: false)
            check("模型写好的话不加料", a.lastSaid == "模型写好的话")
        }
        await tallShot("人设-填好了")
        app.perform(.setPersona(deskPet.id, PetPersona()))
        await wait()
        check("清空人设：存档里不留空壳", app.store.profile(deskPet.id)?.persona == nil)
        check("清空后桌面上那只不再加料", app.stage.actor(id: deskPet.id)?.persona.isEmpty == true)
        app.perform(.showPets(stored.id))       // 回到收起来那只的详情，接着往下测
        await wait(400)

        section("放到桌面上 / 收起")
        app.perform(.putOnDesk(stored.id))
        await wait(300)
        app.perform(.toggleSleep(stored.id))   // 还在往下掉的时候就哄睡
        await waitLanded(stored.id)
        let actor = app.stage.actor(id: stored.id)
        check("掉下来的途中哄睡：落稳就睡着", actor?.mode == .sleeping, "\(String(describing: actor?.mode))")
        app.perform(.toggleSleep(stored.id))
        await wait()
        check("放上桌面了", actor != nil)
        check("用的是刚换的造型", actor?.style == newStyle)
        check("记住了（重启后还在桌面上）", savedDesk().contains(stored.id))
        check("详情页变成「在桌面上」的按钮", DPMenuModel.body(for: model.opened, concealed: false) != .stored)
        check("放上桌面后窗口还开着、还在这只的详情", app.petsWindow.isShown && model.openID == stored.id)
        shot("放上桌面后")

        app.perform(.toggleSleep(stored.id))
        await wait()
        check("哄睡：状态变成睡觉中", info(stored.id)?.status == .sleeping, "\(String(describing: info(stored.id)?.status))")
        app.perform(.toggleSleep(stored.id))
        await wait()
        check("叫醒：不再是睡觉中", info(stored.id)?.status != .sleeping)

        app.perform(.putAway(stored.id))
        await wait()
        check("收起：从桌面上拿走了", app.stage.actor(id: stored.id) == nil)
        check("收起：记住了", !savedDesk().contains(stored.id))
        check("收起：界面显示收起来了", info(stored.id)?.status == .stored)
        check("详情页和面板同步提供撤销", model.canUndoDesk && app.panelModel.canUndoDesk)
        model.perform(.undoDesk)
        check("详情页撤销重新放回，两个入口同步关闭", savedDesk().contains(stored.id) && !model.canUndoDesk && !app.panelModel.canUndoDesk)
        model.perform(.putAway(stored.id))

        let onDesk = app.stage.actors.compactMap(\.petID)
        if onDesk.count == 1, let last = onDesk.first {
            check("最后一只不让收起（按钮是灰的）", info(last).map { !DPPetsModel.canPutAway($0, in: model.pets) } == true)
            app.perform(.putAway(last))
            await wait()
            check("最后一只就算发了「收起」也还在桌面上", app.stage.actor(id: last) != nil)
        }

        section("全部隐藏")
        app.perform(.toggleConcealed)
        await wait()
        check("隐藏后界面知道「全部隐藏中」", model.concealed)
        app.perform(.showPets(deskPet.id))
        await wait()
        check("隐藏时详情页的按钮灰掉、旁边是「显示 | 隐藏」", DPMenuModel.body(for: model.opened, concealed: model.concealed) == .concealed)
        shot("全部隐藏")
        app.perform(.toggleConcealed)
        await wait()
        check("再按一次就都出来了", !model.concealed && !app.stage.isConcealed)

        section("菜单：成对的项都在，现在是哪个就打勾")
        func find(_ m: NSMenu, _ t: String) -> NSMenuItem? { m.items.first { $0.title == t } }
        func click(_ m: NSMenu, _ i: NSMenuItem?) { if let i, let n = m.items.firstIndex(of: i) { m.performActionForItem(at: n) } }
        let cm = app.classicMenu
        let many = app.stage.actors.count > 1
        let showT = many ? "显示全部桌宠" : "显示桌宠", hideT = many ? "隐藏全部桌宠" : "隐藏桌宠"
        app.menuNeedsUpdate(cm)
        check("菜单栏右键：「显示」「隐藏」两项都在，显示打勾", find(cm, showT)?.state == .on && find(cm, hideT)?.state == .off
              && find(cm, hideT)?.isEnabled == true)
        check("菜单栏右键：「出来玩」「躲到边上」两项都在",
              find(cm, many ? "全部出来玩" : "出来玩") != nil && find(cm, many ? "全部躲到边上" : "躲到边上") != nil)
        let shownCount = cm.items.count
        click(cm, find(cm, hideT))
        await wait()
        check("点「\(hideT)」：隐藏了", app.stage.isConcealed && model.concealed)
        app.menuNeedsUpdate(cm)
        check("隐藏后：两项还在，「隐藏」打勾", find(cm, showT)?.state == .off && find(cm, hideT)?.state == .on)
        check("隐藏后：投喂、叫回来、躲边还在，只是灰掉",
              find(cm, "投喂 🍙")?.isEnabled == false && cm.items.first { $0.title.contains("叫回来") }?.isEnabled == false
              && find(cm, many ? "全部躲到边上" : "躲到边上")?.isEnabled == false)
        check("隐藏后：有一行说明为什么灰", cm.items.contains { $0.title.hasPrefix("桌宠隐藏中") && !$0.isEnabled })
        check("隐藏前后菜单项一样多（只多一行说明）", cm.items.count == shownCount + 1, "\(shownCount) → \(cm.items.count)")
        shot("全部隐藏-显示隐藏开关")
        await panelShot("面板-隐藏中")
        click(cm, find(cm, hideT))      // 点已经打勾的：什么都不做
        await wait()
        check("点已经打勾的「隐藏」：还是隐藏", app.stage.isConcealed)
        click(cm, find(cm, showT))
        await wait()
        check("点「\(showT)」：显示出来", !app.stage.isConcealed && !model.concealed)
        await panelShot("面板-显示中")
        if let a = app.stage.actors.first {
            let pm = app.petMenu(for: a)
            let pairs = [("醒着", "睡觉"), ("出来玩", "躲到边上"), (showT, hideT)]
            for (x, y) in pairs {
                let ix = find(pm, x), iy = find(pm, y)
                check("桌宠右键：「\(x)」「\(y)」两项都在，只有一个打勾",
                      ix != nil && iy != nil && [ix?.state, iy?.state].filter { $0 == .on }.count == 1)
            }
            click(pm, find(pm, "睡觉"))
            await wait()
            check("点「睡觉」：睡了", a.mode == .sleeping)
            let pm2 = app.petMenu(for: a)
            check("再打开：「睡觉」打勾", find(pm2, "睡觉")?.state == .on && find(pm2, "醒着")?.state == .off)
            click(pm2, find(pm2, "醒着"))
            await wait()
            check("点「醒着」：醒了", a.mode != .sleeping)
        }

        section("键盘")
        app.perform(.showPets(stored.id))
        await wait()
        let w = app.petsWindow.nsWindow
        // 直接调用取消命令，不合成按键或向系统投递事件。
        w.cancelOperation(nil)
        await wait(500)
        check("取消命令：从详情回到卡片墙", model.openID == nil, "openID = \(String(describing: model.openID))")
        check("主菜单里有「编辑」（输入框里 ⌘C ⌘V ⌘A 要靠它）",
              ["cut:", "copy:", "paste:", "selectAll:", "undo:"].allSatisfy { sel in menuItem { $0.action == Selector(sel) } != nil })
        if let close = menuItem({ $0.keyEquivalent == "w" && $0.keyEquivalentModifierMask == .command }), let action = close.action {
            NSApp.sendAction(action, to: w, from: close)
            await wait(500)
            check("⌘W：关掉窗口", !app.petsWindow.isShown)
            check("关掉后停止刷新", app.petsRefresh == nil)
        } else {
            check("主菜单里有 ⌘W", false)
        }

        section("从菜单栏面板进来")
        app.showPanel()
        await wait(500)
        app.panelModel.perform(.showPets(stored.id))
        await wait(600)
        check("点面板上的头像 / 网格：面板收起", !app.panelWindow.isShown)
        check("「我的桌宠」打开在这只的详情", app.petsWindow.isShown && model.openID == stored.id)

        section("删除")
        let doomed = profiles.first { $0.id != stored.id && $0.id != deskPet.id } ?? stored
        app.perform(.showPets(doomed.id))
        await wait()
        app.perform(.showOnly(doomed.id))
        app.deletePet(doomed.id, ask: false)
        check("删除后旧组合不可撤销", !model.canUndoDesk && !app.panelModel.canUndoDesk)
        model.perform(.undoDesk)
        await wait()
        check("删掉后存档没有了", app.store.profile(doomed.id) == nil)
        check("界面上也没有了", info(doomed.id) == nil)
        check("正在看它的详情：回到卡片墙", model.openID == nil)
        check("桌面上至少还有一只", !app.stage.actors.isEmpty)
        shot("删除后")
    }

    /// 在主菜单里找一项
    private func menuItem(_ match: (NSMenuItem) -> Bool) -> NSMenuItem? {
        func find(_ m: NSMenu?) -> NSMenuItem? {
            for i in m?.items ?? [] {
                if match(i) { return i }
                if let f = find(i.submenu) { return f }
            }
            return nil
        }
        return find(NSApp.mainMenu)
    }
}

/// 自测的看门狗：输出改成逐行（管道 / 文件里也能看到停在哪一步）；超时还没结束就把主线程调用栈存下来再退出，
/// 不会一直挂着。在后台线程计时，主线程卡死也能触发
enum SelfTestWatchdog {
    static func arm(_ name: String, seconds: Double = 120) {
        setvbuf(stdout, nil, _IOLBF, 0)
        let seconds = ProcessInfo.processInfo.environment["DESKPET_SELFTEST_TIMEOUT"].flatMap(Double.init) ?? seconds
        // 用独立线程睡觉计时，不靠 GCD / RunLoop 的定时器（那些被系统压住时它也得能触发）
        Thread.detachNewThread {
            Thread.sleep(forTimeInterval: seconds)
            let path = NSTemporaryDirectory() + "deskpet-\(name)-hang-\(getpid()).txt"
            print("\n⏱ 自测 \(Int(seconds)) 秒还没结束，可能卡住了；调用栈存到 \(path)")
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/sample")
            p.arguments = ["\(getpid())", "2", "-file", path]
            p.standardOutput = FileHandle.nullDevice
            p.standardError = FileHandle.nullDevice
            try? p.run()
            p.waitUntilExit()
            exit(3)
        }
    }
}
