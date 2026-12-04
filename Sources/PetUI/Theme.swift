import SwiftUI

/// DeskPet 的设计基础（颜色、字体、间距、圆角）。所有界面只用这里的值，不在页面里写死颜色和尺寸。
///
/// 气质：温暖的米色纸面 + 陶土橙点缀 + 液态玻璃面板；大圆角；排版安静克制。
/// 标题用衬线体（中文是宋体），正文和数字用系统字体。
package enum DP {}

// MARK: - 颜色

/// 一个会跟着浅色 / 深色模式变的颜色。可以直接当 ShapeStyle 用（`.foregroundStyle(DP.ink)`），
/// 需要 `Color` 的地方用 `color(scheme)`。
package struct DPColor: ShapeStyle, Sendable {
    package let light: Color
    package let dark: Color
    /// 不透明颜色的原始值（检查对比度用）；半透明的颜色没有
    package let hex: (light: UInt32, dark: UInt32)?

    package init(_ light: UInt32, _ dark: UInt32) {
        self.light = Color(hex: light)
        self.dark = Color(hex: dark)
        self.hex = (light, dark)
    }

    package init(light: Color, dark: Color) {
        self.light = light
        self.dark = dark
        self.hex = nil
    }

    package func resolve(in environment: EnvironmentValues) -> Color { color(environment.colorScheme) }
    package func color(_ scheme: ColorScheme) -> Color { scheme == .dark ? dark : light }
    package func opacity(_ a: Double) -> DPColor { DPColor(light: light.opacity(a), dark: dark.opacity(a)) }
}

extension DP {
    // 纸面
    /// 窗口最底下的背景
    package static let canvas = DPColor(0xF4EFE7, 0x1C1A17)
    /// 卡片、实心面板
    package static let surface = DPColor(0xFBF8F3, 0x282521)
    /// 浮起来的控件（次要按钮、输入框）
    package static let raised = DPColor(0xFFFFFF, 0x34302B)
    /// 细分隔线 / 描边
    package static let hairline = DPColor(light: Color(hex: 0x2B2621).opacity(0.10), dark: Color.white.opacity(0.10))

    // 文字
    package static let ink = DPColor(0x2B2621, 0xF3EDE5)
    package static let ink2 = DPColor(0x6E645A, 0xB5AA9E)
    package static let ink3 = DPColor(0x908579, 0x7F756B)

    // 强调色：陶土橙（按钮底、图标、进度）
    package static let accent = DPColor(0xB4583A, 0xE07F5C)
    package static let accentPressed = DPColor(0x9C4A2F, 0xC96A48)
    /// 陶土橙的文字（文字按钮、链接）：浅色模式下比 accent 再深一点，在米色纸面上才够清楚（WCAG 4.5:1）
    package static let accentText = DPColor(0xAC5231, 0xE07F5C)
    package static let accentSoft = DPColor(light: Color(hex: 0xB4583A).opacity(0.12), dark: Color(hex: 0xE07F5C).opacity(0.18))
    /// 放在强调色上面的文字
    package static let onAccent = DPColor(0xFFFFFF, 0x1C1A17)

    // 属性 / 状态色（彼此能分清，又都偏暖、不刺眼）
    package static let amber = DPColor(0xD9973A, 0xE6AC55)     // 饱食
    package static let rose = DPColor(0xD86F6F, 0xE68686)      // 亲密
    package static let sage = DPColor(0x6F9A6B, 0x8DB489)      // 心情、在桌面上、成功
    package static let brick = DPColor(0xB4483A, 0xE06E62)     // 警告、删除
}

extension Color {
    init(hex: UInt32) {
        self.init(.sRGB,
                  red: Double((hex >> 16) & 0xFF) / 255,
                  green: Double((hex >> 8) & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255,
                  opacity: 1)
    }
}

// MARK: - 字体

extension DP {
    /// 页面大标题（衬线）
    package static let display = Font.system(size: 26, weight: .semibold, design: .serif)
    /// 区块标题（衬线）
    package static let title = Font.system(size: 19, weight: .semibold, design: .serif)
    /// 卡片标题、桌宠名字
    package static let headline = Font.system(size: 14, weight: .semibold)
    package static let body = Font.system(size: 13)
    package static let callout = Font.system(size: 12)
    package static let caption = Font.system(size: 11, weight: .medium)
    /// 属性数值：等宽数字，变化时不跳动
    package static let number = Font.system(size: 12, weight: .semibold).monospacedDigit()
}

// MARK: - 间距、圆角、阴影

extension DP {
    package enum Space {
        package static let xs: CGFloat = 4
        package static let s: CGFloat = 8
        package static let m: CGFloat = 12
        package static let l: CGFloat = 16
        package static let xl: CGFloat = 24
        package static let xxl: CGFloat = 32
    }

    package enum Radius {
        /// 小标签
        package static let s: CGFloat = 8
        /// 按钮、输入框、图标底
        package static let m: CGFloat = 12
        /// 卡片
        package static let l: CGFloat = 18
        /// 面板、窗口里的大块区域
        package static let xl: CGFloat = 26
    }
}

extension View {
    /// 卡片的柔和阴影（深色模式下几乎看不见，靠描边区分层次）
    package func dpShadow(_ level: Int = 1) -> some View {
        modifier(DPShadow(level: level))
    }
}

private struct DPShadow: ViewModifier {
    let level: Int
    @Environment(\.colorScheme) private var scheme

    func body(content: Content) -> some View {
        let k = Double(level)
        content
            .shadow(color: Color(hex: 0x3B2A1E).opacity(scheme == .dark ? 0.30 : 0.07 * k), radius: 2 * k, y: 1 * k)
            .shadow(color: Color(hex: 0x3B2A1E).opacity(scheme == .dark ? 0.25 : 0.06 * k), radius: 12 * k, y: 6 * k)
    }
}
