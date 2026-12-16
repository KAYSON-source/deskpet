import CoreGraphics
import PetCore

/// 还没上传照片时的默认形象：一个画出来的小团子
package enum DefaultPet {
    static let skin = PetDefaults.skin
    static let shirt = PetDefaults.shirt

    package static func make() -> PetAssets {
        let raw = Bitmap.render(300, 300) { drawHead($0) }
        let head = ImageKit.sticker(ImageKit.trim(raw) ?? raw, outline: 8)
        return PetAssets(head: head, body: head, shirt: shirt, skin: skin, hasFace: false)
    }

    /// 团子的头（矢量），画在 300×300 的坐标里（y 朝上）。App 图标也用它，放大了也清楚
    package static let headFace = CGRect(x: 30, y: 18, width: 240, height: 230)
    package static let headHair = CGRect(x: 22, y: 150, width: 256, height: 140)

    /// 默认团子用同一份矢量画稿生成桌面头图和面板贴纸，照片仍走原有管线。
    package static func drawHead(_ c: CGContext) {
        c.saveGState()
        defer { c.restoreGState() }
        c.translateBy(x: 0, y: 300)
        c.scaleBy(x: 1, y: -1)
        func color(_ rgb: Int) -> CGColor {
            CGColor(srgbRed: CGFloat(rgb >> 16) / 255, green: CGFloat((rgb >> 8) & 255) / 255,
                    blue: CGFloat(rgb & 255) / 255, alpha: 1)
        }
        let outline = 0x542718
        c.setLineJoin(.round)
        c.setLineCap(.round)
        func paint(_ fill: Int, _ stroke: Int? = nil, _ width: CGFloat = 5) {
            c.setFillColor(color(fill))
            if let stroke {
                c.setStrokeColor(color(stroke))
                c.setLineWidth(width)
                c.drawPath(using: .fillStroke)
            } else { c.fillPath() }
        }
        func oval(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ fill: Int, _ stroke: Int? = nil) {
            c.addEllipse(in: CGRect(x: x, y: y, width: w, height: h))
            paint(fill, stroke)
        }
        func start(_ x: CGFloat, _ y: CGFloat) { c.move(to: CGPoint(x: x, y: y)) }
        func curve(_ x1: CGFloat, _ y1: CGFloat, _ x2: CGFloat, _ y2: CGFloat, _ x: CGFloat, _ y: CGFloat) {
            c.addCurve(to: CGPoint(x: x, y: y), control1: CGPoint(x: x1, y: y1), control2: CGPoint(x: x2, y: y2))
        }
        // 耳朵、奶油色脸颊
        oval(14, 169, 47, 46, 0xF5BA95, outline)
        oval(239, 169, 47, 46, 0xF5BA95, outline)
        start(31, 179)
        curve(31, 43, 269, 43, 269, 179)
        curve(281, 255, 214, 273, 150, 273)
        curve(86, 273, 19, 255, 31, 179)
        paint(0xFFE0BE, outline)
        // 栗色卷发和偏向一侧的翘发
        start(19, 181)
        curve(-3, 133, 36, 101, 49, 99)
        curve(48, 74, 83, 52, 117, 54)
        curve(125, 51, 130, 50, 140, 50)
        curve(124, 9, 180, -3, 191, 30)
        curve(166, 22, 159, 39, 165, 49)
        curve(210, 42, 249, 65, 253, 95)
        curve(286, 108, 301, 151, 277, 184)
        curve(272, 173, 259, 178, 253, 165)
        curve(237, 173, 212, 158, 212, 139)
        curve(180, 137, 177, 110, 170, 106)
        curve(175, 125, 169, 142, 145, 143)
        curve(154, 153, 150, 162, 136, 166)
        curve(118, 169, 107, 152, 106, 142)
        curve(93, 157, 77, 154, 66, 148)
        curve(63, 166, 39, 171, 19, 181)
        c.closePath()
        paint(0x8F472A, outline)
        start(56, 101)
        curve(60, 68, 94, 56, 118, 60)
        curve(106, 62, 95, 74, 92, 82)
        curve(80, 104, 65, 108, 56, 101)
        paint(0xC37850)
        oval(99, 76, 13, 11, 0xE6A077)
        oval(139, 22, 12, 19, 0xC8784D)
        start(216, 138)
        curve(237, 140, 243, 133, 243, 121)
        curve(248, 142, 232, 153, 216, 138)
        paint(0x632F1E)
        for x: CGFloat in [69, 231] {
            oval(x - 28, 192, 56, 36, 0xFFAF98)
            c.setLineWidth(3)
            c.setStrokeColor(color(0xE8796B))
            for d: CGFloat in [-7, 3] {
                start(x + d + 3, 205)
                c.addLine(to: CGPoint(x: x + d - 2, y: 215))
            }
            c.strokePath()
        }
        for x: CGFloat in [99, 201] {
            oval(x - 12, 167, 24, 34, 0x452016)
            oval(x - 7, 170, 9, 10, 0xFFF9EE)
            oval(x + 2, 190, 5, 6, 0xAB6240)
        }
        start(135, 194)
        curve(137, 205, 147, 202, 150, 196)
        curve(153, 202, 163, 205, 165, 194)
        c.setStrokeColor(color(outline))
        c.setLineWidth(5)
        c.strokePath()
    }
}
