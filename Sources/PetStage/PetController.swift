import AppKit
import PetCore
import PetRender

/// 一只桌宠在桌面上的"组装件"：把大脑（PetBrain）、身体（PetBody）、外表（PetRig）和窗口连起来。
/// 由 Stage 创建和驱动（桌面上可以同时有好几只）。
///
/// 每帧：读鼠标 → 大脑决定想干什么 → 身体按状态移动 → 身体的反馈交回大脑 → 画出来。
/// 这里只做"读系统状态"和"执行效果"，行为逻辑都在 PetBrain / PetBody 里。
@MainActor package final class PetController: NSObject {
    // 脚本通过控制器直接触发交互，让真实桌面的鼠标事件穿过测试角色。
    private let scripted = CommandLine.arguments.contains { $0.hasPrefix("--self-test-") }
    let panel: PetPanel
    let view: PetView
    private(set) var rig: PetRig
    package private(set) var style: PetStyle
    private(set) var assets: PetAssets
    /// 抠好的头（界面里当头像用）
    package var headImage: CGImage { Portrait.avatar(assets, style: style) }
    /// 照片头现在是第几张表情（眼睛 × 3 + 嘴）；还没有表情图时 nil（自测用）
    package var faceShown: Int? { rig.faceShown }
    /// 戴着的装扮（档案里的）；换造型时跟着换过去
    package private(set) var outfit = Outfit()
    /// 实际画出来的装扮（找不到眼睛时眼镜不画；自测用）
    package var outfitShown: Outfit { rig.outfitShown }
    /// 现在用的素材（带算好的表情图和脸部定位点；详情页画全身照用）
    package var currentAssets: PetAssets { assets }
    /// 对应的桌宠档案；nil = 没上传照片时的默认团子
    package let petID: UUID?
    package var name: String
    private weak var stage: Stage?

    private let brain = PetBrain()
    private let body = PetBody()
    /// 手里 / 身边的道具（扇子、牌子、文件、键盘、书）
    private let props = PropLayers()
    private var rub = RubDetector()
    /// 鼠标在它附近（要摸头、要拖了）：这时保持满帧率，手感不打折
    private var mouseNear = false
    private var gaze = PointerLook()
    private var lastOrigin: NSPoint?
    // NSScreen 对象可能在布局更新时被替换，另存显示器编号以识别原来的躲边屏。
    private(set) var dockDisplayID: NSNumber?
    private weak var dockScreen: NSScreen? {
        didSet { dockDisplayID = dockScreen?.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber }
    }
    /// 说话时嘴动到什么时候（气泡刚冒出来那一会儿）
    private var talkUntil: Double = -1
    /// 眨眼节奏错开量：几只不会同时眨眼
    private let blinkSeed = Double.random(in: 0..<100)
    /// 后台正在从头图生成表情
    private var faceTask: Task<Void, Never>?

    // 舞台每帧按几只之间的规则填（见 Social）
    /// 分给它的那份食物（两只各吃各的；不够分时去抢最近的）
    weak var targetFood: FoodItem?
    /// 有同伴和它抢同一份
    var racing = false
    /// 附近有同伴在睡觉：挨着睡的位置
    var sleepSpot: CGFloat?
    /// 你离开了：先等同伴睡下
    var waitForBuddy = false
    /// 最后说的一句话（自测用）
    package private(set) var lastSaid = ""
    package var desktopBubbleVisible: Bool { view.bubble.container.opacity > 0 }

    package var mode: PetMode { brain.mode }
    package var hunger: Double { brain.hunger }
    /// 属性（读出来存盘 / 启动时写回去）
    package var stats: PetStats {
        get { brain.stats }
        set { brain.stats = newValue }
    }
    package var isHidden: Bool { brain.isHidden }
    /// 整个从桌面上隐藏了（菜单栏「隐藏桌宠」）。和「躲到边上」不同：一点都不露，也不动、不说话
    package private(set) var isConcealed = false
    /// 正在当鼠标跟班：桌面上的窗口收起来，大脑照常走（会饿、会念叨），说的话冒在跟班旁边
    package private(set) var isFollowing = false
    /// 跟班（当跟班时舞台给的）
    private weak var tagalong: TagalongActor?
    package var autoHide: Bool {
        get { brain.autoHide }
        set { brain.autoHide = newValue }
    }
    /// 提醒频率：饿了多久念叨一次
    package var reminders = ReminderFrequency.normal {
        didSet { brain.hungerNagInterval = reminders.hungerInterval }
    }
    /// 桌宠大小（1 = 标准）。窗口只放大不缩小：小一点时气泡照样有地方放
    package private(set) var scale: CGFloat = 1
    private var winSize: CGSize {
        let k = max(1, scale)
        let top = (rig.fallingHeight ?? 0) * scale + K.feetY
        return CGSize(width: K.winW * k, height: max(K.winH * k, ceil(top)))
    }

    private func fitWindow() {
        let size = winSize
        guard view.frame.size != size else { return }
        panel.setContentSize(size)
        view.frame = CGRect(origin: .zero, size: size)
        view.layoutPet(scale: scale)
        applyWindowPosition()
    }

    package var personality: PetPersonality {
        get { brain.personality }
        set { brain.personality = newValue }
    }
    /// 人设：口头禅、称呼混进它说的话里
    package var persona = PetPersona()
    private var voiceRng = PetRandom()

    init(id: UUID?, name: String, assets: PetAssets, style: PetStyle, stage: Stage) {
        self.petID = id
        self.name = name
        self.stage = stage
        self.assets = assets
        self.style = style
        panel = PetPanel(size: NSSize(width: K.winW, height: K.winH))
        view = PetView(frame: NSRect(x: 0, y: 0, width: K.winW, height: K.winH))
        rig = RigFactory.make(style, assets)
        super.init()
        if scripted { panel.ignoresMouseEvents = true }
        if PetStore.offscreenTest { panel.alphaValue = 0 }
        panel.contentView = view
        view.controller = self
        view.rigHost.addSublayer(rig.root)
        props.attach(to: rig, host: view.rigHost)
        makeFace()
    }

    /// 照片还没有表情图：后台在头图和全身照上找眼睛和嘴、做出眨眼 / 张嘴的几张图，做好了换上
    /// （这期间照片被换掉了就作废）。全身照的给纸片人用
    private func makeFace() {
        faceTask?.cancel()
        guard assets.hasFace, assets.face == nil, assets.bodyFace == nil, let make = stage?.faceMaker else { return }
        let head = assets.head, body = assets.body
        faceTask = Task { [weak self] in
            let (face, bodyFace) = await Task.detached(priority: .utility) { (make(head), make(body)) }.value
            guard let self, !Task.isCancelled, face != nil || bodyFace != nil,
                  self.assets.head === head, self.assets.body === body else { return }
            self.assets.face = face
            self.assets.bodyFace = bodyFace
            self.rig.setAssets(self.assets)
            self.fitWindow()
            if self.isFollowing { self.tagalong?.setLook(assets: self.assets, style: self.style, outfit: self.outfit) }
        }
    }

    func start(at p: CGPoint) {
        body.place(at: p)
        brain.start()
        applyWindowPosition()
        if !isConcealed && !isFollowing { panel.orderFrontRegardless() }
    }

    /// 去当跟班：拿走桌面上的窗口。拖着的时候先松手
    func startFollowing(_ t: TagalongActor) {
        if brain.mode == .dragging { endDrag() }
        tagalong = t
        isFollowing = true
        view.bubble.hide()
        panel.orderOut(nil)
        lastOrigin = nil
    }

    /// 不当跟班了：从 p（跟班所在的地方）掉回桌面
    func stopFollowing(dropAt p: CGPoint) {
        guard isFollowing else { return }
        tagalong?.hush()
        tagalong = nil
        isFollowing = false
        dockScreen = nil
        recall(to: p)
        applyWindowPosition()
        if !isConcealed { panel.orderFrontRegardless() }
    }

    /// 隐藏：拿走窗口，属性停在这一刻（之后按离线补算）
    func conceal() {
        guard !isConcealed else { return }
        if brain.mode == .dragging { endDrag() }   // 拖着的时候被隐藏：先松手，不然窗口收走后收不到松开鼠标
        isConcealed = true
        view.bubble.hide()
        panel.orderOut(nil)
        brain.stats.updatedAt = Date()
    }

    /// 重新出现：补算隐藏期间的饥饿；躲在边上的也出来
    func unconceal() {
        guard isConcealed else { return }
        isConcealed = false
        brain.stats = brain.stats.caughtUp(to: Date())
        view.bubble.hide()
        brain.interacted()
        flush()
        applyWindowPosition()
        if !isFollowing { panel.orderFrontRegardless() }
    }

    func stop() {
        view.bubble.hide()
        panel.orderOut(nil)
    }

    /// 窗口现在在哪（屏幕坐标）
    package var windowFrame: CGRect { panel.frame }
    package var windowNumber: Int { panel.windowNumber }

    // MARK: 自测用（DeskPetApp 的 --self-test-actions）
    package var feet: CGPoint { body.feet }
    /// 朝哪边（1 = 右）
    package var facing: CGFloat { body.facing }
    /// 站在哪个窗口上（nil = 地上或空中）
    package var perchWindow: Int? { body.standingOn }
    package func force(_ m: PetMode, duration: Double = 30, walkTo x: CGFloat? = nil) {
        brain.force(m, duration: duration, goal: x.map { .wander($0) })
        flush()
    }
    /// 往附近的窗口顶上跳；附近没有跳得上去的就返回 false
    package func jumpUp(_ platforms: [Platform]) -> Bool {
        guard let t = body.jumpTarget(platforms, area: currentArea()) else { return false }
        brain.force(.falling)
        body.jump(to: t)
        return true
    }
    /// 大脑以为你离开了电脑
    var userAway: Bool { brain.userAway }

    /// Mac 要睡了：属性停在这一刻（醒来后按离线补算）
    func freezeStats() { brain.stats.updatedAt = Date() }
    /// Mac 醒了：补算睡着那段时间
    func catchUpStats() { brain.stats = brain.stats.caughtUp(to: Date()) }

    func recoverOnScreen(at home: CGPoint) {
        dockScreen = nil
        recall(to: home)
        applyWindowPosition()
    }

    /// 躲边时脚底可能在屏外。根据仍然露出的身体选择屏幕，避免透明边距抢走归属。
    func refreshDockScreen(_ screen: NSScreen) {
        guard isHidden || body.exitingDock || body.snapSide != 0 else { return }
        dockScreen = screen
        if isHidden {
            let side = sideBlocked(screen, body.dockSide) ? dockSideFor(screen) : body.dockSide
            if mode == .docked {
                body.dock(side: side, y: body.feet.y, area: screen.visibleFrame)
            } else {
                body.prepareDock(side: side)
            }
        }
    }

    /// 右键菜单
    func contextMenu() -> NSMenu? { stage?.menuProvider?(self) }

    // MARK: - 公开操作（菜单调用）

    package func setAssets(_ a: PetAssets) {
        let rebuild = assets.isDango != a.isDango
        assets = a
        if rebuild { rebuildRig(style) } else { rig.setAssets(a); fitWindow() }
        makeFace()
        if isFollowing { tagalong?.setLook(assets: assets, style: style, outfit: outfit) }
    }

    package func setOutfit(_ o: Outfit) {
        outfit = o
        rig.setOutfit(o)
        fitWindow()
        if isFollowing { tagalong?.setLook(assets: assets, style: style, outfit: outfit) }
    }

    package func setStyle(_ s: PetStyle) {
        guard s != style else { return }
        rebuildRig(s)
        body.impulse(-3)
        if isFollowing { tagalong?.setLook(assets: assets, style: style, outfit: outfit) }
    }

    private func rebuildRig(_ s: PetStyle) {
        rig.root.removeFromSuperlayer()
        rig = RigFactory.make(s, assets)
        rig.setOutfit(outfit)
        view.rigHost.addSublayer(rig.root)
        props.attach(to: rig, host: view.rigHost)
        style = s
        fitWindow()
    }

    /// 设置页拖「桌宠大小」：马上变，脚底位置不动
    package func setScale(_ s: Double) {
        let v = CGFloat(PetSize.clamp(s))
        guard v != scale else { return }
        scale = v
        body.scale = v
        let sz = winSize
        panel.setContentSize(sz)
        view.frame = CGRect(origin: .zero, size: sz)
        view.layoutPet(scale: v)
        view.bubble.hide()
        applyWindowPosition()
    }

    package func celebrate() { brain.celebrate(); flush() }
    /// 当跟班时这几样不做（桌面上看不见它；鼠标停久了跟班自己会睡）
    package func toggleSleep() { guard !isFollowing else { return }; brain.toggleSleep(); flush() }
    package func toggleHide() { guard !isFollowing else { return }; brain.toggleHide(); flush() }
    package func noteInteraction() { brain.interacted(); flush() }

    /// 电脑上发生了什么（来自 EventBus）
    package func handle(_ e: PetEvent) { brain.react(to: e); flush() }

    // MARK: 电脑联动

    /// 舞台派给它的一件事
    package func perform(_ h: Happening, cue: Cue) { brain.perform(h, cue: cue); flush() }
    /// 当跟班、桌面上又没别的桌宠时：状态悄悄记下，再在指针旁边说一声
    func notice(_ h: Happening, cue: Cue) {
        if h.isState { brain.perform(h, cue: Cue(index: cue.index, seed: cue.seed, quiet: true)); flush() }
        guard !cue.quiet, let s = h.tagalongLine else { return }
        say(s, duration: 3.2, flavored: false)
    }
    /// 某项联动关掉了：收起它带来的道具和状态
    func forget(_ l: PetLink) { brain.forget(l) }
    /// 免打扰：自己不主动说话
    var quiet: Bool {
        get { brain.quiet }
        set { brain.quiet = newValue }
    }
    /// 能被派去做反应：在桌面上、没被你拎着
    var canReact: Bool { !isConcealed && !isFollowing && brain.mode != .dragging }
    var isAwake: Bool { brain.mode != .sleeping }
    /// 大脑想拿的道具 / 实际画出来的（自测用）
    package var prop: Prop? { brain.prop }
    package var propShown: Prop? { props.shown }
    package var isHot: Bool { brain.hot }
    package var isLowPower: Bool { brain.lowPower }
    package var activity: PetBrain.Activity? { brain.activity }
    /// 正在跑去取快递 / 叼着回来
    package var isFetching: Bool { brain.isFetching }
    /// 自测：相当于你点了它一下（直接调大脑，不模拟鼠标）
    package func testPoke() { brain.beginDrag(); brain.released(.poke); flush() }

    package func recall(to p: CGPoint) {
        guard !isFollowing else { return }
        stage?.requestMotion()
        var target = p
        if let height = rig.fallingHeight, let area = screen(containing: p)?.visibleFrame {
            target.y = max(area.minY, min(p.y, area.maxY - height * scale))
        }
        gaze = PointerLook()
        body.place(at: target)
        brain.recall()
        flush()
    }

    /// 要紧的一句（改名搬家的通知、当跟班时的招呼）：这段时间里大脑自己的闲话不盖掉它。
    /// 按真实时间算（不按大脑的时钟：屏幕睡着、藏起来时大脑不走，会一直挡着）
    private var heldUntil: TimeInterval = 0
    private var holding: Bool { ProcessInfo.processInfo.systemUptime < heldUntil }
    package func sayImportant(_ s: String, duration: Double, flavored: Bool = false) {
        say(s, duration: duration, flavored: flavored)
        heldUntil = ProcessInfo.processInfo.systemUptime + duration
    }

    /// - flavored: 混进口头禅、称呼（模型写好的话、你自己打的字不混）
    package func say(_ s: String, duration: Double = 2.8, flavored: Bool = true) {
        let s = flavored ? PersonaFlavor.apply(s, persona, using: &voiceRng) : s
        lastSaid = s
        if isFollowing { tagalong?.say(s, duration: duration); return }
        // 气泡只放在屏幕内可见的那部分窗口里（躲边时窗口有一半在屏幕外）
        let vf = currentArea()
        let w = winSize.width
        let ox = body.feet.x - w / 2
        let visMin = max(0, vf.minX - ox), visMax = min(w, vf.maxX - ox)
        let anchor = min(max(w / 2, visMin + 45), visMax - 45)
        talkUntil = brain.t + min(duration * 0.6, 0.4 + 0.11 * Double(s.count))
        view.bubble.show(s, anchorX: anchor, bottomY: K.feetY + headRect.maxY, until: brain.t + duration,
                         visMin: visMin, visMax: visMax, maxY: winSize.height)
    }

    /// 台词本（App 按设置装上；nil = 用内置台词）
    package var lineBook: LineBook? {
        get { brain.lineBook }
        set { brain.lineBook = newValue }
    }
    package var bookDetails: Bool {
        get { brain.bookDetails }
        set { brain.bookDetails = newValue }
    }

    /// 收起气泡（比如「…」等到一半出错了）
    package func hush() { view.bubble.hide(); if isFollowing { tagalong?.hush() } }

    // MARK: - 聊天

    /// 聊天框开着：站着听你说，大脑自己想说的话先不说（气泡留给聊天）
    package private(set) var chatting = false

    package func listen(_ on: Bool) {
        guard on != chatting else { return }
        if on { brain.startListening() } else { brain.stopListening() }
        flush()                 // 睡醒的那句照样说
        chatting = on
    }

    /// 身体在屏幕上占的地方（头 + 身子），聊天框摆在它旁边
    package var bodyFrame: CGRect {
        if isFollowing, let t = tagalong { return t.bodyRect }
        return headRect.union(hitRect).offsetBy(dx: body.feet.x, dy: body.feet.y)
    }

    /// 双击：打开聊天框（舞台没接就当没双击）
    package func doubleClicked() -> Bool {
        guard let open = stage?.chatOpener else { return false }
        open(self)
        return true
    }

    /// 在它旁边找个地方掉食物（先让它从躲着的地方出来）
    func foodDropPoint() -> CGPoint {
        brain.interacted()
        flush()
        let vf = currentArea()
        let feet = body.feet
        let side: CGFloat = Bool.random() ? 1 : -1
        var x = feet.x + side * CGFloat.random(in: 120...220)
        if x < vf.minX + 40 || x > vf.maxX - 40 { x = feet.x - side * 170 }
        x = min(max(x, vf.minX + 60), vf.maxX - 60)
        return CGPoint(x: x, y: min(vf.maxY - 60, feet.y + 260))
    }

    /// 看到有吃的了
    func noticeFood() { brain.foodSpawned(); flush() }

    // MARK: - 每帧更新

    /// - platforms: 能站的窗口顶边（「在窗口上玩」关掉时为空）
    func update(_ dt: Double, now: Double, platforms: [Platform] = [], pointer mouse: CGPoint = NSEvent.mouseLocation) {
        if isFollowing { followTick(dt, now: now); return }
        let over = updateMouse(mouse, dt: dt)

        let vf = currentArea()
        brain.tick(BrainInput(dt: dt, feetX: body.feet.x,
                              area: vf, foodAvailable: food() != nil,
                              mouseOverPet: over, mouseNearPet: brain.mode == .docked && mouseNearDocked(mouse),
                              span: body.perch.map { $0.minX...$0.maxX },
                              jumpTarget: brain.mode == .idle ? body.jumpTarget(platforms, area: vf) : nil,
                              sleepSpot: sleepSpot, racing: racing, waitForBuddy: waitForBuddy))
        flush()

        let area = currentArea()
        let events = body.step(dt: dt, now: now, mode: brain.mode, goal: brain.goal, walkSpeed: brain.walkSpeed,
                               foodX: food()?.pos.x, wantsReveal: brain.wantsReveal,
                               area: area, shape: shape, platforms: platforms)
        for e in events {
            if e == .reachedFood, let f = food() { eat(f) } else { brain.handle(e) }
        }
        flush()

        let prop = brain.prop
        let holding = prop.flatMap { $0.kind.shown(in: brain.mode) ? $0.kind : nil }
        var state = RigState(mode: brain.mode, t: brain.t, modeTime: brain.modeTime, facing: body.facing,
                            walkPhase: body.walkPhase, squash: body.squash, swing: body.swing, reveal: body.reveal,
                            perched: body.perch != nil, variant: brain.variant,
                            talking: brain.t < talkUntil, blinkSeed: blinkSeed, holding: holding,
                            hungry: brain.hunger < 25, awaitingFood: brain.mode == .walking && brain.goal == .food)
        let receptive = brain.mode == .idle || brain.mode == .sitting || brain.mode == .walking
        if !scripted && receptive && holding == nil {
            let center = headRect
            state.look = gaze.sample(dx: (mouse.x - feet.x - center.midX) / scale,
                                     dy: (mouse.y - feet.y - center.midY) / scale,
                                     dt: dt, enabled: mouseNear)
        } else {
            gaze = PointerLook()
        }
        rig.update(state)
        props.update(prop, mode: brain.mode, t: brain.t)
        view.updateShadow(visible: body.onSurface(area: area), scale: 2 - body.squash)
        view.bubble.tick(brain.t)
        applyWindowPosition()
    }

    /// 当跟班时的一帧：大脑照常走（饿、念叨、困了），身子在看不见的地方照常走（大脑想去哪儿都走得到，不会卡住），
    /// 不读鼠标（窗口收起来了，不能摸），不画，不挪窗口
    private func followTick(_ dt: Double, now: Double) {
        let vf = currentArea()
        // 跟着你就算在陪它玩（不会自己跑去躲边，饿了照样念叨）
        brain.tick(BrainInput(dt: dt, feetX: body.feet.x, area: vf, foodAvailable: false,
                              mouseOverPet: true, mouseNearPet: false, span: nil, jumpTarget: nil,
                              sleepSpot: nil, racing: false, waitForBuddy: false))
        flush()
        let events = body.step(dt: dt, now: now, mode: brain.mode, goal: brain.goal, walkSpeed: brain.walkSpeed,
                               foodX: nil, wantsReveal: brain.wantsReveal, area: vf, shape: shape, platforms: [])
        for e in events where e != .reachedFood { brain.handle(e) }
        flush()
    }

    /// 跟班期间直接喂（跟班摸不到、食物也掉不到它旁边）：算亲手喂
    package func feedDirectly() {
        brain.interacted()
        brain.ate(handFed: true)
        flush()
    }

    /// 执行大脑攒下的效果
    private func flush() {
        for e in brain.drain() {
            switch e {
            case .say(let s, let d): if !chatting && !holding { say(s, duration: d) }
            case .sayAsIs(let s, let d): if !chatting && !holding { say(s, duration: d, flavored: false) }
            case .burst(let s, let n, let size, let rise):
                // 跟班睡不睡看指针停了多久，大脑那边的 Zzz 不搬过去
                if isFollowing { if s != "💤" { tagalong?.puff(s, count: n, size: CGFloat(size), rise: CGFloat(rise)) } }
                else { burst(s, count: n, size: size, rise: rise) }
            case .squash(let v): body.impulse(v)
            case .hop(let vy): body.hop(vy)
            case .jump(let target): body.jump(to: target)
            case .undock: body.undock()
            case .hideBubble: if !chatting { view.bubble.hide(); if isFollowing { tagalong?.hush() } }
            case .revealFile(let path): stage?.revealFile(path)
            case .chooseDockSide:
                guard let scr = screen(containing: body.feet) else { continue }
                dockScreen = scr
                body.prepareDock(side: dockSideFor(scr))
            }
        }
    }

    // MARK: - 鼠标：穿透 + 摸头

    /// 返回鼠标是否停在桌宠身上
    private func updateMouse(_ m: CGPoint, dt: Double) -> Bool {
        guard !scripted else { return false }
        let head = headRect.offsetBy(dx: body.feet.x, dy: body.feet.y)
        let bodyRect = hitRect.offsetBy(dx: body.feet.x, dy: body.feet.y)
        // 鼠标不在桌宠身上时让点击穿透到下面的窗口
        let over = head.contains(m) || bodyRect.contains(m)
        mouseNear = panel.frame.insetBy(dx: -120, dy: -120).contains(m)
        let ignore = !(over || brain.mode == .dragging)
        if panel.ignoresMouseEvents != ignore { panel.ignoresMouseEvents = ignore }

        let onHead = brain.mode != .dragging && NSEvent.pressedMouseButtons == 0 && head.insetBy(dx: -4, dy: -4).contains(m)
        if rub.update(mouse: m, onHead: onHead, dt: dt) {
            brain.petted()
            stage?.onTally?(.petted, 1)
            flush()
        }
        return over
    }

    /// 躲边时鼠标是否靠近露在屏幕里的那部分
    private func mouseNearDocked(_ m: CGPoint) -> Bool {
        let vf = currentArea()
        let visible = shape.offsetBy(dx: body.feet.x, dy: body.feet.y).intersection(vf.insetBy(dx: -1, dy: -1))
        return !visible.isNull && visible.insetBy(dx: -70, dy: -50).contains(m)
    }

    // MARK: - 拖拽 / 扔 / 戳

    func beginDrag() {
        stage?.requestMotion()
        brain.beginDrag()
        body.beginDrag(mouse: NSEvent.mouseLocation, now: CACurrentMediaTime())
    }

    func dragMoved() {
        guard brain.mode == .dragging else { return }
        body.dragMoved(mouse: NSEvent.mouseLocation, now: CACurrentMediaTime())
        applyWindowPosition()
    }

    func endDrag() {
        guard brain.mode == .dragging else { return }
        let m = NSEvent.mouseLocation
        guard let scr = screen(containing: m) else { brain.force(.falling); flush(); return }
        let outcome = body.release(mouse: m, now: CACurrentMediaTime(), area: scr.visibleFrame, shape: shape,
                                   blocked: { [unowned self] side in self.sideBlocked(scr, side) })
        if outcome == .dockedAtEdge || outcome == .flung { dockScreen = scr }
        brain.released(outcome)
        flush()
    }

    // MARK: - 吃文件（拖文件到桌宠身上 → 移到废纸篓）

    func fileHover(_ on: Bool) {
        brain.fileHover(on)
        flush()
    }

    func eatFiles(_ urls: [URL]) {
        var n = 0
        for u in urls where (try? FileManager.default.trashItem(at: u, resultingItemURL: nil)) != nil { n += 1 }
        brain.ateFiles(n)
        stage?.onTally?(.fed, n)
        flush()
    }

    // MARK: - 食物（食物归 Stage 管，大家共享）

    private func nearestFood() -> FoodItem? {
        let x = body.feet.x
        let area = currentArea()
        return stage?.edibleFoods.filter { area.contains($0.pos) }.min { abs($0.pos.x - x) < abs($1.pos.x - x) }
    }

    /// 要去吃的那份：舞台分给它的（还在地上的话），否则最近的
    private func food() -> FoodItem? {
        guard !isFollowing, let stage, !stage.foods.isEmpty else { return nil }
        if let f = targetFood, f.onGround, !f.held, currentArea().contains(f.pos), stage.foods.contains(where: { $0 === f }) { return f }
        return nearestFood()
    }

    /// 食物被拖到它身上松手 = 亲手喂。返回是否吃了
    func tryHandFeed(_ f: FoodItem) -> Bool {
        guard !isFollowing else { return false }
        let r = shape.offsetBy(dx: body.feet.x, dy: body.feet.y).insetBy(dx: -12, dy: -12)
        guard brain.mode != .dragging, r.contains(CGPoint(x: f.pos.x, y: f.pos.y + 24)) else { return false }
        brain.interacted()
        eat(f, handFed: true)
        return true
    }

    private func eat(_ f: FoodItem, handFed: Bool = false) {
        let rival = stage?.rival(for: f, except: self)
        stage?.foodEaten(f, by: self, handFed: handFed)
        brain.ate(handFed: handFed, beat: rival?.name)
        flush()
    }

    // MARK: - 和同伴

    /// 舞台上给几只之间的规则用的样子
    func social(id: Int) -> SocialPet {
        let area = currentArea()
        let bounds = body.perch.map { ($0.minX + 24)...max($0.minX + 24, $0.maxX - 24) } ?? (area.minX + 60)...(area.maxX - 60)
        let m = brain.mode
        return SocialPet(id: id, x: body.feet.x, y: body.feet.y, width: shape.width, surface: body.standingOn,
                         grounded: !isConcealed && !isFollowing && !brain.isHidden && m != .falling && m != .dragging && body.onSurface(area: area),
                         mode: m, goal: brain.goal, bounds: bounds)
    }

    /// 碰到同伴：转过去对着它，delay 秒后挥手。返回是否理它了
    @discardableResult
    func meet(_ other: PetController, delay: Double, reply: Bool) -> Bool {
        guard brain.meet(other.name, delay: delay, reply: reply) else { return false }
        body.face(toward: other.feet.x)
        flush()
        return true
    }

    /// 它要去吃的那份被同伴吃了
    func lostFood(to eater: PetController, handFed: Bool) {
        brain.lostFood(to: eater.name, handFed: handFed, feetX: body.feet.x, eaterX: eater.feet.x)
        flush()
    }

    /// 挨着同伴睡着的（自测用）
    package var isSnuggling: Bool { brain.snuggling }

    // MARK: - 屏幕

    /// 选离得近的那一边；如果那一边连着另一块屏幕，就换另一边（免得露到隔壁屏幕上）
    private func dockSideFor(_ scr: NSScreen) -> CGFloat {
        let leftBlocked = sideBlocked(scr, -1), rightBlocked = sideBlocked(scr, 1)
        let preferRight = body.feet.x > scr.frame.midX
        if preferRight && !rightBlocked { return 1 }
        if !preferRight && !leftBlocked { return -1 }
        if !rightBlocked { return 1 }
        if !leftBlocked { return -1 }
        return preferRight ? 1 : -1
    }

    /// 这一侧是否紧挨着另一块屏幕
    private func sideBlocked(_ scr: NSScreen, _ side: CGFloat) -> Bool {
        let f = scr.frame
        let probe = side > 0 ? CGRect(x: f.maxX, y: f.minY, width: 20, height: f.height)
                             : CGRect(x: f.minX - 20, y: f.minY, width: 20, height: f.height)
        return NSScreen.screens.contains { $0 != scr && $0.frame.intersects(probe) }
    }

    private func currentArea() -> CGRect {
        // 躲边、走去躲边、从边上滑出来、被甩向边上时，脚底可能在屏幕外，按那块屏幕算
        let docking = brain.isHidden || body.exitingDock || body.snapSide != 0
        guard let s = (docking ? dockScreen : nil) ?? screen(containing: body.feet, on: stage?.frameScreens ?? NSScreen.screens) else { return panel.frame }
        return stage?.workArea(of: s) ?? s.visibleFrame
    }


    // MARK: - 工具

    /// 身体外形（相对脚底）
    private var shape: CGRect { hitRect.union(headRect) }
    /// 头 / 身体（相对脚底），已经按大小缩放
    private var headRect: CGRect { rig.headRect.scaled(scale) }
    private var hitRect: CGRect { rig.hitRect.scaled(scale) }

    private func burst(_ s: String, count: Int, size: Double, rise: Double) {
        let k = scale
        let base = CGPoint(x: winSize.width / 2, y: K.feetY + headRect.maxY - 10 * k)
        for i in 0..<count {
            let p = CGPoint(x: base.x + .random(in: -30...30) * k, y: base.y + .random(in: -10...10) * k)
            view.spawnParticle(emoji(s), at: p, size: size * k, rise: (rise + .random(in: 0...30)) * k,
                               dx: .random(in: -25...25) * k, duration: 1.1, delay: Double(i) * 0.15)
        }
    }

    private func emoji(_ s: String) -> CGImage { stage?.emoji(s) ?? Emoji.image(s, px: 96) }

    private func applyWindowPosition() {
        let o = NSPoint(x: body.feet.x - winSize.width / 2, y: body.feet.y - K.feetY)
        // AppKit 可能把小数坐标取整。静止时忽略不足一点的误差，系统挪动窗口后仍要纠正。
        if o == lastOrigin {
            let actual = panel.frame.origin
            if abs(actual.x - o.x) < 1 && abs(actual.y - o.y) < 1 { return }
        }
        panel.setFrameOrigin(o)
        lastOrigin = o
    }

    /// 开发用：安静判断的各项（帧率日志里看）
    var calmDebug: String {
        String(format: "%@ near=%d sq=%.4f v=(%.2f,%.2f) feet=(%.0f,%.0f) 窗口=%@", "\(brain.mode)",  // tr:keep 开发用的帧率日志 mouseNear ? 1 : 0, body.squash,
               body.vel.dx, body.vel.dy, body.feet.x, body.feet.y, body.standingOn.map(String.init) ?? "-")
    }

    /// 站在别的窗口顶上
    package var isPerched: Bool { body.perch != nil }

    /// 安静：站着 / 睡着 / 躲在边上，身子不在动，鼠标也不在旁边。全部安静时舞台降到 30 帧，省电

    var isCalm: Bool {
        if isFollowing { return true }      // 桌面上看不见它，跟班自己另算
        switch brain.mode {
        case .idle, .sleeping, .docked, .lying: break
        case .sitting where body.perch == nil: break     // 坐在窗口边上腿在晃，不算安静
        default: return false
        }
        return !mouseNear && abs(body.squash - 1) < 0.003 && abs(body.vel.dx) < 0.5 && abs(body.vel.dy) < 0.5
    }
}

extension CGRect {
    /// 以原点（脚底中心）为中心缩放
    func scaled(_ s: CGFloat) -> CGRect {
        s == 1 ? self : CGRect(x: minX * s, y: minY * s, width: width * s, height: height * s)
    }
}

/// 只处理当前帧传入的相对坐标。指针离开后平滑回正，无额外监听器或计时器。
package struct PointerLook {
    private var value = CGPoint.zero
    package init() {}

    package mutating func sample(dx: CGFloat, dy: CGFloat, dt: Double, enabled: Bool) -> CGPoint {
        guard dt.isFinite, dt > 0 else { return value }
        var target = CGPoint.zero
        if enabled && dx.isFinite && dy.isFinite {
            let weight = max(0, min(1, (235 - hypot(dx, dy)) / 65))
            target.x = min(1, max(-1, dx / 112)) * weight
            target.y = min(1, max(-0.3, dy / 104)) * weight
        }
        if value == target { return value }
        let blend = 1 - exp(-dt * 10)
        value.x += (target.x - value.x) * blend
        value.y += (target.y - value.y) * blend
        if hypot(value.x - target.x, value.y - target.y) < 0.001 { value = target }
        return value
    }
}
