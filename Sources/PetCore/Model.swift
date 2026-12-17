import CoreGraphics

/// 桌宠的造型（身体模板）。存档里存的是 rawValue；有哪些造型、长什么样由 `BodyCatalog` 决定。
/// 认不出的值（比如新版本存的、旧版本读）按大头Q版卫衣处理。和界面风格（PetUI 的 DPTheme：陶土、奶糖……）不是一回事
package struct PetStyle: RawRepresentable, Hashable, Codable, Sendable {
    package let rawValue: String
    package init(rawValue: String) { self.rawValue = rawValue }
    package init(from decoder: Decoder) throws { rawValue = try decoder.singleValueContainer().decode(String.self) }
    package func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(rawValue)
    }

    /// 大头Q版 · 卫衣（第一版就有的 A，存档里叫 chibi）
    package static let hoodie = PetStyle(rawValue: "chibi")
    /// 纸片人（第一版就有的 B）
    package static let paper = PetStyle(rawValue: "paper")
    package static let suit = PetStyle(rawValue: "suit")
    package static let uniform = PetStyle(rawValue: "uniform")
    package static let cat = PetStyle(rawValue: "cat")
    package static let mochi = PetStyle(rawValue: "mochi")

    /// 对应的身体模板（认不出的按卫衣）
    package var template: BodyTemplate { BodyCatalog.template(self) }
}

package struct RGB: Codable, Equatable, Sendable {
    package var r: Double, g: Double, b: Double
    package init(r: Double, g: Double, b: Double) { self.r = r; self.g = g; self.b = b }
    package var cg: CGColor { CGColor(srgbRed: r, green: g, blue: b, alpha: 1) }
    package func scaled(_ f: Double) -> RGB { RGB(r: min(1, r * f), g: min(1, g * f), b: min(1, b * f)) }
}

/// 没有从照片里取到颜色时用的默认颜色
package enum PetDefaults {
    package static let skin = RGB(r: 1.0, g: 0.86, b: 0.74)
    package static let shirt = RGB(r: 0.55, g: 0.74, b: 0.96)
}

/// 一只桌宠需要的全部素材
package struct PetAssets: @unchecked Sendable {   // CGImage 不可变
    /// 只由内置素材工厂设置，不从照片或导入包推断。
    package var isDango = false
    package var head: CGImage   // 抠好的头（带白色贴纸描边）
    package var body: CGImage   // 抠好的全身（带白色贴纸描边）
    package var shirt: RGB      // 从照片里取的衣服颜色 → Q版身体颜色
    package var skin: RGB       // 从照片里取的肤色 → Q版手的颜色
    package var hasFace: Bool
    /// 照片头的表情（眨眼、张嘴），在头图上找到眼睛和嘴才有；没有就一直用 head
    package var face: FaceFrames?
    /// 全身照的表情（纸片人用整张照片，脸也要会眨眼）
    package var bodyFace: FaceFrames?

    package init(head: CGImage, body: CGImage, shirt: RGB, skin: RGB, hasFace: Bool, face: FaceFrames? = nil, bodyFace: FaceFrames? = nil) {
        self.head = head; self.body = body; self.shirt = shirt; self.skin = skin; self.hasFace = hasFace
        self.face = face; self.bodyFace = bodyFace
    }
}

/// 照片头的几种表情：同一张头图把眼睛（睁 / 半闭 / 闭）和嘴（闭 / 微张 / 张大）变形后的 9 张图，和 head 一样大
package struct FaceFrames: @unchecked Sendable {   // CGImage 不可变
    package enum Eyes: Int, CaseIterable, Sendable { case open, half, closed }
    package enum Mouth: Int, CaseIterable, Sendable { case closed, small, big }

    /// 下标 = eyes × 3 + mouth；第 0 张（睁眼闭嘴）就是原来的头图
    package let images: [CGImage]
    /// 五官在图上的位置（戴眼镜、帽子用）
    package let anchors: FaceAnchors?

    package init(images: [CGImage], anchors: FaceAnchors? = nil) {
        precondition(images.count == 9)
        self.images = images
        self.anchors = anchors
    }

    package func image(_ e: Eyes, _ m: Mouth) -> CGImage { images[e.rawValue * 3 + m.rawValue] }
}

package enum PetMode {
    case idle, walking, sleeping, dragging, falling, eating, happy, excited
    case docked     // 躲在屏幕侧边，只露出一点
    case sitting    // 坐下（站在窗口顶上时腿垂下来晃）
    case lying      // 趴着
    case rolling    // 打滚（边滚边往前走）
    case stretching // 伸懒腰（睡醒、发呆久了）
}
