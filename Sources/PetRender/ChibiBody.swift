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
    let skin: CGColor, skinTop: CGColor, skinBottom: CGColor, skinLine: CGColor
    let hood: CGColor, hoodLine: CGColor, hoodInside: CGColor        // 领口：帽圈、线、开口里面的暗面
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

        // 照片平均出来的肤色偏灰，提一点饱和度再上色
        let warm = RGB(r: 0.62, g: 0.24, b: 0.16)
        let tone = Tone.vivid(s, 1.12)
        skin = tone.cg
        skinTop = Tone.mix(tone, Tone.white, 0.07).cg
        skinBottom = Tone.mix(tone, warm, 0.06).cg
        skinLine = Tone.mix(tone.scaled(0.66), warm, 0.22).cg
        let collar = outfit == .tracksuit ? a : shirt
        hood = Tone.mix(collar, Tone.white, 0.09).cg
        hoodLine = Tone.line(for: collar).cg
        hoodInside = Tone.mix(collar.scaled(0.5), warm.scaled(0.5), 0.25).cg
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
    static let neckY: CGFloat = 52           // 头图的下沿（下巴在它上面约 5 点，中间露出脖子）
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
        let t = StickerArt.pair([torso, Self.neckPath()], scale: StickerArt.photoScale) { c in self.drawTorso(torso, c) }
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
        var paths: [CGPath] = [torsoPath(), neckPath()].map { $0.copy(using: [torsoT])! }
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

    /// 脖子：上端伸进头后面（抬头、点头时不断开），下端收在领口里
    static func neckPath() -> CGPath {
        let p = CGMutablePath()
        p.move(to: CGPoint(x: -7.4, y: 66))
        p.addQuadCurve(to: CGPoint(x: -9, y: 50), control: CGPoint(x: -7, y: 54))
        p.addQuadCurve(to: CGPoint(x: 9, y: 50), control: CGPoint(x: 0, y: 44.5))
        p.addQuadCurve(to: CGPoint(x: 7.4, y: 66), control: CGPoint(x: 7, y: 54))
        p.closeSubpath()
        return p
    }

    private func drawNeck(_ c: CGContext) {
        let p = Self.neckPath()
        StickerArt.gradient(p, StickerArt.gradient(pal.skinBottom, pal.skin), c)
        c.saveGState()
        c.addPath(p); c.clip()
        StickerArt.softShadow(at: CGPoint(x: 0, y: 59), width: 17, height: 8.5, alpha: 0.5, c)    // 下巴的影子
        c.restoreGState()
        StickerArt.stroke(p, pal.skinLine, c, width: 0.9)
    }

    /// 领口开口：里面是衣服内侧的暗面，脖子从里面伸出来
    private func drawOpening(_ hole: CGPath, _ c: CGContext) {
        StickerArt.fill(hole, pal.hoodInside, c)
        c.saveGState()
        c.addPath(hole); c.clip()
        drawNeck(c)
        c.restoreGState()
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
        c.restoreGState()
        StickerArt.stroke(torso, pal.shirtLine, c)
        // 衣服轮廓线压过了脖子，把领口以上那一截补回来
        c.saveGState()
        c.clip(to: CGRect(x: -20, y: Self.topY - 1.4, width: 40, height: 20))
        drawNeck(c)
        c.restoreGState()
    }

    /// 卫衣：罗纹下摆 + 袋鼠口袋 + 一圈软帽领，正面兜住脖子
    private func drawHoodieFront(_ box: CGRect, _ c: CGContext) {
        c.setFillColor(pal.shirtRib.copy(alpha: 0.8)!)
        c.fill(CGRect(x: box.minX, y: box.minY - 1, width: box.width, height: Self.hemY + 4.5 - box.minY + 1))
        let pocket = CGMutablePath()
        pocket.move(to: CGPoint(x: -15.5, y: 25.5))
        pocket.addLine(to: CGPoint(x: 15.5, y: 25.5))
        pocket.addQuadCurve(to: CGPoint(x: 11, y: 37), control: CGPoint(x: 14.5, y: 33.5))
        pocket.addLine(to: CGPoint(x: -11, y: 37))
        pocket.addQuadCurve(to: CGPoint(x: -15.5, y: 25.5), control: CGPoint(x: -14.5, y: 33.5))
        StickerArt.gradient(pocket, shirtGrad, c)
        StickerArt.stroke(pocket, pal.shirtLine, c, width: 0.9)

        let hood = CGMutablePath()
        hood.move(to: CGPoint(x: -23, y: 60))
        hood.addCurve(to: CGPoint(x: 0, y: 41.5), control1: CGPoint(x: -25, y: 48), control2: CGPoint(x: -13, y: 41.5))
        hood.addCurve(to: CGPoint(x: 23, y: 60), control1: CGPoint(x: 13, y: 41.5), control2: CGPoint(x: 25, y: 48))
        hood.closeSubpath()
        StickerArt.gradient(hood, StickerArt.gradient(pal.hood, pal.shirtBottom), c)
        StickerArt.stroke(hood, pal.hoodLine, c, width: 1.1)
        let hole = CGPath(ellipseIn: CGRect(x: -13, y: 47.2, width: 26, height: 17.6), transform: nil)
        drawOpening(hole, c)
        StickerArt.stroke(hole, pal.hoodLine, c, width: 1)

        // 两根帽绳，从帽圈里垂到口袋上沿
        for x: CGFloat in [-6.5, 6.5] {
            c.setStrokeColor(pal.cord)
            c.setLineWidth(2)
            c.move(to: CGPoint(x: x, y: 44)); c.addLine(to: CGPoint(x: x * 1.04, y: 38.5))
            c.strokePath()
            c.setFillColor(pal.cord)
            c.fillEllipse(in: CGRect(x: x * 1.04 - 1.9, y: 35.5, width: 3.8, height: 4.2))
        }
        PhotoDetails.star(c)
    }

    private static func polygon(_ points: [(CGFloat, CGFloat)]) -> CGPath {
        let p = CGMutablePath()
        p.addLines(between: points.map { CGPoint(x: $0.0, y: $0.1) })
        p.closeSubpath()
        return p
    }

    /// 西装：V 领里露出脖子、白衬衫和领带，翻领，一颗扣子，两个口袋盖
    private func drawSuitFront(_ box: CGRect, _ c: CGContext) {
        StickerArt.fill(Self.polygon([(-13, 60), (0, 30), (13, 60)]), pal.inner, c)
        drawNeck(c)
        // 领带：往下变宽、尖头，上面压一个领结
        let blade = Self.polygon([(-1.8, 45), (1.8, 45), (3.8, 33), (0, 29), (-3.8, 33)])
        let knot = Self.polygon([(-3, 48.6), (3, 48.6), (2, 44.6), (-2, 44.6)])
        StickerArt.fill(blade, pal.accent, c)
        StickerArt.stroke(blade, pal.accentLine, c, width: 0.8)
        StickerArt.fill(knot, pal.accentDark, c)
        StickerArt.stroke(knot, pal.accentLine, c, width: 0.8)
        // 衬衫领尖压在脖子两侧
        for side: CGFloat in [-1, 1] {
            let collar = Self.polygon([(side * 1.2, 48.8), (side * 8.4, 56), (side * 12.5, 54), (side * 7, 43.6)])
            StickerArt.fill(collar, pal.inner, c)
            StickerArt.stroke(collar, pal.innerLine, c, width: 0.7)
        }
        // 翻领：V 领两边各一片，颜色比外套亮一点
        for side: CGFloat in [-1, 1] {
            let lapel = Self.polygon([(side * 12, 60), (side * 0.4, 29.5), (side * 9, 38), (side * 14, 42),
                                      (side * 11.6, 44.6), (side * 18, 50), (side * 19, 60)])
            StickerArt.gradient(lapel, StickerArt.gradient(pal.hood, pal.shirtTop), c)
            StickerArt.stroke(lapel, pal.shirtLine, c, width: 0.9)
        }
        // 门襟：V 领底部到下摆，下摆处微微分开
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.85)!)
        c.setLineWidth(1)
        c.move(to: CGPoint(x: 0.4, y: 29.5)); c.addLine(to: CGPoint(x: 0.8, y: 22))
        c.addLine(to: CGPoint(x: 3.5, y: box.minY - 1))
        c.strokePath()
        // 扣子
        let button = CGPath(ellipseIn: CGRect(x: 2, y: 23.6, width: 3.6, height: 3.6), transform: nil)
        StickerArt.fill(button, CGColor(red: 0.95, green: 0.75, blue: 0.42, alpha: 1), c)
        StickerArt.stroke(button, CGColor(red: 0.54, green: 0.42, blue: 0.24, alpha: 1), c, width: 0.7)
        // 口袋盖
        for side: CGFloat in [-1, 1] {
            c.move(to: CGPoint(x: side * 9.5, y: 26)); c.addLine(to: CGPoint(x: side * 19, y: 26.5))
        }
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.7)!)
        c.setLineWidth(1.1)
        c.strokePath()
    }

    /// 运动校服：白色衣身，肩膀是色块，翻开的立领，中间一条拉链，下摆一圈色块罗纹
    private func drawTracksuitFront(_ box: CGRect, _ c: CGContext) {
        let yoke = CGMutablePath()
        yoke.move(to: CGPoint(x: -32, y: 39))
        yoke.addCurve(to: CGPoint(x: 0, y: 41), control1: CGPoint(x: -18, y: 41), control2: CGPoint(x: -10, y: 45))
        yoke.addCurve(to: CGPoint(x: 32, y: 39), control1: CGPoint(x: 10, y: 45), control2: CGPoint(x: 18, y: 41))
        yoke.addLine(to: CGPoint(x: 32, y: 64)); yoke.addLine(to: CGPoint(x: -32, y: 64))
        yoke.closeSubpath()
        StickerArt.gradient(yoke, StickerArt.gradient(pal.hood, pal.accent), c)
        StickerArt.stroke(yoke, pal.accentLine, c, width: 0.9)
        // 下摆罗纹
        c.setFillColor(pal.accent)
        c.fill(CGRect(x: box.minX, y: box.minY - 1, width: box.width, height: Self.hemY + 4 - box.minY + 1))
        // 拉链
        c.setStrokeColor(pal.innerLine)
        c.setLineWidth(1.1)
        c.move(to: CGPoint(x: 0, y: 46)); c.addLine(to: CGPoint(x: 0, y: box.minY - 1))
        c.strokePath()
        drawOpening(CGPath(ellipseIn: CGRect(x: -11.5, y: 47.5, width: 23, height: 17), transform: nil), c)
        for side: CGFloat in [-1, 1] {
            let collar = CGMutablePath()
            collar.move(to: CGPoint(x: side * 0.4, y: 45.5))
            collar.addQuadCurve(to: CGPoint(x: side * 13.5, y: 58), control: CGPoint(x: side * 9, y: 48))
            collar.addLine(to: CGPoint(x: side * 18.5, y: 54))
            collar.addQuadCurve(to: CGPoint(x: side * 0.4, y: 40.5), control: CGPoint(x: side * 13, y: 42))
            collar.closeSubpath()
            StickerArt.gradient(collar, StickerArt.gradient(pal.hood, pal.accent), c)
            StickerArt.stroke(collar, pal.accentLine, c, width: 0.9)
        }
        // 拉链头
        let pull = CGPath(roundedRect: CGRect(x: -1.6, y: 35.5, width: 3.2, height: 5.4), cornerWidth: 1.4, cornerHeight: 1.4, transform: nil)
        StickerArt.fill(pull, CGColor(red: 0.86, green: 0.88, blue: 0.92, alpha: 1), c)
        StickerArt.stroke(pull, pal.accentLine, c, width: 0.8)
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
            c.setFillColor(pal.shoeLine.copy(alpha: 0.18)!)
            c.fill(CGRect(x: sb.minX, y: sb.minY, width: sb.width, height: 2.8))
            c.restoreGState()
            StickerArt.fill(CGPath(ellipseIn: CGRect(x: sb.midX - 0.3, y: sb.maxY - 3.6, width: 5.6, height: 2), transform: nil), CGColor(gray: 1, alpha: 0.9), c)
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
            // 袖子：从肩膀往下，粗细差不多，袖口圆
            let s = CGMutablePath()
            s.move(to: CGPoint(x: -6, y: 1))
            s.addQuadCurve(to: CGPoint(x: 6, y: 1), control: CGPoint(x: 0, y: 7.5))
            s.addCurve(to: CGPoint(x: 6.2, y: -15), control1: CGPoint(x: 6.6, y: -5), control2: CGPoint(x: 6.6, y: -10))
            s.addQuadCurve(to: CGPoint(x: -6.2, y: -15), control: CGPoint(x: 0, y: -18.5))
            s.addCurve(to: CGPoint(x: -6, y: 1), control1: CGPoint(x: -6.6, y: -10), control2: CGPoint(x: -6.6, y: -5))
            s.closeSubpath()
            sleeve = s
            hand = gesture.path
        }
    }

    private func drawArm(_ a: Arm, _ c: CGContext) {
        a.gesture.paint(a.hand, pal, in: c)
        StickerArt.gradient(a.sleeve, shirtGrad, c)
        c.saveGState()
        c.addPath(a.sleeve); c.clip()
        switch pal.outfit {
        case .tracksuit:
            // 双白条随袖子整体摆动
            c.setFillColor(pal.accent)
            c.fill(CGRect(x: -9, y: -12.5, width: 18, height: 22))
            c.setFillColor(pal.inner)
            for x: CGFloat in [-3, 1.2] { c.fill(CGRect(x: x, y: -12.5, width: 1.8, height: 22)) }
        case .suit:
            // 袖口露一点白衬衫
            c.setFillColor(pal.inner)
            c.fill(CGRect(x: -9, y: -20, width: 18, height: 6.2))
        default:
            c.setFillColor(pal.shirtRib.copy(alpha: 0.6)!)
            c.fill(CGRect(x: -9, y: -20, width: 18, height: 7.6))
        }
        c.restoreGState()
        StickerArt.stroke(a.sleeve, pal.shirtLine, c)
    }
}

/// 圆手：一颗圆拳头加一个小拇指包，和默认团子、猫爪是一个画法。
/// 手腕藏在袖口里。左右共用一份矢量原图，随手臂镜像。
enum PhotoHand: CaseIterable {
    case rest, grip, open

    var path: CGPath {
        func oval(_ x: CGFloat, _ y: CGFloat, _ rx: CGFloat, _ ry: CGFloat, _ angle: CGFloat = 0) -> CGPath {
            CGPath(ellipseIn: CGRect(x: -rx, y: -ry, width: rx * 2, height: ry * 2),
                   transform: [CGAffineTransform(translationX: x, y: y).rotated(by: angle)])
        }
        return switch self {
        case .rest: oval(-0.6, -20.6, 5.5, 5.8).union(oval(4.3, -19.4, 2, 3.5, 0.45))
        case .grip: oval(-0.4, -20.2, 5.4, 5.4).union(oval(3.4, -18, 2, 2.8, 0.9))
        // 张手时手臂往外抬，拇指长在外侧才会朝上（长在内侧就成了「点踩」）
        case .open: oval(0.6, -21.2, 5.7, 6.3).union(oval(-5.2, -18.8, 2.1, 3.9, -0.95))
        }
    }

    func paint(_ path: CGPath, _ pal: ChibiPalette, in c: CGContext) {
        StickerArt.gradient(path, StickerArt.gradient(pal.skinTop, pal.skinBottom), c)
        // 袖口落在手背上的影子
        c.saveGState()
        c.addPath(path); c.clip()
        StickerArt.softShadow(at: CGPoint(x: 0, y: -15.2), width: 8, height: 3.4, alpha: 0.3, c)
        c.restoreGState()
        StickerArt.stroke(path, pal.skinLine, c, width: 1.1)
    }
}
