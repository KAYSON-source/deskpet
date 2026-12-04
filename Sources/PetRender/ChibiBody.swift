import CoreGraphics
import PetCore

/// 大头Q版身体某一帧的姿势。角度单位是弧度，正数 = 逆时针（y 轴向上）。
/// 手臂：左臂负数 = 往外张开，右臂正数 = 往外张开。腿绕胯部转。
struct ChibiPose {
    var legL: CGFloat = 0, legR: CGFloat = 0
    var liftL: CGFloat = 0, liftR: CGFloat = 0
    var armL: CGFloat = -0.14, armR: CGFloat = 0.14
    var torsoSY: CGFloat = 1        // 呼吸：身体以下摆为支点微微伸缩
}

/// 身体用的一套颜色，从照片里取的衣服色和肤色推出来
struct ChibiPalette {
    let shirtTop: CGColor, shirtBottom: CGColor, shirtRib: CGColor, shirtLine: CGColor
    let pantsTop: CGColor, pantsBottom: CGColor, pantsLine: CGColor
    let skin: CGColor, skinLine: CGColor
    let shoe: CGColor, shoeLine: CGColor
    let cord: CGColor            // 帽绳：衣服很浅时用深色，否则用白色

    init(shirt: RGB, skin s: RGB) {
        let lum = Self.luminance(shirt)
        shirtTop = Self.mix(shirt, .white, 0.14).cg
        shirtBottom = shirt.scaled(0.9).cg
        shirtRib = shirt.scaled(0.8).cg
        // 深色衣服用偏亮的线，浅色衣服用加深的线，保证手臂压在身体前面时分得清
        shirtLine = (lum < 0.22 ? Self.mix(shirt, .white, 0.38) : Self.mix(shirt.scaled(0.62), .black, 0.08)).cg

        // 裤子：默认牛仔蓝；衣服本身是蓝色系就换成卡其色，免得上下糊成一片
        let denim = RGB(r: 0.30, g: 0.37, b: 0.54), khaki = RGB(r: 0.80, g: 0.70, b: 0.55)
        let pants = Self.distance(shirt, denim) < 0.32 ? khaki : denim
        pantsTop = Self.mix(pants, .white, 0.06).cg
        pantsBottom = pants.scaled(0.88).cg
        pantsLine = pants.scaled(0.62).cg

        skin = s.cg
        skinLine = Self.mix(s.scaled(0.72), RGB(r: 0.55, g: 0.25, b: 0.2), 0.25).cg
        shoe = RGB(r: 0.32, g: 0.26, b: 0.27).cg
        shoeLine = RGB(r: 0.2, g: 0.16, b: 0.17).cg
        cord = lum > 0.78 ? shirt.scaled(0.55).cg : CGColor(gray: 0.97, alpha: 1)
    }

    static func luminance(_ c: RGB) -> Double { 0.299 * c.r + 0.587 * c.g + 0.114 * c.b }
    static func distance(_ a: RGB, _ b: RGB) -> Double {
        ((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b)).squareRoot()
    }
    static func mix(_ a: RGB, _ b: RGB, _ t: Double) -> RGB {
        RGB(r: a.r + (b.r - a.r) * t, g: a.g + (b.g - a.g) * t, b: a.b + (b.b - a.b) * t)
    }
}

private extension RGB {
    static let white = RGB(r: 1, g: 1, b: 1)
    static let black = RGB(r: 0, g: 0, b: 0)
}

/// 一个部件画好的图。rect 是这张图在部件自己坐标系里的范围，原点就是它转动 / 伸缩的支点（胯、肩、下摆中心）
struct ChibiSprite {
    let image: CGImage
    let rect: CGRect
}

/// 大头Q版身体的全部部件图。每个部件两张：白色贴纸底（white）和上色的本体（color）
struct ChibiSprites {
    let torso: ChibiSprite, torsoWhite: ChibiSprite
    let legL: ChibiSprite, legLWhite: ChibiSprite
    let legR: ChibiSprite, legRWhite: ChibiSprite
    let arm: ChibiSprite, armWhite: ChibiSprite     // 左右手臂形状一样，共用一张
}

/// 大头Q版的身体：上衣（圆滚滚的小卫衣，带口袋和帽绳）、短手短脚、圆头鞋，外面一圈和照片头一样的白色贴纸描边。
///
/// 每个部件只在换颜色时画一次，之后每一帧只是由 Core Animation 转动、移动这些图（不占 CPU）。
/// 白色贴纸底全部叠在所有彩色部件下面，所以手臂、腿怎么动，描边看起来都是一整圈连起来的。
/// 坐标原点 = 脚底中心，y 向上，单位是点。
final class ChibiBodyPainter {
    static let scale: CGFloat = 2

    // 尺寸
    static let hemY: CGFloat = 20            // 衣服下摆（下面露出一截裤腿）
    static let topY: CGFloat = 57            // 领口（会被头挡住）
    static let hemHalf: CGFloat = 27         // 下摆半宽
    static let shoulderHalf: CGFloat = 20    // 肩膀半宽
    static let hipX: CGFloat = 8, hipY: CGFloat = 24
    static let shoulderX: CGFloat = 18, shoulderY: CGFloat = 46
    static let outline: CGFloat = 3.2        // 白色描边宽度
    static let line: CGFloat = 1.3           // 内部线稿宽度

    // 贴纸底下的投影（加在白色底那一组图层上）
    static let shadowOpacity: Float = 0.22
    static let shadowOffset = CGSize(width: 0, height: -0.8)
    static let shadowRadius: CGFloat = 1.4

    private let pal: ChibiPalette
    private let shirtGrad: CGGradient, pantsGrad: CGGradient, neckShade: CGGradient

    init(shirt: RGB, skin: RGB) {
        pal = ChibiPalette(shirt: shirt, skin: skin)
        let cs = Bitmap.sRGB
        shirtGrad = CGGradient(colorsSpace: cs, colors: [pal.shirtTop, pal.shirtBottom] as CFArray, locations: [0, 1])!
        pantsGrad = CGGradient(colorsSpace: cs, colors: [pal.pantsTop, pal.pantsBottom] as CFArray, locations: [0, 1])!
        neckShade = CGGradient(colorsSpace: cs, colors: [CGColor(gray: 0, alpha: 0.24), CGColor(gray: 0, alpha: 0)] as CFArray,
                               locations: [0, 1])!
    }

    /// 画出全部部件图（换照片 / 换颜色时调用一次）
    func sprites() -> ChibiSprites {
        let torso = Self.torsoPath()
        let legs = [-1 as CGFloat, 1].map { Leg(side: $0) }
        let arm = Arm()
        // 身体是按脚底坐标画的，换成以支点（下摆中心）为原点
        func fromPivot(_ s: ChibiSprite) -> ChibiSprite {
            ChibiSprite(image: s.image, rect: s.rect.offsetBy(dx: -Self.torsoPivot.x, dy: -Self.torsoPivot.y))
        }
        return ChibiSprites(
            torso: fromPivot(Self.sprite(around: [torso], pad: Self.line) { c in self.drawTorso(torso, c) }),
            torsoWhite: fromPivot(Self.white([torso])),
            legL: Self.sprite(around: legs[0].parts, pad: Self.line) { c in self.drawLeg(legs[0], c) },
            legLWhite: Self.white(legs[0].parts),
            legR: Self.sprite(around: legs[1].parts, pad: Self.line) { c in self.drawLeg(legs[1], c) },
            legRWhite: Self.white(legs[1].parts),
            arm: Self.sprite(around: arm.parts, pad: Self.line) { c in self.drawArm(arm, c) },
            armWhite: Self.white(arm.parts))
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
            let t = CGAffineTransform(translationX: o.x, y: o.y).rotated(by: angle)
            paths += Arm().parts.map { $0.copy(using: [t])! }
        }
        let box = paths.reduce(CGRect.null) { $0.union($1.boundingBox) }
        let shadow = shadowRadius * 2
        return box.insetBy(dx: -(outline + shadow), dy: -(outline + shadow))
            .offsetBy(dx: shadowOffset.width, dy: shadowOffset.height)
    }

    // MARK: 画图

    /// 把若干路径周围（外扩 pad）画成一张图
    private static func sprite(around paths: [CGPath], pad: CGFloat, _ draw: (CGContext) -> Void) -> ChibiSprite {
        let box = paths.reduce(CGRect.null) { $0.union($1.boundingBox) }.insetBy(dx: -(pad + 1), dy: -(pad + 1)).integral
        let img = Bitmap.render(Int(box.width * scale), Int(box.height * scale)) { c in
            c.scaleBy(x: scale, y: scale)
            c.translateBy(x: -box.minX, y: -box.minY)
            c.setLineJoin(.round)
            c.setLineCap(.round)
            draw(c)
        }
        return ChibiSprite(image: img, rect: box)
    }

    /// 白色贴纸底：轮廓往外加粗 outline
    private static func white(_ paths: [CGPath]) -> ChibiSprite {
        sprite(around: paths, pad: outline) { c in
            c.setFillColor(.white)
            c.setStrokeColor(.white)
            c.setLineWidth(outline * 2)
            for p in paths { c.addPath(p); c.drawPath(using: .fillStroke) }
        }
    }

    /// A 字小卫衣：肩膀圆、下摆微微张开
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
        // 罗纹下摆
        c.setFillColor(pal.shirtRib)
        c.fill(CGRect(x: box.minX, y: box.minY - 1, width: box.width, height: Self.hemY + 5 - box.minY + 1))
        c.setStrokeColor(pal.shirtLine.copy(alpha: 0.55)!)
        c.setLineWidth(1)
        c.move(to: CGPoint(x: box.minX, y: Self.hemY + 5)); c.addLine(to: CGPoint(x: box.maxX, y: Self.hemY + 5))
        c.strokePath()
        do {
            // 卫衣口袋
            let pocket = CGMutablePath()
            let py = Self.hemY + 6.5, ph: CGFloat = 11, pw: CGFloat = 15, pt: CGFloat = 11
            pocket.move(to: CGPoint(x: -pw, y: py))
            pocket.addLine(to: CGPoint(x: pw, y: py))
            pocket.addQuadCurve(to: CGPoint(x: pt, y: py + ph), control: CGPoint(x: pw - 1, y: py + ph * 0.7))
            pocket.addLine(to: CGPoint(x: -pt, y: py + ph))
            pocket.addQuadCurve(to: CGPoint(x: -pw, y: py), control: CGPoint(x: -(pw - 1), y: py + ph * 0.7))
            c.addPath(pocket)
            c.setFillColor(pal.shirtBottom)
            c.fillPath()
            c.addPath(pocket)
            c.setStrokeColor(pal.shirtLine.copy(alpha: 0.7)!)
            c.setLineWidth(1)
            c.strokePath()
        }
        // 头在肩膀上投下的软影子
        c.saveGState()
        c.translateBy(x: 0, y: box.maxY + 1)
        c.scaleBy(x: 1, y: 0.42)
        c.drawRadialGradient(neckShade, startCenter: .zero, startRadius: 0, endCenter: .zero, endRadius: 30, options: [])
        c.restoreGState()
        c.restoreGState()

        stroke(torso, pal.shirtLine, c)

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
        let box = l.pants.boundingBox
        c.saveGState()
        c.addPath(l.pants); c.clip()
        c.drawLinearGradient(pantsGrad, start: CGPoint(x: 0, y: box.maxY), end: CGPoint(x: 0, y: box.minY), options: [])
        c.restoreGState()
        stroke(l.pants, pal.pantsLine, c)

        c.addPath(l.shoe)
        c.setFillColor(pal.shoe)
        c.fillPath()
        let sb = l.shoe.boundingBox
        c.setFillColor(CGColor(gray: 1, alpha: 0.28))
        c.fillEllipse(in: CGRect(x: sb.midX - 5 + l.side * 1.5, y: sb.maxY - 4.5, width: 7, height: 2.6))
        stroke(l.shoe, pal.shoeLine, c)
    }

    /// 一只手臂，原点 = 肩膀
    private struct Arm {
        let sleeve: CGPath, hand: CGPath
        var parts: [CGPath] { [sleeve, hand] }
        init() {
            // 袖子：从肩膀往下，末端稍细
            let s = CGMutablePath()
            s.move(to: CGPoint(x: -6, y: 1))
            s.addQuadCurve(to: CGPoint(x: 6, y: 1), control: CGPoint(x: 0, y: 7.5))
            s.addLine(to: CGPoint(x: 5.2, y: -16))
            s.addQuadCurve(to: CGPoint(x: -5.2, y: -16), control: CGPoint(x: 0, y: -19))
            s.closeSubpath()
            sleeve = s
            hand = CGPath(ellipseIn: CGRect(x: -6.25, y: -26, width: 12.5, height: 12.5), transform: nil)
        }
    }

    private func drawArm(_ a: Arm, _ c: CGContext) {
        c.addPath(a.sleeve)
        c.setFillColor(pal.shirtBottom)
        c.fillPath()
        stroke(a.sleeve, pal.shirtLine, c)
        c.addPath(a.hand)
        c.setFillColor(pal.skin)
        c.fillPath()
        stroke(a.hand, pal.skinLine, c)
    }

    private func stroke(_ p: CGPath, _ color: CGColor, _ c: CGContext) {
        c.addPath(p)
        c.setStrokeColor(color)
        c.setLineWidth(Self.line)
        c.strokePath()
    }
}
