import AppKit
import SwiftUI
import PetCore

/// DeskPet 的设计基础（颜色、字体、间距、圆角）。所有界面只用这里的值，不在页面里写死颜色和尺寸。
///
/// 颜色、字体风格、圆角都来自当前主题（`DPTheme`，默认「雾蓝」：冷灰 + 雾蓝 + 系统字体）。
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
    package static var canvas: DPColor { theme.canvas }
    /// 卡片、实心面板
    package static var surface: DPColor { theme.surface }
    /// 浮起来的控件（次要按钮、输入框）
    package static var raised: DPColor { theme.raised }
    /// 细分隔线 / 描边
    package static var hairline: DPColor {
        DPColor(light: theme.ink.light.opacity(0.10), dark: Color.white.opacity(0.10))
    }

    // 文字
    package static var ink: DPColor { theme.ink }
    package static var ink2: DPColor { theme.ink2 }
    package static var ink3: DPColor { theme.ink3 }

    // 强调色
    /// 填充用：主按钮底色、开关
    package static var accent: DPColor { theme.accent }
    package static var accentPressed: DPColor { theme.accentPressed }
    /// 文字和图标用：文字按钮、链接、带颜色的图标。比 accent 深（或浅）一点，保证在纸面上看得清（WCAG）
    package static var accentText: DPColor { theme.accentText }
    package static var accentSoft: DPColor {
        DPColor(light: theme.accent.light.opacity(0.12), dark: theme.accent.dark.opacity(0.18))
    }
    /// 放在主按钮底色上的文字
    package static var onAccent: DPColor { theme.onAccent }

    // 属性 / 状态色（彼此能分清，又都不刺眼）
    package static var amber: DPColor { theme.amber }     // 饱食
    package static var rose: DPColor { theme.rose }       // 亲密
    package static var sage: DPColor { theme.sage }       // 心情、在桌面上、成功
    package static var brick: DPColor { theme.brick }     // 警告、删除
}

// MARK: - 主题（整套风格）

/// 一整套风格：颜色（浅色 / 深色）、标题字体、圆角大小。换主题 = 所有页面一起换
package struct DPTheme: Sendable, Identifiable {
    package let id: String
    package var name: String { Tr.s("ui.theme.\(id).name") }
    package var summary: String { Tr.s("ui.theme.\(id).summary") }
    package let canvas, surface, raised: DPColor
    package let ink, ink2, ink3: DPColor
    package let accent, accentPressed, accentText, onAccent: DPColor
    package let amber, rose, sage, brick: DPColor
    /// 标题用的字体风格（衬线 / 圆体 / 默认）
    package let titleDesign: Font.Design
    /// 正文的字体风格（只影响英文和数字，中文都是苹方）
    package let bodyDesign: Font.Design
    /// 圆角倍数：1 = 标准，越大越圆润
    package let roundness: CGFloat

    /// 属性色大家共用（饱食永远是琥珀色、亲密永远是玫瑰色）
    static let amber0 = DPColor(0xD9973A, 0xE6AC55)
    static let rose0 = DPColor(0xD86F6F, 0xE68686)
    static let sage0 = DPColor(0x6F9A6B, 0x8DB489)
    static let brick0 = DPColor(0xB4483A, 0xE06E62)

    package static let clay = DPTheme(
        id: "clay",
        canvas: DPColor(0xF4EFE7, 0x1C1A17), surface: DPColor(0xFBF8F3, 0x282521), raised: DPColor(0xFFFFFF, 0x34302B),
        ink: DPColor(0x2B2621, 0xF3EDE5), ink2: DPColor(0x6E645A, 0xB5AA9E), ink3: DPColor(0x908579, 0x7F756B),
        accent: DPColor(0xB4583A, 0xE07F5C), accentPressed: DPColor(0x9C4A2F, 0xC96A48),
        accentText: DPColor(0xAC5231, 0xE07F5C), onAccent: DPColor(0xFFFFFF, 0x1C1A17),
        amber: amber0, rose: rose0, sage: sage0, brick: brick0,
        titleDesign: .serif, bodyDesign: .default, roundness: 1)

    package static let candy = DPTheme(
        id: "candy",
        canvas: DPColor(0xFFF6EE, 0x1F1917), surface: DPColor(0xFFFCF8, 0x2B2320), raised: DPColor(0xFFFFFF, 0x372D29),
        ink: DPColor(0x3A2A24, 0xFBEDE6), ink2: DPColor(0x7A6258, 0xC7AFA5), ink3: DPColor(0x9A8479, 0x8C7A72),
        accent: DPColor(0xF2896A, 0xF29A7E), accentPressed: DPColor(0xE9805F, 0xE0856A),
        accentText: DPColor(0xB24E33, 0xF29A7E), onAccent: DPColor(0x3A2A24, 0x2A1D19),
        amber: amber0, rose: rose0, sage: sage0, brick: brick0,
        titleDesign: .rounded, bodyDesign: .rounded, roundness: 1.25)

    package static let matcha = DPTheme(
        id: "matcha",
        canvas: DPColor(0xF3F2EA, 0x171A16), surface: DPColor(0xFAFAF5, 0x22261F), raised: DPColor(0xFFFFFF, 0x2D3229),
        ink: DPColor(0x252A22, 0xEAEFE5), ink2: DPColor(0x5E6658, 0xAAB4A2), ink3: DPColor(0x838B7C, 0x76806E),
        accent: DPColor(0x4F7B3D, 0x9CC487), accentPressed: DPColor(0x426833, 0x88B072),
        accentText: DPColor(0x46703A, 0x9CC487), onAccent: DPColor(0xFFFFFF, 0x171A16),
        amber: amber0, rose: rose0, sage: DPColor(0x5F8F8A, 0x86B8B2), brick: brick0,
        titleDesign: .rounded, bodyDesign: .default, roundness: 1.1)

    package static let mist = DPTheme(
        id: "mist",
        canvas: DPColor(0xF1F3F6, 0x15181C), surface: DPColor(0xFAFBFC, 0x1F2329), raised: DPColor(0xFFFFFF, 0x2A2F36),
        ink: DPColor(0x1E2329, 0xECEFF3), ink2: DPColor(0x5A636E, 0xA9B1BC), ink3: DPColor(0x7E8792, 0x747D88),
        accent: DPColor(0x3F5FE0, 0x8AA2FF), accentPressed: DPColor(0x334FC4, 0x7189F0),
        accentText: DPColor(0x3A57CF, 0x8AA2FF), onAccent: DPColor(0xFFFFFF, 0x111522),
        amber: amber0, rose: rose0, sage: sage0, brick: brick0,
        titleDesign: .default, bodyDesign: .default, roundness: 0.8)

    package static let sakura = DPTheme(
        id: "sakura",
        canvas: DPColor(0xFBF1F2, 0x1D1719), surface: DPColor(0xFFF9FA, 0x2A2125), raised: DPColor(0xFFFFFF, 0x352B30),
        ink: DPColor(0x33252A, 0xF8EAEE), ink2: DPColor(0x735D64, 0xC5ABB3), ink3: DPColor(0x958088, 0x8A767D),
        accent: DPColor(0xBF4569, 0xF08DAA), accentPressed: DPColor(0xA63A5A, 0xDD7896),
        accentText: DPColor(0xB2405F, 0xF08DAA), onAccent: DPColor(0xFFFFFF, 0x24161B),
        amber: amber0, rose: DPColor(0xC9707F, 0xE8909E), sage: sage0, brick: brick0,
        titleDesign: .rounded, bodyDesign: .rounded, roundness: 1.25)

    package static let all: [DPTheme] = [.mist, .clay, .candy, .matcha, .sakura]   // 默认的排第一

    package static func named(_ id: String) -> DPTheme? { all.first { $0.id == id || $0.name == id } }

    /// 简介里讲配色的那一段（「米色纸面 + 陶土橙」）
    package var palette: String { summary.components(separatedBy: " · ").first ?? summary }

    /// 字体风格的中文叫法（样板页里的说明用）
    package static func label(_ d: Font.Design, short: Bool = false) -> String {
        switch d {
        case .serif: short ? Tr.s("ui.theme.font.serifShort") : Tr.s("ui.theme.font.serif")
        case .rounded: short ? Tr.s("ui.theme.font.roundedShort") : Tr.s("ui.theme.font.rounded")
        case .monospaced: short ? Tr.s("ui.theme.font.monospacedShort") : Tr.s("ui.theme.font.monospaced")
        default: short ? Tr.s("ui.theme.font.systemShort") : Tr.s("ui.theme.font.system")
        }
    }
}

extension DP {
    /// 现在用的主题。启动时设一次；样板页里切换时整页重建
    nonisolated(unsafe) package static var theme: DPTheme = .mist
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
    /// 页面大标题（字体风格跟主题）
    package static var display: Font { titleFont(26, .semibold) }
    /// 区块标题
    package static var title: Font { titleFont(19, .semibold) }
    /// 卡片里的名字（和标题同一种字体风格）
    package static var name: Font { titleFont(15, .semibold) }
    /// 卡片标题、桌宠名字
    package static var headline: Font { text(14, .semibold) }
    package static var body: Font { text(13) }
    package static var callout: Font { text(12) }
    package static var caption: Font { text(11, .medium) }
    /// 属性数值：等宽数字，变化时不跳动
    package static var number: Font { text(12, .semibold).monospacedDigit() }

    /// 标题字体：跟着主题的标题风格
    package static func titleFont(_ size: CGFloat, _ weight: NSFont.Weight) -> Font {
        Font(DPFonts.nsFont(size, weight, design: theme.titleDesign) as CTFont)
    }

    /// 正文字体（组件里个别特殊字号也用这个，别直接写 .system(size:)，不然中文不跟主题）
    package static func text(_ size: CGFloat, _ weight: NSFont.Weight = .regular) -> Font {
        Font(DPFonts.nsFont(size, weight, design: theme.bodyDesign) as CTFont)
    }
}

/// 拼字体：英文和数字用系统字体的对应风格（衬线 = New York、圆体 = SF Rounded），
/// 中文接上同风格的中文字体（衬线 → 宋体、圆体 → 圆体）。系统的 `.serif` / `.rounded` 只管英文，
/// 中文会一律退回苹方，所以要自己接。
package enum DPFonts {
    nonisolated(unsafe) private static var cache: [String: NSFont] = [:]

    /// 某种风格配的中文字体（PostScript 名）；nil = 用系统默认的苹方
    package static func cjkName(_ design: Font.Design, _ weight: NSFont.Weight) -> String? {
        let bold = weight.rawValue >= NSFont.Weight.semibold.rawValue
        switch design {
        case .serif: return bold ? "STSongti-SC-Bold" : "STSongti-SC-Regular"
        case .rounded: return bold ? "STYuanti-SC-Bold" : "STYuanti-SC-Regular"
        default: return nil
        }
    }

    /// 某种风格配的韩文字体；nil = 用系统默认的 Apple SD Gothic Neo
    package static func koreanName(_ design: Font.Design) -> String? {
        design == .serif ? "AppleMyungjo" : nil
    }

    package static func nsFont(_ size: CGFloat, _ weight: NSFont.Weight, design: Font.Design) -> NSFont {
        let key = "\(size)|\(weight.rawValue)|\(design)"
        if let f = cache[key] { return f }
        let base = NSFont.systemFont(ofSize: size, weight: weight)
        var desc = base.fontDescriptor
        let sys: NSFontDescriptor.SystemDesign? = switch design {
        case .serif: .serif
        case .rounded: .rounded
        case .monospaced: .monospaced
        default: nil
        }
        if let sys, let d = desc.withDesign(sys) { desc = d }
        // 中文字体没装（圆体是按需下载的系统字体）就不接，退回苹方。
        // 韩文：衬线接系统自带的明朝体（AppleMyungjo）；系统没有韩文圆体，圆体风格的韩文用默认的 Apple SD Gothic Neo
        var cascade: [NSFontDescriptor] = []
        if let k = koreanName(design), Tr.language == "ko", NSFont(name: k, size: size) != nil {
            cascade.append(NSFontDescriptor(name: k, size: size))
        }
        if let name = cjkName(design, weight), NSFont(name: name, size: size) != nil {
            cascade.append(NSFontDescriptor(name: name, size: size))
        }
        if !cascade.isEmpty { desc = desc.addingAttributes([.cascadeList: cascade]) }
        let f = NSFont(descriptor: desc, size: size) ?? base
        cache[key] = f
        return f
    }

    /// 这套风格要用的中文字体里，还没装的（圆体在新 Mac 上可能还没下载）
    package static func missing(for t: DPTheme) -> [String] {
        let names = Set([t.titleDesign, t.bodyDesign].flatMap { d in
            [NSFont.Weight.regular, .semibold].compactMap { cjkName(d, $0) }
        })
        return names.filter { NSFont(name: $0, size: 12) == nil }.sorted()
    }

    /// 请系统把缺的中文字体下载下来（和「字体册」里点「下载」一样，从 Apple 下载）。下好了调 done
    package static func download(_ names: [String], done: @escaping @MainActor () -> Void) {
        guard !names.isEmpty else { return }
        let descs = names.map { CTFontDescriptorCreateWithNameAndSize($0 as CFString, 12) } as CFArray
        CTFontDescriptorMatchFontDescriptorsWithProgressHandler(descs, nil) { state, _ in
            if state == .didFinish {
                DispatchQueue.main.async {
                    MainActor.assumeIsolated {
                        cache.removeAll()
                        done()
                    }
                }
            }
            return true
        }
    }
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

    /// 圆角（乘上主题的圆角倍数）
    package enum Radius {
        /// 小标签
        package static var s: CGFloat { 8 * theme.roundness }
        /// 按钮、输入框、图标底
        package static var m: CGFloat { 12 * theme.roundness }
        /// 卡片
        package static var l: CGFloat { 18 * theme.roundness }
        /// 面板、窗口里的大块区域
        package static var xl: CGFloat { 26 * theme.roundness }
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
