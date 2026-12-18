import CoreGraphics

// MARK: - 大脑和外界交流用的类型

/// 走路的目的地（只在 mode == .walking 时有意义）
package enum WalkGoal: Equatable {
    case wander(CGFloat)   // 随便走走，走到这个 x
    case food              // 去吃最近的食物
    case dock              // 走到侧边躲起来
    case snuggle(CGFloat)  // 走到睡着的同伴旁边这个 x，挨着它睡
}

/// 大脑想让身体 / 界面做的事
package enum PetEffect: Equatable {
    case say(String, duration: Double)
    /// 台词本里的话（模型按人设写好的）：照原样说，不再混口头禅、称呼
    case sayAsIs(String, duration: Double)
    case burst(String, count: Int, size: Double, rise: Double)   // 冒出一串 emoji 粒子
    case squash(Double)          // 给挤压弹簧一个冲量（负数 = 压扁）
    case hop(Double)             // 原地往上蹦，参数是竖直初速度
    case jump(to: CGPoint)       // 跳到某个地方（窗口顶上），身体自己算抛物线
    case undock                  // 从边上滑出来
    case chooseDockSide          // 选躲哪一边（要看有几块屏幕，交给外面决定）
    case hideBubble
    case revealFile(String)      // 在访达里显示这个文件（点了叼来的下载文件）
}

/// 身体（物理）告诉大脑发生了什么
package enum BodyEvent: Equatable {
    case landed(impact: Double, settled: Bool)   // 落地；settled = 不再弹了
    case arrived                                 // 随便走走走到了
    case reachedFood                             // 走到食物跟前了
    case docked                                  // 已经贴在屏幕边上
    case lostGround                              // 脚下悬空（比如挂在半空的躲边状态滑出来）
}

/// 松开鼠标那一下是什么手势（由身体根据速度和位置判断）
package enum ReleaseOutcome: Equatable {
    case poke                    // 点了一下
    case dockedAtEdge            // 在屏幕边上松手，直接贴住
    case flung                   // 朝边上用力一甩，正飞过去
    case thrown(speed: Double)   // 普通地扔出去
}

/// 每一帧大脑需要知道的桌宠周围的情况。全部由外面传进来，大脑自己不读系统状态，所以可以用假数据测试。
/// （电脑上发生的事不在这里，而是通过 PetEvent 告诉大脑，见 react(to:)）
package struct BrainInput {
    package var dt: Double
    package var feetX: CGFloat            // 桌宠现在的横坐标
    package var area: CGRect              // 当前屏幕的可用区域
    package var foodAvailable: Bool       // 地上有没有能吃的
    package var mouseOverPet: Bool        // 鼠标停在它身上
    package var mouseNearPet: Bool        // 躲边时鼠标靠近露出来的那部分
    package var span: ClosedRange<CGFloat>?   // 站在窗口顶上时，这条顶边能走的范围（站在地上是 nil）
    package var jumpTarget: CGPoint?      // 附近有个跳得上去的窗口顶边：落脚点
    package var sleepSpot: CGFloat?       // 附近有同伴在睡觉：挨着它睡的位置（同一个地面上、旁边空着）
    package var racing = false            // 有同伴和它抢同一份食物
    package var waitForBuddy = false      // 你离开了：先等同伴睡下，再去挨着它睡（不各睡各的）

    package init(dt: Double, feetX: CGFloat = 700,
                 area: CGRect = CGRect(x: 0, y: 0, width: 1440, height: 875),
                 foodAvailable: Bool = false, mouseOverPet: Bool = false, mouseNearPet: Bool = false,
                 span: ClosedRange<CGFloat>? = nil, jumpTarget: CGPoint? = nil,
                sleepSpot: CGFloat? = nil, racing: Bool = false, waitForBuddy: Bool = false) {
        self.dt = dt; self.feetX = feetX; self.area = area
        self.foodAvailable = foodAvailable; self.mouseOverPet = mouseOverPet; self.mouseNearPet = mouseNearPet
        self.span = span; self.jumpTarget = jumpTarget
        self.sleepSpot = sleepSpot; self.racing = racing; self.waitForBuddy = waitForBuddy
    }
}

/// 可以指定种子的随机数，测试时结果固定
package struct PetRandom: RandomNumberGenerator {
    private var state: UInt64
    package init(seed: UInt64) { state = seed }
    package init() { state = UInt64.random(in: .min ... .max) }
    package mutating func next() -> UInt64 {   // SplitMix64
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
}

// MARK: - 大脑

/// 桌宠的大脑：状态机 + 饱食度 + 台词。
///
/// 只决定"想干什么"，不管"怎么动"（那是 PetBody 的事），也不碰窗口、鼠标、系统时间。
/// 用法：每帧 `tick(input)`；有事发生就调对应的方法；然后 `drain()` 取出要执行的效果。
package final class PetBrain {
    package static let autoHideDelay = 25.0      // 多久不理它就去躲起来（秒）
    package static let stretchLength = 1.9       // 伸一次懒腰多久（秒）
    package static let rollSpeed: CGFloat = 140  // 打滚往前滚的速度

    package static var idleLines: [String] { Tr.list("personality.easygoing.idle") }
    package static var petLines: [String] { Tr.list("personality.easygoing.pet") }
    package static var pokeLines: [String] { Tr.list("personality.easygoing.poke") }
    package static var eatLines: [String] { Tr.list("personality.easygoing.eat") }
    package static var hungryLines: [String] { Tr.list("pet.hungry") }
    package static var ouchLines: [String] { Tr.list("pet.ouch") }
    package static var nagLines: [String] { Tr.list("pet.lateNight") }

    package private(set) var mode: PetMode = .idle
    package private(set) var modeTime = 0.0
    package private(set) var modeDuration = 2.0
    package private(set) var goal: WalkGoal = .wander(0)
    /// 同一个动作的第几种样子（比如趴着：侧躺 / 下巴搁手上），每次换动作时随机挑
    package private(set) var variant = 0
    package private(set) var t = 0.0
    package var stats = PetStats()               // 饱食度、亲密度、计数（存盘由外面负责）
    package var hunger: Double {                 // 饱食度 0...100，大约一小时饿完
        get { stats.hunger }
        set { stats.hunger = newValue }
    }
    package private(set) var manualSleep = false
    /// 在空中时被哄睡了：落稳就睡
    package private(set) var sleepAfterLanding = false
    package var autoHide = true
    /// 性格（影响走动、发呆、话多不多、躲边、亲密度、台词）
    package var personality: PetPersonality = .easygoing
    /// 饿了多久念叨一次（秒，按设置里的提醒频率）
    package var hungerNagInterval = ReminderFrequency.normal.hungerInterval
    /// 慵懒的自己打盹：到这个时间自己醒
    package private(set) var napUntil: Double?
    package private(set) var wantsReveal = false // 躲边时要不要多探出来一点
    package private(set) var userAway = false    // 用户离开了电脑（由 .userAway / .userBack 事件更新）
    /// 正在和同伴抢食物（跑得更快）
    package private(set) var racing = false
    /// 挨着同伴睡的（自测、界面用）
    package private(set) var snuggling = false
    /// 等着跟同伴打招呼：到这个时间挥手（先停下来转过去）
    private var greetAt: Double?, greetName = "", greetReply = false
    /// 过一会儿再说的一句（抢输了先退开再嘟囔，不和抢赢的那句叠在一起）
    private var pendingSay: (at: Double, text: String)?
    /// 你什么时候离开的（等同伴先睡最多等一会儿）
    private var awaySince = 0.0
    package static let waitForBuddyLimit = 8.0

    // 电脑联动
    /// 免打扰（全屏、开会、专注）：自己不主动说话；你直接逗它（摸、戳、喂）照样回你
    package var quiet = false
    /// 电脑很热（CPU 一直很忙）：拿扇子、冒汗
    package private(set) var hot = false
    /// 电脑快没电了：走得慢
    package private(set) var lowPower = false
    /// 在陪你做一件事（专注时看书、打字时敲键盘）：坐着不乱跑
    package private(set) var activity: Activity?
    /// 被会议提醒 / 开会打断的那件事：放下牌子、开完会接着做
    private var pausedActivity: Activity?
    /// 专注时坐的位置（接着看书时走回去）
    private var focusX: CGFloat?
    /// 接着看书：先走回屏幕下角再坐下
    private var returnTo: CGFloat?
    /// 一会儿就放下的道具（叼来的文件、会议牌子）
    private var held: (prop: Prop, until: Double)?
    private var nextSweat = 0.0
    /// 最近一帧的屏幕区域（走到屏幕中间举牌用）
    private var lastArea = CGRect(x: 0, y: 0, width: 1440, height: 875)
    private var lastFeetX: CGFloat = 700
    /// 正在回应你的操作（免打扰时也说话）
    private var replying = false

    /// 现在手里 / 身边的道具：叼来的文件、牌子优先，其次是在做的事，再其次是热了拿扇子
    package var prop: Prop? {
        if let h = held { return h.prop }
        switch activity {
        case .reading?: return .book
        case .typing?: return .keyboard
        case nil: return hot ? .fan : nil
        }
    }

    private var lastInteract = 0.0
    private var wasSleeping = false, wasDocked = false
    private var mouseWasNear = false
    private var nextPeek = 50.0, peekUntil = 0.0
    private var nextZ = 0.0, nextHungry = 60.0
    private var pendingNag = false               // 有一句"快去睡觉"等着说（等它闲下来）
    private var rng: PetRandom
    private var variantRng = PetRandom()   // 只影响长什么样，不影响行为
    private var outbox: [PetEffect] = []

    package init(rng: PetRandom = PetRandom()) { self.rng = rng }

    package var isHidden: Bool { mode == .docked || (mode == .walking && goal == .dock) }
    package var walkSpeed: CGFloat {
        if mode == .rolling { return Self.rollSpeed }
        let food = mode == .walking && goal == .food
        if fetch != nil { return 110 * CGFloat(personality.walkScale) * (lowPower ? 0.6 : 1) }   // 取快递：小跑
        return (food ? (racing ? 125 : 95) : (hunger < 20 ? 35 : 58)) * CGFloat(personality.walkScale) * (lowPower ? 0.6 : 1)
    }
    /// 多久不理它就去躲边（按性格）
    package var autoHideAfter: Double { Self.autoHideDelay * personality.autoHideScale }

    /// 取出（并清空）累积的效果
    package func drain() -> [PetEffect] {
        defer { outbox.removeAll() }
        return outbox
    }

    // MARK: 每帧

    package func start() { setMode(.falling) }

    package func tick(_ i: BrainInput) {
        t += i.dt; modeTime += i.dt
        hunger = max(0, hunger - i.dt / 36)
        lastArea = i.area
        lastFeetX = i.feetX
        if let h = held, t >= h.until {
            let wasSign = holdingSign
            held = nil
            if wasSign { resumeActivity() }
        }
        // 取快递半路被打断（被拖走、去吃东西、掉下去）：落稳了就直接把文件放在身边
        if fetch != nil, mode != .walking, mode != .falling, mode != .dragging { fetchStep(arrived: false) }
        if fetch != nil, mode == .walking, goal == .food || goal == .dock { fetchStep(arrived: false) }
        if hot && awake && t > nextSweat {
            nextSweat = t + rand(2.5...4)
            emit(.burst("💦", count: 1, size: 18, rise: 40))
        }
        if i.mouseOverPet && mode != .docked { lastInteract = t }   // 鼠标停在它身上也算在陪它玩

        // 抢食物：刚发现有同伴和它抢同一份，喊一声
        let wasRacing = racing
        racing = i.racing && mode == .walking && goal == .food
        if racing && !wasRacing && rand() < 0.5 { say(pick(personality.raceLines), 1.4) }

        if !listening, let p = pendingSay, t >= p.at || mode != .walking {
            pendingSay = nil
            if mode != .sleeping && mode != .dragging { say(p.text) }
        }

        // 和同伴打招呼（停下来转过去之后）
        if let g = greetAt, t >= g {
            greetAt = nil
            if mode == .idle { wave() }
        }

        switch mode {
        case .walking:
            if listening {
                setMode(.idle, duration: 3)                          // 在听你说话：停下
            } else if goal == .food {
                if !i.foodAvailable { setMode(.idle, duration: 1) }   // 食物被拿走了
            } else if i.foodAvailable {
                goToFood()
            } else if case .snuggle = goal {
                // 同伴醒了（或者旁边被占了）就不去了；还睡着就跟着它的位置走
                if let s = i.sleepSpot { goal = .snuggle(s) } else { setMode(.idle, duration: 1) }
            }

        case .idle, .sitting, .lying:
            if listening {
                // 在听你说话：原地待着（站着的隔一会儿换个站姿，坐着躺着的就这样）
                lastInteract = t
                if mode == .idle && modeTime > modeDuration { setMode(.idle, duration: 3) }
            }
            else if i.foodAvailable { goToFood() }
            else if greetAt != nil { break }
            else if holdingSign {
                // 举着会议牌子：站在原地等你看到，不乱跑、不去躲边
                if mode != .idle || modeTime > modeDuration { setMode(.idle, duration: 4) }
            }
            else if activity != nil && !userAway {
                // 陪你专注 / 打字：一直坐着（接着看书的先走回屏幕下角）
                if activity == .reading, let x = returnTo {
                    returnTo = nil
                    if abs(x - i.feetX) > 30 { goal = .wander(x); setMode(.walking) }
                } else if mode != .sitting { setMode(.sitting, duration: .infinity) }
            }
            else if autoHide && t - lastInteract > autoHideAfter { goDock() }
            else if userAway {
                if let s = i.sleepSpot { goSnuggle(s) }
                else if !(i.waitForBuddy && t - awaySince < Self.waitForBuddyLimit) { sleep(manual: false) }
            }
            else if modeTime > modeDuration { mode == .idle ? decideNext(i) : getUp() }

        case .stretching:
            if i.foodAvailable { goToFood() }
            else if modeTime > modeDuration { setMode(.idle, duration: rand(1...2.5)) }

        case .rolling:
            if listening { setMode(.idle, duration: 3) }
            else if i.foodAvailable { goToFood() }

        case .docked:
            if i.mouseNearPet && !mouseWasNear && rand() < 0.35 {
                say(pick(Tr.list("pet.dockedMouseNear")), 1.8)
            }
            mouseWasNear = i.mouseNearPet
            if t > nextPeek { peekUntil = t + 1.6; nextPeek = t + rand(35...70) }   // 偶尔自己偷看一眼
            wantsReveal = i.mouseNearPet || t < peekUntil
            if i.foodAvailable { undock(); goToFood() }

        case .sleeping:
            if t > nextZ { nextZ = t + 1.4; emit(.burst("💤", count: 1, size: 18, rise: 50)) }
            if let n = napUntil, t > n { napUntil = nil; wake(Tr.s("pet.napOver")) }

        case .eating, .happy:
            if modeTime > modeDuration { setMode(.idle, duration: rand(1...3)) }

        case .dragging, .falling, .excited:
            break
        }

        // 深夜催睡觉 / 饿了要吃的
        if (mode == .idle || mode == .sitting || mode == .lying) && !holdingSign && !listening {
            if pendingNag {
                pendingNag = false
                say(pick(Self.nagLines))
            } else if hunger < 25 && t > nextHungry {
                nextHungry = t + hungerNagInterval
                say(pick(Self.hungryLines))
            }
        }
    }

    // MARK: 电脑上发生的事

    package func react(to e: PetEvent) {
        switch e {
        case .userAway:
            if !userAway { awaySince = t }
            userAway = true          // 下次闲着的时候就去睡觉
        case .userBack:
            userAway = false
            if mode == .sleeping && !manualSleep { wake(Tr.s("pet.userBack")) }
        case .lateNight:
            pendingNag = true        // 等它闲下来再说，不打断正在做的事
        case .computer(let h):
            perform(h, cue: Cue())   // 一般由舞台派过来（perform），这里是直接收到的
        }
    }

    // MARK: 电脑联动

    /// 陪你做的事
    package enum Activity: Equatable, Sendable { case reading, typing }

    /// 醒着、脚踩在地上，能做反应
    private var awake: Bool {
        switch mode {
        case .sleeping, .dragging, .falling: return false
        default: return true
        }
    }

    /// 电脑上发生的一件事派给了它（cue：第几个去的、要不要出声）
    package func perform(_ h: Happening, cue: Cue) {
        func line(_ k: LineKey, _ a: [String], _ d: Double = 2.8, _ values: [LinePlaceholder: String] = [:]) {
            if !cue.quiet { emit(spoken(k, a, cue: cue, values: values), d) }
        }
        switch h {
        case .busy:
            if !hot { nextSweat = t + 0.4 + Double(cue.index) * 0.7 }
            hot = true
            if awake { line(.busy, Tr.list("link.busy.say")) }
        case .overheated:
            hot = true
            if awake && !isHidden {
                setMode(.lying, duration: 8)
                emit(.burst("🥵", count: 1, size: 22, rise: 45))
                line(.overheated, Tr.list("link.overheated.say"))
            }
        case .cooled:
            guard hot else { return }
            hot = false
            if awake { line(.cooled, Tr.list("link.cooled.say")) }
        case .batteryLow(let p):
            lowPower = true
            if awake && !isHidden {
                if mode == .idle || mode == .sitting { setMode(.stretching, duration: Self.stretchLength) }
                line(.batteryLow, Tr.list("link.batteryLow.say", ["百分比": "\(p)"]), 2.8, [.battery: "\(p)%"])
            }
        case .pluggedIn:
            guard lowPower else { return }
            lowPower = false
            if awake && !isHidden {
                emit(.hop(380)); setMode(.falling)
                emit(.burst("⚡️", count: 2, size: 20, rise: 50))
                line(.pluggedIn, Tr.list("link.pluggedIn.say"))
            }
        case .gameOpened(let name):
            guard awake else { return }
            if mode == .docked { undock() }
            setMode(.happy, duration: 1.8)
            emit(.burst("🎮", count: 1, size: 22, rise: 50))
            line(.gameOpened, Tr.list("link.gameOpened.say", ["App": name]), 2.8, [.app: name])
        case .meetingStarted:
            // 开会：自己躲到边上不出声（在看书、打字的先放下，开完会接着）
            setAsideActivity()
            if mode != .docked && mode != .dragging { goDock() }
        case .meetingEnded:
            if mode == .docked { undock(); setMode(.idle, duration: 1.5) }
            resumeActivity()
            if awake { line(.meetingEnded, Tr.list("link.meetingEnded.say")) }
        case .copied(let burst):
            guard awake else { return }
            emit(.burst("📝", count: 1, size: 20, rise: 55))
            if burst { line(.copiedBurst, Tr.list("link.copiedBurst.say")) }
        case .screenshot:
            guard awake, !isHidden else { return }
            setMode(.happy, duration: 1.8)
            emit(.burst("✌️", count: 1, size: 24, rise: 45))
            line(.screenshot, Tr.list("link.screenshot.say"))
        case .focusStarted:
            activity = .reading
            pausedActivity = nil
            focusX = focusSpot(cue.index)
            returnTo = nil
            if mode == .docked { undock() }
            if mode == .sleeping && !manualSleep { wake(Tr.s("link.focusStarted.wake")) }
            if awake {
                line(.focusStarted, Tr.list("link.focusStarted.say"))
                // 走到近的那个屏幕下角坐下看书（几只的话排开），不挡着你干活
                if mode != .dragging && mode != .falling {
                    goal = .wander(focusX ?? focusSpot(cue.index))
                    setMode(.walking)
                }
            }
        case .breakStarted:
            activity = nil
            if pausedActivity == .reading { pausedActivity = nil }
            returnTo = nil
            if mode == .sleeping { wake(Tr.s("link.breakStarted.wake")) } else if awake {
                stretchNow()
                emit(.burst("🍅", count: 1, size: 22, rise: 50))
            }
            if awake { line(.breakStarted, Tr.list("link.breakStarted.say")) }
        case .focusEnded:
            if pausedActivity == .reading { pausedActivity = nil }
            returnTo = nil
            if activity == .reading { activity = nil; if mode == .sitting { setMode(.idle, duration: 1) } }
        case .downloaded(let name, let path, _):
            let file = Prop.file(name: name, path: path)
            let arrive = cue.quiet ? nil : spoken(.downloaded, Tr.list("link.downloaded.say", ["文件名": name]), cue: cue,
                                                  values: [.file: name])
            let free: Bool
            switch mode {
            case .idle, .sitting, .lying, .happy: free = true
            case .walking: if case .wander = goal { free = true } else { free = false }
            default: free = false
            }
            if free && activity == nil && !holdingSign {
                // 跑到近的屏幕边上去「取快递」，叼着文件回到原来的地方
                let edge = lastFeetX < lastArea.midX ? lastArea.minX + 45 : lastArea.maxX - 45
                fetch = Fetch(prop: file, back: lastFeetX, line: arrive, returning: false)
                held = nil
                goal = .wander(edge)
                setMode(.walking)
                emit(.burst("📦", count: 1, size: 20, rise: 45))
                if !cue.quiet { say(Tr.s("link.downloaded.go"), 1.4) }
            } else {
                if mode == .docked { undock() }
                if mode == .sleeping { wake(Tr.s("link.downloaded.wake")) }
                held = (file, t + Self.fileHoldTime)
                if awake { setMode(.happy, duration: 1.6) }
                if let arrive { emit(arrive, 3.2) }
            }
        case .meetingSoon(let title, let time):
            if mode == .docked { undock() }
            if mode == .sleeping { wake(Tr.s("link.meetingSoon.wake")) }
            setAsideActivity()                 // 在看书、打字的先放下，放下牌子接着做
            held = (.sign("\(time)\n\(title)"), t + Self.signHoldTime)
            if awake {
                // 走到屏幕中间举牌（几只的话错开一点）
                goal = .wander(lastArea.midX + CGFloat(cue.index) * 120)
                setMode(.walking)
            }
            line(.meetingSoon, Tr.list("link.meetingSoon.say", ["时间": time]), 4, [.time: time, .meeting: title])
        case .typingStarted:
            // 在做别的事（看书、举牌）不理；免打扰时躲在边上的（开会、全屏）不出来
            guard activity == nil, pausedActivity == nil, !holdingSign, !(quiet && isHidden) else { return }
            activity = .typing
            if mode == .docked { undock() }
        case .typingStopped:
            if pausedActivity == .typing { pausedActivity = nil }
            if activity == .typing { activity = nil; if mode == .sitting { setMode(.idle, duration: 1) } }
        case .typedLong:
            if awake { line(.typedLong, Tr.list("link.typedLong.say")) }
        }
    }

    // MARK: 台词本

    /// 模型按人设写的台词本（开了「会说话」才有）；nil = 用内置台词
    package var lineBook: LineBook?
    /// 台词本里带具体内容（文件名、会议名、游戏名）的句子能不能用
    package var bookDetails = false
    /// 每种事上次从台词本里说的那句（尽量不重样）
    private var lastBookLine: [LineKey: String] = [:]

    /// 要说的一句，和它是不是台词本里的
    private struct Spoken: Equatable { var text: String; var asIs: Bool }

    /// 这件事说什么：台词本里有能用的就用，没有就用内置的
    private func spoken(_ k: LineKey, _ builtin: [String], cue: Cue, values: [LinePlaceholder: String]) -> Spoken {
        if let b = lineBook, let s = b.pick(k, cue: cue, values: values, details: bookDetails, avoid: lastBookLine[k]) {
            lastBookLine[k] = s
            return Spoken(text: s, asIs: true)
        }
        return Spoken(text: cue.line(builtin), asIs: false)
    }

    private func emit(_ s: Spoken, _ d: Double) {
        emit(s.asIs ? .sayAsIs(s.text, duration: d) : .say(s.text, duration: d))
    }

    /// 这项联动被关掉了：它带来的状态都悄悄收起来（不说话）
    package func forget(_ l: PetLink) {
        switch l {
        case .heat: hot = false
        case .battery: lowPower = false
        case .pomodoro:
            if activity == .reading { activity = nil }
            if pausedActivity == .reading { pausedActivity = nil }
            returnTo = nil
        case .typing:
            if activity == .typing { activity = nil }
            if pausedActivity == .typing { pausedActivity = nil }
        case .downloads: if case .file? = held?.prop { held = nil }; fetch = nil
        case .calendar: if case .sign? = held?.prop { held = nil; resumeActivity() }
        case .apps, .copy, .screenshot: break
        }
    }

    /// 先放下手上的事（会议提醒、开会），记着之后接着做
    private func setAsideActivity() {
        if let a = activity { pausedActivity = a }
        activity = nil
    }

    /// 放下牌子 / 开完会：接着做原来的事（看书的走回屏幕下角，打字的就地坐下）
    private func resumeActivity() {
        guard let p = pausedActivity else { return }
        pausedActivity = nil
        guard activity == nil, !holdingSign else { return }
        activity = p
        if p == .reading { returnTo = focusX ?? focusSpot(0) }
    }

    /// 专注时坐在哪：离它近的那个屏幕下角（不用横穿整个屏幕），几只的话往里排开
    private func focusSpot(_ index: Int) -> CGFloat {
        let step = 110 + CGFloat(index) * 95
        return lastFeetX < lastArea.midX ? min(lastArea.minX + step, lastArea.midX) : max(lastArea.maxX - step, lastArea.midX)
    }

    /// 取快递：先跑到屏幕边上，叼起文件，再回到原来的地方
    private struct Fetch { var prop: Prop; var back: CGFloat; var line: Spoken?; var returning: Bool }
    private var fetch: Fetch?
    /// 正在跑去取快递 / 叼着回来（自测用）
    package var isFetching: Bool { fetch != nil }

    /// 到了屏幕边：叼起来往回走；回到了（或者半路被打断）：放在身边说一声
    private func fetchStep(arrived: Bool) {
        guard let f = fetch else { return }
        if arrived && !f.returning {
            held = (f.prop, t + Self.fileHoldTime)
            fetch?.returning = true
            emit(.hop(220))
            goal = .wander(f.back)
            setMode(.walking)
            return
        }
        fetch = nil
        if held?.prop != f.prop { held = (f.prop, t + Self.fileHoldTime) }
        if arrived { setMode(.happy, duration: 1.6) }
        if let l = f.line { emit(l, 3.2) }
        nextHungry = max(nextHungry, t + 10)   // 「文件到啦」别马上被「肚子饿」盖掉
    }

    /// 举着会议牌子（这时不念叨别的、不乱跑）
    private var holdingSign: Bool { if case .sign? = held?.prop { return true } else { return false } }

    /// 叼来的文件放多久（点了就收）
    package static let fileHoldTime = 60.0
    /// 会议牌子举多久（点一下表示知道了）
    package static let signHoldTime = 90.0

    // MARK: 用户操作

    /// 在听你说话（聊天框开着）：站着不走、不去躲边、不睡觉、不主动念叨
    package private(set) var listening = false

    /// 打开聊天框：躲着的出来、睡着的醒来、走着的停下
    package func startListening() {
        replying = true; defer { replying = false }
        listening = true
        interacted()
        if mode == .sleeping { wake(Tr.s("pet.listening")) }
        else if mode == .walking || mode == .rolling { setMode(.idle, duration: 3) }
    }

    /// 聊天框关了：接着自己玩（从现在起重新算多久没理它）
    package func stopListening() {
        listening = false
        lastInteract = t
    }

    /// 用户和桌宠有互动：重新计时；如果躲着就出来
    package func interacted() {
        lastInteract = t
        if mode == .walking && goal == .dock { setMode(.idle, duration: 1) }
        if mode == .docked { undock() }
    }

    package func celebrate() {
        interacted()
        setMode(.happy, duration: 2.4)
        emit(.burst("💗", count: 4, size: 22, rise: 60))
    }

    package func toggleSleep() {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        interacted()
        // 还在空中（刚放上桌面、被甩出去）：不能在半空睡着，记下来，落稳了再睡；再按一次就算了
        if mode == .falling || mode == .dragging {
            sleepAfterLanding.toggle()
            if sleepAfterLanding { say(Tr.s("pet.sleepAfterLanding"), 1.6) }
            return
        }
        if mode == .sleeping { wake(Tr.s("pet.wokenByMenu")) } else { sleep(manual: true) }
    }

    package func toggleHide() {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        if isHidden { interacted(); say(Tr.s("pet.comeOut")) } else { goDock() }
    }

    /// 召回到屏幕中间（身体由外面直接放过去，这里只管状态）
    package func recall() {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        lastInteract = t
        manualSleep = false
        setMode(.falling)
        say(Tr.s("pet.recalled"))
    }

    package func petted() {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        interacted()
        stats.timesPetted += 1
        stats.affection = min(100, stats.affection + 2 * personality.affectionScale)
        if mode == .sleeping {
            if manualSleep { say(Tr.s("pet.pettedManualSleep")); return }
            wake(Tr.s("pet.pettedAwake"))
        }
        if fetch != nil && mode == .walking {
            // 正在取快递：开心一下，脚不停
            emit(.burst("💗", count: 2, size: 20, rise: 55))
            say(fetch?.returning == true ? Tr.s("pet.fetchReturning") : Tr.s("pet.fetchGoing"), 1.4)
            return
        }
        setMode(.happy, duration: 2.2)
        emit(.burst("💗", count: 3, size: 22, rise: 60))
        say(pick(personality.petLines))
    }

    package func foodSpawned() {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        interacted()
        if mode == .sleeping { wake(Tr.s("pet.foodWakes")) } else { say(Tr.s("pet.foodSpotted")) }
    }

    /// 吃到一份食物（自己走过去吃的，或者被直接喂到嘴边）
    package func ate(handFed: Bool, beat rival: String? = nil) {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        if handFed { manualSleep = false }
        racing = false
        let wasHungry = hunger < 25
        hunger = min(100, hunger + 35)
        stats.foodsEaten += 1
        stats.affection = min(100, stats.affection + (handFed ? 3 : 1) * personality.affectionScale)
        setMode(.eating, duration: 1.8)
        emit(.squash(-1.5))
        emit(.burst("✨", count: 3, size: 16, rise: 40))
        if let rival, !handFed { say(pick(personality.winLines(rival)), 1.5) }
        else if wasHungry { say(Tr.s("pet.ateStarving")) }
        else if hunger >= 99 { say(Tr.s("pet.ateFull")) }
        else { say(pick((handFed ? Tr.list("pet.handFed") : []) + personality.eatLines)) }
    }

    /// 有文件拖到它身上（on）/ 拖走了（off）
    package func fileHover(_ on: Bool) {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        if on {
            interacted()
            if mode != .dragging && mode != .excited {
                setMode(.excited)
                say(Tr.s("pet.fileHover"), 5)
            }
        } else if mode == .excited {
            setMode(.idle, duration: 1.5)
            emit(.hideBubble)
        }
    }

    /// 吃掉了 n 个文件（已经移到废纸篓）；n == 0 表示一个都没吃成
    package func ateFiles(_ n: Int) {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        if n > 0 {
            setMode(.eating, duration: 2.0)
            emit(.squash(-2))
            hunger = min(100, hunger + Double(5 * n))
            stats.filesEaten += n
            emit(.burst("📄", count: min(n, 4), size: 18, rise: 40))
            say(Tr.s("pet.ateFiles", ["个数": "\(n)"]), 4)
        } else {
            setMode(.idle, duration: 1.5)
            say(Tr.s("pet.cannotEat"))
        }
    }

    // MARK: 同伴

    /// 碰到同伴：先停下来，delay 秒后挥手打招呼（reply = 回应对方的招呼）。
    /// 正忙着（吃、睡、被拎着、躲着、去吃东西、去挨着睡……）就不理。返回是否会打招呼
    @discardableResult
    package func meet(_ name: String, delay: Double = 0, reply: Bool = false) -> Bool {
        // 举着会议牌子赶去屏幕中间：不停下来打招呼
        guard Self.canMeet(mode: mode, goal: goal), greetAt == nil, !holdingSign, activity == nil, fetch == nil else { return false }
        greetName = name; greetReply = reply
        greetAt = t + delay
        setMode(.idle, duration: delay + 1.8)
        return true
    }

    /// 什么状态下有空和同伴打招呼：站着、坐着、随便走走
    package static func canMeet(mode: PetMode, goal: WalkGoal) -> Bool {
        switch mode {
        case .idle, .sitting: return true
        case .walking: if case .wander = goal { return true } else { return false }
        default: return false
        }
    }

    /// 它要去吃的那份被同伴吃掉了（handFed = 是你喂给同伴的）。
    /// 挤在吃的那只身上（eaterX 离 feetX 很近）就先退开一步，退到了再嘟囔
    package func lostFood(to name: String, handFed: Bool, feetX: CGFloat = 0, eaterX: CGFloat? = nil) {
        guard mode == .walking && goal == .food else { return }
        racing = false
        emit(.squash(-1.2))
        emit(.burst(handFed ? "😤" : "💢", count: 1, size: 20, rise: 40))
        let line = handFed ? pick(Tr.list("pet.unfair", ["名字": name])) : pick(personality.lostFoodLines(name))
        if let ex = eaterX, abs(ex - feetX) < 90 {
            goal = .wander(feetX + (feetX < ex ? -1 : 1) * Self.backOff)
            setMode(.walking)
            pendingSay = (t + 2.5, line)       // 退开了就说（最多等 2.5 秒）
        } else {
            setMode(.idle, duration: 1.5)
            say(line)
        }
    }

    /// 抢输了退开多远
    package static let backOff: CGFloat = 110

    private func wave() {
        setMode(.happy, duration: 1.6)
        emit(.burst("👋", count: 1, size: 22, rise: 40))
        say(greetReply ? pick(personality.replyLines) : pick(personality.greetLines(greetName)), 2.2)
    }

    private func goSnuggle(_ x: CGFloat) {
        goal = .snuggle(x)
        setMode(.walking)
    }

    // MARK: 拖拽

    package func beginDrag() {
        wasSleeping = mode == .sleeping
        wasDocked = mode == .docked
        lastInteract = t
        setMode(.dragging)
    }

    package func released(_ r: ReleaseOutcome) {
        replying = true; defer { replying = false }   // 回应你的操作：免打扰时也说
        switch r {
        case .poke:
            if let h = held {
                // 点一下：文件 → 在访达里显示；牌子 → 知道啦
                held = nil
                if case .file(_, let path) = h.prop { emit(.revealFile(path)); say(Tr.s("pet.revealFile"), 1.6) }
                else { say(Tr.s("pet.signSeen"), 1.8); resumeActivity() }
                emit(.hop(300)); setMode(.falling)
            } else if wasDocked {
                // 点一下躲着的它：自己从边上滑出来
                undock()
                setMode(.idle, duration: 2)
                say(pick(Tr.list("pet.pokedDocked")))
            } else if wasSleeping {
                wake(Tr.s("pet.pokedAsleep"))
                emit(.hop(300))
                setMode(.falling)
            } else {
                emit(.hop(420))
                setMode(.falling)
                emit(.squash(-2.5))
                say(pick(personality.pokeLines))
            }
        case .dockedAtEdge:
            setMode(.docked)
            say(pick(Tr.list("pet.docked")), 1.8)
        case .flung:
            setMode(.falling)
            say(pick(Tr.list("pet.flung")), 1.5)
        case .thrown(let speed):
            setMode(.falling)
            if speed > 1400 { say(pick(Tr.list("pet.thrown"))) }
        }
    }

    // MARK: 身体的反馈

    package func handle(_ e: BodyEvent) {
        switch e {
        case .landed(let impact, let settled):
            if impact > 1700 { replying = true; say(pick(Self.ouchLines)); replying = false }
            if settled {
                if sleepAfterLanding { sleepAfterLanding = false; sleep(manual: true) }
                else { setMode(.idle, duration: rand(1...2.5)) }
            }
        case .arrived:
            if fetch != nil && mode == .walking {
                fetchStep(arrived: true)
            } else if mode == .walking, case .snuggle = goal {
                // 走到同伴旁边了：挨着睡。你在的时候只是打个盹
                sleep(manual: false, line: pick(personality.snuggleLines))
                snuggling = true
                emit(.burst("💞", count: 2, size: 18, rise: 45))
                if !userAway { napUntil = t + rand(20...40) }
            } else {
                setMode(.idle, duration: rand(1.5...4))
            }
        case .reachedFood:
            break   // 由外面把食物拿走后调用 ate(handFed:)
        case .docked:
            setMode(.docked)
        case .lostGround:
            setMode(.falling)
        }
    }

    // MARK: 自测用

    /// 直接切到某个动作（自测里摆姿势、让它走到某处用）
    package func force(_ m: PetMode, duration: Double = 5, goal: WalkGoal? = nil) {
        if let goal { self.goal = goal }
        lastInteract = t
        setMode(m, duration: duration)
    }

    // MARK: 内部

    private func setMode(_ m: PetMode, duration: Double = 0) {
        if m != mode { variant = Int(variantRng.next() % 2) }   // 单独的随机数，不打乱主随机序列（测试结果不变）
        if m != .sleeping { snuggling = false }
        mode = m; modeTime = 0; modeDuration = duration
    }

    private var recent = FreeChoices()

    private func decideNext(_ i: BrainInput) {
        let p = personality
        // 旁边有同伴在睡觉：按性格去挨着它睡
        if let s = i.sleepSpot, rand() < p.snuggleChance {
            goSnuggle(s)
            if rand() < 0.4 { say(pick(Tr.list("pet.snuggleGo")), 1.6) }
            return
        }
        let r = rand()
        if r < p.wanderChance {
            if i.span == nil, let target = i.jumpTarget, rand() < p.climbChance {
                // 旁边有个窗口，跳上去玩
                emit(.jump(to: target))
                setMode(.falling)
                if rand() < 0.4 { say(pick(Tr.list("pet.climb")), 1.4) }
                return
            }
            performFreeChoice(rand() < p.rollChance ? .rolling : .walking, input: i)
        } else if r < p.wanderChance + p.napChance {
            sleep(manual: false, line: Tr.s("pet.napStart"))
            napUntil = t + rand(15...30)
        } else {
            let q = rand()
            let choice: PetMode
            if q < p.sitChance { choice = .sitting }
            else if q < p.sitChance + p.lieChance { choice = .lying }
            else if q < p.sitChance + p.lieChance + p.stretchChance { choice = .stretching }
            else { choice = .idle }
            performFreeChoice(choice, input: i)
            if r > 1 - p.chatChance { say(pick(p.idleLines)) }
        }
    }

    private func performFreeChoice(_ choice: PetMode, input i: BrainInput) {
        let p = personality
        let action = recent.accept(choice, at: t)
        switch action {
        case .walking, .rolling:
            let rolling = action == .rolling
            goal = .wander(wanderTarget(i, distance: rolling ? 140...300 : 60...380, stayOnSpan: rolling))
            setMode(rolling ? .rolling : .walking)
        case .sitting: setMode(.sitting, duration: rand(p.restRange))
        case .lying: setMode(.lying, duration: rand(p.restRange) * 1.3)
        case .stretching: stretch()
        default: setMode(.idle, duration: rand(p.idleRange))
        }
    }

    /// 随便走走 / 滚一滚的目的地。站在窗口顶上时一般只在这条边上走，偶尔走过头掉下去
    private func wanderTarget(_ i: BrainInput, distance: ClosedRange<Double>, stayOnSpan: Bool) -> CGFloat {
        let d = CGFloat(rand(distance)) * (rand() < 0.5 ? -1 : 1)
        var lo = i.area.minX + 60, hi = i.area.maxX - 60
        if let s = i.span, stayOnSpan || rand() > 0.15 {
            lo = max(lo, s.lowerBound + 24); hi = min(hi, s.upperBound - 24)
            if lo > hi { return i.feetX }
        }
        var x = i.feetX + d
        if x < lo || x > hi { x = i.feetX - d }      // 往这边走不了就往另一边
        return min(max(x, lo), hi)
    }

    /// 坐够了 / 躺够了：起来，躺久了伸个懒腰
    private func getUp() {
        if mode == .lying && rand() < 0.6 && recent.canStretch(at: t) {
            _ = recent.accept(.stretching, at: t)
            stretch()
        } else { setMode(.idle, duration: rand(1...2.5)) }
    }

    private func stretchNow() { setMode(.stretching, duration: Self.stretchLength) }

    private func stretch() {
        setMode(.stretching, duration: Self.stretchLength)
        if rand() < 0.3 { say(pick(Tr.list("pet.stretch")), 1.6) }
    }

    private func goToFood() {
        goal = .food
        setMode(.walking)
    }

    private func goDock() {
        guard mode != .dragging && mode != .falling else { return }
        manualSleep = false
        goal = .dock
        setMode(.walking)
        emit(.chooseDockSide)
    }

    private func undock() {
        emit(.undock)
        if mode == .docked { setMode(.idle, duration: 1.5) }
    }

    private func sleep(manual: Bool, line: String = Tr.s("pet.goodnight")) {
        manualSleep = manual
        napUntil = nil
        setMode(.sleeping)
        nextZ = t + 0.5
        say(line, 2)
    }

    private func wake(_ line: String) {
        manualSleep = false
        napUntil = nil
        setMode(.stretching, duration: Self.stretchLength)   // 睡醒先伸个懒腰
        emit(.squash(-1.5))
        say(line)
    }

    /// 免打扰时只回应你的操作（replying），自己不主动说话
    private func say(_ s: String, _ duration: Double = 2.8) {
        if quiet && !replying { return }
        emit(.say(s, duration: duration))
    }

    private func emit(_ e: PetEffect) { outbox.append(e) }
    private func rand() -> Double { Double.random(in: 0..<1, using: &rng) }
    private func rand(_ r: ClosedRange<Double>) -> Double { Double.random(in: r, using: &rng) }
    private func pick(_ a: [String]) -> String { a.randomElement(using: &rng)! }
}

// MARK: - 摸头检测

/// 鼠标在头上来回滑动 = 摸头。来回换方向比一直往一个方向划更容易触发
package struct RubDetector {
    private var rub: CGFloat = 0, dir: CGFloat = 0, last = CGPoint.zero

    package init() {}

    /// onHead：鼠标在头上、没按键、没在拖。返回 true = 刚完成一次摸头
    package mutating func update(mouse m: CGPoint, onHead: Bool, dt: Double) -> Bool {
        if onHead {
            let dx = m.x - last.x
            if abs(dx) > 0.5 {
                rub += abs(dx)
                let d: CGFloat = dx > 0 ? 1 : -1
                if d != dir { rub += 12; dir = d }
            }
        }
        rub = max(0, rub - 110 * CGFloat(dt))
        last = m
        if rub > 280 { rub = 0; return true }
        return false
    }
}

/// 只记录自主选中的动作。指令、食物、休息提醒和物理事件都不经过此处。
struct FreeChoices {
    private var last: PetMode?
    private var repeats = 0
    private var time = -Double.infinity
    private var lastRoll = -Double.infinity
    private var lastStretch = -Double.infinity

    func canStretch(at now: Double) -> Bool { now - lastStretch >= 24 }

    mutating func accept(_ proposed: PetMode, at now: Double) -> PetMode {
        let previous = now - time < 18 ? last : nil
        var result = proposed
        if proposed == .rolling && now - lastRoll < 24 { result = .walking }
        if proposed == .stretching && !canStretch(at: now) { result = .idle }
        if previous == result {
            switch result {
            case .walking where repeats >= 2: result = .idle
            case .idle where repeats >= 2: result = .sitting
            case .sitting, .lying: result = .idle
            default: break
            }
        }
        repeats = previous == result ? repeats + 1 : 1
        last = result
        time = now
        if result == .rolling { lastRoll = now }
        if result == .stretching { lastStretch = now }
        return result
    }
}
