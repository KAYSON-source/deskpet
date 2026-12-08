import AppKit
import SwiftUI
import PetCore

/// 平面风格的 App 图标（「探头」：一个圆头从桌边探出来，两只眼睛，扒着边）。
///
/// 和 `AppIconArt` 一样按 macOS 模板画（1024 画布、824 的连续圆角方块、底下投影），但底板几乎是纯色、
/// 符号是一整块单色（眼睛是镂空的，透出底色），没有高光和细节，缩到 16 像素也认得出。
/// 比例、粗细、眼睛都是参数，`DeskPet --render-peek-sheet <目录>` 把几版变化排成一张对比图
enum AppIconFlat {
    /// 一版「探头」的参数（长度都按方块边长 824 的比例给）
    struct Peek {
        var id: String
        var title: String
        /// 头宽
        var headW: CGFloat = 0.52
        /// 头的高宽比（< 1 扁一点）
        var aspect: CGFloat = 1
        /// 头露出来多少：0 = 正好半个，1 = 整个
        var rise: CGFloat = 0
        /// 桌边多粗
        var bar: CGFloat = 0.06
        /// 桌边多宽；0 = 横穿整块方块（像屏幕底边）
        var barW: CGFloat = 0.72
        /// 眼睛半径（按头宽）
        var eye: CGFloat = 0.055
        /// 眼睛竖着长一点
        var eyeTall: CGFloat = 1
        /// 眼睛高度：0 = 露出来那部分的底，1 = 顶
        var eyeY: CGFloat = 0.4
        /// 两眼间距（按头宽）
        var eyeGap: CGFloat = 0.38
        /// 往哪边看（按头宽，正 = 往右）
        var look: CGFloat = 0
        /// 扒着边的两只手
        var hands = true
        /// 头顶一根呆毛
        var tuft = false
    }

    /// 配色
    enum Scheme: String, CaseIterable {
        case white      // 白底黑标
        case blue       // 雾蓝底白标
        case whiteBlue  // 白底蓝标

        var title: String {
            switch self {
            case .white: return "白底黑标"
            case .blue: return "雾蓝底白标"
            case .whiteBlue: return "白底蓝标"
            }
        }
    }

    /// 第二轮（第一轮的手像车轮、符号太扁太小：头放大、多露一点，手改成扒在边上的小拳头）
    static let variants: [Peek] = [
        Peek(id: "a", title: "A 放大的 B：大半个头", headW: 0.60, rise: 0.5, bar: 0.075, barW: 0.80, eye: 0.065, eyeY: 0.36, eyeGap: 0.38, hands: false),
        Peek(id: "b", title: "B 露得更多 + 大眼睛", headW: 0.58, rise: 0.75, bar: 0.07, barW: 0.80, eye: 0.075, eyeY: 0.34, eyeGap: 0.40, hands: false),
        Peek(id: "c", title: "C 往上看", headW: 0.60, rise: 0.5, bar: 0.075, barW: 0.80, eye: 0.07, eyeY: 0.56, eyeGap: 0.40, hands: false),
        Peek(id: "d", title: "D 呆毛", headW: 0.60, rise: 0.5, bar: 0.075, barW: 0.80, eye: 0.065, eyeY: 0.36, eyeGap: 0.38, hands: false, tuft: true),
        Peek(id: "e", title: "E 竖眼睛 + 呆毛", headW: 0.60, rise: 0.5, bar: 0.075, barW: 0.80, eye: 0.052, eyeTall: 1.45, eyeY: 0.38, eyeGap: 0.36, hands: false, tuft: true),
        Peek(id: "f", title: "F 高个子头", headW: 0.54, aspect: 1.18, rise: 0.55, bar: 0.075, barW: 0.78, eye: 0.068, eyeY: 0.34, eyeGap: 0.40, hands: false),
        Peek(id: "g", title: "G 扒着边（小拳头）", headW: 0.58, rise: 0.45, bar: 0.075, barW: 0.84, eye: 0.065, eyeY: 0.40, eyeGap: 0.38),
        Peek(id: "h", title: "H 往旁边看 + 呆毛", headW: 0.60, rise: 0.5, bar: 0.075, barW: 0.80, eye: 0.065, eyeY: 0.38, eyeGap: 0.36, look: 0.07, hands: false, tuft: true),
    ]

    /// 现在的 App 图标：D（呆毛）白底黑标（2026-12-08 你选的）。make_icon.sh 打包的就是它
    static let chosen = (id: "d", scheme: Scheme.white)

    static let tile = CGRect(x: 100, y: 100, width: 824, height: 824)
    nonisolated(unsafe) private static var outScale: CGFloat = 1

    static func render(_ v: Peek, _ s: Scheme, px: Int = 1024) -> CGImage {
        Bitmap.render(px, px) { c in
            c.interpolationQuality = .high
            c.setShouldAntialias(true)
            outScale = CGFloat(px) / 1024
            c.scaleBy(x: outScale, y: outScale)
            draw(v, s, c)
        }
    }

    // MARK: 画

    private static func draw(_ v: Peek, _ s: Scheme, _ c: CGContext) {
        let path = RoundedRectangle(cornerRadius: 185.4, style: .continuous).path(in: tile).cgPath
        // 底下的投影（macOS 图标模板）
        c.saveGState()
        c.setShadow(offset: CGSize(width: 0, height: -10 * outScale), blur: 24 * outScale, color: CGColor(gray: 0, alpha: 0.28))
        c.addPath(path); c.setFillColor(CGColor(gray: 0.5, alpha: 1)); c.fillPath()
        c.restoreGState()

        c.saveGState()
        c.addPath(path); c.clip()
        // 底板：几乎纯色，上面亮一丁点
        let (top, bottom, ink) = colors(s)
        let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: [top, bottom] as CFArray, locations: [0, 1])!
        c.drawLinearGradient(g, start: CGPoint(x: 512, y: 924), end: CGPoint(x: 512, y: 100), options: [])
        mark(v, ink: ink, c)
        c.restoreGState()

        // 白底的一圈很淡的边（放在白色桌面上也看得出边界）
        if s != .blue {
            c.addPath(path); c.setStrokeColor(CGColor(gray: 0, alpha: 0.08)); c.setLineWidth(2); c.strokePath()
        }
    }

    private static func colors(_ s: Scheme) -> (CGColor, CGColor, CGColor) {
        switch s {
        case .white: return (hex(0xFFFFFF), hex(0xEFF0F2), hex(0x16181C))
        case .whiteBlue: return (hex(0xFFFFFF), hex(0xEFF1F6), hex(0x3F5FE0))
        case .blue: return (hex(0x5574EC), hex(0x3653D3), hex(0xFFFFFF))
        }
    }

    /// 符号：桌边 + 头 + 手 + 呆毛画成一整块，眼睛和手边上的缝挖空（透出底色）
    private static func mark(_ v: Peek, ink: CGColor, _ c: CGContext) {
        let T = tile.width
        let W = T * v.headW, H = W * v.aspect
        let barH = T * v.bar
        let barW = v.barW == 0 ? T + 40 : T * v.barW
        // 先按桌边中线在 y = 0 排好，再整体挪到方块中间（视觉中心稍微偏下一点点）
        let cy = v.rise * H / 2                        // 头的圆心
        let headTop = cy + H / 2
        let tuftTop = v.tuft ? headTop + W * 0.13 : headTop
        let bottom = -barH / 2
        let shift = 505 - (bottom + tuftTop) / 2
        c.saveGState()
        c.translateBy(x: 512, y: shift)

        c.beginTransparencyLayer(auxiliaryInfo: nil)
        c.setFillColor(ink)
        // 桌边
        let barRect = CGRect(x: -barW / 2, y: -barH / 2, width: barW, height: barH)
        c.addPath(CGPath(roundedRect: barRect, cornerWidth: min(barH / 2, barW / 2), cornerHeight: min(barH / 2, barW / 2), transform: nil))
        c.fillPath()
        // 头：桌边以下的部分藏起来
        c.saveGState()
        c.clip(to: CGRect(x: -T, y: 0, width: 2 * T, height: 2 * T))
        c.fillEllipse(in: CGRect(x: -W / 2, y: cy - H / 2, width: W, height: H))
        c.restoreGState()
        // 呆毛：从头顶翘起来的一笔
        if v.tuft {
            let p = CGMutablePath()
            p.move(to: CGPoint(x: -W * 0.02, y: headTop - W * 0.03))
            p.addCurve(to: CGPoint(x: W * 0.12, y: tuftTop - W * 0.02),
                       control1: CGPoint(x: -W * 0.04, y: headTop + W * 0.08),
                       control2: CGPoint(x: W * 0.06, y: tuftTop + W * 0.01))
            c.addPath(p)
            c.setStrokeColor(ink); c.setLineWidth(W * 0.06); c.setLineCap(.round); c.strokePath()
        }
        // 手：两个小圆扒在桌边上，周围挖一圈缝
        // 小拳头搭在桌边上：拳头和头之间挖一道缝（桌边以下不挖），拳头是露在桌边上面的半个椭圆
        let handR = W * 0.10, gap = W * 0.03
        let hands = v.hands ? [-W * 0.40, W * 0.40].map { CGPoint(x: $0, y: barH / 2) } : []
        c.saveGState()
        c.clip(to: CGRect(x: -T, y: barH / 2, width: 2 * T, height: 2 * T))
        c.setBlendMode(.clear)
        for h in hands { c.fillEllipse(in: CGRect(x: h.x - handR - gap, y: h.y - handR * 0.8 - gap, width: 2 * (handR + gap), height: 1.6 * handR + 2 * gap)) }
        c.setBlendMode(.normal)
        c.setFillColor(ink)
        for h in hands { c.fillEllipse(in: CGRect(x: h.x - handR, y: h.y - handR * 0.8, width: 2 * handR, height: 1.6 * handR)) }
        c.restoreGState()
        // 眼睛：挖空
        let visibleBottom: CGFloat = barH / 2
        let ey = visibleBottom + (headTop - visibleBottom) * v.eyeY
        let er = W * v.eye, eh = er * v.eyeTall
        c.setBlendMode(.clear)
        for sx in [-1.0, 1.0] as [CGFloat] {
            let ex = sx * W * v.eyeGap / 2 + W * v.look
            c.fillEllipse(in: CGRect(x: ex - er, y: ey - eh, width: 2 * er, height: 2 * eh))
        }
        c.setBlendMode(.normal)
        c.endTransparencyLayer()
        c.restoreGState()
    }

    private static func hex(_ v: UInt32, _ a: CGFloat = 1) -> CGColor {
        CGColor(srgbRed: CGFloat((v >> 16) & 0xFF) / 255, green: CGFloat((v >> 8) & 0xFF) / 255,
                blue: CGFloat(v & 0xFF) / 255, alpha: a)
    }

    // MARK: 对比图

    /// `DeskPet --render-peek-sheet <目录>`：每一版出 1024 大图，再拼两张对比图——
    /// sheet.png（每版：三种配色的大图 + 64 / 32 / 16 的真实小尺寸），dock.png（深色程序坞里排一排，像真的那样）
    @MainActor static func sheetCommand(outDir: String) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for v in variants {
            for s in Scheme.allCases {
                Bitmap.writePNG(render(v, s), to: dir.appendingPathComponent("peek-\(v.id)-\(s.rawValue)-1024.png"))
            }
        }
        Bitmap.writePNG(sheet(), to: dir.appendingPathComponent("sheet.png"))
        Bitmap.writePNG(dock(), to: dir.appendingPathComponent("dock.png"))
        print("✅ 已画到 \(dir.path)")
    }

    /// `DeskPet --render-peek-iconset <版本 id> <配色> <X.iconset>`：按 iconutil 要的文件名出全套尺寸（每个尺寸按像素数重画）
    static func iconsetCommand(id: String, scheme: String, outDir: String) {
        guard let v = variants.first(where: { $0.id == id }), let s = Scheme(rawValue: scheme) else { print("没有这一版"); return }
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for pt in [16, 32, 128, 256, 512] {
            Bitmap.writePNG(render(v, s, px: pt), to: dir.appendingPathComponent("icon_\(pt)x\(pt).png"))
            Bitmap.writePNG(render(v, s, px: pt * 2), to: dir.appendingPathComponent("icon_\(pt)x\(pt)@2x.png"))
        }
    }

    /// 每版一行：三种配色各一个 200 点的大图，再加白底黑标的 64 / 32 / 16（按那个像素数重画，和系统实际用的一样）
    private static func sheet() -> CGImage {
        let rowH = 250, w = 1500, h = 70 + rowH * variants.count
        return Bitmap.render(w, h) { c in
            c.setFillColor(CGColor(gray: 0.96, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w, height: h))
            text(c, "「探头」几版变化 · 左三个是三种配色（200 点），右边是真实小尺寸 64 / 32 / 16 像素", at: CGPoint(x: 30, y: h - 46), size: 22)
            for (i, v) in variants.enumerated() {
                let y = h - 70 - rowH * (i + 1)
                text(c, v.title, at: CGPoint(x: 30, y: y + rowH - 34), size: 20)
                for (j, s) in Scheme.allCases.enumerated() {
                    c.draw(render(v, s, px: 400), in: CGRect(x: 20 + j * 215, y: y + 6, width: 200, height: 200))
                }
                var x = 700
                for px in [64, 32, 16] {
                    let img = render(v, .white, px: px)
                    c.draw(img, in: CGRect(x: x, y: y + 80, width: px, height: px))
                    x += px + 30
                }
                x += 30
                for px in [64, 32, 16] {
                    let img = render(v, .blue, px: px)
                    c.draw(img, in: CGRect(x: x, y: y + 80, width: px, height: px))
                    x += px + 30
                }
            }
        }
    }

    /// 深色程序坞：两排（白底黑标、雾蓝底白标），每个 128 像素（Retina 屏上程序坞 64 点的实际大小），旁边放几个系统风格的灰色占位
    private static func dock() -> CGImage {
        let n = variants.count, icon = 128, gap = 22
        let w = 60 + n * (icon + gap), h = 2 * (icon + 70) + 60
        return Bitmap.render(w, h) { c in
            c.setFillColor(CGColor(gray: 0.12, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w, height: h))
            for (r, s) in [Scheme.white, .blue].enumerated() {
                let y = h - 40 - (r + 1) * (icon + 70) + 40
                let bar = CGRect(x: 20, y: y - 14, width: w - 40, height: icon + 28)
                c.addPath(CGPath(roundedRect: bar, cornerWidth: 34, cornerHeight: 34, transform: nil))
                c.setFillColor(CGColor(gray: 0.22, alpha: 1)); c.fillPath()
                for (i, v) in variants.enumerated() {
                    let x = 40 + i * (icon + gap)
                    let img = render(v, s, px: icon)
                    c.draw(img, in: CGRect(x: x, y: y, width: icon, height: icon))
                    text(c, String(v.title.prefix(1)), at: CGPoint(x: x + icon / 2 - 6, y: y - 40), size: 18, white: true)
                }
            }
        }
    }

    private static func text(_ c: CGContext, _ s: String, at p: CGPoint, size: CGFloat, white: Bool = false) {
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
        NSAttributedString(string: s, attributes: [
            .font: NSFont.systemFont(ofSize: size, weight: .medium),
            .foregroundColor: white ? NSColor(white: 0.85, alpha: 1) : NSColor(white: 0.15, alpha: 1),
        ]).draw(at: p)
        NSGraphicsContext.restoreGraphicsState()
    }
}
