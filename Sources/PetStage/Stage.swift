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
    /// 从照片头做表情图（眨眼、张嘴）。App 装上（PetStudio 里的 FaceRig）；在后台线程调用
    package var faceMaker: (@Sendable (CGImage) -> FaceFrames?)?
    package var autoHide = true {
        didSet { for a in actors { a.autoHide = autoHide } }
    }
    /// 桌宠大小（设置页），所有桌宠一起变
    package var petScale = PetSize.standard {
        didSet { for a in actors { a.setScale(petScale) } }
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

    package init(bus: EventBus) {
        super.init()
        bus.subscribe { [weak self] e in
            guard let self else { return }
            guard !self.isConcealed else {
                if e == .userAway || e == .userBack { self.missedPresence = e }   // 深夜催睡这种过了就算了
                return
            }
            for a in self.actors { a.handle(e) }
        }
        let nc = NotificationCenter.default, ws = NSWorkspace.shared.notificationCenter
        nc.addObserver(self, selector: #selector(screensDidChange), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        ws.addObserver(self, selector: #selector(willSleep), name: NSWorkspace.willSleepNotification, object: nil)
        ws.addObserver(self, selector: #selector(didWake), name: NSWorkspace.didWakeNotification, object: nil)
    }

    // MARK: 桌宠上场 / 下场

    /// 放一只桌宠到桌面上。dropIn = 从屏幕上方掉下来（运行中新加的）；否则在地面附近出现（启动时）
    @discardableResult
    package func add(id: UUID?, name: String, assets: PetAssets, style: PetStyle, dropIn: Bool = false) -> PetController {
        let a = PetController(id: id, name: name, assets: assets, style: style, stage: self)
        a.autoHide = autoHide
        a.setScale(petScale)
        a.reminders = reminders
        if isConcealed { a.conceal() }
        actors.append(a)
        let vf = mainArea()
        let xs = Self.spread(count: actors.count, in: vf)
        a.start(at: CGPoint(x: xs.last!, y: dropIn ? vf.maxY - 220 : vf.minY + 260))
        return a
    }

    package func remove(_ a: PetController) {
        a.stop()
        actors.removeAll { $0 === a }
    }

    package func actor(id: UUID?) -> PetController? { actors.first { $0.petID == id } }

    /// n 只桌宠在屏幕上排开的位置：以中间为中心，间隔 180，超出屏幕就挤一挤
    nonisolated package static func spread(count n: Int, in area: CGRect) -> [CGFloat] {
        guard n > 0 else { return [] }
        let usable = area.width - 200
        let gap = n > 1 ? min(180, usable / CGFloat(n - 1)) : 0
        return (0..<n).map { i in area.midX + (CGFloat(i) - CGFloat(n - 1) / 2) * gap }
    }

    // MARK: 全体操作

    package func start() {
        guard link == nil else { return }
        makeLink()
    }

    /// 每帧回调挂在一块屏幕上；那块屏幕被拔掉，回调就停了，所以屏幕变了要重新挂
    private func makeLink() {
        link?.invalidate()
        link = nil
        guard let scr = NSScreen.main ?? NSScreen.screens.first else { return }
        let l = scr.displayLink(target: self, selector: #selector(step(_:)))
        l.preferredFrameRateRange = Self.frameRange(calm: calm)
        l.add(to: .main, forMode: .common)
        l.isPaused = isConcealed || systemAsleep
        link = l
        lastTS = 0
    }

    /// 隐藏 / 显示全部桌宠。隐藏时地上的食物也收走
    package func setConcealed(_ on: Bool) {
        guard on != isConcealed else { return }
        isConcealed = on
        if on {
            for f in foods { f.remove() }
            foods.removeAll()
            for a in actors { a.conceal() }
        } else {
            lastTS = 0
            for a in actors { a.unconceal() }
            if let e = missedPresence { for a in actors { a.handle(e) } }
        }
        missedPresence = nil
        link?.isPaused = on || systemAsleep
    }

    // MARK: 系统事件

    /// 接上 / 拔掉显示器、改分辨率：重新挂每帧回调；跑到已经不存在的屏幕上的桌宠叫回主屏幕
    @objc package func screensDidChange() {
        if link != nil { makeLink() }
        let screens = NSScreen.screens.map(\.visibleFrame)
        let vf = mainArea()
        for a in actors {
            a.screensChanged(stillVisible: Self.isVisible(a.windowFrame, on: screens),
                             home: CGPoint(x: vf.midX, y: vf.maxY - 220))
        }
    }

    /// Mac 睡着的这段时间按「不在桌面上」算（每小时饿 25，最多饿到 20），和 App 关着时一样
    @objc package func willSleep() {
        guard !systemAsleep else { return }
        systemAsleep = true
        link?.isPaused = true
        for a in actors where !a.isConcealed { a.freezeStats() }
    }

    @objc package func didWake() {
        guard systemAsleep else { return }
        systemAsleep = false
        lastTS = 0
        for a in actors where !a.isConcealed { a.catchUpStats() }
        link?.isPaused = isConcealed
    }

    /// 桌宠窗口在这些屏幕上能看到够大一块（躲边时只露半个也算）
    nonisolated package static func isVisible(_ window: CGRect, on screens: [CGRect]) -> Bool {
        screens.contains { s in
            let i = s.intersection(window)
            return !i.isNull && i.width >= 30 && i.height >= 30
        }
    }

    package func recallAll() {
        let vf = mainArea()
        for (a, x) in zip(actors, Self.spread(count: actors.count, in: vf)) {
            a.recall(to: CGPoint(x: x, y: vf.maxY - 220))
        }
    }

    package var allHidden: Bool { !actors.isEmpty && actors.allSatisfy(\.isHidden) }

    /// 全部躲起来；如果已经全躲着了，就全部出来
    package func toggleHideAll() {
        let hide = !allHidden
        for a in actors where a.isHidden != hide { a.toggleHide() }
    }

    // MARK: 食物

    /// 在某只桌宠旁边掉一份食物；nil = 随便挑一只
    package func spawnFood(near a: PetController? = nil) {
        guard !isConcealed, let a = a ?? actors.randomElement() else { return }
        let p = a.foodDropPoint()
        let e = ["🍙", "🍰", "🍓", "🍗", "🍩", "🧋", "🍜"].randomElement()!
        foods.append(FoodItem(image: emoji(e), at: p, stage: self))
        a.noticeFood()
    }

    /// 自测用：在指定的地方掉一份
    package func spawnFood(at p: CGPoint) {
        foods.append(FoodItem(image: emoji("🍙"), at: p, stage: self))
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
    }

    // MARK: 每帧

    @objc private func step(_ l: CADisplayLink) {
        let now = CACurrentMediaTime()
        let dt = lastTS == 0 ? 1.0 / 60 : min(0.05, now - lastTS)
        lastTS = now
        updateFoods(dt)
        pollPlatforms(now)
        updateSocial(now)
        for a in actors { a.update(dt, now: now, platforms: platforms) }
        setCalm(foods.isEmpty && actors.allSatisfy(\.isCalm))
        if Self.logFPS { logFrame(now) }
    }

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
    private func setCalm(_ on: Bool) {
        guard on != calm else { return }
        calm = on
        link?.preferredFrameRateRange = Self.frameRange(calm: on)
    }

    private static func frameRange(calm: Bool) -> CAFrameRateRange {
        calm ? CAFrameRateRange(minimum: 20, maximum: 30, preferred: 30)
             : CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)
    }

    /// 读窗口位置：平时一秒 4 次；有桌宠站在窗口上时一秒 15 次，拖动窗口时它跟得上
    private func pollPlatforms(_ now: CFTimeInterval) {
        guard windowPlay else { return }
        let perched = actors.contains { $0.isPerched }
        guard now - lastPlatformPoll >= (perched ? 1.0 / 15 : 0.25) else { return }
        lastPlatformPoll = now
        platforms = PlatformFinder.platforms(from: PlatformFinder.onScreenWindows(alsoOwn: testPlatformWindows),
                                             areas: NSScreen.screens.map(\.visibleFrame), headroom: 200 * CGFloat(petScale))
    }

    // MARK: 几只之间

    private var lastPairMet: [Social.Pair: Double] = [:]
    private var lastPetMet: [Int: Double] = [:]
    private var lastMeetCheck: CFTimeInterval = 0

    /// 每帧：分食物、找挨着睡的地方；一秒五次看看有没有碰到的
    private func updateSocial(_ now: CFTimeInterval) {
        let live = actors.filter { !$0.isConcealed }
        guard !live.isEmpty else { return }
        let ids = live.map { ObjectIdentifier($0).hashValue }
        let pets = zip(live, ids).map { $0.social(id: $1) }

        let edible = edibleFoods
        let wants = pets.map { p in ![.sleeping, .dragging, .falling, .excited].contains(p.mode) }
        let targets = Social.assignFood(pets: zip(pets, wants).map { ($0.x, $1) }, foods: edible.map(\.pos.x))
        let racing = Social.racing(targets)
        for (k, a) in live.enumerated() {
            a.targetFood = targets[k].map { edible[$0] }
            a.racing = racing[k]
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
            let g = screen(containing: f.pos).visibleFrame.minY
            if f.pos.y <= g {
                f.pos.y = g
                if f.vy < -350 { f.vy = -f.vy * 0.3 } else { f.vy = 0; f.onGround = true }
            }
            f.applyPosition()
        }
    }

    // MARK: 工具

    func emoji(_ s: String) -> CGImage {
        if let c = emojiCache[s] { return c }
        let img = Emoji.image(s, px: 96)
        emojiCache[s] = img
        return img
    }

    private func mainArea() -> CGRect { (NSScreen.main ?? NSScreen.screens[0]).visibleFrame }
}

@MainActor func screen(containing p: CGPoint) -> NSScreen {
    NSScreen.screens.first { $0.frame.insetBy(dx: 0, dy: -1).contains(p) } ?? NSScreen.main ?? NSScreen.screens[0]
}
