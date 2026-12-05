import CoreGraphics

/// 桌宠的造型：A = 大头Q版（照片头 + 卡通身体），B = 纸片人（整张抠图做弹性形变）。
/// 和界面风格（PetUI 的 DPTheme：陶土、奶糖……）不是一回事
package enum PetStyle: String, Codable, Sendable {
    case chibi, paper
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
    package var head: CGImage   // 抠好的头（带白色贴纸描边）
    package var body: CGImage   // 抠好的全身（带白色贴纸描边）
    package var shirt: RGB      // 从照片里取的衣服颜色 → Q版身体颜色
    package var skin: RGB       // 从照片里取的肤色 → Q版手的颜色
    package var hasFace: Bool

    package init(head: CGImage, body: CGImage, shirt: RGB, skin: RGB, hasFace: Bool) {
        self.head = head; self.body = body; self.shirt = shirt; self.skin = skin; self.hasFace = hasFace
    }
}

package enum PetMode {
    case idle, walking, sleeping, dragging, falling, eating, happy, excited
    case docked     // 躲在屏幕侧边，只露出一点
}
