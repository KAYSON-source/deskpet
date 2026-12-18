import AppKit
import PetCore

/// 猫猫身体的姿势（弧度；前爪：左爪正数 = 往里收，和 Q版人的手臂一样）
struct CatPose {
    var pawL: CGFloat = 0, pawR: CGFloat = 0
    var liftL: CGFloat = 0, liftR: CGFloat = 0      // 前爪抬起
    var hindL: CGFloat = 0, hindR: CGFloat = 0      // 后脚抬起
    var tail: CGFloat = 0                           // 尾巴绕根部转
    var bodySY: CGFloat = 1
    var pawSY: CGFloat = 1                          // 前爪缩进去（揣手趴着）
}

/// 猫猫身体：正面坐着的小猫——梨形的身子、奶白肚皮、两侧的虎斑纹、两只前爪、坐着鼓起来的后腿、一条会摇的尾巴。
/// 和 Q版人一样是贴纸风（白色描边 + 投影），部件只画一次，每帧只转动图层。坐标原点 = 脚底中心，y 向上
final class CatBodyPainter {
    static let neckY: CGFloat = 46
    static let bodyPivot = CGPoint(x: 0, y: 3)
    static let tailPivot = CGPoint(x: 17, y: 12)
    static func pawPivot(side: CGFloat, lift: CGFloat, bodySY: CGFloat) -> CGPoint {
        CGPoint(x: side * 8.5, y: bodyPivot.y + (25 - bodyPivot.y) * bodySY + lift)
    }
    static func hindPivot(side: CGFloat, lift: CGFloat) -> CGPoint { CGPoint(x: side * 18, y: 9 + lift) }

    struct Colors {
        let furTop: CGColor, furBottom: CGColor, line: CGColor
        let stripe: CGColor, belly: CGColor, sock: CGColor, sockLine: CGColor
        init(main: RGB, accent: RGB) {
            furTop = Tone.mix(main, Tone.white, 0.12).cg
            furBottom = main.scaled(0.93).cg
            line = Tone.line(for: main).cg
            stripe = accent.cg
            belly = Tone.mix(main, RGB(r: 1, g: 0.97, b: 0.92), 0.82).cg
            sock = RGB(r: 1, g: 0.97, b: 0.93).cg
            sockLine = Tone.mix(Tone.line(for: main), Tone.white, 0.25).cg
        }
    }

    struct Sprites {
        let body: StickerPair, pawL: StickerPair, pawR: StickerPair, hindL: StickerPair, hindR: StickerPair, tail: StickerPair
    }

    private let col: Colors
    private let furGrad: CGGradient

    init(main: RGB, accent: RGB) {
        col = Colors(main: main, accent: accent)
        furGrad = StickerArt.gradient(col.furTop, col.furBottom)
    }

    func sprites() -> Sprites {
        let body = Self.bodyPath()
        let b = StickerArt.pair([body], scale: StickerArt.photoScale) { c in self.drawBody(body, c) }.offset(CGPoint(x: -Self.bodyPivot.x, y: -Self.bodyPivot.y))
        func paw(_ side: CGFloat) -> StickerPair {
            let (leg, foot) = Self.pawPaths(side)
            return StickerArt.pair([leg, foot], scale: StickerArt.photoScale) { c in self.drawPaw(leg, foot, side, c) }
        }
        func hind(_ side: CGFloat) -> StickerPair {
            let (thigh, foot) = Self.hindPaths(side)
            return StickerArt.pair([thigh, foot], scale: StickerArt.photoScale) { c in self.drawHind(thigh, foot, side, c) }
        }
        let tail = Self.tailPath()
        let t = StickerArt.pair([tail], scale: StickerArt.photoScale) { c in self.drawTail(tail, c) }
        return Sprites(body: b, pawL: paw(-1), pawR: paw(1), hindL: hind(-1), hindR: hind(1), tail: t)
    }

    // MARK: 形状（各自以支点为原点，身体除外：身体按脚底坐标画）

    /// 梨形身子：上窄下宽，底边圆
    static func bodyPath() -> CGPath {
        let p = CGMutablePath()
        p.move(to: CGPoint(x: 0, y: 54))
        p.addCurve(to: CGPoint(x: 26, y: 20), control1: CGPoint(x: 16, y: 54), control2: CGPoint(x: 25, y: 38))
        p.addCurve(to: CGPoint(x: 14, y: 2), control1: CGPoint(x: 27, y: 9), control2: CGPoint(x: 22, y: 2))
        p.addLine(to: CGPoint(x: -14, y: 2))
        p.addCurve(to: CGPoint(x: -26, y: 20), control1: CGPoint(x: -22, y: 2), control2: CGPoint(x: -27, y: 9))
        p.addCurve(to: CGPoint(x: 0, y: 54), control1: CGPoint(x: -25, y: 38), control2: CGPoint(x: -16, y: 54))
        p.closeSubpath()
        return p
    }

    /// 前爪：短短的一截腿 + 圆圆的爪子，原点 = 肩膀
    static func pawPaths(_ side: CGFloat) -> (CGPath, CGPath) {
        let leg = CGPath(roundedRect: CGRect(x: -5.4, y: -19, width: 10.8, height: 22), cornerWidth: 5.4, cornerHeight: 5.4, transform: nil)
        let foot = CGPath(ellipseIn: CGRect(x: -7 + side * 0.8, y: -24.5, width: 14, height: 10), transform: nil)
        return (leg, foot)
    }

    /// 坐着的后腿：鼓起来的大腿 + 往外伸的脚掌，原点 = 大腿中心
    static func hindPaths(_ side: CGFloat) -> (CGPath, CGPath) {
        let thigh = CGPath(ellipseIn: CGRect(x: -10, y: -8.5, width: 20, height: 17), transform: nil)
        let foot = CGPath(ellipseIn: CGRect(x: -6 + side * 5.5, y: -9.5, width: 13.5, height: 7.5), transform: nil)
        return (thigh, foot)
    }

    /// 尾巴：从根部往外、往上弯，末端微微勾回来，原点 = 尾巴根
    static func tailCurve() -> CGPath {
        let p = CGMutablePath()
        p.move(to: .zero)
        p.addCurve(to: CGPoint(x: 18, y: 26), control1: CGPoint(x: 15, y: -2), control2: CGPoint(x: 22, y: 12))
        p.addQuadCurve(to: CGPoint(x: 12, y: 38), control: CGPoint(x: 15, y: 36))
        return p
    }

    static func tailPath() -> CGPath {
        tailCurve().copy(strokingWithWidth: 8.5, lineCap: .round, lineJoin: .round, miterLimit: 4)
    }

    /// 某个姿势下整只猫的身子（连描边和投影）占多大地方
    static func inkBounds(_ p: CatPose) -> CGRect {
        var paths: [CGPath] = []
        let bt = CGAffineTransform(translationX: 0, y: bodyPivot.y).scaledBy(x: 1, y: p.bodySY).translatedBy(x: 0, y: -bodyPivot.y)
        paths.append(bodyPath().copy(using: [bt])!)
        for (side, a, lift) in [(-1 as CGFloat, p.pawL, p.liftL), (1, p.pawR, p.liftR)] {
            let o = pawPivot(side: side, lift: lift, bodySY: p.bodySY)
            var t = CGAffineTransform(translationX: o.x, y: o.y).rotated(by: a)
            let (leg, foot) = pawPaths(side)
            paths += [leg.copy(using: &t)!, foot.copy(using: &t)!]
        }
        for (side, lift) in [(-1 as CGFloat, p.hindL), (1, p.hindR)] {
            let o = hindPivot(side: side, lift: lift)
            var t = CGAffineTransform(translationX: o.x, y: o.y)
            let (a, b) = hindPaths(side)
            paths += [a.copy(using: &t)!, b.copy(using: &t)!]
        }
        var tt = CGAffineTransform(translationX: tailPivot.x, y: tailPivot.y).rotated(by: p.tail)
        paths.append(tailPath().copy(using: &tt)!)
        return StickerArt.inkBounds(paths)
    }

    // MARK: 画

    private func drawBody(_ body: CGPath, _ c: CGContext) {
        let box = body.boundingBox
        c.saveGState()
        c.addPath(body); c.clip()
        c.drawLinearGradient(furGrad, start: CGPoint(x: 0, y: box.maxY), end: CGPoint(x: 0, y: box.minY), options: [])
        // 奶白肚皮
        c.setFillColor(col.belly)
        c.fillEllipse(in: CGRect(x: -12.5, y: 4, width: 25, height: 40))
        // 两侧虎斑纹：从边上往里的几道弧
        c.setStrokeColor(col.stripe)
        c.setLineWidth(2.6)
        for side: CGFloat in [-1, 1] {
            for (y, len) in [(37 as CGFloat, 7 as CGFloat), (28, 9), (19, 8)] {
                let x0 = side * 28
                c.move(to: CGPoint(x: x0, y: y + 1.5))
                c.addQuadCurve(to: CGPoint(x: x0 - side * (len + 6), y: y - 1), control: CGPoint(x: x0 - side * 6, y: y + 2.5))
            }
        }
        c.strokePath()
        StickerArt.photoShadow(at: CGPoint(x: 0, y: CatBodyPainter.neckY + 2), radius: 28, c)
        PhotoDetails.bell(c)
        c.restoreGState()
        StickerArt.stroke(body, col.line, c)
    }

    private func drawPaw(_ leg: CGPath, _ foot: CGPath, _ side: CGFloat, _ c: CGContext) {
        StickerArt.gradient(leg, furGrad, c)
        c.saveGState()
        c.addPath(leg); c.clip()
        c.setStrokeColor(col.stripe)
        c.setLineWidth(2.2)
        c.move(to: CGPoint(x: -6, y: -4)); c.addQuadCurve(to: CGPoint(x: 6, y: -5), control: CGPoint(x: 0, y: -2.5))
        c.strokePath()
        c.restoreGState()
        StickerArt.stroke(leg, col.line, c)
        // 白爪子 + 两道脚趾缝
        StickerArt.gradient(foot, StickerArt.gradient(.white, col.sock), c)
        let fb = foot.boundingBox
        c.setStrokeColor(col.sockLine)
        c.setLineWidth(0.9)
        for dx: CGFloat in [-2.3, 2.3] {
            c.move(to: CGPoint(x: fb.midX + dx, y: fb.minY + 0.8))
            c.addQuadCurve(to: CGPoint(x: fb.midX + dx, y: fb.minY + 4.5),
                           control: CGPoint(x: fb.midX + dx * 0.45, y: fb.minY + 3))
        }
        c.strokePath()
        StickerArt.stroke(foot, col.line, c)
    }

    private func drawHind(_ thigh: CGPath, _ foot: CGPath, _ side: CGFloat, _ c: CGContext) {
        StickerArt.gradient(foot, StickerArt.gradient(.white, col.sock), c)
        StickerArt.stroke(foot, col.sockLine, c)
        StickerArt.gradient(thigh, furGrad, c)
        c.saveGState()
        c.addPath(thigh); c.clip()
        c.setStrokeColor(col.stripe)
        c.setLineWidth(2.3)
        c.move(to: CGPoint(x: side * 10, y: 3)); c.addQuadCurve(to: CGPoint(x: side * 2, y: 5.5), control: CGPoint(x: side * 6, y: 6))
        c.strokePath()
        c.restoreGState()
        StickerArt.stroke(thigh, col.line, c)
    }

    private func drawTail(_ tail: CGPath, _ c: CGContext) {
        StickerArt.gradient(tail, furGrad, c)
        c.saveGState()
        c.addPath(tail); c.clip()
        // 尾巴上一圈圈的环纹（沿着尾巴等距取点，垂直于尾巴画短线）
        c.setStrokeColor(col.stripe)
        c.setLineWidth(3)
        let pts: [(CGPoint, CGPoint)] = [(CGPoint(x: 11.5, y: 3), CGPoint(x: 8.5, y: -4)),
                                         (CGPoint(x: 21.5, y: 14), CGPoint(x: 13.5, y: 15.5)),
                                         (CGPoint(x: 21, y: 27.5), CGPoint(x: 13, y: 24.5))]
        for (a, b) in pts { c.move(to: a); c.addLine(to: b) }
        c.strokePath()
        c.restoreGState()
        StickerArt.stroke(tail, col.line, c)
    }
}

/// 猫猫造型：照片里的头 + 猫猫身子
@MainActor final class CatRig: PetRig {
    let root = CALayer()
    private let head = HeadLayer()
    private let ears = CALayer()
    private var earOutline: [CGPoint] = []
    private let tail = StickerPart(), hindL = StickerPart(), hindR = StickerPart(), body = StickerPart()
    private let pawL = StickerPart(), pawR = StickerPart()
    private let template: BodyTemplate
    private var neckY: CGFloat { CatBodyPainter.neckY }

    private var transition = PoseBlend<(p: CatPose, tilt: CGFloat, bob: CGFloat, headDY: CGFloat, lean: CGFloat)>()
    private var tilted = CGAffineTransform.identity
    var headRect: CGRect { head.rect(neckY: neckY).applying(tilted) }
    var faceShown: Int? { head.faceShown }
    func setOutfit(_ o: Outfit) {
        head.outfit = o
        ears.isHidden = o.hat != nil
    }
    var outfitShown: Outfit { head.outfitShown }
    var hitRect: CGRect { CGRect(x: -36, y: 0, width: 72, height: neckY + 8).applying(tilted) }
    private var figure = Figure(head: nil, body: .zero)

    init(assets: PetAssets, template: BodyTemplate) {
        self.template = template
        // 从后往前：尾巴 → 身子 → 后腿 → 前爪
        let parts = StickerBody([tail, body, hindL, hindR, pawL, pawR])
        parts.add(to: root)
        head.layer.position = CGPoint(x: 0, y: neckY)
        ears.name = "photo.cat.ears"
        ears.anchorPoint = head.layer.anchorPoint
        root.addSublayer(ears)
        root.addSublayer(head.layer)
        setAssets(assets)
        pose(CatPose())
    }

    func setAssets(_ a: PetAssets) {
        head.set(a.head, face: a.face, maxW: 99, maxH: 96)
        ears.bounds = head.layer.bounds
        let image = PhotoDetails.ears(size: head.size)
        ears.contents = image
        earOutline = Figure.outline(of: image, in: head.rect(neckY: neckY))
        figure = Figure(head: (a.head, head.rect(neckY: neckY)), body: CatBodyPainter.bodyPath().boundingBox)   // 不算尾巴
        let sp = CatBodyPainter(main: template.main.resolve(shirt: a.shirt), accent: template.accent.resolve(shirt: a.shirt)).sprites()
        body.set(sp.body); tail.set(sp.tail)
        pawL.set(sp.pawL); pawR.set(sp.pawR)
        hindL.set(sp.hindL); hindR.set(sp.hindR)
    }

    private func pose(_ p: CatPose) {
        typealias P = CatBodyPainter
        body.place(P.bodyPivot, CGAffineTransform(scaleX: 1, y: p.bodySY))
        pawL.place(P.pawPivot(side: -1, lift: p.liftL, bodySY: p.bodySY), CGAffineTransform(rotationAngle: p.pawL).scaledBy(x: 1, y: p.pawSY))
        pawR.place(P.pawPivot(side: 1, lift: p.liftR, bodySY: p.bodySY), CGAffineTransform(rotationAngle: p.pawR).scaledBy(x: 1, y: p.pawSY))
        hindL.place(P.hindPivot(side: -1, lift: p.hindL), .identity)
        hindR.place(P.hindPivot(side: 1, lift: p.hindR), .identity)
        tail.place(P.tailPivot, CGAffineTransform(rotationAngle: p.tail))
    }

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(s.breathTime * 2.4))
        var p = CatPose()
        var tilt: CGFloat = 0, bob: CGFloat = 0, headDY: CGFloat = 0, lean: CGFloat = 0
        var turn = CGAffineTransform.identity
        p.tail = CGFloat(sin(t * 1.7)) * 0.22

        switch s.mode {
        case .idle:
            p.bodySY = 1 + br * 0.022; headDY = br * 0.9
            tilt = CGFloat(sin(t * 0.9)) * 0.05
        case .walking:
            // 小碎步：前爪和对角的后脚一起抬
            let w = CGFloat(sin(s.walkPhase))
            p.liftL = max(0, w) * 5; p.liftR = max(0, -w) * 5
            p.hindR = max(0, w) * 3; p.hindL = max(0, -w) * 3
            bob = w * w * 0.6
            headDY = w * w * 2.1
            p.bodySY = 1 + w * w * 0.035
            tilt = -s.facing * 0.07 + w * 0.03
            lean = -s.facing * 0.025 - w * 0.04
            p.tail = CGFloat(sin(s.walkPhase * 0.5)) * 0.3 + 0.1
        case .sleeping:
            let b2 = CGFloat(sin(t * 1.3))
            p.bodySY = 0.93 + b2 * 0.025
            tilt = 0.36; headDY = -5 + b2 * 1.1
            p.tail = -0.3 + b2 * 0.04        // 尾巴放下来
        case .dragging:
            let w = CGFloat(sin(t * 10))
            p.pawL = -0.5 + w * 0.3 + s.swing * 0.4; p.pawR = 0.5 + w * 0.3 + s.swing * 0.4
            p.hindL = -3; p.hindR = -3
            p.tail = -0.6 + w * 0.15 - s.swing * 0.15     // 尾巴垂下来晃（再往下会被窗口底边切掉）
            lean = -s.swing * 0.14; tilt = s.swing * 0.08
        case .falling:
            lean = -s.swing * 0.14; tilt = s.swing * 0.08
            let w = CGFloat(sin(t * 14))
            p.pawL = -2.3 + w * 0.2; p.pawR = 2.3 - w * 0.2
            p.tail = 0.5 + w * 0.15
        case .eating:
            let ch = abs(CGFloat(sin(s.modeTime * 13)))
            headDY = -ch * 4.5
            p.pawL = 0.42 + ch * 0.1; p.pawR = -0.42 - ch * 0.1     // 两只前爪捧着
            p.liftL = 7; p.liftR = 7
            p.tail = CGFloat(sin(s.modeTime * 4)) * 0.35
        case .happy:
            let w = CGFloat(sin(t * 12))
            p.pawL = -2.4 + w * 0.35; p.pawR = 2.4 + w * 0.35
            tilt = CGFloat(sin(t * 9)) * 0.12
            bob = abs(CGFloat(sin(t * 9))) * 6
            p.tail = 0.25 + CGFloat(sin(t * 16)) * 0.18       // 尾巴竖起来抖
        case .excited:
            bob = abs(CGFloat(sin(t * 8))) * 2.5
            tilt = CGFloat(sin(t * 5)) * 0.06
            p.tail = CGFloat(sin(t * 11)) * 0.35
        case .docked:
            lean = -s.facing * 0.16
            tilt = -s.facing * 0.12 + CGFloat(sin(t * 0.9)) * 0.03
            p.bodySY = 1 + br * 0.022
            if s.reveal > 0.5 {   // 探出头时，靠里的那只爪子招一招
                let wave = -1.9 + CGFloat(sin(t * 12)) * 0.35
                if s.facing < 0 { p.pawL = wave } else { p.pawR = -wave }
            }
        case .sitting:
            let e = s.ease(0.3)
            p.bodySY = 1 + br * 0.02; headDY = br * 0.8
            tilt = CGFloat(sin(t * 0.7)) * 0.07
            if s.perched {
                // 坐在窗口顶边上：两只前爪垂下来轮流晃，尾巴也垂下去慢慢摆
                let k = CGFloat(sin(t * 3))
                p.liftL = (-15 + k * 3) * e; p.liftR = (-15 - k * 3) * e
                p.tail = -2.3 * e + CGFloat(sin(t * 1.4)) * 0.15
            } else {
                // 坐得端端正正，尾巴放低慢慢摆
                p.pawL = 0.08 * e; p.pawR = -0.08 * e
                p.tail = -0.3 * e + CGFloat(sin(t * 1.2)) * 0.08
            }
        case .lying:
            // 揣手趴着（母鸡蹲）：身子变矮，前爪缩进去，头低下来
            let e = s.ease(0.45)
            let b2 = CGFloat(sin(t * 1.5))
            p.bodySY = 1 - 0.16 * e + b2 * 0.02
            p.pawSY = 1 - 0.5 * e; p.liftL = -2 * e; p.liftR = -2 * e
            p.hindL = -2 * e; p.hindR = -2 * e
            headDY = -8 * e + b2 * 0.8
            tilt = CGFloat(sin(t * 0.6)) * 0.05
            p.tail = -0.45 * e + CGFloat(sin(t * 1.1)) * 0.1
        case .rolling:
            turn = figure.grounded(s.rollAngle(radius: figure.center), extra: ears.isHidden ? [] : earOutline)
            p.pawL = 0.5; p.pawR = -0.5; p.liftL = 4; p.liftR = 4
            p.tail = 0.3
        case .stretching:
            // 伸懒腰：两只前爪往上举，身子拉长，尾巴竖起来
            let k = s.stretchAmount
            p.pawL = -2.5 * k; p.pawR = 2.5 * k
            p.bodySY = 1 + 0.08 * k
            headDY = 3 * k
            p.tail = 0.55 * k + CGFloat(sin(s.modeTime * 5)) * 0.1 * k
            tilt = CGFloat(sin(s.modeTime * 3)) * 0.06 * k
        }

        let gesture = s.quietGesture
        tilt += 0.115 * gesture.turn
        headDY += 3.5 * gesture.lift
        p.tail += 0.24 * gesture.turn; p.bodySY += 0.045 * gesture.lift
        (p, tilt, bob, headDY, lean) = transition.sample(s, (p, tilt, bob, headDY, lean)) { old, k in
            func blend(_ a: CGFloat, _ b: CGFloat) -> CGFloat { a + (b - a) * k }
            var body = p
            body.pawL = blend(old.p.pawL, p.pawL)
            body.pawR = blend(old.p.pawR, p.pawR)
            body.liftL = blend(old.p.liftL, p.liftL)
            body.liftR = blend(old.p.liftR, p.liftR)
            body.hindL = blend(old.p.hindL, p.hindL)
            body.hindR = blend(old.p.hindR, p.hindR)
            body.tail = blend(old.p.tail, p.tail)
            body.bodySY = blend(old.p.bodySY, p.bodySY)
            body.pawSY = blend(old.p.pawSY, p.pawSY)
            return (body, blend(old.tilt, tilt),
                    blend(old.bob, bob),
                    blend(old.headDY, headDY),
                    blend(old.lean, lean))
        }

        // 拿着道具：左爪扇扇子、右爪举牌、两只前爪捧着、敲键盘
        switch s.holding {
        case .fan?: p.pawL = -1.6 + CGFloat(sin(t * 11)) * 0.25; p.liftL = 4
        case .sign?: p.pawR = 1.35; p.liftR = 4
        case .file?, .book?: p.pawL = 0.42; p.pawR = -0.42; p.liftL = 7; p.liftR = 7
        case .keyboard?: p.pawL = 0.3 + CGFloat(sin(t * 17)) * 0.12; p.pawR = -0.3 + CGFloat(sin(t * 17 + 1.7)) * 0.12
        case nil: break
        }
        pose(p)
        tilt -= 0.13 * s.look.x
        headDY += 3.2 * s.look.y
        head.layer.position = CGPoint(x: 0, y: neckY + headDY)
        head.layer.setAffineTransform(CGAffineTransform(rotationAngle: tilt))
        ears.position = head.layer.position
        ears.transform = head.layer.transform
        head.express(s)
        root.setAffineTransform(turn.concatenating(CGAffineTransform(translationX: 0, y: bob)).rotated(by: lean)
            .scaledBy(x: 2 - s.squash, y: s.squash))
        tilted = s.mode == .rolling ? turn : .identity
    }
}
