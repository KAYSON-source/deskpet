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

    package static func drawHead(_ c: CGContext) {
        // 脸
        c.setFillColor(skin.cg)
        c.fillEllipse(in: headFace)
        // 头发（蘑菇头）
        c.setFillColor(CGColor(srgbRed: 0.36, green: 0.25, blue: 0.2, alpha: 1))
        c.fillEllipse(in: headHair)
        // 眼睛
        c.setFillColor(CGColor(gray: 0.1, alpha: 1))
        c.fillEllipse(in: CGRect(x: 98, y: 108, width: 24, height: 32))
        c.fillEllipse(in: CGRect(x: 178, y: 108, width: 24, height: 32))
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fillEllipse(in: CGRect(x: 106, y: 125, width: 9, height: 9))
        c.fillEllipse(in: CGRect(x: 186, y: 125, width: 9, height: 9))
        // 腮红
        c.setFillColor(CGColor(srgbRed: 0.98, green: 0.55, blue: 0.6, alpha: 0.5))
        c.fillEllipse(in: CGRect(x: 60, y: 84, width: 46, height: 24))
        c.fillEllipse(in: CGRect(x: 194, y: 84, width: 46, height: 24))
        // ω 嘴
        c.setStrokeColor(CGColor(srgbRed: 0.45, green: 0.25, blue: 0.2, alpha: 1))
        c.setLineWidth(5); c.setLineCap(.round)
        c.move(to: CGPoint(x: 134, y: 92)); c.addQuadCurve(to: CGPoint(x: 150, y: 92), control: CGPoint(x: 142, y: 80))
        c.addQuadCurve(to: CGPoint(x: 166, y: 92), control: CGPoint(x: 158, y: 80))
        c.strokePath()
    }
}
