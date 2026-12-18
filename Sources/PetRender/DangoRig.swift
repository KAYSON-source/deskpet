import AppKit
import PetCore

/// 使用现有行为和物理时钟，不给照片表情的 3×3 编码增加新值。
enum DangoExpression {
    static func pick(_ s: RigState, style: PetStyle) -> DangoFace {
        switch s.mode {
        case .sleeping, .rolling: return .asleep
        case .falling: return .surprised
        case .dragging: return s.modeTime < 0.85 ? .surprised : .sad
        case .stretching: return s.stretchAmount > 0.5 ? .laugh : .drowsy
        case .eating: return abs(sin(s.modeTime * 13)) < 0.5 ? .speaking : .chewing
        default: break
        }
        if s.talking && Expression.talk(s.t) == .small { return .speaking }
        switch Expression.blink(s.t + s.blinkSeed) {
        case .closed: return .asleep
        case .half: return .drowsy
        case .open: break
        }
        switch s.mode {
        case .happy:
            if s.modeTime < 0.44 { return .wink }
            return s.modeTime > 1.32 ? .proud : .laugh
        case .excited: return .eager
        case .docked: return s.reveal > 0.5 ? .wink : .curious
        case .lying: return .drowsy
        case .sitting: return .curious
        default:
            if s.awaitingFood { return .eager }
            if s.hungry { return .sad }
            if s.mode == .idle && s.modeTime < 0.55 {
                if style == .paper { return .wink }
                if style == .mochi { return .asleep }
            }
            return .smile
        }
    }
}

/// 根据动作时钟保留离开上一姿势时的幅度，低帧率和快照也能在同一时刻到达终点。
struct DangoMotion {
    struct Pose {
        var sit, rest, sleep, stride, perch: CGFloat
        static let neutral = Pose(sit: 0, rest: 0, sleep: 0, stride: 0, perch: 0)
    }
    private var previous: PetMode?
    private var start = Pose.neutral
    private var current = Pose.neutral

    mutating func sample(_ s: RigState) -> Pose {
        if previous != s.mode {
            start = current
            previous = s.mode
        }
        switch s.mode {
        case .idle, .walking, .sitting, .sleeping, .lying:
            let blend = s.ease(s.mode == .lying ? 0.42 : s.mode == .sitting ? 0.30 : 0.22)
            func mix(_ from: CGFloat, _ to: CGFloat) -> CGFloat { from + (to - from) * blend }
            current = Pose(sit: mix(start.sit, s.mode == .sitting ? 1 : 0),
                           rest: mix(start.rest, s.mode == .lying ? 1 : 0),
                           sleep: mix(start.sleep, s.mode == .sleeping ? 1 : 0),
                           stride: mix(start.stride, s.mode == .walking ? CGFloat(sin(s.walkPhase)) : 0),
                           perch: mix(start.perch, s.mode == .sitting && s.perched ? 1 : 0))
        default:
            current = .neutral
        }
        return current
    }

    /// 闲下来才歪头，双耳轻抖两次。说话、等吃和拿道具时让出动作。
    static func attention(_ s: RigState) -> CGFloat {
        guard s.mode == .idle, !s.hungry, !s.awaitingFood, !s.talking, s.holding == nil else { return 0 }
        let phase = (s.modeTime + (s.variant == 0 ? 0 : 0.65)).truncatingRemainder(dividingBy: 8)
        guard phase > 1.6 && phase < 3.2 else { return 0 }
        let wave = sin((phase - 1.6) * Double.pi / 1.6)
        return CGFloat(wave * wave)
    }
}

/// C 版内置团子。图层沿用 StickerBody 的双层白边，所有关节坐标以脚底为原点。
@MainActor final class DangoRig: PetRig {
    private var motion = DangoMotion()
    let root = CALayer()
    private let style: PetStyle
    private let head = StickerPart(), torso = StickerPart(), tail = StickerPart()
    private let arms = [StickerPart(), StickerPart()], legs = [StickerPart(), StickerPart()]
    private let ears = [StickerPart(), StickerPart()], fold = StickerPart(), cookie = StickerPart()
    private lazy var dressing = AccessoryLayers(host: head.color, neckScale: 0.72)
    private let figure: Figure
    private var cat: Bool { style == .cat }
    private var blob: Bool { style == .mochi }
    private var paper: Bool { style == .paper }
    private var headBox = CGRect(x: -68, y: 56, width: 136, height: 117)
    private var bodyBox = CGRect(x: -38, y: 0, width: 76, height: 64)
    private var transform = CGAffineTransform.identity
    private(set) var expression = DangoFace.smile
    var headRect: CGRect { headBox.applying(transform) }
    var hitRect: CGRect { bodyBox.applying(transform) }
    var outfitShown: Outfit { dressing.shown }

    init(_ style: PetStyle) {
        self.style = style
        let sprite = DangoSprites.head(.smile)
        head.set(sprite)
        if style == .mochi { bodyBox = CGRect(x: -59, y: 0, width: 118, height: 64) }
        figure = Figure(head: (sprite.color.image, sprite.color.rect.offsetBy(dx: 0, dy: style == .cat || style == .mochi ? 56 : 61)),
                        body: CGRect(x: -25, y: 0, width: 50, height: 58))
        var layers = [StickerPart]()
        if cat {
            tail.set(DangoSprites.tail())
            let ear = DangoSprites.ear()
            for part in ears { part.set(ear) }
            layers += [tail] + ears
        }
        if !blob {
            let leg = DangoSprites.leg(style)
            for part in legs { part.set(leg) }
            layers += legs
        }
        torso.set(DangoSprites.torso(style))
        let arm = DangoSprites.arm(style)
        for part in arms { part.set(arm) }
        layers += [torso, head] + arms
        if paper {
            fold.set(DangoSprites.fold())
            layers.append(fold)
        }
        cookie.set(DangoSprites.cookie())
        layers.append(cookie)
        StickerBody(layers).add(to: root)
        update(RigState(mode: .idle, t: 0, modeTime: 0, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    }

    // 内置画稿与照片之间切换会由 PetController 重建骨架。
    func setAssets(_ a: PetAssets) {}

    func setOutfit(_ outfit: Outfit) {
        let base = DangoSprites.head(.smile).color
        let box = base.rect, k = StickerArt.scale
        func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            CGPoint(x: (x-box.minX)*k, y: (box.maxY-y)*k)
        }
        let anchors = FaceAnchors(leftEye: point(-23,35), rightEye: point(23,35),
                                  chin: point(0,0), faceWidth: 118*k)
        dressing.update(outfit: outfit, image: base.image, anchors: anchors, size: box.size)
    }

    func update(_ s: RigState) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let next = DangoExpression.pick(s, style: style)
        if next != expression {
            head.set(DangoSprites.head(next))
            expression = next
        }
        let t = CGFloat(s.t), age = CGFloat(s.modeTime)
        let pose = motion.sample(s)
        let attention = DangoMotion.attention(s)
        let breath = sin(t * 1.61), step = pose.stride
        let sit = pose.sit, rest = pose.rest
        let stretch = s.mode == .stretching ? s.stretchAmount : 0
        let chew = s.mode == .eating ? abs(sin(age * 13)) : 0
        let happy = s.mode == .happy
        let wave = happy ? min(1,age*6) * min(1,max(0,(0.9-age)*5)) : 0
        let jumpPhase = min(1, max(0,(age-0.61)/0.63))
        let jump = happy ? 4 * jumpPhase * (1-jumpPhase) : 0
        let brace = happy ? max(0,1-abs(age-0.6)*7,1-abs(age-1.25)*7) : 0
        let lift = step * step
        let transfer = step * (1.5 - 0.5 * lift)
        var bob = jump*21 + lift*(blob ? 10 : 0.65)
        var tilt = (cat ? 0.08 : 0) + breath*0.035 + sit*0.15 + wave*0.12
        var lean = transfer*0.052, neck: CGFloat = (cat || blob ? 56 : 61) + breath - 2*chew + 4*stretch
        var turn = CGAffineTransform.identity
        var squash = s.squash - 0.075*brace
        if blob { squash += 0.035*breath + 0.045*lift - 0.09*sit }
        if !paper {
            neck += 2.6*lift + 3.8*s.look.y
            // 右脚抬起时重心向左，头部略晚反向平衡。
            let lag = s.mode == .walking ? CGFloat(sin(s.walkPhase - 0.24)) * s.ease(0.22) : step
            tilt -= 0.038*lag + 0.135*s.look.x
            squash += 0.012*lift
        }
        tilt += (0.24 + 0.03*breath - tilt) * pose.sleep
        neck -= 4 * pose.sleep
        squash -= 0.035 * pose.sleep
        if !blob && !cat { bob -= 11*sit + 12*pose.perch }
        neck -= (cat || blob ? 43 : 48)*rest
        tilt += (0.045*breath - tilt)*rest
        tilt += attention * (s.variant == 0 ? 0.105 : -0.105)
        if blob { squash -= 0.047 * attention }
        switch s.mode {
        case .dragging, .falling:
            lean = -0.18*s.swing
            tilt += 0.11*s.swing
        case .excited:
            bob += 4*abs(sin(t*7))
            tilt += 0.1*sin(t*5)
        case .docked:
            lean = -s.facing*0.14
            tilt -= s.facing*0.13
        case .rolling:
            turn = figure.grounded(s.rollAngle(radius: figure.center))
            tilt = 0
            neck = cat || blob ? 56 : 61
        default: break
        }
        if s.talking { tilt += 0.035*sin(t*6) }
        if paper {
            lean += tilt*0.65 - 0.07*s.look.x + step*0.025 + rest*0.9 - stretch*0.15
            neck = 61
            tilt = 0
            if rest > 0 {
                turn = figure.grounded(lean)
                lean = 0
            } else {
                bob += 22*abs(lean)
            }
            fold.place(.zero, .identity)
        }

        let headTransform = CGAffineTransform(rotationAngle: tilt).scaledBy(x: 1, y: 1 + (paper ? 0 : 0.022*s.look.y))
        head.place(CGPoint(x: 0, y: neck), headTransform)
        headBox = CGRect(x: -68, y: 0, width: 136, height: 117).applying(headTransform).offsetBy(dx: 0, dy: neck)
        let bodyScale: CGFloat = paper ? 1.07 : (cat || blob ? 1 : 1.07) + breath*0.015 + stretch*0.055 - rest*0.78
        torso.place(.zero, CGAffineTransform(scaleX: cat || blob ? 1 : 1.12, y: bodyScale))
        if cat {
            tail.place(CGPoint(x: 21, y: 13), CGAffineTransform(rotationAngle: 0.23*sin(t*2.6-0.6) - step*0.14))
        }
        for j in 0...1 {
            let side: CGFloat = j == 0 ? -1 : 1
            if cat {
                var ear = CGPoint(x: 47*side, y: 88).applying(headTransform)
                ear.y += neck
                ears[j].place(ear, headTransform.rotated(by: side*(0.045*sin(t*3) + 0.16*attention*sin(age*8))).scaledBy(x: side,y: 1))
            }
            let stride = max(0,step*side) * abs(step)
            let lift = paper ? 0 : stride*(cat ? 4 : 8)
            var kick = stride*(style == .uniform ? 0.76 : 0.4) + jump*0.43
            if s.mode == .dragging { kick += 0.35*sin(t*10)*side + s.swing*0.4 }
            if s.mode == .falling { kick += 0.25 }
            var length: CGFloat = 1
            if !cat && !paper {
                kick += 0.48*sit - 0.40*pose.perch
                length -= 0.38*sit + pose.perch*(side*0.14*sin(t*3.2) - 0.23)
            }
            if cat { kick += 0.45*sit }
            if !blob {
                legs[j].isHidden = rest > 0.55 && !paper
                legs[j].place(CGPoint(x: side*(cat ? 25 : 11), y: 24+lift),
                              CGAffineTransform(scaleX: side,y: length).rotated(by: paper ? 0 : kick))
            }
            var angle = 0.17 - transfer*side*(style == .uniform ? 0.72 : 0.43) + stretch*2.22 + jump*1.12
            let waving = (s.mode == .docked && s.reveal > 0.5 && side == s.facing) ? 1 : wave
            if side > 0 || s.mode == .docked { angle += waving*(2.22+0.36*sin(age*15)) }
            switch s.mode {
            case .dragging: angle = 0.42 + side*(0.26*sin(t*9) - s.swing*0.35)
            case .falling: angle = 1.7 + 0.15*sin(t*11)
            case .eating: angle = -1.08 - chew*0.16
            case .excited: angle = 1.02 + 0.17*breath
            case .rolling: angle = -0.7
            default: break
            }
            switch s.holding {
            case .fan? where side < 0: angle = 1.6 + 0.25*sin(t*11)
            case .sign? where side > 0: angle = 1.24
            case .book?, .file?: angle = -1.05
            case .keyboard?: angle = -0.58 + side*0.15*sin(t*17)
            default: break
            }
            if paper { angle = 0.44 }
            var hand = CGPoint(x: side*(cat ? 13 : 28), y: (cat ? 32 : 51) + stretch*3)
            if s.mode == .eating { hand = CGPoint(x: side*27, y: 52) }
            if cat && (waving > 0 || stretch > 0) { hand.y += 14*max(waving,stretch) }
            if blob {
                hand = CGPoint(x: side*23 + side*angle*5, y: 41+angle*6+breath)
                if s.mode == .eating { hand = CGPoint(x: side*10,y: 45+chew) }
                angle *= 0.25
            }
            if !paper && rest > 0 {
                // 趴下时袖口藏在脸后，只露出手掌。
                arms[j].color.zPosition = -1
            } else {
                arms[j].color.zPosition = 0
            }
            if !paper && rest > 0 {
                hand.y += ((blob ? 8 : 31)-hand.y)*rest
                hand.x += (side*28-hand.x)*rest
                angle *= 1-rest
            }
            arms[j].place(hand, CGAffineTransform(scaleX: side,y: 1).rotated(by: angle))
        }
        cookie.isHidden = s.mode != .eating
        if !cookie.isHidden {
            cookie.place(CGPoint(x: 0, y: (cat || blob ? 48 : 52)+7*(1-chew)), CGAffineTransform(rotationAngle: chew*0.2))
        }
        // 与原有 128 点头宽一致，落地压缩固定脚底，点击区域跟着姿态走。
        transform = turn.concatenating(CGAffineTransform(translationX: 0,y: bob))
            .rotated(by: lean).scaledBy(x: 0.94*(2-squash), y: 0.94*squash)
        root.setAffineTransform(transform)
    }
}
