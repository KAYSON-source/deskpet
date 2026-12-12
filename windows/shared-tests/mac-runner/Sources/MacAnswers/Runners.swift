import CoreGraphics
import Foundation

// 照着题目文件一步步做，把结果写到答题纸上。Windows 那边 windows/tests/Tufty.Core.Tests/Shared/Runners.cs 一行一行对应

enum Runners {
    typealias J = [String: Any]

    static func run(_ area: String, _ cases: [J]) -> String {
        let sheet = Sheet()
        for c in cases {
            let name = c["name"] as! String
            FileHandle.standardError.write(Data("  \(area) · \(name)\n".utf8))
            sheet.caseName(name)
            switch area {
            case "brain": brain(c, sheet)
            case "dispatch": dispatch(c, sheet)
            case "pomodoro": pomodoro(c, sheet)
            case "text": text(c, sheet)
            default: fatalError("不认识的题目：\(area)")
            }
        }
        return sheet.text
    }

    // MARK: - 大脑

    static func brain(_ c: J, _ o: Sheet) {
        let b = PetBrain(rng: PetRandom(seed: (c["seed"] as! NSNumber).uint64Value))
        let setup = c["setup"] as? J
        if let p = Answer.s(setup, "personality") { b.personality = Answer.personality(p) }
        if Answer.has(setup, "autoHide") { b.autoHide = Answer.b(setup, "autoHide") }
        if Answer.has(setup, "hunger") { b.hunger = Answer.d(setup, "hunger") }
        if let book = setup?["lineBook"] as? J { b.lineBook = Answer.readBook(book) }
        if Answer.has(setup, "bookDetails") { b.bookDetails = Answer.b(setup, "bookDetails") }

        for (index, item) in Answer.a(c, "steps").enumerated() {
            let step = item as! J
            let what = Answer.s(step, "do")!
            o.line("> \(index) \(what)")
            switch what {
            case "start": b.start()
            case "run", "tick": frames(b, step, o, fakeBody: what == "run")
            case "interacted": b.interacted()
            case "celebrate": b.celebrate()
            case "toggleSleep": b.toggleSleep()
            case "toggleHide": b.toggleHide()
            case "recall": b.recall()
            case "petted": b.petted()
            case "foodSpawned": b.foodSpawned()
            case "ate": b.ate(handFed: Answer.b(step, "handFed"), beat: Answer.s(step, "beat"))
            case "fileHover": b.fileHover(Answer.b(step, "on"))
            case "ateFiles": b.ateFiles(Answer.i(step, "n"))
            case "meet":
                let met = b.meet(Answer.s(step, "name")!, delay: Answer.d(step, "delay"), reply: Answer.b(step, "reply"))
                o.line("  -> " + Answer.bool(met))
            case "lostFood":
                b.lostFood(to: Answer.s(step, "name")!, handFed: Answer.b(step, "handFed"),
                           feetX: CGFloat(Answer.d(step, "feetX")),
                           eaterX: Answer.has(step, "eaterX") ? CGFloat(Answer.d(step, "eaterX")) : nil)
            case "beginDrag": b.beginDrag()
            case "released":
                let r: ReleaseOutcome
                switch Answer.s(step, "outcome")! {
                case "poke": r = .poke
                case "dockedAtEdge": r = .dockedAtEdge
                case "flung": r = .flung
                default: r = .thrown(speed: Answer.d(step, "speed"))
                }
                b.released(r)
            case "handle":
                let e: BodyEvent
                switch Answer.s(step, "event")! {
                case "landed": e = .landed(impact: Answer.d(step, "impact"), settled: Answer.b(step, "settled"))
                case "arrived": e = .arrived
                case "reachedFood": e = .reachedFood
                case "docked": e = .docked
                default: e = .lostGround
                }
                b.handle(e)
            case "force":
                var goal: WalkGoal?
                if let g = step["goal"] as? J {
                    switch Answer.s(g, "kind")! {
                    case "wander": goal = .wander(CGFloat(Answer.d(g, "x")))
                    case "food": goal = .food
                    case "dock": goal = .dock
                    default: goal = .snuggle(CGFloat(Answer.d(g, "x")))
                    }
                }
                b.force(Answer.petMode(Answer.s(step, "mode")!), duration: Answer.d(step, "duration"), goal: goal)
            case "react":
                switch Answer.s(step, "event")! {
                case "userAway": b.react(to: .userAway)
                case "userBack": b.react(to: .userBack)
                default: b.react(to: .lateNight)
                }
            case "perform": b.perform(Answer.readHappening(step["happening"] as! J), cue: Answer.readCue(step["cue"] as? J))
            case "forget": b.forget(PetLink(rawValue: Answer.s(step, "link")!)!)
            case "startListening": b.startListening()
            case "stopListening": b.stopListening()
            case "set":
                if Answer.has(step, "quiet") { b.quiet = Answer.b(step, "quiet") }
                if Answer.has(step, "hunger") { b.hunger = Answer.d(step, "hunger") }
                if Answer.has(step, "affection") { b.stats.affection = Answer.d(step, "affection") }
                if let q = Answer.s(step, "personality") { b.personality = Answer.personality(q) }
                if Answer.has(step, "hungerNagInterval") { b.hungerNagInterval = Answer.d(step, "hungerNagInterval") }
                if Answer.has(step, "autoHide") { b.autoHide = Answer.b(step, "autoHide") }
            default: fatalError("不认识的操作：\(what)")
            }
            for e in b.drain() { o.line("  " + Answer.effect(e)) }
            o.line("  = " + state(b))
        }
    }

    /// 一帧一帧地跑。run = 用「瞬移的假身体」（掉下来立刻落稳、随便走走立刻到达，和 Mac 测试里的 run 一样）；tick = 只跑大脑
    static func frames(_ b: PetBrain, _ step: J, _ o: Sheet, fakeBody: Bool) {
        let i = input(step["input"] as? J)
        let auto: Set<String> = !fakeBody ? [] : (step["auto"] as? [Any]).map { Set($0.map { $0 as! String }) } ?? ["land", "arrive"]
        var last = mode(b)
        let end = b.t + Answer.d(step, "seconds")
        while b.t < end {
            b.tick(i)
            if auto.contains("land") && b.mode == .falling { b.handle(.landed(impact: 0, settled: true)) }
            if auto.contains("arrive"), b.mode == .walking || b.mode == .rolling, case .wander = b.goal { b.handle(.arrived) }
            if auto.contains("food") && b.mode == .walking && b.goal == .food { b.handle(.reachedFood) }
            if auto.contains("dock") && b.mode == .walking && b.goal == .dock { b.handle(.docked) }
            if auto.contains("snuggle"), b.mode == .walking, case .snuggle = b.goal { b.handle(.arrived) }
            if auto.contains("fetch") && b.mode == .walking && b.isFetching { b.handle(.arrived) }
            for e in b.drain() { o.line("  @\(Answer.num(b.t)) \(Answer.effect(e))") }
            let now = mode(b)
            if now != last { o.line("  @\(Answer.num(b.t)) \(now)"); last = now }
        }
    }

    static func mode(_ b: PetBrain) -> String { "\(Answer.mode(b.mode)) \(Answer.goal(b.goal))" }

    static func input(_ i: J?) -> BrainInput {
        let area = Answer.doubles(i?["area"] ?? [Any]())
        let span = Answer.doubles(i?["span"] ?? [Any]())
        let jump = Answer.doubles(i?["jump"] ?? [Any]())
        return BrainInput(
            dt: Answer.has(i, "dt") ? Answer.d(i, "dt") : 1.0 / 60,
            feetX: Answer.has(i, "feetX") ? CGFloat(Answer.d(i, "feetX")) : 700,
            area: area.count == 4 ? CGRect(x: area[0], y: area[1], width: area[2], height: area[3])
                                  : CGRect(x: 0, y: 0, width: 1440, height: 875),
            foodAvailable: Answer.b(i, "food"),
            mouseOverPet: Answer.b(i, "mouseOver"),
            mouseNearPet: Answer.b(i, "mouseNear"),
            span: span.count == 2 ? CGFloat(span[0])...CGFloat(span[1]) : nil,
            jumpTarget: jump.count == 2 ? CGPoint(x: jump[0], y: jump[1]) : nil,
            sleepSpot: Answer.has(i, "sleepSpot") ? CGFloat(Answer.d(i, "sleepSpot")) : nil,
            racing: Answer.b(i, "racing"),
            waitForBuddy: Answer.b(i, "waitForBuddy"))
    }

    static func state(_ b: PetBrain) -> String {
        let n = Answer.num as (Double) -> String, f = Answer.bool
        var s = "t=\(n(b.t)) mode=\(mode(b)) mt=\(n(b.modeTime)) dur=\(n(b.modeDuration)) hunger=\(n(b.hunger)) "
        s += "affection=\(n(b.stats.affection)) petted=\(b.stats.timesPetted) foods=\(b.stats.foodsEaten) files=\(b.stats.filesEaten) "
        s += "hidden=\(f(b.isHidden)) prop=\(Answer.prop(b.prop)) activity=\(b.activity.map { "\($0)" } ?? "nil") "
        s += "hot=\(f(b.hot)) lowPower=\(f(b.lowPower)) quiet=\(f(b.quiet)) away=\(f(b.userAway)) racing=\(f(b.racing)) "
        s += "snuggling=\(f(b.snuggling)) manualSleep=\(f(b.manualSleep)) sleepAfterLanding=\(f(b.sleepAfterLanding)) "
        s += "nap=\(b.napUntil.map(n) ?? "nil") reveal=\(f(b.wantsReveal)) listening=\(f(b.listening)) "
        s += "fetching=\(f(b.isFetching)) speed=\(Answer.num(b.walkSpeed)) hideAfter=\(n(b.autoHideAfter))"
        return s
    }

    // MARK: - 派谁去

    static func dispatch(_ c: J, _ o: Sheet) {
        var d = Dispatcher()
        for item in Answer.a(c, "steps") {
            let step = item as! J
            if Answer.s(step, "do") == "reset" { d.reset(); o.line("> reset"); continue }
            let pets = Answer.a(step, "pets").map { item -> Dispatcher.Pet in
                let p = item as! J
                return Dispatcher.Pet(id: Answer.i(p, "id"), x: CGFloat(Answer.d(p, "x")), free: Answer.b(p, "free"),
                                      awake: Answer.b(p, "awake"))
            }
            let h = Answer.readHappening(step["happening"] as! J)
            let plan = d.plan(h, pets: pets, mouseX: Answer.has(step, "mouseX") ? CGFloat(Answer.d(step, "mouseX")) : nil,
                              now: Answer.d(step, "now"), quiet: Answer.b(step, "quiet"),
                              frequency: ReminderFrequency(rawValue: Answer.s(step, "frequency")!)!, seed: Answer.i(step, "seed"))
            o.line("> plan \(Answer.happening(h)) @\(Answer.num(Answer.d(step, "now")))")
            if plan.isEmpty { o.line("  (nobody)") }
            for p in plan {
                o.line("  id=\(p.id) delay=\(Answer.num(p.delay)) cue=\(p.cue.index),\(p.cue.seed),\(Answer.bool(p.cue.quiet))")
            }
        }
    }

    // MARK: - 番茄钟

    /// 题目里的时间：从 2027-01-15 08:00 UTC（Unix 1800000000）起多少秒
    static func at(_ s: Double) -> Date { Date(timeIntervalSince1970: 1_800_000_000 + s) }

    static func pomodoro(_ c: J, _ o: Sheet) {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(identifier: Answer.s(c, "zone")!)!
        let len = Answer.doubles(c["lengths"]!)
        var p = Pomodoro(lengths: .init(focus: len[0], shortBreak: len[1], longBreak: len[2]))
        for item in Answer.a(c, "steps") {
            let step = item as! J
            let what = Answer.s(step, "do")!
            let now = at(Answer.d(step, "at"))
            let happened: [Happening]
            switch what {
            case "start": happened = p.start(now: now)
            case "pause": happened = p.pause(now: now)
            case "resume": happened = p.resume(now: now)
            case "skip": happened = p.skip(now: now)
            case "stop": happened = p.stop()
            default: happened = p.tick(now: now, calendar: cal)
            }
            o.line("> \(what) @\(Answer.num(Answer.d(step, "at")))")
            o.line("  -> " + (happened.isEmpty ? "-" : happened.map(Answer.happening).joined(separator: ",")))
            let left = p.remaining(now: now)
            o.line("  = phase=\(p.phase.rawValue) round=\(p.round) running=\(Answer.bool(p.isRunning)) paused=\(Answer.bool(p.isPaused)) "
                   + "left=\(Answer.num(left)) clock=\(Pomodoro.clock(left)) done=\(p.doneToday(now: now, calendar: cal))")
        }
    }

    // MARK: - 文字规则

    static func text(_ c: J, _ o: Sheet) {
        for (index, item) in Answer.a(c, "calls").enumerated() {
            o.line("\(index) \(call(item as! J))")
        }
    }

    static func list(_ a: [String]) -> String { a.map { "[" + Answer.str($0) + "]" }.joined() }

    static func call(_ c: J) -> String {
        let fn = Answer.s(c, "fn")!
        let text = Answer.s(c, "text") ?? ""
        switch fn {
        case "chatFallback":
            var rng = PetRandom(seed: UInt64(Answer.i(c, "seed")))
            return Answer.str(ChatFallback.reply(to: Answer.s(c, "message")!, personality: Answer.personality(Answer.s(c, "personality")!),
                                                 using: &rng))
        case "tidy": return Answer.str(VoicePrompt.tidy(text))
        case "chatClean": return Answer.str(ChatLog.clean(text))
        case "lineBookClean":
            return Answer.str(LineBook.clean(text, key: LineKey(rawValue: Answer.s(c, "key")!)!, details: Answer.b(c, "details")))
        case "lineBookParse":
            guard let parsed = LineBook.parse(text, details: Answer.b(c, "details")) else { return "nil" }
            return LineKey.allCases.map(\.rawValue).filter { parsed[$0] != nil }
                .map { $0 + "=" + list(parsed[$0]!) }.joined(separator: "; ")
        case "lineBookPick":
            var values: [LinePlaceholder: String] = [:]
            for (k, v) in (c["values"] as? J) ?? [:] { values[Answer.placeholder(k)] = (v as! String) }
            let book = Answer.readBook(c["lines"] as! J)
            return Answer.str(book.pick(LineKey(rawValue: Answer.s(c, "key")!)!, cue: Answer.readCue(c["cue"] as? J), values: values,
                                        details: Answer.b(c, "details"), avoid: Answer.s(c, "avoid")))
        case "personaApply":
            var rng = PetRandom(seed: UInt64(Answer.i(c, "seed")))
            return Answer.str(PersonaFlavor.apply(Answer.s(c, "line")!, Answer.readPersona(c["persona"] as? J), using: &rng))
        case "personaCanFlavor": return Answer.bool(PersonaFlavor.canFlavor(Answer.s(c, "line")!))
        case "personaSample":
            return Answer.str(PersonaFlavor.sample(Answer.readPersona(c["persona"] as? J),
                                                   personality: Answer.personality(Answer.s(c, "personality")!)))
        case "personaLines": return list(PetPersona.lines(text))
        case "personaCleaned":
            let p = Answer.readPersona(c["persona"] as? J).cleaned()
            return "nick=[\(Answer.str(p.nickname))] phrases=\(list(p.catchphrases)) style=[\(Answer.str(p.style))] "
                + "rel=[\(Answer.str(p.relationship))] examples=\(list(p.examples))"
        case "rub":
            var rub = RubDetector()
            var hits: [Int] = []
            for (i, item) in Answer.a(c, "points").enumerated() {
                let a = item as! [Any]
                let x = (a[0] as! NSNumber).doubleValue, onHead = a[1] as! Bool, dt = (a[2] as! NSNumber).doubleValue
                if rub.update(mouse: CGPoint(x: x, y: 0), onHead: onHead, dt: dt) { hits.append(i) }
            }
            return hits.isEmpty ? "-" : hits.map(String.init).joined(separator: ",")
        case "clock": return Pomodoro.clock(Answer.d(c, "seconds"))
        // 发给模型的提示词（按现在的语言，TUFTY_LANG 定）
        case "promptSystem":
            return Answer.str(VoicePrompt.system(name: Answer.s(c, "name")!, personality: Answer.personality(Answer.s(c, "personality")!),
                                                 persona: Answer.readPersona(c["persona"] as? J)))
        case "promptBook":
            return Answer.str(LineBookPrompt.system(name: Answer.s(c, "name")!, personality: Answer.personality(Answer.s(c, "personality")!),
                                                    persona: Answer.readPersona(c["persona"] as? J)))
        case "promptRequest": return Answer.str(LineBookPrompt.request(details: Answer.b(c, "details")))
        case "promptChat":
            let history = Answer.a(c, "history").map { item -> VoiceTurn in
                let a = item as! [String]
                return VoiceTurn(a[0] == "you" ? .you : .pet, a[1])
            }
            let turns = VoicePrompt.chat(history: history, message: Answer.s(c, "message")!, today: (c["today"] as? [String]) ?? [])
            return turns.map { ($0.who == .you ? "you:" : "pet:") + Answer.str($0.text) }.joined(separator: " | ")
        case "fingerprint":
            return LineBook.fingerprint(name: Answer.s(c, "name")!, personality: Answer.personality(Answer.s(c, "personality")!),
                                        persona: Answer.readPersona(c["persona"] as? J), details: Answer.b(c, "details"))
        case "bookUsable":
            let now = Date(timeIntervalSince1970: 1_800_000_000)
            let book = LineBook(lines: [:], createdAt: now, fingerprint: "x", author: "a", language: Answer.s(c, "language"))
            let made = LineBook(lines: [:], createdAt: now, fingerprint: "x", author: "a")   // 不给语言：记下现在的语言
            return "usable=\(Answer.bool(book.isUsable(now: now))) made=\(made.language ?? "nil")"
        default: fatalError("不认识的规则：\(fn)")
        }
    }
}
