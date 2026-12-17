import AppKit
import PetCore
import PetRender

/// 舞台：管理桌面上的**所有**桌宠和食物。
///
/// - 统一驱动每一帧（一个屏幕刷新回调，先算食物，再让每只桌宠走一帧）
/// - 食物是大家共享的：谁离得近谁去吃，被拖到谁身上就喂谁
/// - EventBus 上的事件（电脑上发生的事）广播给每一只
@MainActor package final class Stage: NSObject {
    package private(set) var actors: [PetController] = []
    private(set) var foods: [FoodItem] = []
    /// 右键某只桌宠时弹出的菜单
    package var menuProvider: (@MainActor (PetController) -> NSMenu)?
    /// 双击桌宠：打开聊天框（App 接）
    package var chatOpener: (@MainActor (PetController) -> Void)?
    /// 今天的小事发生了一次（喂文件、摸头、下载……）：App 记下来，聊天时告诉模型
    package var onTally: (@MainActor (DayTally.Kind, Int) -> Void)?
    /// 从照片头做表情图（眨眼、张嘴）。App 装上（PetStudio 里的 FaceRig）；在后台线程调用
    package var faceMaker: (@Sendable (CGImage) -> FaceFrames?)?
    package var autoHide = true {
        didSet { for a in actors { a.autoHide = autoHide } }
    }
    /// 桌宠大小（设置页），所有桌宠一起变
    package var petScale = PetSize.standard {
        didSet {
            for a in actors { a.setScale(petScale) }
            tagalong?.setScale(tagScale)
        }
    }
    /// 提醒频率（设置页）：饿了多久念叨一次
    package var reminders = ReminderFrequency.normal {
        didSet { for a in actors { a.reminders = reminders } }
    }
    /// 在别的窗口顶上玩（设置页「在窗口上玩」）。关掉后站在窗口上的会掉下来
    package var windowPlay = true {
        didSet { if !windowPlay { platforms = [] } }
    }
    /// 现在能站的窗口顶边（定时读一次窗口位置）
    package private(set) var platforms: [Platform] = []
    private var lastPlatformPoll: CFTimeInterval = 0
    /// 自测：自己开的假窗口也当成别的 App 的窗口
    package var testPlatformWindows: Set<Int> = []

    /// 全部隐藏（只剩菜单栏图标）：窗口都拿走，每帧更新也停掉（不占 CPU），电脑上的事件也不理
    package private(set) var isConcealed = false

    private var link: CADisplayLink?
    private var lastTS: CFTimeInterval = 0
    private var emojiCache: [String: CGImage] = [:]
    /// 隐藏期间你离开 / 回来了：最后一次是哪个。显示时补告诉它们（不然睡着的会一直以为你不在）
    private var missedPresence: PetEvent?
    /// Mac 正在睡眠（合盖、休眠）
    package private(set) var systemAsleep = false
    private var displaysAsleep = false
    // 无屏的动作自测需要真实时间推进。只有隔离副本 + 离屏自测 + 显式开关可用。
    private var useTestClock = false
    private var testFrameTimer: Timer?
    var renderingPaused: Bool { isConcealed || systemAsleep || (displaysAsleep && !useTestClock) }

    private func refreshTestClock() {
        testFrameTimer?.invalidate()
        testFrameTimer = nil
        guard useTestClock, !renderingPaused else { return }
        let timer = Timer(timeInterval: calm ? 1.0 / 30 : 1.0 / 60, repeats: true) { [weak self] timer in
            guard let self else { timer.invalidate(); return }
            MainActor.assumeIsolated { self.advanceFrame() }
        }
        testFrameTimer = timer
        RunLoop.main.add(timer, forMode: .common)
    }

    // 隐藏、显示器关闭、系统睡眠可重叠。最后一个原因解除后再一起恢复。
    private func refreshActivity() {
        lastAreaRead = 0
        if useTestClock { refreshTestClock() }
        link?.isPaused = renderingPaused
        fullscreenTimer?.fireDate = renderingPaused ? .distantFuture : Date(timeIntervalSinceNow: 1)
        lastTS = 0
        skippedDT = 0
        skipParity = false
    }

    // MARK: 电脑联动的状态
    /// 派谁去（冷却、只派一只还是大家）
    private var dispatcher = Dispatcher()
    /// 每项联动被关掉过几次：排队晚到的那几只发现关过（哪怕又打开了）就不去了
    private var linkGeneration: [PetLink: Int] = [:]
    /// 免打扰：全屏、开会、专注时自己不出声
    package private(set) var quiet = QuietState() {
        didSet { if quiet != oldValue { applyQuiet() } }
    }
    /// 这项联动开着吗（设置里的开关，App 装上）。关着的事件直接丢掉
    package var linkEnabled: (PetLink) -> Bool = { _ in true }
    /// 「全屏时安静」开着吗（设置里的开关）
    package var quietInFullscreen = true {
        didSet { if !quietInFullscreen { quiet.set(.fullscreen, false) } }
    }
    /// 最前面的 App 正全屏着（跟班先不跟；不管「全屏时安静」开没开）
    package private(set) var fullscreenNow = false {
        didSet { if fullscreenNow != oldValue { syncTagalong() } }
    }
    /// 点了叼来的文件：在访达里显示。自测换成只记下来
    package var revealFile: (String) -> Void = { path in
        // 演示用的文件不存在：不打开访达
        guard FileManager.default.fileExists(atPath: path) else { return }
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }
    /// 免打扰变了（菜单栏、设置页显示用）
    package var onQuietChange: ((QuietReason?) -> Void)?
    private var fullscreenTimer: Timer?
    /// 自测：假装现在是全屏（nil = 真的去看）
    package var testFullscreen: Bool?

    package init(bus: EventBus) {
        super.init()
        bus.subscribe { [weak self] e in
            guard let self else { return }
            guard !self.isConcealed else {
                if e == .userAway || e == .userBack { self.missedPresence = e }   // 深夜催睡这种过了就算了
                return
            }
            if case .computer(let h) = e { self.dispatch(h); return }
            for a in self.actors { a.handle(e) }
        }
        let nc = NotificationCenter.default, ws = NSWorkspace.shared.notificationCenter
        nc.addObserver(self, selector: #selector(screensDidChange), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        ws.addObserver(self, selector: #selector(willSleep), name: NSWorkspace.willSleepNotification, object: nil)
        ws.addObserver(self, selector: #selector(displaysDidSleep), name: NSWorkspace.screensDidSleepNotification, object: nil)
        ws.addObserver(self, selector: #selector(displaysDidWake), name: NSWorkspace.screensDidWakeNotification, object: nil)
        ws.addObserver(self, selector: #selector(didWake), name: NSWorkspace.didWakeNotification, object: nil)
    }

    // MARK: 桌宠上场 / 下场

    /// 放一只桌宠到桌面上。dropIn = 从屏幕上方掉下来（运行中新加的）；否则在地面附近出现（启动时）
    @discardableResult
    package func add(id: UUID?, name: String, assets: PetAssets, style: PetStyle, dropIn: Bool = false) -> PetController {
        if let id, let existing = actor(id: id) { return existing }
        let a = PetController(id: id, name: name, assets: assets, style: style, stage: self)
        a.autoHide = autoHide
        a.setScale(petScale)
        a.reminders = reminders
        a.quiet = quiet.isQuiet
        if isConcealed { a.conceal() }
        actors.append(a)
        let vf = mainArea()
        let xs = Self.spread(count: actors.count, in: vf)
        a.start(at: CGPoint(x: xs.last!, y: dropIn ? vf.maxY - 220 : vf.minY + 260))
        return a
    }

    package func remove(_ a: PetController) {
        if a === follower { setFollower(nil) }
        a.stop()
        actors.removeAll { $0 === a }
        let id = ObjectIdentifier(a).hashValue
        lastPetMet[id] = nil
        lastPairMet = lastPairMet.filter { $0.key.a != id && $0.key.b != id }
        if actors.isEmpty { clearFood() }
    }

    package func actor(id: UUID?) -> PetController? { actors.first { $0.petID == id } }

    // MARK: 鼠标跟班（第 6 阶段）

    /// 跟着指针跑的那只（最多一只）
    package private(set) var tagalong: TagalongActor?
    private var screenAreas: [CGRect] = []
    private var lastScreenRead: CFTimeInterval = 0

    /// 当跟班的那只（它桌面上的窗口收起来了）
    package private(set) var follower: PetController?
    /// 跟班多大（设置页）
    package var tagalongSize = TagalongSize.medium {
        didSet { tagalong?.setScale(tagScale) }
    }
    private var tagScale: CGFloat { CGFloat(petScale * tagalongSize.factor) }
    /// 自测：换成编好的指针路线（nil = 真鼠标）
    package var tagalongPointer: (@MainActor () -> PointerSource)?

    /// 让某只去当跟班（nil = 不要跟班）。换人时原来那只从跟班的位置掉回桌面；
    /// 新的那只从它在桌面上的位置出发，跑到指针旁边
    package func setFollower(_ a: PetController?) {
        guard a !== follower else { return }
        if let old = follower {
            let p = tagalong?.feet ?? old.feet
            setTagalong(nil)
            follower = nil
            old.stopFollowing(dropAt: p)
        }
        guard let a, actors.contains(where: { $0 === a }) else { return }
        let t = TagalongActor(petID: a.petID, assets: a.currentAssets, style: a.style, outfit: a.outfit,
                              scale: tagScale, pointer: tagalongPointer?())
        t.place(at: a.feet)
        follower = a
        a.startFollowing(t)
        setTagalong(t)
    }

    /// 换上 / 拿掉跟班。全部藏起来、全屏、开会的时候先不露面
    package func setTagalong(_ t: TagalongActor?) {
        guard t !== tagalong else { return }
        tagalong?.close()
        tagalong = t
        syncTagalong()
        setCalm(false)
    }

    /// 跟班现在该不该露面：全部藏起来、全屏、开视频会议（可能在共享屏幕）时都先不跟
    package var tagalongPaused: Bool { isConcealed || fullscreenNow || quiet.reasons.contains(.meeting) }

    private func syncTagalong() {
        guard let t = tagalong else { return }
        if tagalongPaused { t.hide() } else if !t.shown { t.show() }
    }

    /// n 只桌宠在屏幕上排开的位置：以中间为中心，间隔 180，超出屏幕就挤一挤
    nonisolated package static func spread(count n: Int, in area: CGRect) -> [CGFloat] {
        guard n > 0 else { return [] }
        let usable = max(0, area.width - 200)
        let gap = n > 1 ? min(180, usable / CGFloat(n - 1)) : 0
        return (0..<n).map { i in area.midX + (CGFloat(i) - CGFloat(n - 1) / 2) * gap }
    }

    // MARK: 全体操作

    package func start() {
        guard fullscreenTimer == nil else { return }
        useTestClock = PetStore.offscreenTest && ProcessInfo.processInfo.environment["TUFTY_TEST_CLOCK"] == "1"
        let t = Timer(timeInterval: 1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, !self.renderingPaused else { return }
                // 拔插途中可能短暂无屏，系统未再次通知时也能恢复帧回调。
                if self.link == nil && !self.useTestClock { self.screensDidChange() }
                self.checkFullscreen()
            }
        }
        t.tolerance = 0.3
        RunLoop.main.add(t, forMode: .common)
        fullscreenTimer = t
        refreshActivity()
        makeLink(on: NSScreen.screens.first { !$0.visibleFrame.isEmpty })
    }

    private func makeLink(on screen: NSScreen?) {
        guard !useTestClock else { return }
        link?.invalidate()
        link = nil
        guard let scr = screen else { return }
        let l = scr.displayLink(target: self, selector: #selector(step(_:)))
        l.preferredFrameRateRange = Self.frameRange(calm: calm)
        l.add(to: .main, forMode: .common)
        l.isPaused = renderingPaused
        link = l
        lastTS = 0
    }

    /// 隐藏 / 显示全部桌宠。隐藏时地上的食物也收走
    package func setConcealed(_ on: Bool) {
        guard on != isConcealed else { return }
        isConcealed = on
        if on {
            clearFood()
            for a in actors { a.conceal() }
        } else {
            lastTS = 0
            for a in actors { a.unconceal() }
            if let e = missedPresence { for a in actors { a.handle(e) } }
        }
        missedPresence = nil
        syncTagalong()
        refreshActivity()
    }

    @objc private func displaysDidSleep() {
        displaysAsleep = true
        refreshActivity()
    }

    @objc private func displaysDidWake() {
        displaysAsleep = false
        refreshActivity()
        screensDidChange()
    }

    // MARK: 系统事件

    /// 接上 / 拔掉显示器、改分辨率：重新挂每帧回调；跑到已经不存在的屏幕上的桌宠叫回主屏幕
    @objc package func screensDidChange() {
        guard !systemAsleep, !displaysAsleep else { return }
        let screens = NSScreen.screens.filter { !$0.visibleFrame.isEmpty }
        if fullscreenTimer != nil { makeLink(on: screens.first) }
        lastAreaRead = 0
        screenAreas = []
        platforms = []
        lastPlatformPoll = 0
        skippedDT = 0
        skipParity = false
        recoverDisplayPositions(on: screens)
    }

    /// 屏幕变化与主动重开共用身体可见性规则。首个工作区是系统主屏。
    package func recoverDisplayPositions(on screens: [NSScreen] = NSScreen.screens) {
        recoverPositions(in: screens.map(\.visibleFrame), screens: screens)
    }

    func recoverPositions(in areas: [CGRect], screens: [NSScreen] = []) {
        guard !systemAsleep, let home = areas.first(where: { !$0.isEmpty }) else { return }
        var lost: [PetController] = []
        for a in deskActors {
            let preferred = a.dockDisplayID.flatMap { id in
                screens.firstIndex { ($0.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber) == id }
            }
            if let index = Self.visibleScreen(for: a.bodyFrame, on: areas, docked: a.mode == .docked, preferred: preferred) {
                if screens.indices.contains(index) { a.refreshDockScreen(screens[index]) }
            } else {
                lost.append(a)
            }
        }
        for (a, x) in zip(lost, Self.spread(count: lost.count, in: home)) {
            let top = min(home.height / 2, 220 * max(1, a.scale))
            a.recoverOnScreen(at: CGPoint(x: x, y: home.maxY - top))
        }
    }

    /// Mac 睡着的这段时间按「不在桌面上」算（每小时饿 25，最多饿到 20），和 App 关着时一样
    @objc package func willSleep() {
        guard !systemAsleep else { return }
        systemAsleep = true
        refreshActivity()
        for a in actors where !a.isConcealed { a.freezeStats() }
    }

    @objc package func didWake() {
        guard systemAsleep else { return }
        systemAsleep = false
        refreshActivity()
        for a in actors where !a.isConcealed { a.catchUpStats() }
        screensDidChange()
    }

    /// 只看身体和工作区的交集，透明窗口、气泡不计。主动躲边允许少于 30 点。
    nonisolated static func visibleScreen(for body: CGRect, on screens: [CGRect], docked: Bool, preferred: Int? = nil) -> Int? {
        var best: Int?
        var largest: CGFloat = 0
        for (index, area) in screens.enumerated() {
            let hit = area.intersection(body)
            guard !hit.isEmpty, docked || (hit.width >= 30 && hit.height >= 30) else { continue }
            if docked && index == preferred { return index }
            let overlap = hit.width * hit.height
            if overlap > largest { largest = overlap; best = index }
        }
        return best
    }

    /// 桌面上的（不算当跟班的那只）
    package var deskActors: [PetController] { actors.filter { !$0.isFollowing } }

    package func recallAll() {
        let vf = mainArea()
        let desk = deskActors
        for (a, x) in zip(desk, Self.spread(count: desk.count, in: vf)) {
            a.recall(to: CGPoint(x: x, y: vf.maxY - 220))
        }
    }

    package var allHidden: Bool { !deskActors.isEmpty && deskActors.allSatisfy(\.isHidden) }

    /// 全部躲起来；如果已经全躲着了，就全部出来
    package func toggleHideAll() {
        let hide = !allHidden
        for a in deskActors where a.isHidden != hide { a.toggleHide() }
    }

    /// 全部躲到边上 / 全部出来玩（已经是这样的不动）
    package func setAllDocked(_ hide: Bool) {
        for a in deskActors where a.isHidden != hide { a.toggleHide() }
    }

    // MARK: 食物

    /// 在某只桌宠旁边掉一份食物；nil = 随便挑一只
    /// 跟班（或者只剩跟班）：直接喂，不掉食物
    package func spawnFood(near a: PetController? = nil) {
        guard !isConcealed, let a = a ?? deskActors.randomElement() ?? follower,
              actors.contains(where: { $0 === a }) else { return }
        requestMotion()
        if a.isFollowing { a.feedDirectly(); return }
        let p = a.foodDropPoint()
        let e = ["🍙", "🍰", "🍓", "🍗", "🍩", "🧋", "🍜"].randomElement()!
        dropFood(e, at: p)
        a.noticeFood()
    }

    /// 自测用：在指定的地方掉一份
    package func spawnFood(at p: CGPoint) {
        dropFood("🍙", at: p)
    }

    private func clearFood() {
        for f in foods { f.remove() }
        foods.removeAll()
    }

    // 每份食物都有独立窗口。连点时替换最早的空闲食物，保护正在拖的那份。
    private func dropFood(_ symbol: String, at p: CGPoint) {
        guard !isConcealed else { return }
        if foods.count >= 12 {
            guard let oldest = foods.first(where: { !$0.held }) else { return }
            removeFood(oldest)
        }
        foods.append(FoodItem(image: emoji(symbol), at: p, stage: self))
    }
    /// 自测用：忘掉谁和谁最近打过招呼
    package func forgetMeetings() { lastPairMet = [:]; lastPetMet = [:] }
    /// 自测用：地上还有几份
    package var foodCount: Int { foods.count }

    /// 地上可以吃的食物（没被拿着、已经落地）
    var edibleFoods: [FoodItem] { foods.filter { $0.onGround && !$0.held } }

    func removeFood(_ f: FoodItem) {
        foods.removeAll { $0 === f }
        f.remove()
    }

    /// 和 a 抢同一份的同伴（正往那儿跑的）
    func rival(for f: FoodItem, except a: PetController) -> PetController? {
        actors.first { $0 !== a && $0.targetFood === f && $0.racing && $0.mode == .walking }
    }

    /// 食物被吃掉：本来也要去吃这份的同伴（离得不远的）会不高兴
    func foodEaten(_ f: FoodItem, by eater: PetController, handFed: Bool) {
        for a in actors where a !== eater && a.targetFood === f && abs(a.feet.x - f.pos.x) < 500 {
            a.lostFood(to: eater, handFed: handFed)
        }
        removeFood(f)
    }

    /// 把食物拖到某只桌宠身上松手 = 亲手喂它
    func foodReleased(_ f: FoodItem) {
        for a in actors.reversed() where a.tryHandFeed(f) { return }
        guard let area = screen(containing: f.pos)?.visibleFrame else { return }
        f.pos.x = min(max(f.pos.x, area.minX + 60), area.maxX - 60)
        f.applyPosition()
    }

    // MARK: 每帧

    // 同一帧共享屏幕列表。安静时短暂复用系统工作区，屏幕通知和直接交互立即失效。
    private var lastAreaRead: CFTimeInterval = 0
    private(set) var frameScreens: [NSScreen]?
    private var frameAreas: [ObjectIdentifier: CGRect] = [:]

    func workArea(of screen: NSScreen) -> CGRect {
        guard frameScreens != nil else { return screen.visibleFrame }
        let key = ObjectIdentifier(screen)
        if let area = frameAreas[key] { return area }
        let area = screen.visibleFrame
        frameAreas[key] = area
        return area
    }

    @objc private func step(_ l: CADisplayLink) {
        guard l === link else { return }
        advanceFrame()
    }

    private func advanceFrame() {
        guard !renderingPaused else { return }
        let now = CACurrentMediaTime()
        let dt = lastTS == 0 ? 1.0 / 60 : min(0.05, now - lastTS)
        lastTS = now
        // 同一帧统一提交。各骨骼仍自行控制隐式动画，气泡和粒子的显式动画照常运行。
        CATransaction.begin()
        if !calm || now - lastAreaRead >= 0.1 || lastAreaRead == 0 {
            frameAreas.removeAll(keepingCapacity: true)
            lastAreaRead = now
        }
        frameScreens = NSScreen.screens
        defer {
            frameScreens = nil
            CATransaction.commit()
        }
        updateFoods(dt)
        pollPlatforms(now)
        // 只有跟班在跑、桌面上的都安静着：桌面上的照旧一秒 30 帧（隔一帧更新一次），不被跟班拉到 60
        let tag = tagalong.flatMap { $0.shown ? $0 : nil }      // 藏着的跟班不算、也不更新
        let halfRate = calmBeforeTag && tag?.isCalm == false
        skipParity = halfRate && !skipParity
        if skipParity {
            skippedDT += dt
        } else {
            let adt = min(0.1, dt + skippedDT)
            skippedDT = 0
            updateSocial(now)
            let pointer = NSEvent.mouseLocation
            for a in actors { a.update(adt, now: now, platforms: platforms, pointer: pointer) }
        }
        if let t = tag {
            // 屏幕的可用区域一秒读一次（Dock 显示 / 隐藏会变；每帧都读不值得）
            if now - lastScreenRead > 1 || screenAreas.isEmpty {
                screenAreas = NSScreen.screens.map(\.visibleFrame)
                lastScreenRead = now
            }
            t.update(dt, now: now, screens: screenAreas)
        }
        calmBeforeTag = foods.isEmpty && actors.allSatisfy(\.isCalm)
        setCalm(calmBeforeTag && tag?.isCalm != false)
        if Self.logFPS { logFrame(now) }
    }
    /// 不算跟班的话，桌面上是不是都安静着
    private var calmBeforeTag = false
    private var skipParity = false
    private var skippedDT = 0.0

    // 开发用：DESKPET_LOG_FPS=1 时每 5 秒打印一次实际帧率、安静帧的比例和各只的状态。
    // 用独立的计时器打印，每帧回调停了也看得出来
    private static let logFPS = ProcessInfo.processInfo.environment["DESKPET_LOG_FPS"] != nil
    private var fpsFrames = 0, fpsCalm = 0
    private var fpsTimer: Timer?
    private func logFrame(_ now: Double) {
        fpsFrames += 1
        if calm { fpsCalm += 1 }
        guard fpsTimer == nil else { return }
        fpsTimer = Timer.scheduledTimer(withTimeInterval: 5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                print("[fps] \(self.fpsFrames / 5)/s  安静 \(self.fpsCalm * 100 / max(1, self.fpsFrames))%  \(self.actors.map(\.calmDebug))")
                fflush(stdout)
                self.fpsFrames = 0; self.fpsCalm = 0
            }
        }
    }

    /// 帧率：平时最多 60（120Hz 屏上也不跑 120，桌宠看不出区别、耗电翻倍）；
    /// 全部安静时降到 30。鼠标一靠近、有东西动起来，下一帧就回到 60
    private(set) var calm = false

    // 直接操作立即申请活动帧率，避免等下一次静止帧或跟班的隔帧更新。
    func requestMotion() {
        lastAreaRead = 0
        calmBeforeTag = false
        setCalm(false)
    }

    private func setCalm(_ on: Bool) {
        guard on != calm else { return }
        calm = on
        if useTestClock { refreshTestClock() }
        link?.preferredFrameRateRange = Self.frameRange(calm: on)
    }

    private static func frameRange(calm: Bool) -> CAFrameRateRange {
        calm ? CAFrameRateRange(minimum: 20, maximum: 30, preferred: 30)
             : CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)
    }

    /// 读窗口位置：平时一秒 4 次；有桌宠站在窗口上时一秒 15 次，拖动窗口时它跟得上
    private func pollPlatforms(_ now: CFTimeInterval) {
        guard windowPlay else { return }
        // 睡在桌面或已经贴边时不需要查其他应用的窗口。趴在窗口上的仍要跟随。
        guard actors.contains(where: { !$0.isFollowing && ($0.isPerched || ($0.mode != .sleeping && $0.mode != .docked)) }) else {
            if !platforms.isEmpty { platforms = [] }
            lastPlatformPoll = 0
            return
        }
        let perched = actors.contains { $0.isPerched }
        guard now - lastPlatformPoll >= (perched ? 1.0 / 15 : 0.25) else { return }
        lastPlatformPoll = now
        let windows = PlatformFinder.onScreenWindows(alsoOwn: testPlatformWindows)
        // 只让自测窗口参与自测，其他应用的前台窗口可能恰好遮住它。
        let candidates = testPlatformWindows.isEmpty ? windows : windows.filter { testPlatformWindows.contains($0.id) }
        platforms = PlatformFinder.platforms(from: candidates,
                                             areas: NSScreen.screens.map(\.visibleFrame), headroom: 200 * CGFloat(petScale))
    }

    // MARK: 几只之间

    private var lastPairMet: [Social.Pair: Double] = [:]
    private var lastPetMet: [Int: Double] = [:]
    private var lastMeetCheck: CFTimeInterval = 0

    /// 每帧：分食物、找挨着睡的地方；一秒五次看看有没有碰到的
    private func updateSocial(_ now: CFTimeInterval) {
        let live = actors.filter { !$0.isConcealed && !$0.isFollowing }
        guard !live.isEmpty else { return }
        if live.count == 1 && foods.isEmpty {
            let a = live[0]
            a.targetFood = nil
            a.racing = false
            a.sleepSpot = nil
            a.waitForBuddy = false
            return
        }
        let ids = live.map { ObjectIdentifier($0).hashValue }
        let pets = zip(live, ids).map { $0.social(id: $1) }

        let edible = edibleFoods
        if edible.isEmpty {
            for a in live {
                a.targetFood = nil
                a.racing = false
            }
        } else {
            let wants = pets.map { p in ![.sleeping, .dragging, .falling, .excited].contains(p.mode) }
            let targets = Social.assignFood(pets: zip(pets, wants).map { ($0.x, $1) }, foods: edible.map(\.pos.x))
            let racing = Social.racing(targets)
            for (k, a) in live.enumerated() {
                a.targetFood = targets[k].map { edible[$0] }
                a.racing = racing[k]
            }
        }
        for (k, a) in live.enumerated() {
            a.sleepSpot = live.count > 1 ? Social.sleepSpot(for: pets[k], among: pets) : nil
            a.waitForBuddy = live.count > 1 && Social.waitsForBuddy(pets[k], among: pets)
        }

        guard live.count > 1, now - lastMeetCheck >= 0.2 else { return }
        lastMeetCheck = now
        let byID = Dictionary(uniqueKeysWithValues: zip(ids, live))
        for m in Social.meetings(pets, now: now, lastPair: lastPairMet, lastPet: lastPetMet) {
            guard let a = byID[m.first], let b = byID[m.second] else { continue }
            guard a.meet(b, delay: 0, reply: false) else { continue }
            b.meet(a, delay: 0.7, reply: true)
            lastPairMet[Social.Pair(m.first, m.second)] = now
            lastPetMet[m.first] = now
            lastPetMet[m.second] = now
        }
    }

    private func updateFoods(_ dt: Double) {
        let fdt = CGFloat(dt)
        for f in foods where !f.held && !f.onGround {
            f.vy -= 2400 * fdt
            f.pos.y += f.vy * fdt
            guard let screen = screen(containing: f.pos) else { continue }
            let g = workArea(of: screen).minY
            if f.pos.y <= g {
                f.pos.y = g
                if f.vy < -350 { f.vy = -f.vy * 0.3 } else { f.vy = 0; f.onGround = true }
            }
            f.applyPosition()
        }
    }

    // MARK: 电脑联动

    private var activeLinks = Set<PetLink>()
    private var previewGeneration: [PetLink: Int] = [:]

    /// 预览不参与统计、真实冷却和免打扰。真实状态优先，过期的收尾不能撤销新状态。
    package func preview(_ link: PetLink) {
        guard !activeLinks.contains(link), !isConcealed else { return }
        previewGeneration[link, default: 0] += 1
        let token = previewGeneration[link]
        for h in Happening.demo(link) { dispatch(h, force: true, previewing: true) }
        if let (delay, end) = Happening.demoEnd(link) {
            DispatchQueue.main.asyncAfter(deadline: .now() + delay) { [weak self] in
                guard let self, self.previewGeneration[link] == token else { return }
                self.dispatch(end, force: true, previewing: true)
            }
        }
    }

    /// 一件电脑上的事：按规则派一只或几只去（几只一起的错开一点时间、台词不重样）
    /// - force: 自测时可绕过设置开关
    package func dispatch(_ h: Happening, force: Bool = false, previewing: Bool = false) {
        lastDispatch = []
        guard force || linkEnabled(h.link) else { return }
        // 开视频会议时不陪你打字（大家都躲在边上，会议里打字不该把谁叫出来）
        if h == .typingStarted && quiet.reasons.contains(.meeting) { return }
        if !previewing {
            if h.isState {
                previewGeneration[h.link, default: 0] += 1
                switch h {
                case .busy, .overheated, .batteryLow, .focusStarted, .typingStarted, .meetingStarted:
                    activeLinks.insert(h.link)
                default: activeLinks.remove(h.link)
                }
            }
            switch h {
            case .downloaded(_, _, let count): onTally?(.downloaded, count)
            case .screenshot: onTally?(.screenshot, 1)
            case .meetingStarted: onTally?(.meeting, 1)
            case .typedLong: onTally?(.typedLong, 1)
            default: break
            }
        }
        let previewToken = previewGeneration[h.link]
        var routing = previewing ? Dispatcher() : dispatcher
        defer { if !previewing { dispatcher = routing } }
        // 结束免打扰的事（开完会、休息时间到）先解除再派，好让它说出来；开始的派完再进入
        let ends: Bool
        switch h { case .meetingEnded, .breakStarted, .focusEnded: ends = true; default: ends = false }
        if ends && !previewing { quiet.apply(h) }
        defer { if !ends && !previewing { quiet.apply(h) } }
        // 跟班不派：它专心跟着指针。状态类的（电脑热、没电）悄悄告诉它，不跟班了照样知道
        let live = actors.filter { !$0.isConcealed && !$0.isFollowing }
        if let f = follower, !f.isConcealed {
            if live.isEmpty {
                // 桌面上没别的了：在跟班旁边冒个气泡
                let plan = routing.plan(h, pets: [Dispatcher.Pet(id: 0, x: tagalong?.feet.x ?? f.feet.x, free: true, awake: true)],
                                           mouseX: NSEvent.mouseLocation.x, now: CACurrentMediaTime(),
                                           quiet: quiet.isQuiet, frequency: reminders, seed: Int.random(in: 0..<60))
                if let p = plan.first { f.notice(h, cue: p.cue) }
                lastDispatch = plan.prefix(1).map { (f, $0.cue) }
                return
            }
            if h.isState && h != .typingStarted { f.perform(h, cue: Cue(quiet: true)) }
        }
        if live.isEmpty {
            // 都藏起来了：状态类的悄悄记下（显示出来时照样热、照样没电），一次性的就算了
            // 「在打字」不记：不然放出来时每只都坐着敲键盘
            if h.isState && h != .typingStarted { for a in actors { a.perform(h, cue: Cue(quiet: true)) } }
            return
        }
        let pets = live.enumerated().map { i, a in Dispatcher.Pet(id: i, x: a.feet.x, free: a.canReact, awake: a.isAwake) }
        var plan = routing.plan(h, pets: pets, mouseX: NSEvent.mouseLocation.x, now: CACurrentMediaTime(),
                                   quiet: quiet.isQuiet, frequency: reminders, seed: Int.random(in: 0..<60))
        // 「歇会儿手吧」让正在敲键盘的那只说（不一定是离鼠标最近的）
        if h == .typedLong, let first = plan.first, let i = live.firstIndex(where: { $0.activity == .typing }) {
            plan = [(i, 0, first.cue)]
        }
        let gen = linkGeneration[h.link, default: 0]
        for p in plan {
            let a = live[p.id]
            if p.delay <= 0 { a.perform(h, cue: p.cue) } else {
                // 晚到的那几只：这段时间里这项联动被关掉过（哪怕马上又打开了）就不去了
                DispatchQueue.main.asyncAfter(deadline: .now() + p.delay) { [weak self, weak a] in
                    guard let self, self.linkGeneration[h.link, default: 0] == gen, force || self.linkEnabled(h.link) else { return }
                    guard (!previewing && !h.isState) || self.previewGeneration[h.link] == previewToken else { return }
                    a?.perform(h, cue: p.cue)
                }
            }
        }
        lastDispatch = plan.map { (live[$0.id], $0.cue) }
    }

    /// 最近一次派了谁（自测用）
    package private(set) var lastDispatch: [(PetController, Cue)] = []

    /// 某项联动在设置里关掉了：大家把它带来的道具、状态收起来
    package func forget(_ l: PetLink) {
        linkGeneration[l, default: 0] += 1
        activeLinks.remove(l)
        previewGeneration[l, default: 0] += 1
        for a in actors { a.forget(l) }
        switch l {
        case .apps: quiet.set(.meeting, false)
        case .pomodoro: quiet.set(.focus, false)
        default: break
        }
    }

    /// 忘掉冷却（自测、演示用）
    package func resetLinkCooldowns() { dispatcher.reset() }

    private func applyQuiet() {
        for a in actors { a.quiet = quiet.isQuiet }
        syncTagalong()
        onQuietChange?(quiet.reason)
    }

    /// 一秒看一次：最前面的 App 有没有盖满整块屏幕的窗口（全屏看视频、演示、全屏游戏）
    private func checkFullscreen() {
        guard quietInFullscreen || tagalong != nil, !isConcealed, !systemAsleep else { return }
        let on: Bool
        if let t = testFullscreen { on = t } else {
            guard let front = NSWorkspace.shared.frontmostApplication,
                  front.processIdentifier != ProcessInfo.processInfo.processIdentifier else {
                quiet.set(.fullscreen, false); fullscreenNow = false; return
            }
            on = QuietState.isFullscreen(frontWindows: Self.windows(of: front.processIdentifier),
                                         screens: NSScreen.screens.map(\.frame))
        }
        quiet.set(.fullscreen, on && quietInFullscreen)
        fullscreenNow = on
    }

    /// 自测：马上看一次全屏（不用等一秒一次的定时器）
    package func checkFullscreenNow() { checkFullscreen() }

    /// 某个 App 在屏幕上的普通窗口（屏幕坐标，左下角原点）。只读位置大小，不读内容
    private static func windows(of pid: pid_t) -> [CGRect] {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
                as? [[String: Any]] else { return [] }
        let primaryH = NSScreen.screens.first?.frame.height ?? 0
        return list.compactMap { d in
            guard (d[kCGWindowOwnerPID as String] as? Int32) == pid, (d[kCGWindowLayer as String] as? Int) == 0,
                  let bd = d[kCGWindowBounds as String] as? NSDictionary,
                  let r = CGRect(dictionaryRepresentation: bd) else { return nil }
            return CGRect(x: r.minX, y: primaryH - r.maxY, width: r.width, height: r.height)
        }
    }

    // MARK: 工具

    func emoji(_ s: String) -> CGImage {
        if let c = emojiCache[s] { return c }
        let img = Emoji.image(s, px: 96)
        emojiCache[s] = img
        return img
    }

    private func mainArea() -> CGRect { (NSScreen.main ?? NSScreen.screens.first)?.visibleFrame ?? .zero }
}

// AppKit 的下边界属于本屏，上边界属于上屏。接缝处不能先扩展下屏。
func screenAtPoint<T>(_ p: CGPoint, on screens: [T], frame: (T) -> CGRect) -> T? {
    screens.first { frame($0).contains(p) }
        ?? screens.first { frame($0).insetBy(dx: 0, dy: -1).contains(p) }
}

@MainActor func screen(containing p: CGPoint, on screens: [NSScreen] = NSScreen.screens) -> NSScreen? {
    screenAtPoint(p, on: screens) { $0.frame } ?? NSScreen.main ?? screens.first
}
