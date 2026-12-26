import AppKit
import PetCore

/// 大头Q版小人（卫衣 / 西装 / 校服）：照片里抠出的头 + 程序画的小身体
@MainActor final class ChibiRig: PetRig {
    let root = CALayer()
    private let headL = HeadLayer()
    private var head: CALayer { headL.layer }
    /// 身体：每个部件一张图层，由 Core Animation 转动 / 移动（每帧不画图）。
    /// 白色贴纸底单独一组叠在所有彩色部件下面，这一组带投影，所以描边是一整圈连起来的，和照片头的贴纸风格一致
    private let torso = StickerPart(), legL = StickerPart(), legR = StickerPart(), armL = StickerPart(), armR = StickerPart()
    private let neckY = ChibiBodyPainter.neckY
    private(set) var arms: [PhotoHand: StickerPair] = [:]
    private(set) var hands: (PhotoHand, PhotoHand) = (.rest, .rest)

    private func showHands(_ left: PhotoHand, _ right: PhotoHand) {
        if hands.0 != left, let sprite = arms[left] { armL.set(sprite) }
        if hands.1 != right, let sprite = arms[right] { armR.set(sprite) }
        hands = (left, right)
    }
    private let template: BodyTemplate

    // 最高点仍留出双拳描边的间距，保持原咀嚼摆幅。
    static func eatingAngle(_ chew: CGFloat) -> CGFloat { 0.49 + chew * 0.09 }

    private var transition = PoseBlend<(p: ChibiPose, tilt: CGFloat, bob: CGFloat, headDY: CGFloat, lean: CGFloat, angle: CGFloat, hitOffset: CGFloat)>()
    /// 整个身体现在的变换（躺下、打滚时转过去了，点击和摸头的范围跟着转）
    private var tilted = CGAffineTransform.identity
    var headRect: CGRect { headL.rect(neckY: neckY).applying(tilted) }
    var faceShown: Int? { headL.faceShown }
    func setOutfit(_ o: Outfit) { headL.outfit = o }
    var outfitShown: Outfit { headL.outfitShown }
    var hitRect: CGRect { CGRect(x: -38, y: 0, width: 76, height: neckY + 8).applying(tilted) }


    init(assets: PetAssets, template: BodyTemplate = BodyCatalog.template(.hoodie)) {
        self.template = template
        // 从后往前：腿 → 身体 → 手臂
        StickerBody([legL, legR, torso, armL, armR]).add(to: root)
        head.position = CGPoint(x: 0, y: neckY)       // 绕脖子转
        root.addSublayer(head)
        setAssets(assets)
        pose(ChibiPose())
    }

    func setAssets(_ a: PetAssets) {
        headL.set(a.head, face: a.face, maxW: 98, maxH: 96)
        figure = Figure(head: (a.head, headL.rect(neckY: neckY)), body: ChibiBodyPainter.inkBounds(ChibiPose()).insetBy(dx: 5, dy: 5), feetHalfWidth: 17)
        let base = template.main.resolve(shirt: a.shirt)
        // 低饱和度的照片（白 T 恤、灰色背景）用雾蓝作为卫衣底色。
        let spread = max(base.r, base.g, base.b) - min(base.r, base.g, base.b)
        let main = template.outfit == .hoodie && spread < 0.13
            ? Tone.mix(base, RGB(r: 0.57, g: 0.71, b: 0.87), 0.84) : base
        let pal = ChibiPalette(outfit: template.outfit, main: main,
                               accent: template.accent.resolve(shirt: a.shirt), skin: a.skin)
        let sp = ChibiBodyPainter(pal).sprites()
        torso.set(StickerPair(color: sp.torso, white: sp.torsoWhite))
        legL.set(StickerPair(color: sp.legL, white: sp.legLWhite))
        legR.set(StickerPair(color: sp.legR, white: sp.legRWhite))
        arms = sp.arms
        armL.set(arms[hands.0]!)
        armR.set(arms[hands.1]!)
    }

    /// 把身体各部件摆成这个姿势
    private func pose(_ p: ChibiPose) {
        typealias P = ChibiBodyPainter
        torso.place(P.torsoPivot, CGAffineTransform(scaleX: 1, y: p.torsoSY))
        legL.place(P.hipPivot(side: -1, lift: p.liftL), CGAffineTransform(rotationAngle: p.legL).scaledBy(x: 1, y: p.legSYL))
        legR.place(P.hipPivot(side: 1, lift: p.liftR), CGAffineTransform(rotationAngle: p.legR).scaledBy(x: 1, y: p.legSYR))
        armL.place(P.shoulderPivot(side: -1, torsoSY: p.torsoSY), CGAffineTransform(rotationAngle: p.armL))
        armR.place(P.shoulderPivot(side: 1, torsoSY: p.torsoSY), CGAffineTransform(rotationAngle: p.armR).scaledBy(x: -1, y: 1))
        for part in [torso, legL, legR] { part.isHidden = p.bodyHidden }
    }

    /// 打滚、侧躺时绕着转的身体中心（脚底往上），半宽
    private var figure = Figure(head: nil, body: .zero)

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(s.breathTime * 2.4))   // 呼吸
        var p = ChibiPose()
        var legA: CGFloat = 0
        var tilt: CGFloat = 0, bob: CGFloat = 0, headDY: CGFloat = 0
        var walkLean: CGFloat = 0, lean: CGFloat = 0
        var angle: CGFloat = 0
        var turn = CGAffineTransform.identity     // 侧躺 / 打滚：整个身体绕中心转
        var legsShown = false                     // 身子藏起来时腿还要露出来（趴着翘脚）

        switch s.mode {
        case .idle:
            p.armL = -0.14 - br * 0.05; p.armR = 0.14 + br * 0.05
            tilt = CGFloat(sin(t * 0.9)) * 0.05; p.torsoSY = 1 + br * 0.025; headDY = br * 1.0
        case .walking:
            let w = CGFloat(sin(s.walkPhase)) * s.ease(0.14)
            // 两条腿轮流抬起（正面视角下比剪刀式摆腿自然，不会交叉）
            p.liftL = max(0, w) * abs(w) * 8; p.liftR = max(0, -w) * abs(w) * 8
            walkLean = -s.facing * 0.12
            let arm = CGFloat(sin(s.walkPhase - 0.20)) * s.ease(0.14)
            p.armL = -0.15 + arm * 0.46; p.armR = 0.15 + arm * 0.46
            lean = -w * 0.055
            p.torsoSY = 1 + 0.045 * w * w
            headDY = 2.6 * w * w
            bob = 0.6 * w * w
            tilt = -s.facing * 0.07 + w * 0.03
        case .sleeping:
            let b2 = CGFloat(sin(t * 1.3))
            tilt = 0.38; headDY = -4 + b2 * 1.2; p.torsoSY = 1 + b2 * 0.03
            p.armL = -0.06; p.armR = 0.06
        case .dragging:
            let w = CGFloat(sin(t * 10))
            legA = w * 0.35 + s.swing * 0.5
            p.armL = -2.3 + w * 0.35; p.armR = 2.3 + w * 0.35
            lean = -s.swing * 0.15; tilt = s.swing * 0.09
        case .falling:
            lean = -s.swing * 0.15; tilt = s.swing * 0.09
            let w = CGFloat(sin(t * 14))
            p.armL = -2.1 + w * 0.2; p.armR = 2.1 - w * 0.2; legA = -0.25
        case .eating:
            let c = abs(CGFloat(sin(s.modeTime * 13)))
            headDY = -c * 5
            p.armL = Self.eatingAngle(c); p.armR = -p.armL     // 两只手捧在胸前
            tilt = CGFloat(sin(s.modeTime * 6)) * 0.05
        case .happy:
            let w = CGFloat(sin(t * 12))
            // 避免大头发型遮住举起的手掌。
            p.armL = -1.8 + w * 0.18; p.armR = 1.8 + w * 0.18
            tilt = CGFloat(sin(t * 9)) * 0.13
            bob = abs(CGFloat(sin(t * 9))) * 7
        case .excited:
            let w = CGFloat(sin(t * 9))
            p.armL = -1.1 + w * 0.15; p.armR = 1.1 - w * 0.15
            bob = abs(CGFloat(sin(t * 8))) * 3
            tilt = CGFloat(sin(t * 5)) * 0.06
        case .docked:
            // 身子往屏幕里歪，像从墙后面探头
            lean = -s.facing * 0.16
            tilt = -s.facing * 0.12 + CGFloat(sin(t * 0.9)) * 0.03
            p.torsoSY = 1 + br * 0.025
            if s.reveal > 0.5 {   // 探出头时，靠里的那只手挥一挥
                let wave = -1.8 + CGFloat(sin(t * 12)) * 0.35
                if s.facing < 0 { p.armL = wave } else { p.armR = -wave }
            }
        case .sitting:
            // 一屁股坐下：整个人往下沉，下摆贴地
            let e = s.ease(0.3)
            bob = (s.perched ? -24 : -16) * e
            tilt = CGFloat(sin(t * 0.8)) * 0.06
            p.torsoSY = 1 + br * 0.02; headDY = br * 0.8
            if s.perched {
                // 坐在窗口顶边上：两条腿垂下来，一前一后地晃（正面看就是脚一伸一缩）
                let k = CGFloat(sin(t * 3.2))
                p.legSYL = 1 - e * (0.12 + 0.14 * k); p.legSYR = 1 - e * (0.12 - 0.14 * k)
                p.legL = -0.08 * e; p.legR = 0.08 * e
                p.armL = -0.5; p.armR = 0.5       // 手撑在两边
            } else {
                // 坐在地上：腿朝前伸（正面看缩短了），手放在腿边
                p.legSYL = 1 - 0.5 * e; p.legSYR = 1 - 0.5 * e
                p.legL = -0.35 * e; p.legR = 0.35 * e
                p.armL = -0.32; p.armR = 0.32
            }
        case .lying:
            let e = s.ease(0.45)
            if s.variant % 2 == 1 {
                // 趴着：下巴搁在两只手上，身子藏在大头后面，两只小脚从头后面翘起来轮流晃
                bob = -38 * e
                p.bodyHidden = e > 0.6
                p.armL = 1.25 * e; p.armR = -1.25 * e
                tilt = CGFloat(sin(t * 0.7)) * 0.08
                headDY = -9 * e + br * 0.8      // 下巴压在手上
                let k = CGFloat(sin(t * 2.4))
                // 胯挪到头顶附近（藏在头后面），脚尖从头顶冒出来
                let lift = neckY + headL.size.height - 20 - ChibiBodyPainter.hipY
                p.liftL = lift * e; p.liftR = lift * e
                p.legL = (-.pi + 0.75 + k * 0.25) * e
                p.legR = (.pi - 0.75 + k * 0.25) * e
                legsShown = true
            } else {
                // 侧躺：整个人往脸朝的那边倒下，两条腿轮流蹬一蹬
                angle = s.facing * (.pi / 2) * e
                let k = CGFloat(sin(t * 2.6))
                legA = k * 0.25 * e
                p.armL = -0.5 - br * 0.05; p.armR = 0.9
                tilt = -s.facing * 0.1 * e
                p.torsoSY = 1 + br * 0.02
            }
        case .rolling:
            // 抱成一团往前滚
            turn = figure.grounded(s.rollAngle(radius: figure.center))
            p.armL = 0.9; p.armR = -0.9
            legA = 0.2
        case .stretching:
            // 伸懒腰：两只手举过头顶，身子拉长，踮一踮脚
            let k = s.stretchAmount
            p.armL = -0.14 - k * 2.8; p.armR = 0.14 + k * 2.8
            p.torsoSY = 1 + 0.07 * k
            headDY = 4 * k
            bob = 2.5 * k
            tilt = CGFloat(sin(s.modeTime * 3)) * 0.06 * k
            p.legL = -0.05 * k; p.legR = 0.05 * k
        }

        p.legL += legA + walkLean; p.legR += -legA + walkLean
        let gesture = s.quietGesture
        tilt += 0.115 * gesture.turn
        headDY += 3.5 * gesture.lift
        p.armL -= 0.26 * gesture.lift; p.armR += 0.26 * gesture.lift
        // 坐姿、步态的起伏不改变点击框。单独插值趴下的偏移，打断时也从当前值接续。
        var hitOffset: CGFloat = s.mode == .lying || s.mode == .rolling ? bob : 0
        (p, tilt, bob, headDY, lean, angle, hitOffset) = transition.sample(s,
            (p, tilt, bob, headDY, lean, angle, hitOffset)) { old, k in
            func blend(_ a: CGFloat, _ b: CGFloat) -> CGFloat { a + (b - a) * k }
            var body = p
            body.legL = blend(old.p.legL, p.legL)
            body.legR = blend(old.p.legR, p.legR)
            body.liftL = blend(old.p.liftL, p.liftL)
            body.liftR = blend(old.p.liftR, p.liftR)
            body.armL = blend(old.p.armL, p.armL)
            body.armR = blend(old.p.armR, p.armR)
            body.torsoSY = blend(old.p.torsoSY, p.torsoSY)
            body.legSYL = blend(old.p.legSYL, p.legSYL)
            body.legSYR = blend(old.p.legSYR, p.legSYR)
            if k < 0.4 { body.bodyHidden = old.p.bodyHidden }
            return (body, blend(old.tilt, tilt),
                    blend(old.bob, bob),
                    blend(old.headDY, headDY),
                    blend(old.lean, lean),
                    blend(old.angle, angle), blend(old.hitOffset, hitOffset))
        }
        if angle != 0 { turn = figure.grounded(angle) }
        if p.bodyHidden { legsShown = true }

        // 拿着道具：左手扇扇子、右手举牌、两只手捧着文件 / 书、敲键盘
        switch s.holding {
        case .fan?: p.armL = -1.75 + CGFloat(sin(t * 11)) * 0.25
        case .sign?: p.armR = 1.45
        case .file?, .book?: p.armL = 1.1; p.armR = -1.1
        case .keyboard?: p.armL = 0.6 + CGFloat(sin(t * 17)) * 0.14; p.armR = -0.6 + CGFloat(sin(t * 17 + 1.7)) * 0.14
        case nil: break
        }
        switch s.holding {
        case .fan?: showHands(.grip, .rest)
        case .sign?: showHands(.rest, .grip)
        case .file?, .book?: showHands(.grip, .grip)
        case .keyboard?: showHands(.open, .open)
        case nil:
            switch s.mode {
            case .eating, .rolling: showHands(.grip, .grip)
            case .happy, .excited, .stretching, .dragging, .falling: showHands(.open, .open)
            case .docked where s.reveal > 0.5:
                showHands(s.facing < 0 ? .open : .rest, s.facing < 0 ? .rest : .open)
            default: showHands(.rest, .rest)
            }
        }
        pose(p)
        if legsShown { legL.isHidden = false; legR.isHidden = false }
        tilt -= 0.14 * s.look.x
        head.position = CGPoint(x: 0, y: neckY + headDY + 3.6 * s.look.y)
        head.setAffineTransform(CGAffineTransform(rotationAngle: tilt))
        headL.express(s)
        // 落地挤压：变矮的同时变宽，以脚底为支点
        root.setAffineTransform(turn.concatenating(CGAffineTransform(translationX: 0, y: bob)).rotated(by: lean)
            .scaledBy(x: 2 - s.squash, y: s.squash))
        tilted = turn.concatenating(CGAffineTransform(translationX: 0, y: hitOffset))
    }
}

/// 路线 B：纸片人 —— 整张抠图，靠挤压拉伸、弹跳、摇摆动起来
@MainActor final class PaperRig: PetRig {
    let root = CALayer()
    private let img = CALayer()
    private var size = CGSize(width: 150, height: 190)

    private var transition = PoseBlend<(hop: CGFloat, rot: CGFloat, sx: CGFloat, sy: CGFloat, angle: CGFloat)>()
    private var tilted = CGAffineTransform.identity
    var headRect: CGRect {
        CGRect(x: -size.width * 0.4, y: size.height * 0.6, width: size.width * 0.8, height: size.height * 0.4).applying(tilted)
    }
    var hitRect: CGRect { CGRect(x: -size.width / 2, y: 0, width: size.width, height: size.height).applying(tilted) }

    init(assets: PetAssets) {
        img.anchorPoint = CGPoint(x: 0.5, y: 0)
        img.position = .zero
        img.contentsGravity = .resizeAspect
        img.minificationFilter = .trilinear
        root.addSublayer(img)
        setAssets(assets)
    }

    private var figure = Figure(head: nil, body: .zero)
    private var face: FaceFrames?
    private var shown = 0
    var faceShown: Int? { face == nil ? nil : shown }
    private lazy var dressing = AccessoryLayers(host: img, neckScale: 0.95)
    private static let fallStretch: CGFloat = 1.05
    private static let fallAngle: CGFloat = 0.1
    // 只在换图或换装时读帽子图层，移动窗口的每帧路径只读缓存。
    private(set) var fallingHeight: CGFloat?
    private func measureFallingHeight() -> CGFloat? {
        guard let hat = dressing.hatFrame else { return nil }
        let bounds = img.bounds.union(hat)
        let reach = max(img.bounds.midX - bounds.minX, bounds.maxX - img.bounds.midX)
        return ceil(bounds.maxY * Self.fallStretch + reach * sin(Self.fallAngle) + 2)
    }
    private var outfit = Outfit()
    private var photo: CGImage?
    func setOutfit(_ o: Outfit) { outfit = o; redress() }
    var outfitShown: Outfit { dressing.shown }
    /// 纸片人没有手：扇子贴在脸旁边（左肩上面）
    func propSpot(_ k: PropKind) -> PropSpot {
        k == .fan ? PropSpot(at: CGPoint(x: -size.width * 0.4, y: size.height * 0.52), angle: 0.3) : defaultPropSpot(k)
    }
    private func redress() {
        guard let photo else { return }
        dressing.update(outfit: outfit, image: photo, anchors: face?.anchors, size: size)
        fallingHeight = measureFallingHeight()
    }

    func setAssets(_ a: PetAssets) {
        face = a.bodyFace
        shown = 0
        photo = a.body
        let iw = CGFloat(a.body.width), ih = CGFloat(a.body.height)
        let s = min(150 / iw, 190 / ih)
        size = CGSize(width: iw * s, height: ih * s)
        img.bounds = CGRect(origin: .zero, size: size)
        img.contents = a.body
        redress()
        // 整张纸的轮廓就是照片里不透明的部分（身子当成很窄的一条，只为了让脚底在 y = 0）
        figure = Figure(head: (a.body, CGRect(origin: CGPoint(x: -size.width / 2, y: 0), size: size)), body: CGRect(x: -1, y: 0, width: 2, height: 1))
    }

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(s.breathTime * 2.4))
        var hop: CGFloat = 0, rot: CGFloat = 0, sx: CGFloat = 1, sy: CGFloat = 1
        var angle: CGFloat = 0
        var turn = CGAffineTransform.identity

        switch s.mode {
        case .idle:
            sy = 1 + br * 0.025; sx = 1 - br * 0.015; rot = CGFloat(sin(t * 0.8)) * 0.03
        case .walking:
            // 一蹦一蹦地走：落地瞬间压扁
            let p = s.walkPhase * 0.5
            let up = CGFloat(sin(p) * sin(p))
            hop = up * 14
            let contact = 1 - up
            sy = 1 - contact * 0.08; sx = 1 + contact * 0.06
            rot = -s.facing * 0.06 + CGFloat(sin(p * 2)) * 0.03
        case .sleeping:
            rot = 0.18; sy = 0.94 + CGFloat(sin(t * 1.3)) * 0.02
        case .dragging:
            rot = -s.swing * 0.5 + CGFloat(sin(t * 8)) * 0.08
            sy = 1.06; sx = 0.95
        case .falling:
            sy = Self.fallStretch; rot = CGFloat(sin(t * 12)) * Self.fallAngle
        case .eating:
            let c = abs(CGFloat(sin(s.modeTime * 13)))
            sy = 1 - c * 0.07; sx = 1 + c * 0.05
        case .happy:
            hop = abs(CGFloat(sin(t * 9))) * 16; rot = CGFloat(sin(t * 9)) * 0.1
        case .excited:
            sy = 1 + abs(CGFloat(sin(t * 8))) * 0.06; rot = CGFloat(sin(t * 5)) * 0.05
        case .docked:
            rot = -s.facing * 0.2 + CGFloat(sin(t * 0.9)) * 0.02
            sy = 1 + br * 0.02
            if s.reveal > 0.5 { hop = abs(CGFloat(sin(t * 7))) * 5 }
        case .sitting:
            // 纸片人没有腿，坐下就是往下一蹲、轻轻晃
            let e = s.ease(0.3)
            sy = 1 - 0.1 * e + br * 0.02; sx = 1 + 0.04 * e
            rot = CGFloat(sin(t * (s.perched ? 3.2 : 0.8))) * (s.perched ? 0.05 : 0.03)
            if s.perched { hop = -8 * e }
        case .lying:
            // 整张纸往脸朝的那边倒下，平躺着一起一伏
            let e = s.ease(0.45)
            angle = s.facing * (.pi / 2) * e
            sy = 1 + CGFloat(sin(t * 1.4)) * 0.015
        case .rolling:
            turn = figure.grounded(s.rollAngle(radius: (size.width + size.height) / 4))
        case .stretching:
            let k = s.stretchAmount
            sy = 1 + 0.12 * k; sx = 1 - 0.05 * k
            rot = CGFloat(sin(s.modeTime * 3)) * 0.05 * k
        }

        let gesture = s.quietGesture
        rot += 0.052 * gesture.turn; sy += 0.032 * gesture.lift
        (hop, rot, sx, sy, angle) = transition.sample(s, (hop, rot, sx, sy, angle)) { old, k in
            func blend(_ a: CGFloat, _ b: CGFloat) -> CGFloat { a + (b - a) * k }
            return (blend(old.hop, hop),
                    blend(old.rot, rot),
                    blend(old.sx, sx),
                    blend(old.sy, sy),
                    blend(old.angle, angle))
        }
        if angle != 0 { turn = figure.grounded(angle) }

        rot -= 0.07 * s.look.x
        sy += 0.022 * s.look.y
        sy *= s.squash
        sx *= 2 - s.squash
        root.setAffineTransform(turn.concatenating(CGAffineTransform(translationX: 0, y: hop)).rotated(by: rot).scaledBy(x: sx, y: sy))
        tilted = angle != 0 || s.mode == .lying || s.mode == .rolling ? turn : .identity
        // 整张照片换表情
        if let face {
            let (e, m) = Expression.pick(s)
            let k = e.rawValue * 3 + m.rawValue
            if k != shown { shown = k; img.contents = face.images[k] }
        }
    }
}
