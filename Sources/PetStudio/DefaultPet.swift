import CoreGraphics
import PetCore

/// 还没上传照片时的默认形象：一个画出来的小团子
package enum DefaultPet {
    static let skin = PetDefaults.skin
    static let shirt = PetDefaults.shirt

    package static func make() -> PetAssets {
        let raw = Bitmap.render(300, 300) { drawHead($0) }
        let head = ImageKit.sticker(ImageKit.trim(raw) ?? raw, outline: 8)
        var assets = PetAssets(head: head, body: head, shirt: shirt, skin: skin, hasFace: false)
        assets.isDango = true
        return assets
    }

    /// 团子的头（矢量），画在 300×300 的坐标里（y 朝上）。App 图标也用它，放大了也清楚
    package static let headFace = CGRect(x: 30, y: 18, width: 240, height: 230)
    package static let headHair = CGRect(x: 22, y: 150, width: 256, height: 140)

    /// 默认团子用同一份矢量画稿生成桌面头图和面板贴纸，照片仍走原有管线。
    package static func drawHead(_ c: CGContext) {
        c.saveGState()
        defer { c.restoreGState() }
        c.translateBy(x: 150, y: 20)
        c.scaleBy(x: 2.1, y: 2.1)
        DangoArt(c).draw(.smile)
    }
}
