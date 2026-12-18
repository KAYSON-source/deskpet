import AppKit
import PetCore

// MARK: - 画装扮

/// 帽子、眼镜、脖子上的：全是程序画的贴纸风（彩色本体 + 白色贴纸底 + 线稿），和身体一个风格。
/// 每件画在自己的坐标系里（点，y 向上），原点就是挂的位置：帽子 = 帽檐中间，眼镜 = 两眼中间，脖子上的 = 下巴尖
enum AccessoryArt {
    static let scale: CGFloat = 3
    static let outline: CGFloat = 2.2

    private static func rgb(_ r: Double, _ g: Double, _ b: Double, _ a: Double = 1) -> CGColor {
        CGColor(srgbRed: r, green: g, blue: b, alpha: a)
    }
    private static func line(_ r: Double, _ g: Double, _ b: Double) -> CGColor { Tone.line(for: RGB(r: r, g: g, b: b)).cg }

    /// shapes 往外加粗一圈白色当贴纸底，再在上面画 draw
    static func render(_ shapes: [CGPath], outline: CGFloat = outline, _ draw: (CGContext) -> Void) -> ChibiSprite {
        let box = shapes.reduce(CGRect.null) { $0.union($1.boundingBox) }.insetBy(dx: -(outline + 2), dy: -(outline + 2)).integral
        let img = Bitmap.render(max(1, Int(box.width * scale)), max(1, Int(box.height * scale))) { c in
            c.scaleBy(x: scale, y: scale)
            c.translateBy(x: -box.minX, y: -box.minY)
            c.setLineJoin(.round)
            c.setLineCap(.round)
            c.setFillColor(.white)
            c.setStrokeColor(.white)
            c.setLineWidth(outline * 2)
            for p in shapes { c.addPath(p); c.drawPath(using: .fillStroke) }
            draw(c)
        }
        return ChibiSprite(image: img, rect: box)
    }

    private static func fill(_ c: CGContext, _ p: CGPath, _ col: CGColor) { c.addPath(p); c.setFillColor(col); c.fillPath() }
    private static func stroke(_ c: CGContext, _ p: CGPath, _ col: CGColor, _ w: CGFloat) {
        c.addPath(p); c.setStrokeColor(col); c.setLineWidth(w); c.strokePath()
    }
    private static func circle(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat) -> CGPath {
        CGPath(ellipseIn: CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r), transform: nil)
    }
    private static func lineW(_ w: CGFloat) -> CGFloat { max(0.9, min(1.6, w * 0.016)) }

    // MARK: 帽子（w = 头在帽檐那儿的宽度）

    static func hat(_ k: HatKind, width w: CGFloat) -> ChibiSprite {
        switch k {
        case .beanie: return beanie(w)
        case .cap: return cap(w)
        case .party: return party(w)
        case .crown: return crown(w)
        }
    }

    /// 毛线帽：圆顶 + 翻边罗纹 + 顶上一个毛球
    private static func beanie(_ w: CGFloat) -> ChibiSprite {
        let dome = CGMutablePath()
        dome.move(to: CGPoint(x: -0.47 * w, y: 0.08 * w))
        dome.addCurve(to: CGPoint(x: 0, y: 0.52 * w), control1: CGPoint(x: -0.49 * w, y: 0.38 * w), control2: CGPoint(x: -0.28 * w, y: 0.52 * w))
        dome.addCurve(to: CGPoint(x: 0.47 * w, y: 0.08 * w), control1: CGPoint(x: 0.28 * w, y: 0.52 * w), control2: CGPoint(x: 0.49 * w, y: 0.38 * w))
        dome.closeSubpath()
        let cuff = CGPath(roundedRect: CGRect(x: -0.52 * w, y: -0.07 * w, width: 1.04 * w, height: 0.2 * w),
                          cornerWidth: 0.07 * w, cornerHeight: 0.07 * w, transform: nil)
        let pom = circle(0, 0.55 * w, 0.1 * w)
        let main = (0.86, 0.37, 0.34), band = (0.76, 0.28, 0.27), cream = (0.99, 0.95, 0.88)
        let lw = lineW(w)
        return render([dome, cuff, pom]) { c in
            fill(c, pom, rgb(cream.0, cream.1, cream.2)); stroke(c, pom, line(0.85, 0.8, 0.7), lw)
            fill(c, dome, rgb(main.0, main.1, main.2))
            // 毛线的纹路
            c.saveGState(); c.addPath(dome); c.clip()
            c.setStrokeColor(line(main.0, main.1, main.2).copy(alpha: 0.35)!); c.setLineWidth(lw * 0.8)
            for i in -3...3 {
                let x = CGFloat(i) * 0.13 * w
                c.move(to: CGPoint(x: x, y: 0.1 * w))
                c.addQuadCurve(to: CGPoint(x: x * 0.5, y: 0.54 * w), control: CGPoint(x: x * 1.05, y: 0.36 * w))
            }
            c.strokePath(); c.restoreGState()
            stroke(c, dome, line(main.0, main.1, main.2), lw)
            fill(c, cuff, rgb(band.0, band.1, band.2))
            c.saveGState(); c.addPath(cuff); c.clip()
            c.setStrokeColor(line(band.0, band.1, band.2).copy(alpha: 0.45)!); c.setLineWidth(lw * 0.8)
            var x = -0.48 * w
            while x < 0.5 * w { c.move(to: CGPoint(x: x, y: -0.05 * w)); c.addLine(to: CGPoint(x: x, y: 0.11 * w)); x += 0.075 * w }
            c.strokePath(); c.restoreGState()
            stroke(c, cuff, line(band.0, band.1, band.2), lw)
        }
    }

    /// 棒球帽（正面）：半圆的帽顶、中间一道缝、顶上一颗扣子，下面一圈帽舌
    private static func cap(_ w: CGFloat) -> ChibiSprite {
        let crown = CGMutablePath()
        crown.move(to: CGPoint(x: -0.47 * w, y: 0.03 * w))
        crown.addCurve(to: CGPoint(x: 0, y: 0.47 * w), control1: CGPoint(x: -0.47 * w, y: 0.36 * w), control2: CGPoint(x: -0.27 * w, y: 0.47 * w))
        crown.addCurve(to: CGPoint(x: 0.47 * w, y: 0.03 * w), control1: CGPoint(x: 0.27 * w, y: 0.47 * w), control2: CGPoint(x: 0.47 * w, y: 0.36 * w))
        crown.closeSubpath()
        let bill = CGMutablePath()
        bill.move(to: CGPoint(x: -0.5 * w, y: 0.05 * w))
        bill.addQuadCurve(to: CGPoint(x: 0.5 * w, y: 0.05 * w), control: CGPoint(x: 0, y: 0.13 * w))
        bill.addQuadCurve(to: CGPoint(x: -0.5 * w, y: 0.05 * w), control: CGPoint(x: 0, y: -0.2 * w))
        bill.closeSubpath()
        let button = circle(0, 0.47 * w, 0.035 * w)
        let badge = circle(0, 0.24 * w, 0.075 * w)
        let main = (0.29, 0.5, 0.85), dark = (0.2, 0.36, 0.67)
        let lw = lineW(w)
        return render([crown, bill, button]) { c in
            fill(c, crown, rgb(main.0, main.1, main.2))
            let seams = CGMutablePath()
            seams.move(to: CGPoint(x: 0, y: 0.46 * w)); seams.addLine(to: CGPoint(x: 0, y: 0.33 * w))
            seams.move(to: CGPoint(x: -0.06 * w, y: 0.45 * w)); seams.addQuadCurve(to: CGPoint(x: -0.3 * w, y: 0.06 * w), control: CGPoint(x: -0.28 * w, y: 0.36 * w))
            seams.move(to: CGPoint(x: 0.06 * w, y: 0.45 * w)); seams.addQuadCurve(to: CGPoint(x: 0.3 * w, y: 0.06 * w), control: CGPoint(x: 0.28 * w, y: 0.36 * w))
            stroke(c, seams, line(main.0, main.1, main.2).copy(alpha: 0.6)!, lw * 0.8)
            fill(c, badge, rgb(1, 0.98, 0.94)); stroke(c, badge, line(main.0, main.1, main.2), lw * 0.8)
            fill(c, rgb(1, 0.78, 0.3), at: circle(0, 0.24 * w, 0.03 * w))
            stroke(c, crown, line(main.0, main.1, main.2), lw)
            fill(c, button, rgb(dark.0, dark.1, dark.2)); stroke(c, button, line(dark.0, dark.1, dark.2), lw * 0.7)
            fill(c, bill, rgb(dark.0, dark.1, dark.2)); stroke(c, bill, line(dark.0, dark.1, dark.2), lw)
        }
    }
    private static func fill(_ c: CGContext, _ col: CGColor, at p: CGPath) { fill(c, p, col) }

    /// 派对帽：斜条纹的尖帽子，帽尖一个毛球，帽底一圈毛边
    private static func party(_ w: CGFloat) -> ChibiSprite {
        let bw = 0.6 * w, h = 0.88 * w
        let cone = CGMutablePath()
        cone.move(to: CGPoint(x: -bw / 2, y: 0.02 * w))
        cone.addLine(to: CGPoint(x: 0.02 * w, y: h))
        cone.addLine(to: CGPoint(x: bw / 2, y: 0.02 * w))
        cone.closeSubpath()
        let trim = CGPath(roundedRect: CGRect(x: -bw / 2 - 0.04 * w, y: -0.05 * w, width: bw + 0.08 * w, height: 0.11 * w),
                          cornerWidth: 0.05 * w, cornerHeight: 0.05 * w, transform: nil)
        let pom = circle(0.02 * w, h, 0.075 * w)
        let pink = (0.98, 0.47, 0.62), yellow = (1.0, 0.84, 0.38)
        let lw = lineW(w)
        return render([cone, trim, pom]) { c in
            fill(c, cone, rgb(pink.0, pink.1, pink.2))
            c.saveGState(); c.addPath(cone); c.clip()
            c.setFillColor(rgb(yellow.0, yellow.1, yellow.2))
            var y = -0.3 * w
            while y < h {
                let band = CGMutablePath()
                band.move(to: CGPoint(x: -w, y: y)); band.addLine(to: CGPoint(x: w, y: y + 0.45 * w))
                band.addLine(to: CGPoint(x: w, y: y + 0.55 * w)); band.addLine(to: CGPoint(x: -w, y: y + 0.1 * w)); band.closeSubpath()
                c.addPath(band); c.fillPath()
                y += 0.22 * w
            }
            c.restoreGState()
            stroke(c, cone, line(pink.0, pink.1, pink.2), lw)
            fill(c, trim, rgb(0.99, 0.96, 0.9)); stroke(c, trim, line(0.85, 0.8, 0.72), lw)
            fill(c, pom, rgb(yellow.0, yellow.1, yellow.2)); stroke(c, pom, line(yellow.0, yellow.1, yellow.2), lw)
        }
    }

    /// 皇冠：金色五个尖，尖上和中间镶宝石
    private static func crown(_ w: CGFloat) -> ChibiSprite {
        let cw = 0.72 * w
        let body = CGMutablePath()
        body.move(to: CGPoint(x: -cw / 2, y: 0))
        body.addLine(to: CGPoint(x: -cw / 2, y: 0.3 * w))
        body.addLine(to: CGPoint(x: -cw / 4, y: 0.16 * w))
        body.addLine(to: CGPoint(x: 0, y: 0.36 * w))
        body.addLine(to: CGPoint(x: cw / 4, y: 0.16 * w))
        body.addLine(to: CGPoint(x: cw / 2, y: 0.3 * w))
        body.addLine(to: CGPoint(x: cw / 2, y: 0))
        body.closeSubpath()
        let band = CGPath(rect: CGRect(x: -cw / 2, y: 0, width: cw, height: 0.1 * w), transform: nil)
        let tips = [circle(-cw / 2, 0.3 * w, 0.035 * w), circle(0, 0.36 * w, 0.04 * w), circle(cw / 2, 0.3 * w, 0.035 * w)]
        let gold = (0.99, 0.8, 0.28), deep = (0.93, 0.64, 0.17)
        let lw = lineW(w)
        return render([body] + tips) { c in
            fill(c, body, rgb(gold.0, gold.1, gold.2))
            fill(c, band, rgb(deep.0, deep.1, deep.2))
            stroke(c, body, line(gold.0, gold.1, gold.2), lw)
            for (p, col) in zip(tips, [(0.35, 0.6, 0.95), (0.92, 0.25, 0.32), (0.35, 0.78, 0.5)]) {
                fill(c, p, rgb(col.0, col.1, col.2)); stroke(c, p, line(gold.0, gold.1, gold.2), lw * 0.8)
            }
            let gem = circle(0, 0.05 * w, 0.04 * w)
            fill(c, gem, rgb(0.92, 0.25, 0.32)); stroke(c, gem, line(deep.0, deep.1, deep.2), lw * 0.8)
            // 一点反光
            c.setFillColor(rgb(1, 1, 1, 0.7))
            c.addPath(circle(-cw / 2 + 0.07 * w, 0.2 * w, 0.02 * w)); c.fillPath()
        }
    }

    // MARK: 眼镜（d = 两眼距离）

    static func glasses(_ k: GlassesKind, eyeDistance d: CGFloat) -> ChibiSprite {
        let fw = max(1.1, 0.075 * d)            // 镜框粗细
        var lenses: [CGPath] = []
        let r = 0.42 * d
        switch k {
        case .round:
            lenses = [circle(-d / 2, 0, r), circle(d / 2, 0, r)]
        case .shades:
            lenses = [-1, 1].map { (s: CGFloat) in
                CGPath(roundedRect: CGRect(x: s * d / 2 - 0.46 * d, y: -0.32 * d, width: 0.92 * d, height: 0.62 * d),
                       cornerWidth: 0.24 * d, cornerHeight: 0.24 * d, transform: nil)
            }
        case .heart:
            lenses = [heart(-d / 2, -0.02 * d, 0.98 * d), heart(d / 2, -0.02 * d, 0.98 * d)]
        }
        let inner = k == .shades ? 0.46 * d : r
        let bridge = CGMutablePath()
        bridge.move(to: CGPoint(x: -d / 2 + inner * 0.92, y: 0.08 * d))
        bridge.addQuadCurve(to: CGPoint(x: d / 2 - inner * 0.92, y: 0.08 * d), control: CGPoint(x: 0, y: 0.2 * d))
        if k == .shades {
            bridge.move(to: CGPoint(x: -d / 2 - 0.3 * d, y: 0.29 * d)); bridge.addLine(to: CGPoint(x: d / 2 + 0.3 * d, y: 0.29 * d))
        }
        let temples = CGMutablePath()
        for s: CGFloat in [-1, 1] {
            temples.move(to: CGPoint(x: s * (d / 2 + inner * 0.98), y: 0.1 * d))
            temples.addLine(to: CGPoint(x: s * (d / 2 + inner + 0.14 * d), y: 0.14 * d))
        }
        let frame = CGMutablePath()
        lenses.forEach { frame.addPath($0) }
        frame.addPath(bridge); frame.addPath(temples)
        // 白色贴纸底只垫在镜框下面（镜片是透明的，不能垫白）
        let band = frame.copy(strokingWithWidth: fw, lineCap: .round, lineJoin: .round, miterLimit: 4)
        let (tint, rim): (CGColor, CGColor)
        switch k {
        case .round: (tint, rim) = (rgb(0.78, 0.9, 1, 0.22), rgb(0.27, 0.2, 0.16))
        case .shades: (tint, rim) = (rgb(0.07, 0.07, 0.09, 0.9), rgb(0.08, 0.08, 0.1))
        case .heart: (tint, rim) = (rgb(1, 0.42, 0.62, 0.55), rgb(0.86, 0.16, 0.42))
        }
        return render([band], outline: 1.3) { c in
            for l in lenses {
                fill(c, l, tint)
                // 镜片左上一道反光
                c.saveGState(); c.addPath(l); c.clip()
                let b = l.boundingBox
                c.setStrokeColor(rgb(1, 1, 1, k == .shades ? 0.45 : 0.75)); c.setLineWidth(max(0.8, 0.07 * d))
                c.move(to: CGPoint(x: b.minX + b.width * 0.22, y: b.minY + b.height * 0.55))
                c.addQuadCurve(to: CGPoint(x: b.minX + b.width * 0.48, y: b.minY + b.height * 0.84),
                               control: CGPoint(x: b.minX + b.width * 0.24, y: b.minY + b.height * 0.8))
                c.strokePath(); c.restoreGState()
            }
            stroke(c, frame, rim, fw)
        }
    }

    /// 爱心（中心在 (x, y)，宽 s）
    private static func heart(_ x: CGFloat, _ y: CGFloat, _ s: CGFloat) -> CGPath {
        let p = CGMutablePath()
        let h = s * 0.9
        p.move(to: CGPoint(x: x, y: y - h * 0.48))
        p.addCurve(to: CGPoint(x: x - s * 0.5, y: y + h * 0.12), control1: CGPoint(x: x - s * 0.12, y: y - h * 0.3),
                   control2: CGPoint(x: x - s * 0.5, y: y - h * 0.12))
        p.addCurve(to: CGPoint(x: x, y: y + h * 0.3), control1: CGPoint(x: x - s * 0.5, y: y + h * 0.5),
                   control2: CGPoint(x: x - s * 0.08, y: y + h * 0.52))
        p.addCurve(to: CGPoint(x: x + s * 0.5, y: y + h * 0.12), control1: CGPoint(x: x + s * 0.08, y: y + h * 0.52),
                   control2: CGPoint(x: x + s * 0.5, y: y + h * 0.5))
        p.addCurve(to: CGPoint(x: x, y: y - h * 0.48), control1: CGPoint(x: x + s * 0.5, y: y - h * 0.12),
                   control2: CGPoint(x: x + s * 0.12, y: y - h * 0.3))
        p.closeSubpath()
        return p
    }

    // MARK: 脖子上的（w = 宽度，原点在下巴尖）

    static func neck(_ k: NeckKind, width w: CGFloat) -> ChibiSprite {
        switch k {
        case .scarf: return scarf(w)
        case .bowtie: return bowtie(w)
        case .bell: return bell(w)
        }
    }

    /// 围巾：绕脖子一圈，右边垂下一截，末端有流苏，两道米色条纹
    private static func scarf(_ w: CGFloat) -> ChibiSprite {
        let wrap = CGMutablePath()
        wrap.move(to: CGPoint(x: -0.5 * w, y: 0.02 * w))
        wrap.addQuadCurve(to: CGPoint(x: 0.5 * w, y: 0.02 * w), control: CGPoint(x: 0, y: -0.06 * w))
        wrap.addLine(to: CGPoint(x: 0.47 * w, y: -0.16 * w))
        wrap.addQuadCurve(to: CGPoint(x: -0.47 * w, y: -0.16 * w), control: CGPoint(x: 0, y: -0.26 * w))
        wrap.closeSubpath()
        let tail = CGPath(roundedRect: CGRect(x: 0.1 * w, y: -0.62 * w, width: 0.22 * w, height: 0.5 * w),
                          cornerWidth: 0.04 * w, cornerHeight: 0.04 * w,
                          transform: nil)
        var tilt = CGAffineTransform(translationX: 0.21 * w, y: -0.14 * w).rotated(by: 0.14).translatedBy(x: -0.21 * w, y: 0.14 * w)
        let tailT = tail.copy(using: &tilt)!
        let main = (0.8, 0.25, 0.27), cream = (0.98, 0.92, 0.82)
        let lw = lineW(w)
        return render([wrap, tailT]) { c in
            fill(c, tailT, rgb(main.0, main.1, main.2))
            c.saveGState(); c.addPath(tailT); c.clip()
            c.concatenate(tilt)
            c.setFillColor(rgb(cream.0, cream.1, cream.2))
            c.fill(CGRect(x: 0, y: -0.5 * w, width: w, height: 0.05 * w))
            c.fill(CGRect(x: 0, y: -0.4 * w, width: w, height: 0.05 * w))
            // 流苏
            c.setStrokeColor(line(main.0, main.1, main.2)); c.setLineWidth(lw * 0.8)
            var x = 0.12 * w
            while x < 0.32 * w { c.move(to: CGPoint(x: x, y: -0.62 * w)); c.addLine(to: CGPoint(x: x, y: -0.56 * w)); x += 0.04 * w }
            c.strokePath()
            c.restoreGState()
            stroke(c, tailT, line(main.0, main.1, main.2), lw)
            fill(c, wrap, rgb(main.0, main.1, main.2))
            c.saveGState(); c.addPath(wrap); c.clip()
            c.setStrokeColor(rgb(cream.0, cream.1, cream.2)); c.setLineWidth(0.045 * w)
            for dx: CGFloat in [-0.25, 0.25] {
                c.move(to: CGPoint(x: dx * w, y: 0.05 * w)); c.addLine(to: CGPoint(x: dx * w + 0.03 * w, y: -0.25 * w))
            }
            c.strokePath(); c.restoreGState()
            stroke(c, wrap, line(main.0, main.1, main.2), lw)
        }
    }

    /// 领结
    private static func bowtie(_ w: CGFloat) -> ChibiSprite {
        let cy = -0.08 * w
        let wings = CGMutablePath()
        for s: CGFloat in [-1, 1] {
            wings.move(to: CGPoint(x: s * 0.03 * w, y: cy))
            wings.addLine(to: CGPoint(x: s * 0.25 * w, y: cy + 0.1 * w))
            wings.addQuadCurve(to: CGPoint(x: s * 0.25 * w, y: cy - 0.1 * w), control: CGPoint(x: s * 0.29 * w, y: cy))
            wings.closeSubpath()
        }
        let knot = CGPath(roundedRect: CGRect(x: -0.05 * w, y: cy - 0.05 * w, width: 0.1 * w, height: 0.1 * w),
                          cornerWidth: 0.03 * w, cornerHeight: 0.03 * w, transform: nil)
        let main = (0.84, 0.18, 0.25)
        let lw = lineW(w)
        return render([wings, knot]) { c in
            fill(c, wings, rgb(main.0, main.1, main.2))
            // 褶子
            c.setStrokeColor(line(main.0, main.1, main.2).copy(alpha: 0.6)!); c.setLineWidth(lw * 0.8)
            for s: CGFloat in [-1, 1] {
                c.move(to: CGPoint(x: s * 0.08 * w, y: cy + 0.02 * w)); c.addLine(to: CGPoint(x: s * 0.17 * w, y: cy + 0.05 * w))
                c.move(to: CGPoint(x: s * 0.08 * w, y: cy - 0.02 * w)); c.addLine(to: CGPoint(x: s * 0.17 * w, y: cy - 0.05 * w))
            }
            c.strokePath()
            stroke(c, wings, line(main.0, main.1, main.2), lw)
            fill(c, knot, rgb(0.72, 0.13, 0.2)); stroke(c, knot, line(main.0, main.1, main.2), lw)
        }
    }

    /// 铃铛项圈：一条红色项圈，中间挂一颗金铃铛
    private static func bell(_ w: CGFloat) -> ChibiSprite {
        let collar = CGMutablePath()
        collar.move(to: CGPoint(x: -0.44 * w, y: 0.01 * w))
        collar.addQuadCurve(to: CGPoint(x: 0.44 * w, y: 0.01 * w), control: CGPoint(x: 0, y: -0.09 * w))
        collar.addLine(to: CGPoint(x: 0.43 * w, y: -0.07 * w))
        collar.addQuadCurve(to: CGPoint(x: -0.43 * w, y: -0.07 * w), control: CGPoint(x: 0, y: -0.17 * w))
        collar.closeSubpath()
        let r = 0.075 * w
        let ball = circle(0, -0.19 * w, r)
        let main = (0.87, 0.22, 0.28), gold = (0.99, 0.8, 0.3)
        let lw = lineW(w)
        return render([collar, ball]) { c in
            fill(c, collar, rgb(main.0, main.1, main.2)); stroke(c, collar, line(main.0, main.1, main.2), lw)
            fill(c, ball, rgb(gold.0, gold.1, gold.2))
            c.setStrokeColor(line(gold.0, gold.1, gold.2)); c.setLineWidth(lw)
            c.move(to: CGPoint(x: -r * 0.85, y: -0.2 * w)); c.addLine(to: CGPoint(x: r * 0.85, y: -0.2 * w)); c.strokePath()
            c.setFillColor(line(gold.0, gold.1, gold.2)); c.addPath(circle(0, -0.19 * w - r * 0.5, r * 0.18)); c.fillPath()
            stroke(c, ball, line(gold.0, gold.1, gold.2), lw)
            c.setFillColor(rgb(1, 1, 1, 0.8)); c.addPath(circle(-r * 0.35, -0.19 * w + r * 0.4, r * 0.18)); c.fillPath()
        }
    }
}

// MARK: - 戴在哪

/// 在一张照片（头图或全身照）上找帽子、眼镜、脖子上的该挂在哪（像素，左上原点，y 向下）
package struct AccessoryFit: Equatable {
    package struct Spot: Equatable {
        package var at: CGPoint
        package var width: CGFloat
        package var angle: CGFloat      // 图像坐标里的角度（y 向下：正数 = 顺时针）
    }
    package var hat: Spot
    package var glasses: Spot?          // 没找到眼睛就戴不了
    package var neck: Spot

    /// - neckScale: 脖子上的东西比脸宽窄多少（大头 Q 版身子细，取小一点）
    package static func fit(_ img: CGImage, anchors a: FaceAnchors?, hat kind: HatKind?, neckScale: CGFloat) -> AccessoryFit {
        let w = img.width, h = img.height
        let c = Bitmap.context(w, h)
        c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        let px = c.data!.assumingMemoryBound(to: UInt8.self)
        let bpr = c.bytesPerRow
        func solid(_ x: Int, _ y: Int) -> Bool { px[y * bpr + x * 4 + 3] > 128 }   // y = 0 是最上面一行

        // 脸的中线：有眼睛用两眼中间，没有用最上面那段的重心
        var cx = a.map { Int($0.eyeCenter.x) } ?? w / 2
        if a == nil {
            var sum = 0, n = 0
            for y in 0..<h { for x in 0..<w where solid(x, y) { sum += x; n += 1 }; if n > w * 4 { break } }
            if n > 0 { cx = sum / n }
        }
        cx = min(max(cx, 0), w - 1)
        let half = max(2, Int(a.map { $0.eyeDistance * 0.6 } ?? CGFloat(w) * 0.12))
        let band = max(0, cx - half)...min(w - 1, cx + half)
        let top = (0..<h).first { y in band.contains { solid($0, y) } } ?? 0
        let bottom = (0..<h).last { y in band.contains { solid($0, y) } } ?? h - 1
        let eyeY = a.map { Int($0.eyeCenter.y) } ?? top + Int(Double(bottom - top) * 0.42)

        // 帽檐在头顶到眼睛之间的哪儿：毛线帽盖得多，派对帽、皇冠只放在头顶
        let k: CGFloat
        switch kind {
        case .beanie?: k = 0.5
        case .cap?: k = 0.4
        case .party?: k = 0.2
        case .crown?: k = 0.24
        case nil: k = 0.3
        }
        let brimY = min(h - 1, top + Int(CGFloat(max(0, eyeY - top)) * k))
        // 那一行里包含中线的那段不透明的宽度（含白边）
        var l = cx, r = cx
        if !solid(cx, brimY), let near = (0..<w).filter({ solid($0, brimY) }).min(by: { abs($0 - cx) < abs($1 - cx) }) { l = near; r = near }
        while l > 0 && solid(l - 1, brimY) { l -= 1 }
        while r < w - 1 && solid(r + 1, brimY) { r += 1 }
        let roll = a?.roll ?? 0
        let hat = Spot(at: CGPoint(x: CGFloat(l + r) / 2, y: CGFloat(brimY)), width: CGFloat(r - l + 1), angle: roll)

        let glasses = a.map { Spot(at: $0.eyeCenter, width: $0.eyeDistance, angle: $0.roll) }

        let neck: Spot
        if let a {
            neck = Spot(at: CGPoint(x: a.chin.x, y: a.chin.y + a.faceWidth * 0.02), width: a.faceWidth * neckScale, angle: roll)
        } else {
            neck = Spot(at: CGPoint(x: CGFloat(cx), y: CGFloat(bottom)), width: CGFloat(w) * 0.6 * neckScale, angle: 0)
        }
        return AccessoryFit(hat: hat, glasses: glasses, neck: neck)
    }
}

// MARK: - 图层

/// 一张照片（头图 / 全身照）上的装扮图层：跟着照片的图层一起动、一起转。
/// 照片换了、装扮换了、照片的表情图（带五官位置）到了，都重新摆
@MainActor final class AccessoryLayers {
    private let hat = CALayer(), glasses = CALayer(), neck = CALayer()
    private let neckScale: CGFloat
    private var key: (CGImage, FaceAnchors?, Outfit, CGSize)?

    init(host: CALayer, neckScale: CGFloat) {
        self.neckScale = neckScale
        for l in [neck, glasses, hat] {
            l.contentsScale = AccessoryArt.scale
            l.isHidden = true
            l.shadowColor = .black
            l.shadowOpacity = StickerArt.shadowOpacity * 0.8
            l.shadowOffset = StickerArt.shadowOffset
            l.shadowRadius = StickerArt.shadowRadius
            host.addSublayer(l)
        }
    }

    // 父图层坐标，包含佩戴角度，不能用未旋转的 bounds 代替。
    var hatFrame: CGRect? { hat.isHidden ? nil : hat.frame }

    var shown: Outfit {
        Outfit(hat: hat.isHidden ? nil : key?.2.hat, glasses: glasses.isHidden ? nil : key?.2.glasses,
               neck: neck.isHidden ? nil : key?.2.neck)
    }

    /// - size: 照片图层的大小（点）
    func update(outfit: Outfit, image: CGImage, anchors: FaceAnchors?, size: CGSize) {
        if let k = key, k.0 === image, k.1 == anchors, k.2 == outfit, k.3 == size { return }
        key = (image, anchors, outfit, size)
        guard !outfit.isEmpty else { [hat, glasses, neck].forEach { $0.isHidden = true }; return }
        let fit = AccessoryFit.fit(image, anchors: anchors, hat: outfit.hat, neckScale: neckScale)
        let s = size.width / CGFloat(image.width)
        let H = CGFloat(image.height)
        func put(_ l: CALayer, _ sprite: ChibiSprite?, _ spot: AccessoryFit.Spot?, extra: CGFloat = 0) {
            guard let sprite, let spot else { l.isHidden = true; return }
            l.isHidden = false
            l.contents = sprite.image
            l.bounds = CGRect(origin: .zero, size: sprite.rect.size)
            l.anchorPoint = CGPoint(x: -sprite.rect.minX / sprite.rect.width, y: -sprite.rect.minY / sprite.rect.height)
            l.position = CGPoint(x: spot.at.x * s, y: (H - spot.at.y) * s)
            l.setAffineTransform(CGAffineTransform(rotationAngle: -spot.angle + extra))
        }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        put(hat, outfit.hat.map { AccessoryArt.hat($0, width: fit.hat.width * s) }, fit.hat,
            extra: outfit.hat == .party ? -0.18 : 0)
        put(glasses, outfit.glasses.map { AccessoryArt.glasses($0, eyeDistance: (fit.glasses?.width ?? 0) * s) }, fit.glasses)
        put(neck, outfit.neck.map { AccessoryArt.neck($0, width: fit.neck.width * s) }, fit.neck)
        CATransaction.commit()
    }
}
