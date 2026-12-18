import CoreGraphics
import PetCore

/// 照片角色的局部刺绣和配件，随所属身体部件一起缓存、移动。
enum PhotoDetails {
    private static let cocoa = RGB(r: 0.49, g: 0.25, b: 0.14).cg
    private static let gold = RGB(r: 1, g: 0.76, b: 0.24).cg
    private static let coral = RGB(r: 0.92, g: 0.29, b: 0.31).cg

    static func star(_ c: CGContext) {
        let path = CGMutablePath()
        for i in 0..<10 {
            let angle = CGFloat(i) * .pi / 5
            let r: CGFloat = i.isMultiple(of: 2) ? 5.1 : 2.65
            let point = CGPoint(x: sin(angle) * r, y: 32.2 + cos(angle) * r)
            if i == 0 { path.move(to: point) } else { path.addLine(to: point) }
        }
        path.closeSubpath()
        StickerArt.gradient(path, StickerArt.gradient(RGB(r: 1, g: 0.96, b: 0.58).cg, gold), c)
        StickerArt.stroke(path, cocoa.copy(alpha: 0.5)!, c, width: 0.6)
    }

    static func berry(_ c: CGContext) {
        c.saveGState()
        defer { c.restoreGState() }
        c.translateBy(x: 10, y: 28)
        c.scaleBy(x: 1.18, y: 1.18)
        c.rotate(by: 0.28)
        let fruit = CGMutablePath()
        fruit.move(to: CGPoint(x: 0, y: -6))
        fruit.addCurve(to: CGPoint(x: 0, y: 4), control1: CGPoint(x: -4, y: -6), control2: CGPoint(x: -10, y: 6))
        fruit.addCurve(to: CGPoint(x: 0, y: -6), control1: CGPoint(x: 10, y: 6), control2: CGPoint(x: 4, y: -6))
        StickerArt.gradient(fruit, StickerArt.gradient(CGColor(red: 1, green: 0.65, blue: 0.65, alpha: 1), coral), c)
        StickerArt.stroke(fruit, cocoa, c, width: 0.85)
        c.setFillColor(gold)
        for x: CGFloat in [-2.5, 0, 2.5] {
            c.fillEllipse(in: CGRect(x: x - 0.5, y: x == 0 ? -3 : -1, width: 1.1, height: 1.6))
        }
        for i in -1...1 {
            c.saveGState()
            c.translateBy(x: 0, y: 3)
            c.rotate(by: CGFloat(i) * 1.28)
            let leaf = CGPath(ellipseIn: CGRect(x: -1.65, y: -1, width: 3.3, height: 5.5), transform: nil)
            StickerArt.fill(leaf, RGB(r: 0.53, g: 0.68, b: 0.27).cg, c)
            StickerArt.stroke(leaf, cocoa, c, width: 0.55)
            c.restoreGState()
        }
    }

    static func bell(_ c: CGContext) {
        let band = CGMutablePath()
        band.move(to: CGPoint(x: -21, y: 45))
        band.addQuadCurve(to: CGPoint(x: 21, y: 45), control: CGPoint(x: 0, y: 37))
        StickerArt.stroke(band, cocoa, c, width: 5)
        StickerArt.stroke(band, coral, c, width: 3.5)
        StickerArt.stroke(band, CGColor(gray: 1, alpha: 0.3), c, width: 0.85)
        let ring = CGPath(ellipseIn: CGRect(x: -5, y: 32, width: 10, height: 10), transform: nil)
        StickerArt.gradient(ring, StickerArt.gradient(CGColor(red: 1, green: 0.95, blue: 0.58, alpha: 1), gold), c)
        StickerArt.stroke(ring, cocoa, c, width: 1)
        c.setFillColor(cocoa)
        c.fillEllipse(in: CGRect(x: -1.2, y: 34, width: 2.4, height: 2.4))
        c.fill(CGRect(x: -0.5, y: 32, width: 1, height: 3))
        c.setFillColor(.white)
        c.fillEllipse(in: CGRect(x: -2.8, y: 38, width: 3, height: 1.5))
    }

    /// 耳朵共用一张贴纸，放在真人头像后方，避免遮挡头发与眼睛。
    static func ears(size: CGSize) -> CGImage {
        let scale = StickerArt.photoScale
        return Bitmap.render(Int(ceil(size.width * scale)), Int(ceil(size.height * scale))) { c in
            c.scaleBy(x: size.width * scale / 100, y: size.height * scale / 100)
            for side: CGFloat in [-1, 1] {
                c.saveGState()
                c.translateBy(x: 50, y: 0)
                c.scaleBy(x: side, y: 1)
                let p = CGMutablePath()
                p.move(to: CGPoint(x: 9, y: 82))
                p.addQuadCurve(to: CGPoint(x: 39, y: 96), control: CGPoint(x: 25, y: 98))
                p.addCurve(to: CGPoint(x: 41, y: 64), control1: CGPoint(x: 46, y: 95), control2: CGPoint(x: 45, y: 76))
                p.closeSubpath()
                StickerArt.stroke(p, .white, c, width: 6)
                StickerArt.gradient(p, StickerArt.gradient(RGB(r: 1, g: 0.83, b: 0.46).cg, RGB(r: 1, g: 0.58, b: 0.19).cg), c)
                StickerArt.stroke(p, cocoa, c, width: 1.5)
                c.translateBy(x: 13, y: 31)
                c.scaleBy(x: 0.60, y: 0.62)
                StickerArt.gradient(p, StickerArt.gradient(RGB(r: 1, g: 0.48, b: 0.4).cg, RGB(r: 1, g: 0.85, b: 0.67).cg), c)
                StickerArt.stroke(p, cocoa, c, width: 1.5)
                c.restoreGState()
            }
        }
    }
}
