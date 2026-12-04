import PetRender
import PetUI

/// 对话气泡跟着界面风格变
@MainActor enum ThemeBubble {
    /// 用主题浅色那一套的纸面色、文字色，描一圈淡淡的强调色；圆角和字体跟着主题
    static func style(_ t: DPTheme) -> BubbleStyle {
        BubbleStyle(fill: t.surface.hex!.light, ink: t.ink.hex!.light, edge: t.accent.hex!.light,
                    cornerRadius: 12 * t.roundness, rounded: t.bodyDesign == .rounded,
                    cjkFont: DPFonts.cjkName(t.bodyDesign, .semibold))
    }
}
