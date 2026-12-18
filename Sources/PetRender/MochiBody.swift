import AppKit
import PetCore

/// 团子身体的姿势
struct MochiPose {
    var sx: CGFloat = 1, sy: CGFloat = 1             // 身子以底部为支点伸缩（软乎乎的弹）
    var handL: CGFloat = 0, handR: CGFloat = 0       // 小手绕身子侧边转（左手正数 = 往上抬）
    var footL: CGFloat = 0, footR: CGFloat = 0       // 小脚抬起
}

/// 团子身体：一个软乎乎的圆团子（颜色取自照片里的衣服，调淡一点），两只小圆手、两只小圆脚，脸颊一块高光。
/// 没有胳膊腿，走路是一蹦一蹦的。坐标原点 = 脚底中心，y 向上
final class MochiBodyPainter {
    static let neckY: CGFloat = 34
    static let radiusX: CGFloat = 29, radiusY: CGFloat = 25
    static let center = CGPoint(x: 0, y: 27)
    static let bodyPivot = CGPoint(x: 0, y: 3)
    /// 小手长在身子侧边，跟着身子伸缩
    static func handPivot(side: CGFloat, _ p: MochiPose) -> CGPoint {
        CGPoint(x: side * (radiusX - 8) * p.sx, y: bodyPivot.y + (20 - bodyPivot.y) * p.sy)
    }
    static func footPivot(side: CGFloat, lift: CGFloat, sx: CGFloat) -> CGPoint {
        CGPoint(x: side * 11 * sx, y: 4 + lift)
    }

    struct Sprites { let body: StickerPair, handL: StickerPair, handR: StickerPair, footL: StickerPair, footR: StickerPair }

    private let top: CGColor, bottom: CGColor, line: CGColor, blush: CGColor
    private let grad: CGGradient

    init(main: RGB) {
        let soft = Self.pastel(main)
        top = Tone.mix(soft, Tone.white, 0.25).cg
        bottom = soft.scaled(0.94).cg
        line = Tone.line(for: soft).cg
        blush = RGB(r: 1, g: 0.55, b: 0.55).cg.copy(alpha: 0.35)!
        grad = StickerArt.gradient(top, bottom)
    }

    /// 团子的几种颜色（像三色团子、麻薯）
    static let sakura = RGB(r: 1.0, g: 0.84, b: 0.87), lemon = RGB(r: 1.0, g: 0.93, b: 0.68)
    static let matcha = RGB(r: 0.81, g: 0.92, b: 0.72), sky = RGB(r: 0.79, g: 0.89, b: 0.99)
    static let lavender = RGB(r: 0.88, g: 0.83, b: 0.98), rice = RGB(r: 1.0, g: 0.96, b: 0.89)

    /// 团子的颜色：按照片衣服的色相挑一种最接近的粉彩色。
    /// 黑白灰的衣服用樱花粉；肤色、棕色、米色一类用糯米白（照着衣服调出来会像光着身子）
    static func pastel(_ c: RGB) -> RGB {
        guard !c.isNeutral else { return sakura }
        let h = c.hue
        if h >= 0.02 && h < 0.11 { return c.saturation > 0.6 && max(c.r, c.g, c.b) > 0.75 ? lemon : rice }
        let options: [(Double, RGB)] = [(0.0, sakura), (0.95, sakura), (1.0, sakura), (0.14, lemon), (0.3, matcha),
                                        (0.56, sky), (0.74, lavender)]
        return options.min { abs($0.0 - h) < abs($1.0 - h) }!.1
    }

    static func bodyPath() -> CGPath {
        // 底部压平一点的圆：坐在地上的团子
        let p = CGMutablePath()
        let cx = center.x, cy = center.y, rx = radiusX, ry = radiusY, flat: CGFloat = 2.5
        p.move(to: CGPoint(x: cx, y: cy + ry))
        p.addCurve(to: CGPoint(x: cx + rx, y: cy), control1: CGPoint(x: cx + rx * 0.56, y: cy + ry), control2: CGPoint(x: cx + rx, y: cy + ry * 0.56))
        p.addCurve(to: CGPoint(x: cx + rx * 0.55, y: cy - ry + flat), control1: CGPoint(x: cx + rx, y: cy - ry * 0.55), control2: CGPoint(x: cx + rx * 0.85, y: cy - ry + flat))
        p.addQuadCurve(to: CGPoint(x: cx - rx * 0.55, y: cy - ry + flat), control: CGPoint(x: cx, y: cy - ry - 1))
        p.addCurve(to: CGPoint(x: cx - rx, y: cy), control1: CGPoint(x: cx - rx * 0.85, y: cy - ry + flat), control2: CGPoint(x: cx - rx, y: cy - ry * 0.55))
        p.addCurve(to: CGPoint(x: cx, y: cy + ry), control1: CGPoint(x: cx - rx, y: cy + ry * 0.56), control2: CGPoint(x: cx - rx * 0.56, y: cy + ry))
        p.closeSubpath()
        return p
    }

    /// 小手：一颗小圆，原点 = 长在身子上的地方
    static func handPath(_ side: CGFloat) -> CGPath {
        CGPath(ellipseIn: CGRect(x: side * 9 - 6, y: -5.5, width: 12, height: 11), transform: nil)
    }

    static func footPath(_ side: CGFloat) -> CGPath {
        CGPath(ellipseIn: CGRect(x: -7.5 + side * 1.5, y: -4, width: 15, height: 8.5), transform: nil)
    }

    func sprites() -> Sprites {
        let body = Self.bodyPath()
        let b = StickerArt.pair([body], scale: StickerArt.photoScale) { c in self.drawBody(body, c) }.offset(CGPoint(x: -Self.bodyPivot.x, y: -Self.bodyPivot.y))
        func blob(_ p: CGPath) -> StickerPair {
            StickerArt.pair([p], scale: StickerArt.photoScale) { c in
                StickerArt.gradient(p, self.grad, c)
                c.setFillColor(CGColor(gray: 1, alpha: 0.64))
                c.fillEllipse(in: CGRect(x: p.boundingBox.midX - 3.6, y: p.boundingBox.midY + 0.5, width: 3, height: 1.8))
                StickerArt.stroke(p, self.line, c)
            }
        }
        return Sprites(body: b, handL: blob(Self.handPath(-1)), handR: blob(Self.handPath(1)),
                       footL: blob(Self.footPath(-1)), footR: blob(Self.footPath(1)))
    }

    static func inkBounds(_ p: MochiPose) -> CGRect {
        let bt = CGAffineTransform(translationX: 0, y: bodyPivot.y).scaledBy(x: p.sx, y: p.sy).translatedBy(x: 0, y: -bodyPivot.y)
        var paths = [bodyPath().copy(using: [bt])!]
        for (side, a) in [(-1 as CGFloat, p.handL), (1, p.handR)] {
            let o = handPivot(side: side, p)
            var t = CGAffineTransform(translationX: o.x, y: o.y).rotated(by: a)
            paths.append(handPath(side).copy(using: &t)!)
        }
        for (side, lift) in [(-1 as CGFloat, p.footL), (1, p.footR)] {
            let o = footPivot(side: side, lift: lift, sx: p.sx)
            var t = CGAffineTransform(translationX: o.x, y: o.y)
            paths.append(footPath(side).copy(using: &t)!)
        }
        return StickerArt.inkBounds(paths)
    }

    private func drawBody(_ body: CGPath, _ c: CGContext) {
        StickerArt.gradient(body, grad, c)
        c.saveGState()
        c.addPath(body); c.clip()
        // 左上一块软高光，两边淡淡的腮红
        c.setFillColor(CGColor(gray: 1, alpha: 0.45))
        c.fillEllipse(in: CGRect(x: -22, y: 30, width: 13, height: 8))
        c.setFillColor(blush)
        for side: CGFloat in [-1, 1] { c.fillEllipse(in: CGRect(x: side * 16 - 5, y: 16, width: 10, height: 5.5)) }
        StickerArt.photoShadow(at: CGPoint(x: 0, y: Self.neckY + 2), radius: 26, c)
        PhotoDetails.berry(c)
        c.restoreGState()
        StickerArt.stroke(body, line, c)
    }
}

/// 团子造型：照片里的头坐在一个软团子上，一蹦一蹦地走
@MainActor final class MochiRig: PetRig {
    let root = CALayer()
    private let head = HeadLayer()
    private let body = StickerPart(), handL = StickerPart(), handR = StickerPart(), footL = StickerPart(), footR = StickerPart()
    private let template: BodyTemplate
    private var neckY: CGFloat { MochiBodyPainter.neckY }

    private var transition = PoseBlend<(p: MochiPose, tilt: CGFloat, hop: CGFloat, headDY: CGFloat, lean: CGFloat)>()
    private var tilted = CGAffineTransform.identity
    var headRect: CGRect { head.rect(neckY: neckY).applying(tilted) }
    var faceShown: Int? { head.faceShown }
    func setOutfit(_ o: Outfit) { head.outfit = o }
    var outfitShown: Outfit { head.outfitShown }
    var hitRect: CGRect { CGRect(x: -34, y: 0, width: 68, height: neckY + 8).applying(tilted) }
    private var figure = Figure(head: nil, body: .zero)

    init(assets: PetAssets, template: BodyTemplate) {
        self.template = template
        StickerBody([footL, footR, body, handL, handR]).add(to: root)
        head.layer.position = CGPoint(x: 0, y: neckY)
        root.addSublayer(head.layer)
        setAssets(assets)
        pose(MochiPose())
    }

    func setAssets(_ a: PetAssets) {
        head.set(a.head, face: a.face, maxW: 100, maxH: 96)
        figure = Figure(head: (a.head, head.rect(neckY: neckY)), body: MochiBodyPainter.inkBounds(MochiPose()).insetBy(dx: 5, dy: 5), feetHalfWidth: 17)
        let sp = MochiBodyPainter(main: template.main.resolve(shirt: a.shirt)).sprites()
        body.set(sp.body)
        handL.set(sp.handL); handR.set(sp.handR)
        footL.set(sp.footL); footR.set(sp.footR)
    }

    private func pose(_ p: MochiPose) {
        typealias P = MochiBodyPainter
        body.place(P.bodyPivot, CGAffineTransform(scaleX: p.sx, y: p.sy))
        handL.place(P.handPivot(side: -1, p), CGAffineTransform(rotationAngle: -p.handL))
        handR.place(P.handPivot(side: 1, p), CGAffineTransform(rotationAngle: p.handR))
        footL.place(P.footPivot(side: -1, lift: p.footL, sx: p.sx), .identity)
        footR.place(P.footPivot(side: 1, lift: p.footR, sx: p.sx), .identity)
    }

    /// 头跟着身子的顶部走（身子压扁时头往下沉）
    private func neck(_ p: MochiPose) -> CGFloat { MochiBodyPainter.bodyPivot.y + (neckY - MochiBodyPainter.bodyPivot.y) * p.sy }

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(s.breathTime * 2.4))
        var p = MochiPose()
        var tilt: CGFloat = 0, hop: CGFloat = 0, headDY: CGFloat = 0, lean: CGFloat = 0
        var turn = CGAffineTransform.identity

        switch s.mode {
        case .idle:
            p.sy = 1 + br * 0.035; p.sx = 1 - br * 0.02
            p.handL = br * 0.12; p.handR = br * 0.12
            tilt = CGFloat(sin(t * 0.9)) * 0.05
        case .walking:
            // 一蹦一蹦：离地时拉长，落地时压扁
            let ph = s.walkPhase * 0.5
            let up = CGFloat(sin(ph) * sin(ph))
            hop = up * 11
            let contact = max(0, 1 - up * 2.2)
            p.sy = 1 - contact * 0.12 + up * 0.05; p.sx = 1 + contact * 0.1 - up * 0.03
            p.handL = 0.3 + up * 0.5; p.handR = 0.3 + up * 0.5
            p.footL = up * 2; p.footR = up * 2
            tilt = -s.facing * 0.06 + CGFloat(sin(ph * 2)) * 0.04
        case .sleeping:
            let b2 = CGFloat(sin(t * 1.3))
            p.sy = 0.9 + b2 * 0.03; p.sx = 1.06 - b2 * 0.02
            tilt = 0.34; headDY = -2 + b2 * 1
            p.handL = -0.25; p.handR = -0.25
        case .dragging:
            // 被拎起来：拉成长条，小手小脚晃
            let w = CGFloat(sin(t * 10))
            p.sy = 1.12; p.sx = 0.9
            p.handL = 0.9 + w * 0.3; p.handR = 0.9 - w * 0.3
            p.footL = -2 + w; p.footR = -2 - w
            lean = -s.swing * 0.14; tilt = s.swing * 0.08
        case .falling:
            lean = -s.swing * 0.14; tilt = s.swing * 0.08
            let w = CGFloat(sin(t * 14))
            p.sy = 1.08; p.sx = 0.94
            p.handL = 1.6 + w * 0.2; p.handR = 1.6 - w * 0.2
        case .eating:
            let ch = abs(CGFloat(sin(s.modeTime * 13)))
            p.sy = 1 - ch * 0.08; p.sx = 1 + ch * 0.06
            headDY = -ch * 2
            p.handL = 0.8 + ch * 0.2; p.handR = 0.8 + ch * 0.2
            tilt = CGFloat(sin(s.modeTime * 6)) * 0.05
        case .happy:
            let w = CGFloat(sin(t * 12))
            let up = abs(CGFloat(sin(t * 9)))
            hop = up * 12
            p.sy = 1 + up * 0.06 - (1 - up) * 0.06; p.sx = 2 - p.sy
            p.handL = 1.7 + w * 0.35; p.handR = 1.7 - w * 0.35
            tilt = CGFloat(sin(t * 9)) * 0.12
        case .excited:
            let j = CGFloat(sin(t * 16))
            p.sy = 1 + j * 0.04; p.sx = 1 - j * 0.03
            p.handL = 0.6 + j * 0.25; p.handR = 0.6 - j * 0.25
            tilt = CGFloat(sin(t * 5)) * 0.06
        case .docked:
            lean = -s.facing * 0.16
            tilt = -s.facing * 0.12 + CGFloat(sin(t * 0.9)) * 0.03
            p.sy = 1 + br * 0.03
            if s.reveal > 0.5 {
                let wave = 1.9 + CGFloat(sin(t * 12)) * 0.4
                if s.facing < 0 { p.handL = wave } else { p.handR = wave }
            }
        case .sitting:
            let e = s.ease(0.3)
            p.sy = 1 - 0.07 * e + br * 0.03; p.sx = 1 + 0.05 * e - br * 0.02
            p.handL = -0.2 + br * 0.08; p.handR = -0.2 + br * 0.08
            tilt = CGFloat(sin(t * 0.8)) * 0.06
            if s.perched {
                // 坐在窗口顶边上：身子往下沉一点，两只小脚垂下来轮流晃
                hop = -9 * e
                let k = CGFloat(sin(t * 3.2))
                p.footL = (-7 + k * 3) * e; p.footR = (-7 - k * 3) * e
            }
        case .lying:
            // 摊成一滩
            let e = s.ease(0.45)
            let b2 = CGFloat(sin(t * 1.6))
            p.sy = 1 - 0.28 * e + b2 * 0.02; p.sx = 1 + 0.22 * e - b2 * 0.015
            p.handL = -0.55 * e; p.handR = -0.55 * e
            tilt = 0.12 * e * -s.facing + CGFloat(sin(t * 0.7)) * 0.04
        case .rolling:
            turn = figure.grounded(s.rollAngle(radius: figure.center))
            p.handL = 0.6; p.handR = 0.6
            p.sy = 0.96; p.sx = 1.03
        case .stretching:
            let k = s.stretchAmount
            p.sy = 1 + 0.16 * k; p.sx = 1 - 0.08 * k
            p.handL = 0.2 + 1.9 * k; p.handR = 0.2 + 1.9 * k
            hop = 2 * k
            tilt = CGFloat(sin(s.modeTime * 3)) * 0.06 * k
        }

        let gesture = s.quietGesture
        tilt += 0.115 * gesture.turn
        headDY += 3.5 * gesture.lift
        p.handL += 0.36 * gesture.lift; p.handR += 0.36 * gesture.lift
        (p, tilt, hop, headDY, lean) = transition.sample(s, (p, tilt, hop, headDY, lean)) { old, k in
            func blend(_ a: CGFloat, _ b: CGFloat) -> CGFloat { a + (b - a) * k }
            var body = p
            body.sx = blend(old.p.sx, p.sx)
            body.sy = blend(old.p.sy, p.sy)
            body.handL = blend(old.p.handL, p.handL)
            body.handR = blend(old.p.handR, p.handR)
            body.footL = blend(old.p.footL, p.footL)
            body.footR = blend(old.p.footR, p.footR)
            return (body, blend(old.tilt, tilt),
                    blend(old.hop, hop),
                    blend(old.headDY, headDY),
                    blend(old.lean, lean))
        }

        // 拿着道具：左手扇扇子、右手举牌、两只手捧着、敲键盘
        switch s.holding {
        case .fan?: p.handL = 1.6 + CGFloat(sin(t * 11)) * 0.25
        case .sign?: p.handR = 1.2
        case .file?, .book?: p.handL = 0.8; p.handR = 0.8
        case .keyboard?: p.handL = 0.25 + CGFloat(sin(t * 17)) * 0.15; p.handR = 0.25 + CGFloat(sin(t * 17 + 1.7)) * 0.15
        case nil: break
        }
        pose(p)
        tilt -= 0.13 * s.look.x
        headDY += 3.2 * s.look.y
        head.layer.position = CGPoint(x: 0, y: neck(p) + headDY)
        head.layer.setAffineTransform(CGAffineTransform(rotationAngle: tilt))
        head.express(s)
        root.setAffineTransform(turn.concatenating(CGAffineTransform(translationX: 0, y: hop)).rotated(by: lean)
            .scaledBy(x: 2 - s.squash, y: s.squash))
        tilted = s.mode == .rolling ? turn : .identity
    }
}
