import CoreGraphics
import PetCore

/// 大头Q版身体某一帧的姿势。角度单位是弧度，正数 = 逆时针（y 轴向上）。
/// 手臂：左臂负数 = 往外张开，右臂正数 = 往外张开。腿绕胯部转。
struct ChibiPose {
    var legL: CGFloat = 0, legR: CGFloat = 0
    var liftL: CGFloat = 0, liftR: CGFloat = 0
    var armL: CGFloat = -0.14, armR: CGFloat = 0.14
    var torsoSY: CGFloat = 1        // 呼吸：身体以下摆为支点微微伸缩
    var legSYL: CGFloat = 1, legSYR: CGFloat = 1   // 腿朝前伸 / 晃的时候正面看变短
    var bodyHidden = false          // 趴着时身子藏在头后面
}

/// Q版人身体用的一套颜色。卫衣：从照片里取的衣服色和肤色推出来；西装、校服：按模板的主色 / 点缀色
struct ChibiPalette {
    let outfit: BodyOutfit
    let shirtTop: CGColor, shirtBottom: CGColor, shirtRib: CGColor, shirtLine: CGColor
    let pantsTop: CGColor, pantsBottom: CGColor, pantsLine: CGColor
    let skin: CGColor, skinLine: CGColor
    let shoe: CGColor, shoeLine: CGColor
    let cord: CGColor            // 帽绳：衣服很浅时用深色，否则用白色
    let accent: CGColor, accentDark: CGColor, accentLine: CGColor   // 领带 / 校服色块
    let inner: CGColor, innerLine: CGColor                          // 西装里面的白衬衫

    /// 卫衣（第一版的大头Q版）
    init(shirt: RGB, skin s: RGB) { self.init(outfit: .hoodie, main: shirt, accent: shirt, skin: s) }

    init(outfit: BodyOutfit, main shirt: RGB, accent a: RGB, skin s: RGB) {
        self.outfit = outfit
        let lum = Tone.luminance(shirt)
        shirtTop = Tone.mix(shirt, Tone.white, 0.14).cg
        shirtBottom = shirt.scaled(0.9).cg
        shirtRib = shirt.scaled(0.8).cg
        // 深色衣服用偏亮的线，浅色衣服用加深的线，保证手臂压在身体前面时分得清
        shirtLine = Tone.line(for: shirt).cg

        let pants: RGB
        switch outfit {
        case .suit: pants = shirt.scaled(0.82)                 // 西裤和外套一个颜色，稍深
        case .tracksuit: pants = a                             // 校服裤子是色块的颜色
        default:
            // 卫衣：默认牛仔蓝；衣服本身是蓝色系就换成卡其色，免得上下糊成一片
            let denim = RGB(r: 0.30, g: 0.37, b: 0.54), khaki = RGB(r: 0.80, g: 0.70, b: 0.55)
            pants = Tone.distance(shirt, denim) < 0.32 ? khaki : denim
        }
        pantsTop = Tone.mix(pants, Tone.white, 0.06).cg
        pantsBottom = pants.scaled(0.88).cg
        pantsLine = (outfit == .hoodie ? pants.scaled(0.62) : Tone.line(for: pants)).cg

        skin = s.cg
        skinLine = Tone.mix(s.scaled(0.72), RGB(r: 0.55, g: 0.25, b: 0.2), 0.25).cg
        switch outfit {
        case .suit:          // 深棕皮鞋
            shoe = RGB(r: 0.26, g: 0.17, b: 0.14).cg; shoeLine = RGB(r: 0.13, g: 0.08, b: 0.07).cg
        case .tracksuit:     // 小白鞋
            shoe = RGB(r: 0.97, g: 0.97, b: 0.96).cg; shoeLine = RGB(r: 0.58, g: 0.60, b: 0.64).cg
        default:
            shoe = RGB(r: 1, g: 0.96, b: 0.89).cg; shoeLine = RGB(r: 0.53, g: 0.38, b: 0.29).cg
        }
        cord = lum > 0.78 ? shirt.scaled(0.55).cg : CGColor(gray: 0.97, alpha: 1)
        // 领带和外套颜色太接近（藏青衬衫配藏青西装）就把领带调亮，免得看不见
        let a = outfit == .suit && Tone.distance(a, shirt) < 0.3 ? Tone.mix(a, Tone.white, 0.5) : a
        accent = a.cg
        accentDark = a.scaled(0.82).cg
        accentLine = Tone.line(for: a).cg
        inner = RGB(r: 0.98, g: 0.98, b: 0.97).cg
        innerLine = RGB(r: 0.66, g: 0.68, b: 0.73).cg
    }

    static func luminance(_ c: RGB) -> Double { Tone.luminance(c) }
}

/// 大头Q版身体的全部部件图（每个部件两张：白色贴纸底和上色的本体）
struct ChibiSprites {
    let torso: ChibiSprite, torsoWhite: ChibiSprite
    let legL: ChibiSprite, legLWhite: ChibiSprite
    let legR: ChibiSprite, legRWhite: ChibiSprite
    let arms: [PhotoHand: StickerPair]
    var arm: ChibiSprite { arms[.rest]!.color }
    var armWhite: ChibiSprite { arms[.rest]!.white }
}

/// 大头Q版的身体：圆滚滚的上衣、短手短脚、圆头鞋，外面一圈和照片头一样的白色贴纸描边。
/// 衣服有几套（`BodyOutfit`）：卫衣（口袋、帽绳）、西装（白衬衫、领带）、运动校服（色块、拉链、裤子侧边白条）。
/// 身材、关节位置都一样，所以动作通用。
///
/// 每个部件只在换颜色时画一次，之后每一帧只是由 Core Animation 转动、移动这些图（不占 CPU）。
/// 坐标原点 = 脚底中心，y 向上，单位是点。
final class ChibiBodyPainter {
    static let scale = StickerArt.photoScale

    // 尺寸
    static let hemY: CGFloat = 20            // 衣服下摆（下面露出一截裤腿）
    static let topY: CGFloat = 57            // 领口（会被头挡住）
    static let hemHalf: CGFloat = 27         // 下摆半宽
    static let shoulderHalf: CGFloat = 20    // 肩膀半宽
    static let hipX: CGFloat = 8, hipY: CGFloat = 24
    static let shoulderX: CGFloat = 18, shoulderY: CGFloat = 46
    static let outline = StickerArt.outline
    static let line = StickerArt.line

    static let shadowOpacity = StickerArt.shadowOpacity
    static let shadowOffset = StickerArt.shadowOffset
    static let shadowRadius = StickerArt.shadowRadius

    private let pal: ChibiPalette
    private let shirtGrad: CGGradient, pantsGrad: CGGradient

    convenience init(shirt: RGB, skin: RGB) { self.init(ChibiPalette(shirt: shirt, skin: skin)) }

    init(_ pal: ChibiPalette) {
        self.pal = pal
        shirtGrad = StickerArt.gradient(pal.shirtTop, pal.shirtBottom)
        pantsGrad = StickerArt.gradient(pal.pantsTop, pal.pantsBottom)
    }

    /// 画出全部部件图（换照片 / 换颜色时调用一次）
    func sprites() -> ChibiSprites {
        let torso = Self.torsoPath()
        let legs = [-1 as CGFloat, 1].map { Leg(side: $0) }

        // 身体是按脚底坐标画的，换成以支点（下摆中心）为原点
        let t = StickerArt.pair([torso], scale: StickerArt.photoScale) { c in self.drawTorso(torso, c) }
            .offset(CGPoint(x: -Self.torsoPivot.x, y: -Self.torsoPivot.y))
        let l = legs.map { leg in StickerArt.pair(leg.parts, scale: StickerArt.photoScale) { c in self.drawLeg(leg, c) } }
        let arms = Dictionary(uniqueKeysWithValues: PhotoHand.allCases.map { gesture in
            let arm = Arm(gesture)
            return (gesture, StickerArt.pair(arm.parts, scale: StickerArt.photoScale) { c in self.drawArm(arm, c) })
        })
        return ChibiSprites(torso: t.color, torsoWhite: t.white, legL: l[0].color, legLWhite: l[0].white,
                            legR: l[1].color, legRWhite: l[1].white, arms: arms)
    }

    // MARK: 支点（部件图贴在身体上的位置）

    static let torsoPivot = CGPoint(x: 0, y: hemY)     // 身体以下摆为支点伸缩（呼吸）
    static func hipPivot(side: CGFloat, lift: CGFloat) -> CGPoint { CGPoint(x: side * hipX, y: hipY + lift) }
    /// 身体伸缩时肩膀跟着上下
    static func shoulderPivot(side: CGFloat, torsoSY: CGFloat) -> CGPoint {
        CGPoint(x: side * shoulderX, y: hemY + (shoulderY - hemY) * torsoSY)
    }

    /// 某个姿势下整个身体（连描边和投影）占多大地方。用来检查窗口装得下、不会被切掉
    static func inkBounds(_ p: ChibiPose) -> CGRect {
        let torsoT = CGAffineTransform(translationX: 0, y: hemY).scaledBy(x: 1, y: p.torsoSY).translatedBy(x: 0, y: -hemY)
        var paths: [CGPath] = [torsoPath().copy(using: [torsoT])!]
        for (side, angle, lift) in [(-1 as CGFloat, p.legL, p.liftL), (1, p.legR, p.liftR)] {
            let o = hipPivot(side: side, lift: lift)
            let t = CGAffineTransform(translationX: o.x, y: o.y).rotated(by: angle)
            paths += Leg(side: side).parts.map { $0.copy(using: [t])! }
        }
        for (side, angle) in [(-1 as CGFloat, p.armL), (1, p.armR)] {
            let o = shoulderPivot(side: side, torsoSY: p.torsoSY)
            let t = CGAffineTransform(translationX: o.x, y: o.y).rotated(by: angle).scaledBy(x: -side, y: 1)
            for hand in PhotoHand.allCases {
                paths += Arm(hand).parts.map { $0.copy(using: [t])! }
            }
        }
        return StickerArt.inkBounds(paths)
    }

    // MARK: 上衣

    /// A 字小上衣：肩膀圆、下摆微微张开
    static func torsoPath() -> CGPath {
        let hw = hemHalf, sw = shoulderHalf, top = topY, hem = hemY, r: CGFloat = 8
        // 从领口顺时针画一圈：右肩 → 右侧 → 下摆 → 左侧 → 左肩
        let closed = CGMutablePath()
        closed.move(to: CGPoint(x: 0, y: top))
        closed.addCurve(to: CGPoint(x: sw + 2, y: top - 9),
                        control1: CGPoint(x: sw * 0.62, y: top), control2: CGPoint(x: sw + 1, y: top - 2))
        closed.addCurve(to: CGPoint(x: hw, y: hem + r),
                        control1: CGPoint(x: sw + 5, y: top - 17), control2: CGPoint(x: hw + 1, y: hem + 13))
        closed.addQuadCurve(to: CGPoint(x: hw - r, y: hem - 0.5), control: CGPoint(x: hw, y: hem - 0.5))
        closed.addQuadCurve(to: CGPoint(x: -(hw - r), y: hem - 0.5), control: CGPoint(x: 0, y: hem - 2.6))
        closed.addQuadCurve(to: CGPoint(x: -hw, y: hem + r), control: CGPoint(x: -hw, y: hem - 0.5))
        closed.addCurve(to: CGPoint(x: -(sw + 2), y: top - 9),
                        control1: CGPoint(x: -(hw + 1), y: hem + 13), control2: CGPoint(x: -(sw + 5), y: top - 17))
        closed.addCurve(to: CGPoint(x: 0, y: top),
                        control1: CGPoint(x: -(sw + 1), y: top - 2), control2: CGPoint(x: -sw * 0.62, y: top))
        closed.closeSubpath()
        return closed
    }

    private func drawTorso(_ torso: CGPath, _ c: CGContext) {
        let box = torso.boundingBox
        c.saveGState()
        c.addPath(torso); c.clip()
        c.drawLinearGradient(shirtGrad, start: CGPoint(x: 0, y: box.maxY), end: CGPoint(x: 0, y: box.minY), options: [])
        switch pal.outfit {
        case .suit: drawSuitFront(box, c)
        case .tracksuit: drawTracksuitFront(box, c)
        default: drawHoodieFront(box, c)
        }
        if pal.outfit == .hoodie {
            // 双层帽沿留在肩部裁切范围内，避免手臂抬起时露出断口。
            let rim = CGMutablePath()
            rim.move(to: CGPoint(x: -21, y: 46))
            rim.addQuadCurve(to: CGPoint(x: 0, y: 46), control: CGPoint(x: -15, y: 57))
            rim.addQuadCurve(to: CGPoint(x: 21, y: 46), control: CGPoint(x: 15, y: 56))
            StickerArt.stroke(rim, pal.shirtLine, c, width: 8)
            StickerArt.stroke(rim, pal.shirtTop, c, width: 6)
            StickerArt.stroke(rim, CGColor(gray: 1, alpha: 0.28), c, width: 1.6)
        }
        // 头在肩膀上投下的软影子
        StickerArt.photoShadow(at: CGPoint(x: 0, y: Self.shoulderY + 5), c)
        c.restoreGState()

        StickerArt.stroke(torso, pal.shirtLine, c)

        if pal.outfit == .hoodie {
            PhotoDetails.star(c)
            // 两根帽绳，从下巴底下垂下来
            for x: CGFloat in [-5.5, 5.5] {
                c.setStrokeColor(pal.cord)
                c.setLineWidth(1.8)
                c.move(to: CGPoint(x: x, y: box.maxY - 6)); c.addLine(to: CGPoint(x: x * 1.1, y: box.maxY - 17))
                c.strokePath()
                c.setFillColor(pal.cord)
                c.fillEllipse(in: CGRect(x: x * 1.1 - 1.8, y: box.maxY - 19.5, width: 3.6, height: 3.6))
            }
        }
    }

    /// 卫衣：罗纹下摆 + 袋鼠口袋
    private func drawHoodieFront(_ box: CGRect, _ c: CGContext) {
        c.setFillColor(pal.shirtRib)
        c.fill(CGRect(x: box.minX, y: box.minY - 1, width: box.width, height: Self.hemY + 5 - box.minY + 1))
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.55)!)
        c.setLineWidth(1)
        c.move(to: CGPoint(x: box.minX, y: Self.hemY + 5)); c.addLine(to: CGPoint(x: box.maxX, y: Self.hemY + 5))
        c.strokePath()
        c.setFillColor(pal.shirtLine.copy(alpha: 0.24)!)
        for x in stride(from: -21, through: 21, by: 3) {
            c.fill(CGRect(x: x, y: 20, width: 1, height: 4))
        }
        let pocket = CGMutablePath()
        let py = Self.hemY + 6.5, ph: CGFloat = 11, pw: CGFloat = 15, pt: CGFloat = 11
        pocket.move(to: CGPoint(x: -pw, y: py))
        pocket.addLine(to: CGPoint(x: pw, y: py))
        pocket.addQuadCurve(to: CGPoint(x: pt, y: py + ph), control: CGPoint(x: pw - 1, y: py + ph * 0.7))
        pocket.addLine(to: CGPoint(x: -pt, y: py + ph))
        pocket.addQuadCurve(to: CGPoint(x: -pw, y: py), control: CGPoint(x: -(pw - 1), y: py + ph * 0.7))
        StickerArt.fill(pocket, pal.shirtBottom, c)
        StickerArt.stroke(pocket, pal.shirtLine.copy(alpha: 0.7)!, c, width: 1)
    }

    /// 西装：V 领里露出白衬衫和领带，翻领，一颗扣子，两个口袋盖
    private func drawSuitFront(_ box: CGRect, _ c: CGContext) {
        let top = box.maxY + 2, vBottom: CGFloat = 31
        // 白衬衫（V 领开口）
        let shirt = CGMutablePath()
        shirt.move(to: CGPoint(x: -12, y: top))
        shirt.addLine(to: CGPoint(x: 0, y: vBottom))
        shirt.addLine(to: CGPoint(x: 12, y: top))
        shirt.closeSubpath()
        StickerArt.fill(shirt, pal.inner, c)
        // 领带：领结 + 往下变宽、尖头
        for side: CGFloat in [-1, 1] {
            let collar = CGMutablePath()
            collar.move(to: CGPoint(x: 0, y: 50))
            collar.addLine(to: CGPoint(x: side * 10, y: 56))
            collar.addLine(to: CGPoint(x: side * 6, y: 44))
            collar.closeSubpath()
            StickerArt.fill(collar, CGColor(gray: 1, alpha: 1), c)
            StickerArt.stroke(collar, pal.innerLine, c, width: 0.65)
        }
        let knotY: CGFloat = 46
        let knot = CGMutablePath()
        knot.move(to: CGPoint(x: -2.6, y: knotY + 3.6)); knot.addLine(to: CGPoint(x: 2.6, y: knotY + 3.6))
        knot.addLine(to: CGPoint(x: 1.7, y: knotY)); knot.addLine(to: CGPoint(x: -1.7, y: knotY)); knot.closeSubpath()
        let blade = CGMutablePath()
        blade.move(to: CGPoint(x: -1.7, y: knotY))
        blade.addLine(to: CGPoint(x: 1.7, y: knotY))
        blade.addLine(to: CGPoint(x: 3.4, y: 29.5))
        blade.addLine(to: CGPoint(x: 0, y: 26))
        blade.addLine(to: CGPoint(x: -3.4, y: 29.5))
        blade.closeSubpath()
        StickerArt.fill(blade, pal.accent, c)
        StickerArt.fill(knot, pal.accentDark, c)
        StickerArt.stroke(blade, pal.accentLine, c, width: 0.8)
        StickerArt.stroke(knot, pal.accentLine, c, width: 0.8)
        // 翻领：V 领两边各一片，颜色比外套亮一点
        for side: CGFloat in [-1, 1] {
            let lapel = CGMutablePath()
            lapel.move(to: CGPoint(x: side * 12, y: top))
            lapel.addLine(to: CGPoint(x: side * 0.8, y: vBottom - 0.5))
            lapel.addLine(to: CGPoint(x: side * 7, y: 40))
            lapel.addLine(to: CGPoint(x: side * 12.5, y: 44))
            lapel.addLine(to: CGPoint(x: side * 16, y: top - 6))
            lapel.closeSubpath()
            StickerArt.fill(lapel, pal.shirtTop, c)
            StickerArt.stroke(lapel, pal.shirtLine.copy(alpha: 0.85)!, c, width: 1)
        }
        // 门襟：V 领底部到下摆，下摆处微微分开
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.8)!)
        c.setLineWidth(1)
        c.move(to: CGPoint(x: 0.8, y: vBottom)); c.addLine(to: CGPoint(x: 0.8, y: Self.hemY + 3))
        c.addLine(to: CGPoint(x: 4, y: box.minY - 1))
        c.strokePath()
        // 扣子
        c.setFillColor(CGColor(red: 0.93, green: 0.74, blue: 0.45, alpha: 1))
        c.fillEllipse(in: CGRect(x: 2.6, y: 25.5, width: 3.1, height: 3.1))
        // 口袋盖
        for side: CGFloat in [-1, 1] {
            c.move(to: CGPoint(x: side * 9, y: 26)); c.addLine(to: CGPoint(x: side * 19, y: 26.5))
        }
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.7)!)
        c.strokePath()
    }

    /// 运动校服：白色衣身，肩膀和领子是色块，中间一条拉链，下摆一圈色块罗纹
    private func drawTracksuitFront(_ box: CGRect, _ c: CGContext) {
        // 肩膀色块：从腋下斜着往领口收
        let yoke = CGMutablePath()
        yoke.move(to: CGPoint(x: box.minX - 2, y: 40))
        yoke.addCurve(to: CGPoint(x: -7, y: box.maxY + 2), control1: CGPoint(x: -16, y: 41), control2: CGPoint(x: -9, y: 47))
        yoke.addLine(to: CGPoint(x: 7, y: box.maxY + 2))
        yoke.addCurve(to: CGPoint(x: box.maxX + 2, y: 40), control1: CGPoint(x: 9, y: 47), control2: CGPoint(x: 16, y: 41))
        yoke.addLine(to: CGPoint(x: box.maxX + 2, y: box.maxY + 2))
        yoke.addLine(to: CGPoint(x: box.minX - 2, y: box.maxY + 2))
        yoke.closeSubpath()
        StickerArt.fill(yoke, pal.accent, c)
        // 色块下面一道白色细边（校服上常见的白滚边）
        let piping = CGMutablePath()
        piping.move(to: CGPoint(x: box.minX - 2, y: 38.6))
        piping.addCurve(to: CGPoint(x: -7.6, y: box.maxY + 2), control1: CGPoint(x: -16.6, y: 39.6), control2: CGPoint(x: -9.8, y: 46))
        piping.move(to: CGPoint(x: box.maxX + 2, y: 38.6))
        piping.addCurve(to: CGPoint(x: 7.6, y: box.maxY + 2), control1: CGPoint(x: 16.6, y: 39.6), control2: CGPoint(x: 9.8, y: 46))
        StickerArt.stroke(piping, pal.accentDark, c, width: 0.9)
        // 下摆罗纹
        c.setFillColor(pal.accent)
        c.fill(CGRect(x: box.minX, y: box.minY - 1, width: box.width, height: Self.hemY + 4.5 - box.minY + 1))
        // 拉链
        c.setStrokeColor(pal.shirtLine)
        c.setLineWidth(1.1)
        c.move(to: CGPoint(x: 0, y: box.maxY)); c.addLine(to: CGPoint(x: 0, y: box.minY - 1))
        c.strokePath()
        for side: CGFloat in [-1, 1] {
            let collar = CGMutablePath()
            collar.move(to: CGPoint(x: side * 3, y: 48))
            collar.addQuadCurve(to: CGPoint(x: side * 14, y: 52), control: CGPoint(x: side * 9, y: 48))
            StickerArt.stroke(collar, pal.accentLine, c, width: 6)
            StickerArt.stroke(collar, pal.accent, c, width: 4.5)
        }
        // 拉链头
        let pull = CGPath(roundedRect: CGRect(x: -1.6, y: 40, width: 3.2, height: 5.2), cornerWidth: 1.2, cornerHeight: 1.2, transform: nil)
        StickerArt.fill(pull, CGColor(gray: 0.78, alpha: 1), c)
        StickerArt.stroke(pull, pal.shirtLine, c, width: 0.7)
    }

    // MARK: 腿

    /// 一条腿，原点 = 胯部
    private struct Leg {
        let side: CGFloat
        let pants: CGPath, shoe: CGPath
        var parts: [CGPath] { [pants, shoe] }
        init(side: CGFloat) {
            self.side = side
            // 裤腿：顶端藏进衣服里
            pants = CGPath(roundedRect: CGRect(x: -6.75, y: -18, width: 13.5, height: 24), cornerWidth: 6.75, cornerHeight: 6.75, transform: nil)
            // 圆头鞋，稍微朝外
            shoe = CGPath(ellipseIn: CGRect(x: -10 + side * 1.5, y: -24, width: 20, height: 11.5), transform: nil)
        }
    }

    private func drawLeg(_ l: Leg, _ c: CGContext) {
        StickerArt.gradient(l.pants, pantsGrad, c)
        if pal.outfit == .tracksuit {
            // 裤子外侧一道白条
            c.saveGState()
            c.addPath(l.pants); c.clip()
            c.setStrokeColor(pal.inner)
            c.setLineWidth(1.8)
            c.move(to: CGPoint(x: l.side * 4.2, y: 8)); c.addLine(to: CGPoint(x: l.side * 4.2, y: -20))
            c.strokePath()
            c.restoreGState()
        }
        StickerArt.stroke(l.pants, pal.pantsLine, c)

        StickerArt.fill(l.shoe, pal.shoe, c)
        let sb = l.shoe.boundingBox
        if pal.outfit == .hoodie {
            c.saveGState()
            c.addPath(l.shoe); c.clip()
            c.setFillColor(pal.shoeLine.copy(alpha: 0.32)!)
            c.fill(CGRect(x: sb.minX, y: sb.minY, width: sb.width, height: 2.8))
            for x: CGFloat in [-2, 1] {
                c.fill(CGRect(x: sb.midX + x, y: sb.midY, width: 1.2, height: 3.5))
            }
            c.restoreGState()
        } else if pal.outfit == .tracksuit {
            // 小白鞋：鞋底一道色边
            c.saveGState()
            c.addPath(l.shoe); c.clip()
            c.setFillColor(pal.accent)
            c.fill(CGRect(x: sb.minX, y: sb.minY, width: sb.width, height: 2.6))
            c.restoreGState()
        } else {
            c.setFillColor(CGColor(gray: 1, alpha: pal.outfit == .suit ? 0.38 : 0.28))
            c.fillEllipse(in: CGRect(x: sb.midX - 5 + l.side * 1.5, y: sb.maxY - 4.5, width: 7, height: 2.6))
        }
        StickerArt.stroke(l.shoe, pal.shoeLine, c)
    }

    // MARK: 手臂

    /// 一只手臂，原点 = 肩膀
    private struct Arm {
        let sleeve: CGPath, hand: CGPath
        var parts: [CGPath] { [sleeve, hand] }
        let gesture: PhotoHand
        init(_ gesture: PhotoHand = .rest) {
            self.gesture = gesture
            // 袖子：从肩膀往下，末端稍细
            let s = CGMutablePath()
            s.move(to: CGPoint(x: -6, y: 1))
            s.addQuadCurve(to: CGPoint(x: 6, y: 1), control: CGPoint(x: 0, y: 7.5))
            s.addLine(to: CGPoint(x: 5.2, y: -16))
            s.addQuadCurve(to: CGPoint(x: -5.2, y: -16), control: CGPoint(x: 0, y: -19))
            s.closeSubpath()
            sleeve = s
            hand = gesture.path
        }
    }

    private func drawArm(_ a: Arm, _ c: CGContext) {
        a.gesture.paint(a.hand, skin: pal.skin, line: pal.skinLine, in: c)
        StickerArt.gradient(a.sleeve, shirtGrad, c)
        switch pal.outfit {
        case .tracksuit:
            // 双白条随袖子整体摆动
            c.saveGState()
            c.addPath(a.sleeve); c.clip()
            c.setFillColor(pal.accent)
            c.fill(CGRect(x: -8, y: -13, width: 16, height: 22))
            c.setStrokeColor(pal.inner)
            c.setLineWidth(1.6)
            for x: CGFloat in [-1.8, 1.8] {
                c.move(to: CGPoint(x: x, y: 6)); c.addLine(to: CGPoint(x: x, y: -13))
            }
            c.strokePath()
            c.restoreGState()
        case .suit:
            // 袖口露一点白衬衫
            c.saveGState()
            c.addPath(a.sleeve); c.clip()
            c.setFillColor(pal.inner)
            c.fill(CGRect(x: -8, y: -19, width: 16, height: 7))
            c.restoreGState()
        default:
            c.saveGState()
            c.addPath(a.sleeve); c.clip()
            c.setFillColor(pal.shirtRib)
            c.fill(CGRect(x: -9, y: -17, width: 18, height: 6))
            c.restoreGState()
        }
        StickerArt.stroke(a.sleeve, pal.shirtLine, c)
        if pal.outfit == .hoodie {
            for x: CGFloat in [-4, -2, 0, 2, 4] {
                c.setFillColor(pal.shirtLine.copy(alpha: 0.32)!)
                c.fill(CGRect(x: x, y: -15, width: 0.6, height: 4))
            }
        }
    }
}

/// 手腕与袖口重叠。左右共用一份矢量原图，随手臂镜像。
enum PhotoHand: CaseIterable {
    case rest, grip, open

    var path: CGPath {
        let p = CGMutablePath()
        p.move(to: CGPoint(x: -4, y: -14))
        func curve(_ x: CGFloat, _ y: CGFloat, _ a: CGFloat, _ b: CGFloat) {
            p.addQuadCurve(to: CGPoint(x: x, y: y), control: CGPoint(x: a, y: b))
        }
        switch self {
        case .rest:
            curve(-5, -22, -6, -18)
            curve(4, -23, -3, -29)
            curve(5, -18, 9, -22)
        case .grip:
            curve(-6, -21, -7, -17)
            curve(1, -25, -5, -26)
            curve(5, -22, 6, -25)
            curve(5, -17, 9, -20)
        case .open:
            curve(-6, -21, -6, -17)
            curve(-3, -24, -7, -29)
            curve(0, -25, -2, -31)
            curve(3, -24, 2, -30)
            curve(5, -21, 6, -27)
            curve(6, -17, 10, -18)
        }
        curve(4, -14, 5, -16)
        p.closeSubpath()
        return p
    }

    func paint(_ path: CGPath, skin: CGColor, line: CGColor, in c: CGContext) {
        StickerArt.fill(path, skin, c)
        StickerArt.gradient(path, StickerArt.gradient(CGColor(gray: 1, alpha: 0.25),
                                                     CGColor(red: 1, green: 0.32, blue: 0.2, alpha: 0.13)), c)
        StickerArt.stroke(path, line, c, width: 1.1)
        let fold = CGMutablePath()
        fold.move(to: CGPoint(x: 5, y: -21))
        fold.addQuadCurve(to: CGPoint(x: self == .grip ? -1 : 3, y: -19), control: CGPoint(x: 2, y: -22))
        if self == .grip {
            for x: CGFloat in [-2, 1] {
                fold.move(to: CGPoint(x: x, y: -24.6))
                fold.addLine(to: CGPoint(x: x, y: -22.6))
            }
        }
        StickerArt.stroke(fold, line, c, width: 0.85)
        c.setFillColor(CGColor(gray: 1, alpha: 0.6))
        c.fillEllipse(in: CGRect(x: -4, y: -21, width: 1.6, height: 2.6))
    }
}
