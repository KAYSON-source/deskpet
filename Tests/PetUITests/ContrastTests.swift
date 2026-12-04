import Foundation
import Testing
@testable import PetUI

/// WCAG 相对亮度
private func luminance(_ hex: UInt32) -> Double {
    func ch(_ v: UInt32) -> Double {
        let c = Double(v) / 255
        return c <= 0.03928 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4)
    }
    return 0.2126 * ch((hex >> 16) & 0xFF) + 0.7152 * ch((hex >> 8) & 0xFF) + 0.0722 * ch(hex & 0xFF)
}

func contrast(_ a: UInt32, _ b: UInt32) -> Double {
    let (l1, l2) = (luminance(a), luminance(b))
    return (max(l1, l2) + 0.05) / (min(l1, l2) + 0.05)
}

struct Pair: CustomStringConvertible, Sendable {
    let name: String
    let fg: KeyPath<DPTheme, DPColor> & Sendable
    let bg: KeyPath<DPTheme, DPColor> & Sendable
    let min: Double
    var description: String { name }
}

/// 文字和底色的组合：正文类要 4.5:1（WCAG AA），只做点缀的灰字要 3:1
let pairs: [Pair] = [
    Pair(name: "正文 / 纸面", fg: \.ink, bg: \.canvas, min: 7),
    Pair(name: "正文 / 卡片", fg: \.ink, bg: \.surface, min: 7),
    Pair(name: "次要文字 / 纸面", fg: \.ink2, bg: \.canvas, min: 4.5),
    Pair(name: "次要文字 / 卡片", fg: \.ink2, bg: \.surface, min: 4.5),
    Pair(name: "淡灰说明 / 纸面", fg: \.ink3, bg: \.canvas, min: 3),
    Pair(name: "淡灰说明 / 卡片", fg: \.ink3, bg: \.surface, min: 3),
    Pair(name: "主按钮文字 / 强调色", fg: \.onAccent, bg: \.accent, min: 4.5),
    Pair(name: "主按钮文字 / 按下", fg: \.onAccent, bg: \.accentPressed, min: 4.5),
    Pair(name: "文字按钮、图标 / 纸面", fg: \.accentText, bg: \.canvas, min: 4.5),
    Pair(name: "文字按钮、图标 / 卡片", fg: \.accentText, bg: \.surface, min: 4.5),
    Pair(name: "删除 / 卡片", fg: \.brick, bg: \.surface, min: 4.5),
    Pair(name: "次要按钮文字 / 浮起", fg: \.ink, bg: \.raised, min: 7),
]

/// 每个主题的每一对都要过（浅色、深色都测）
@Test(arguments: DPTheme.all.map(\.id), pairs)
func textIsReadable(_ themeID: String, _ p: Pair) throws {
    let t = try #require(DPTheme.named(themeID))
    let fg = try #require(t[keyPath: p.fg].hex), bg = try #require(t[keyPath: p.bg].hex)
    let light = contrast(fg.light, bg.light), dark = contrast(fg.dark, bg.dark)
    #expect(light >= p.min, "\(t.name)：\(p.name) 浅色 \(String(format: "%.2f", light)) < \(p.min)")
    #expect(dark >= p.min, "\(t.name)：\(p.name) 深色 \(String(format: "%.2f", dark)) < \(p.min)")
}

/// 属性条的颜色彼此要分得清（色盲也大致能分：亮度也拉开一点）
@Test func statColorsAreDistinct() throws {
    for t in DPTheme.all {
    let stats = [t.amber, t.rose, t.sage, t.brick].map { $0.hex!.light }
    for i in stats.indices {
        for j in stats.indices where j > i {
            let (a, b) = (stats[i], stats[j])
            let d = [16, 8, 0].map { s in abs(Int((a >> UInt32(s)) & 0xFF) - Int((b >> UInt32(s)) & 0xFF)) }.reduce(0, +)
            #expect(d > 90, "\(t.name)：颜色 \(String(a, radix: 16)) 和 \(String(b, radix: 16)) 太像")
        }
    }
    }
}
