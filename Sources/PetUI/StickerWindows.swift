import SwiftUI
import PetCore

/// 纸面和预览共用的低饱和配色。只在浮动控件使用玻璃材质。
struct StickerPaper: View {
    @Environment(\.colorScheme) private var scheme
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let paper = scheme == .light && StickerPalette.mist ? Color(hex: 0xFFFCF5) : DP.canvas.color(scheme)
        if contrast == .increased {
            DP.canvas.color(scheme)
        } else {
            LinearGradient(colors: [StickerPalette.avatar.color(scheme).opacity(scheme == .dark ? 0.25 : 0.52),
                                    paper, DP.amber.color(scheme).opacity(0.10)],
                           startPoint: .topLeading, endPoint: .bottomTrailing)
                .background(paper)
        }
    }
}

struct StickerScenery: View {
    var style: PetStyle
    @Environment(\.colorScheme) private var scheme
    @Environment(\.colorSchemeContrast) private var contrast

    private var shade: DPColor {
        switch style {
        case .cat: DPColor(0xFFE5C1, 0x513D2F)
        case .suit: DPColor(0xDBE4FC, 0x303B56)
        case .uniform: DPColor(0xE9DFFE, 0x48395B)
        case .mochi: DPColor(0xFFDFE3, 0x523841)
        case .paper: DPColor(0xD9F0E6, 0x28463E)
        default: DPColor(0xCCE7FC, 0x253F57)
        }
    }

    var body: some View {
        let color = shade.color(scheme)
        GeometryReader { geo in
            let w = geo.size.width, h = geo.size.height
            ZStack(alignment: .topLeading) {
                LinearGradient(colors: [color, DP.surface.color(scheme)], startPoint: .topLeading, endPoint: .bottomTrailing)
                Image(systemName: "sparkle").font(.system(size: h * 0.12))
                    .foregroundStyle(.white.opacity(0.87)).offset(x: w * 0.14, y: h * 0.24)
                Circle().fill(.white.opacity(0.84)).frame(width: 4, height: 4)
                    .offset(x: w * 0.22, y: h * 0.19)
                Circle().fill(.white.opacity(scheme == .dark ? 0.06 : 0.45))
                    .frame(width: h * 0.68, height: h * 0.68).offset(x: w * 0.68, y: -h * 0.24)
                Ellipse().fill(.white.opacity(scheme == .dark ? 0.05 : 0.54))
                    .frame(width: w * 1.1, height: h * 0.65).offset(x: w * 0.18, y: h * 0.67)
                Ellipse().fill(color.opacity(0.65)).frame(width: w * 1.4, height: h * 0.58)
                    .offset(x: -w * 0.31, y: h * 0.76)
            }.frame(width: w, height: h, alignment: .topLeading).clipped()
        }
        .opacity(contrast == .increased ? 0 : 1)
        .allowsHitTesting(false).accessibilityHidden(true)
    }
}

struct StickerTitle: View {
    let symbol: String
    let title: String
    let detail: String

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: symbol).font(.system(size: 21, weight: .medium))
                .foregroundStyle(StickerPalette.key).frame(width: 46, height: 46)
                .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 16))
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(DP.display).foregroundStyle(StickerPalette.ink)
                Text(detail).font(DP.callout).foregroundStyle(StickerPalette.muted)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}
