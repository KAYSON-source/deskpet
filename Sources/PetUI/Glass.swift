import SwiftUI

/// 玻璃效果用哪一种
package enum DPGlassMode: Sendable {
    /// macOS 26 以上用液态玻璃，旧系统用磨砂玻璃
    case automatic
    /// 强制用旧系统的磨砂玻璃（样板页里切换着看）
    case frosted
    /// 不透明的纸面（离屏渲染截图时用：玻璃和磨砂在离屏渲染里画不出来）
    case flat

    func resolved(reduceTransparency: Bool, increasedContrast: Bool) -> Self {
        reduceTransparency || increasedContrast ? .flat : self
    }
}

private struct DPGlassModeKey: EnvironmentKey {
    static let defaultValue: DPGlassMode = .automatic
}

extension EnvironmentValues {
    package var dpGlassMode: DPGlassMode {
        get { self[DPGlassModeKey.self] }
        set { self[DPGlassModeKey.self] = newValue }
    }
}

extension DP {
    /// 这台 Mac 支不支持液态玻璃
    package static var hasLiquidGlass: Bool {
        if #available(macOS 26, *) { return true } else { return false }
    }
}

extension View {
    /// 玻璃面板背景。tint = 给玻璃染一点颜色；interactive = 鼠标按下时有液态反馈（按钮用）
    package func dpGlass<S: Shape>(in shape: S, tint: Color? = nil, interactive: Bool = false) -> some View {
        modifier(DPGlassBackground(shape: shape, tint: tint, interactive: interactive, paper: false, sticker: false))
    }

    /// 玻璃面板（大圆角矩形）。液态玻璃上铺一层半透明的纸面色：
    /// 面板浮在任意壁纸上，纯透明的玻璃在花哨的壁纸上字会看不清，也会被壁纸染色
    package func dpGlass(cornerRadius: CGFloat = DP.Radius.xl, tint: Color? = nil, sticker: Bool = false) -> some View {
        modifier(DPGlassBackground(shape: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous),
                                   tint: tint, interactive: false, paper: tint == nil, sticker: sticker))
    }
}

private struct DPGlassBackground<S: Shape>: ViewModifier {
    let shape: S
    let tint: Color?
    let interactive: Bool
    let paper: Bool
    let sticker: Bool
    private var surface: Color {
        if sticker && scheme == .light && DP.theme.id == DPTheme.mist.id {
            return Color(red: 1, green: 0.992, blue: 0.972)
        }
        return DP.surface.color(scheme)
    }
    private var paperOpacity: Double {
        if sticker { return scheme == .dark ? 0.85 : 0.62 }
        return scheme == .dark ? 0.40 : 0.60
    }
    @Environment(\.dpGlassMode) private var requested
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.colorSchemeContrast) private var contrast
    private var mode: DPGlassMode {
        requested.resolved(reduceTransparency: reduceTransparency, increasedContrast: contrast == .increased)
    }
    @Environment(\.colorScheme) private var scheme

    func body(content: Content) -> some View {
        if #available(macOS 26, *), mode == .automatic {
            // 纸面色不能当玻璃的 tint 用：液态玻璃会把 tint 的色相放大，近白的纸色（樱花 #FFF9FA）会被染成整块粉红。
            // 所以玻璃本身不染色，纸面色作为一层半透明底铺在玻璃上面、内容下面
            content
                .background { if paper { shape.fill(surface.opacity(paperOpacity)) } }
                .glassEffect(Glass.regular.tint(tint).interactive(interactive), in: shape)
        } else {
            content
                .background {
                    ZStack {
                        if mode == .flat {
                            shape.fill(surface)
                        } else {
                            shape.fill(.regularMaterial)
                            if sticker { shape.fill(surface.opacity(paperOpacity)) }
                        }
                        if let tint { shape.fill(tint.opacity(0.10)) }
                        // 上边缘一道高光，下边缘稍暗：让旧系统的磨砂玻璃也有一点厚度感
                        shape.edge(
                            LinearGradient(colors: [Color.white.opacity(scheme == .dark ? 0.18 : 0.70),
                                                    Color.white.opacity(scheme == .dark ? 0.04 : 0.20)],
                                           startPoint: .top, endPoint: .bottom),
                            lineWidth: 1)
                    }
                }
                .overlay { shape.edge(DP.hairline, lineWidth: 0.5).allowsHitTesting(false) }
                .dpShadow(2)
        }
    }
}

private extension Shape {
    /// 任意 Shape 的细描边（只有 InsettableShape 才有 strokeBorder；线宽很细，用 stroke 看不出差别）
    func edge<SS: ShapeStyle>(_ style: SS, lineWidth: CGFloat) -> some View {
        stroke(style, lineWidth: lineWidth)
    }
}
