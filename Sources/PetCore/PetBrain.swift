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
    case burst(String, count: Int, size: Double, rise: Double)   // 冒出一串 emoji 粒子
    case squash(Double)          // 给挤压弹簧一个冲量（负数 = 压扁）
    case hop(Double)             // 原地往上蹦，参数是竖直初速度
    case jump(to: CGPoint)       // 跳到某个地方（窗口顶上），身体自己算抛物线
    case undock                  // 从边上滑出来
    case chooseDockSide          // 选躲哪一边（要看有几块屏幕，交给外面决定）
    case hideBubble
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

    package static let idleLines = ["今天也要加油鸭", "你在干嘛呀", "陪我玩~", "(发呆)", "好无聊…", "摸摸我的头嘛"]
    package static let petLines = ["嘿嘿~", "好舒服", "再摸摸!", "(蹭蹭)", "喜欢你~"]
    package static let pokeLines = ["干嘛~", "嗯?", "戳我做什么", "哼!", "别闹~"]
    package static let eatLines = ["好吃!", "嗷呜~", "还有吗?", "幸福~"]
    package static let hungryLines = ["好饿…", "肚子咕咕叫", "想吃饭团…", "喂我嘛"]
    package static let ouchLines = ["哎哟!", "好痛…", "摔死我了"]
    package static let nagLines = ["都几点了，快去睡觉!", "熬夜会变秃哦…", "我都困了你还不睡"]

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
        return (food ? (racing ? 125 : 95) : (hunger < 20 ? 35 : 58)) * CGFloat(personality.walkScale)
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
        if i.mouseOverPet && mode != .docked { lastInteract = t }   // 鼠标停在它身上也算在陪它玩

        // 抢食物：刚发现有同伴和它抢同一份，喊一声
        let wasRacing = racing
        racing = i.racing && mode == .walking && goal == .food
        if racing && !wasRacing && rand() < 0.5 { say(pick(personality.raceLines), 1.4) }

        if let p = pendingSay, t >= p.at || mode != .walking {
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
            if goal == .food {
                if !i.foodAvailable { setMode(.idle, duration: 1) }   // 食物被拿走了
            } else if i.foodAvailable {
                goToFood()
            } else if case .snuggle = goal {
                // 同伴醒了（或者旁边被占了）就不去了；还睡着就跟着它的位置走
                if let s = i.sleepSpot { goal = .snuggle(s) } else { setMode(.idle, duration: 1) }
            }

        case .idle, .sitting, .lying:
            if i.foodAvailable { goToFood() }
            else if greetAt != nil { break }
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
            if i.foodAvailable { goToFood() }

        case .docked:
            if i.mouseNearPet && !mouseWasNear && rand() < 0.35 {
                say(pick(["叫我吗?", "嘿嘿", "被你发现了", "(偷看)"]), 1.8)
            }
            mouseWasNear = i.mouseNearPet
            if t > nextPeek { peekUntil = t + 1.6; nextPeek = t + rand(35...70) }   // 偶尔自己偷看一眼
            wantsReveal = i.mouseNearPet || t < peekUntil
            if i.foodAvailable { undock(); goToFood() }

        case .sleeping:
            if t > nextZ { nextZ = t + 1.4; emit(.burst("💤", count: 1, size: 18, rise: 50)) }
            if let n = napUntil, t > n { napUntil = nil; wake("睡饱啦~") }

        case .eating, .happy:
            if modeTime > modeDuration { setMode(.idle, duration: rand(1...3)) }

        case .dragging, .falling, .excited:
            break
        }

        // 深夜催睡觉 / 饿了要吃的
        if mode == .idle || mode == .sitting || mode == .lying {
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
            if mode == .sleeping && !manualSleep { wake("你回来啦!") }
        case .lateNight:
            pendingNag = true        // 等它闲下来再说，不打断正在做的事
        }
    }

    // MARK: 用户操作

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
        interacted()
        // 还在空中（刚放上桌面、被甩出去）：不能在半空睡着，记下来，落稳了再睡；再按一次就算了
        if mode == .falling || mode == .dragging {
            sleepAfterLanding.toggle()
            if sleepAfterLanding { say("等我落地就睡…", 1.6) }
            return
        }
        if mode == .sleeping { wake("醒啦!") } else { sleep(manual: true) }
    }

    package func toggleHide() {
        if isHidden { interacted(); say("出来玩啦!") } else { goDock() }
    }

    /// 召回到屏幕中间（身体由外面直接放过去，这里只管状态）
    package func recall() {
        lastInteract = t
        manualSleep = false
        setMode(.falling)
        say("我回来啦!")
    }

    package func petted() {
        interacted()
        stats.timesPetted += 1
        stats.affection = min(100, stats.affection + 2 * personality.affectionScale)
        if mode == .sleeping {
            if manualSleep { say("唔…再睡五分钟"); return }
            wake("嘿嘿 被摸醒了")
        }
        setMode(.happy, duration: 2.2)
        emit(.burst("💗", count: 3, size: 22, rise: 60))
        say(pick(personality.petLines))
    }

    package func foodSpawned() {
        interacted()
        if mode == .sleeping { wake("闻到香味了!") } else { say("哇! 有吃的!") }
    }

    /// 吃到一份食物（自己走过去吃的，或者被直接喂到嘴边）
    package func ate(handFed: Bool, beat rival: String? = nil) {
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
        else if wasHungry { say("终于有饭吃了 T_T") }
        else if hunger >= 99 { say("撑…撑不下了") }
        else { say(pick((handFed ? ["啊~ 张嘴", "你喂的最好吃!"] : []) + personality.eatLines)) }
    }

    /// 有文件拖到它身上（on）/ 拖走了（off）
    package func fileHover(_ on: Bool) {
        if on {
            interacted()
            if mode != .dragging && mode != .excited {
                setMode(.excited)
                say("这是给我吃的吗?", 5)
            }
        } else if mode == .excited {
            setMode(.idle, duration: 1.5)
            emit(.hideBubble)
        }
    }

    /// 吃掉了 n 个文件（已经移到废纸篓）；n == 0 表示一个都没吃成
    package func ateFiles(_ n: Int) {
        if n > 0 {
            setMode(.eating, duration: 2.0)
            emit(.squash(-2))
            hunger = min(100, hunger + Double(5 * n))
            stats.filesEaten += n
            emit(.burst("📄", count: min(n, 4), size: 18, rise: 40))
            say("嗝~ 吃掉了 \(n) 个文件\n(废纸篓里还能找回)", 4)
        } else {
            setMode(.idle, duration: 1.5)
            say("这个…咬不动")
        }
    }

    // MARK: 同伴

    /// 碰到同伴：先停下来，delay 秒后挥手打招呼（reply = 回应对方的招呼）。
    /// 正忙着（吃、睡、被拎着、躲着、去吃东西、去挨着睡……）就不理。返回是否会打招呼
    @discardableResult
    package func meet(_ name: String, delay: Double = 0, reply: Bool = false) -> Bool {
        guard Self.canMeet(mode: mode, goal: goal), greetAt == nil else { return false }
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
        let line = handFed ? pick(["偏心!", "我也要!", "怎么只喂\(name)…"]) : pick(personality.lostFoodLines(name))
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
        switch r {
        case .poke:
            if wasDocked {
                // 点一下躲着的它：自己从边上滑出来
                undock()
                setMode(.idle, duration: 2)
                say(pick(["被发现了!", "嘿嘿 出来啦", "找我玩吗?"]))
            } else if wasSleeping {
                wake("被你吵醒了…")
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
            say(pick(["藏好啦", "贴住了!", "我在这儿~"]), 1.8)
        case .flung:
            setMode(.falling)
            say(pick(["咻——", "飞喽~", "去墙上待着!"]), 1.5)
        case .thrown(let speed):
            setMode(.falling)
            if speed > 1400 { say(pick(["哇啊啊——", "救命!", "飞起来啦!"])) }
        }
    }

    // MARK: 身体的反馈

    package func handle(_ e: BodyEvent) {
        switch e {
        case .landed(let impact, let settled):
            if impact > 1700 { say(pick(Self.ouchLines)) }
            if settled {
                if sleepAfterLanding { sleepAfterLanding = false; sleep(manual: true) }
                else { setMode(.idle, duration: rand(1...2.5)) }
            }
        case .arrived:
            if mode == .walking, case .snuggle = goal {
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

    private func decideNext(_ i: BrainInput) {
        let p = personality
        // 旁边有同伴在睡觉：按性格去挨着它睡
        if let s = i.sleepSpot, rand() < p.snuggleChance {
            goSnuggle(s)
            if rand() < 0.4 { say(pick(["我也困了…", "等等我~", "一起睡嘛"]), 1.6) }
            return
        }
        let r = rand()
        if r < p.wanderChance {
            if i.span == nil, let target = i.jumpTarget, rand() < p.climbChance {
                // 旁边有个窗口，跳上去玩
                emit(.jump(to: target))
                setMode(.falling)
                if rand() < 0.4 { say(pick(["嘿咻!", "上去看看~", "跳!"]), 1.4) }
                return
            }
            let rolling = rand() < p.rollChance
            goal = .wander(wanderTarget(i, distance: rolling ? 140...300 : 60...380, stayOnSpan: rolling))
            setMode(rolling ? .rolling : .walking)
        } else if r < p.wanderChance + p.napChance {
            // 慵懒的：发着呆就睡着了，过一会儿自己醒
            sleep(manual: false, line: "打个盹…")
            napUntil = t + rand(15...30)
        } else {
            let q = rand()
            if q < p.sitChance {
                setMode(.sitting, duration: rand(p.restRange))
            } else if q < p.sitChance + p.lieChance {
                setMode(.lying, duration: rand(p.restRange) * 1.3)
            } else if q < p.sitChance + p.lieChance + p.stretchChance {
                stretch()
            } else {
                setMode(.idle, duration: rand(p.idleRange))
            }
            if r > 1 - p.chatChance { say(pick(p.idleLines)) }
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
        if mode == .lying && rand() < 0.6 { stretch() } else { setMode(.idle, duration: rand(1...2.5)) }
    }

    private func stretch() {
        setMode(.stretching, duration: Self.stretchLength)
        if rand() < 0.3 { say(pick(["哈~欠", "伸个懒腰~", "嗯——"]), 1.6) }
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

    private func sleep(manual: Bool, line: String = "晚安… zzZ") {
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

    private func say(_ s: String, _ duration: Double = 2.8) { emit(.say(s, duration: duration)) }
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
