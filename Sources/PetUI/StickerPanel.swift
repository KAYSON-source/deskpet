import SwiftUI
import PetCore

// 雾蓝遵循定稿，其他主题保留用户选择的强调色和纸色。
enum StickerPalette {
    static var mist: Bool { DP.theme.id == DPTheme.mist.id }
    static var key: DPColor { mist ? DPColor(0x3469AE, 0xA5CDFF) : DP.accentText }
    static var ink: DPColor { mist ? DPColor(0x283746, 0xF5F8FF) : DP.ink }
    static var muted: DPColor { mist ? DPColor(0x536B82, 0xB9CDE0) : DP.ink2 }
    static var soft: DPColor { mist ? DPColor(0xEEF5FC, 0x344257) : DP.raised }
    static var avatar: DPColor { mist ? DPColor(0xC9E3F9, 0x425E7C) : DP.accentSoft }
}

struct StickerAvatar: View {
    let pet: DPPetInfo?
    let size: CGFloat

    var body: some View {
        ZStack {
            Circle().fill(StickerPalette.avatar)
            if let head = pet?.head {
                Image(decorative: head, scale: 1).resizable().interpolation(.high)
                    .scaledToFit().scaleEffect(pet?.isDefault == true ? 1.04 : 0.92)
                    .offset(y: size * 0.04)
                if pet?.isDefault == true && pet?.style == .hoodie {
                    ForEach([-1, 1], id: \.self) { side in
                        Capsule().fill(DPColor(0x8EBFE6, 0x8EBFE6))
                            .overlay { Capsule().stroke(Color(hex: 0x59382B), lineWidth: size * 0.018) }
                            .frame(width: size * 0.41, height: size * 0.23)
                            .rotationEffect(.degrees(Double(side) * -16))
                            .offset(x: CGFloat(side) * size * 0.18, y: size * 0.48)
                    }
                }
            } else {
                Image(systemName: "pawprint.fill").foregroundStyle(StickerPalette.key)
            }
        }.frame(width: size, height: size).clipShape(Circle())
    }
}

struct StickerChoice: View {
    let symbol: StickerGlyph
    let label: String
    let first, second: String
    let secondSelected: Bool
    let toggle: () -> Void

    var body: some View {
        HStack(spacing: 10) {
            symbol.stroke(style: StrokeStyle(lineWidth: 1.6, lineCap: .round, lineJoin: .round))
                .foregroundStyle(StickerPalette.muted).frame(width: 18, height: 18).accessibilityHidden(true)
            Text(label).font(DP.text(14, .semibold))
            Spacer(minLength: 0)
            HStack(spacing: 3) {
                choice(first, !secondSelected)
                choice(second, secondSelected)
            }
            .padding(3)
            .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 11))
            .shadow(color: .black.opacity(0.05), radius: 2, y: 1)
        }
        .frame(minHeight: 49)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(label)
        .accessibilityValue(secondSelected ? second : first)
    }

    private func choice(_ title: String, _ selected: Bool) -> some View {
        Button { if !selected { toggle() } } label: {
            Text(title).font(DP.text(13, selected ? .bold : .medium))
                .foregroundStyle(selected ? StickerPalette.key : StickerPalette.muted)
                .padding(.horizontal, 12).frame(minHeight: 28)
                .background {
                    if selected {
                        RoundedRectangle(cornerRadius: 8).fill(DP.surface)
                            .shadow(color: .black.opacity(0.11), radius: 2, y: 1)
                    }
                }.contentShape(Rectangle())
        }
        .buttonStyle(DPPressStyle())
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

struct StickerStat: View {
    let stat: DPStat
    let value: Double
    let food: Bool

    var body: some View {
        let v = min(100, max(0, value))
        let low = stat.low.map { v < $0 } ?? false
        let tint = low ? DP.brick : food ? DPColor(0xF1AB45, 0xFFBC64) : DPColor(0xE47F7B, 0xFF9E9E)
        VStack(spacing: 7) {
            HStack(spacing: 5) {
                if food { StickerGlyph.food.stroke(tint, style: StrokeStyle(lineWidth: 1.6, lineCap: .round)).frame(width: 17, height: 17) }
                else { Image(systemName: "heart.fill").foregroundStyle(tint).font(.system(size: 14)) }
                Text(stat.name).font(DP.text(13, .semibold))
                if low, let warning = stat.lowText { Text(warning).font(DP.caption).foregroundStyle(DP.brick) }
                Spacer(minLength: 2)
                Text("\(Int(v.rounded()))").font(.system(size: 14, weight: .bold, design: .rounded).monospacedDigit())
            }
            GeometryReader { proxy in
                Capsule().fill(StickerPalette.soft)
                Capsule().fill(tint).frame(width: proxy.size.width * v / 100)
            }.frame(height: 6)
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(stat.name + " " + String(Int(v.rounded())) + (low ? " " + (stat.lowText ?? "") : ""))
    }
}


/// 以设计稿的 24 点网格绘制，避免系统图标随系统版本改变形状和粗细。
enum StickerGlyph: Shape {
    case food, chat, moon, wake, pin, pointer, eye, timer

    func path(in rect: CGRect) -> Path {
        var p = Path()
        func move(_ x: CGFloat, _ y: CGFloat) { p.move(to: CGPoint(x: x, y: y)) }
        func line(_ x: CGFloat, _ y: CGFloat) { p.addLine(to: CGPoint(x: x, y: y)) }
        func quad(_ x: CGFloat, _ y: CGFloat, _ a: CGFloat, _ b: CGFloat) {
            p.addQuadCurve(to: CGPoint(x: x, y: y), control: CGPoint(x: a, y: b))
        }
        func circle(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat) {
            p.addEllipse(in: CGRect(x: x-r, y: y-r, width: r*2, height: r*2))
        }
        switch self {
        case .food:
            move(2, 11); line(22, 11); quad(12, 21, 21, 21); quad(2, 11, 3, 21)
            move(5, 11); quad(9, 6, 5, 6); quad(17, 7, 13, 0); quad(20, 11, 20, 7)
            move(9, 15); line(15, 15)
        case .chat:
            move(5, 18); quad(2, 12, 2, 16)
            p.addCurve(to: CGPoint(x: 22, y: 12), control1: CGPoint(x: 2, y: 0), control2: CGPoint(x: 22, y: 0))
            quad(9, 20, 22, 22); line(3, 22); p.closeSubpath()
            for x: CGFloat in [8, 12, 16] { move(x, 12); line(x+0.2, 12) }
        case .moon:
            move(10, 3)
            p.addCurve(to: CGPoint(x: 21, y: 14), control1: CGPoint(x: 8, y: 10), control2: CGPoint(x: 14, y: 16))
            p.addCurve(to: CGPoint(x: 10, y: 3), control1: CGPoint(x: 17, y: 29), control2: CGPoint(x: -5, y: 13))
            move(18, 3); line(18, 9); move(15, 6); line(21, 6)
        case .wake:
            circle(12, 12, 5)
            for i in 0..<8 {
                let a = CGFloat(i) * .pi / 4
                move(12 + cos(a)*8, 12 + sin(a)*8); line(12 + cos(a)*10, 12 + sin(a)*10)
            }
        case .pin:
            p.addArc(center: CGPoint(x: 12, y: 10), radius: 7.5, startAngle: .degrees(180), endAngle: .zero, clockwise: false)
            quad(12, 22, 19.5, 15); quad(4.5, 10, 4.5, 15); circle(12, 10, 3)
        case .pointer:
            move(4, 3); line(20, 13); line(13, 14); line(16, 20)
            line(13, 21); line(10, 15); line(5, 20); p.closeSubpath()
        case .eye:
            move(2, 12); quad(22, 12, 12, -4); quad(2, 12, 12, 28); circle(12, 12, 3.5)
        case .timer:
            circle(12, 13.5, 8.5); move(9, 2); line(15, 2); move(12, 2); line(12, 5)
            move(18, 7); line(20, 5); move(12, 9); line(12, 14); line(15, 16)
        }
        return p.applying(CGAffineTransform(scaleX: rect.width / 24, y: rect.height / 24))
    }
}
struct StickerActions: View {
    let pet: DPPetInfo
    let concealed: Bool
    let perform: (DPPetAction) -> Void

    var body: some View {
        let asleep = pet.status == .sleeping
        let following = pet.status == .following
        let labels = [Tr.s("panel.action.feed"), Tr.s("panel.sticker.chat"),
                      asleep ? Tr.s("panel.action.wake") : Tr.s("panel.action.sleep"), Tr.s("panel.sticker.find")]
        let columns = Self.columnCount(labels: labels, width: DPMenuPanel.width - 2 * DPMenuPanel.inset)
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 7), count: columns), spacing: 7) {
            tile(labels[0], .food, DPColor(0x99531D, 0xFFCE8E), DPColor(0xFFEDCF, 0x503C29), .feed(pet.id))
            tile(labels[1], .chat, StickerPalette.key, StickerPalette.soft, .chat(pet.id))
            tile(labels[2], asleep ? .wake : .moon, DPColor(0x70509F, 0xD8BEFF),
                 DPColor(0xEDE7FE, 0x433956), .toggleSleep(pet.id), disabled: following)
                .help(following ? Tr.s("panel.action.sleep.help.following") : asleep ? Tr.s("panel.action.wake.help") : Tr.s("panel.action.sleep.help"))
            tile(labels[3], .pin, DPColor(0x327255, 0xA1E4BF),
                 DPColor(0xE0F4EA, 0x23493E), .recall(pet.id), disabled: following)
                .help(following ? Tr.s("panel.action.recall.help.following") : Tr.s("panel.action.recall.help"))
        }
        .disabled(concealed)
        .opacity(concealed ? 0.45 : 1)
        .help(concealed ? Tr.s("panel.action.concealed.help") : "")
    }

    static func columnCount(labels: [String], width: CGFloat) -> Int {
        let font = DPFonts.nsFont(13, .semibold, design: DP.theme.bodyDesign)
        let widest = labels.map { ceil(($0 as NSString).size(withAttributes: [.font: font]).width) }.max() ?? 0
        return 4 * (widest + 8) + 3 * 7 <= width ? 4 : 2
    }

    private func tile(_ title: String, _ symbol: StickerGlyph, _ ink: DPColor, _ fill: DPColor,
                      _ action: DPPetAction, disabled: Bool = false) -> some View {
        Button { perform(action) } label: {
            VStack(spacing: 7) {
                symbol.stroke(style: StrokeStyle(lineWidth: 1.85, lineCap: .round, lineJoin: .round))
                    .frame(width: 23, height: 23).accessibilityHidden(true)
                Text(title).font(DP.text(13, .semibold)).fixedSize(horizontal: false, vertical: true)
            }
            .foregroundStyle(ink)
            .frame(maxWidth: .infinity, minHeight: 75)
            .background(fill, in: RoundedRectangle(cornerRadius: 18))
            .overlay { RoundedRectangle(cornerRadius: 18).strokeBorder(.white.opacity(0.24), lineWidth: 0.7) }
            .shadow(color: .black.opacity(0.045), radius: 2, y: 1)
            .contentShape(RoundedRectangle(cornerRadius: 18))
        }.buttonStyle(DPPressStyle()).disabled(disabled).opacity(disabled && !concealed ? 0.45 : 1)
    }
}
