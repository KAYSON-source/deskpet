import AppKit
import SwiftUI
import PetCore
import PetStudio

/// App 图标：全部用代码画（矢量），`DeskPet --render-icon <目录>` 出图，`make_icon.sh` 打包成 AppIcon.icns。
///
/// 按 macOS 图标模板：1024 画布里一块 824×824 的连续圆角方块（圆角 185.4），四周留白给阴影。
/// 不用 SF Symbols（Apple 不许用在 App 图标里），爪印、团子都是自己画的
enum AppIconArt {
    enum Concept: String, CaseIterable {
        case head        // 团子大头，陶土底
        case headCream   // 团子大头，米色底
        case photo       // 照片 → 团子
        case paw         // 爪印
        case peek        // 团子从屏幕边探头
    }

    /// 现在用的是哪个（其余留着做比较）
    static let chosen: Concept = .head

    static let tile = CGRect(x: 100, y: 100, width: 824, height: 824)

    static func render(_ k: Concept, px: Int = 1024) -> CGImage {
        Bitmap.render(px, px) { c in
            c.interpolationQuality = .high
            c.setShouldAntialias(true)
            outScale = CGFloat(px) / 1024
            c.scaleBy(x: outScale, y: outScale)
            draw(k, c)
        }
    }

    /// 从 1024 的大图缩小（小尺寸用）
    static func downscale(_ img: CGImage, to px: Int) -> CGImage {
        Bitmap.render(px, px) { c in
            c.interpolationQuality = .high
            c.draw(img, in: CGRect(x: 0, y: 0, width: px, height: px))
        }
    }

    // MARK: - 画

    private static func tilePath() -> CGPath {
        RoundedRectangle(cornerRadius: 185.4, style: .continuous).path(in: tile).cgPath
    }

    private static func draw(_ k: Concept, _ c: CGContext) {
        let path = tilePath()
        // 底下的投影
        c.saveGState()
        shadow(c, dy: 12, blur: 28, alpha: 0.30)
        c.addPath(path); c.setFillColor(hex(0x888888)); c.fillPath()
        c.restoreGState()

        c.saveGState()
        c.addPath(path); c.clip()
        switch k {
        case .head: headIcon(c, cream: false)
        case .headCream: headIcon(c, cream: true)
        case .photo: photoIcon(c)
        case .paw: pawIcon(c)
        case .peek: peekIcon(c)
        }
        // 顶上一点高光，底下一点暗，像一块有厚度的瓷片
        linear(c, [CGColor(gray: 1, alpha: 0.16), CGColor(gray: 1, alpha: 0)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 700))
        linear(c, [CGColor(gray: 0, alpha: 0), CGColor(gray: 0, alpha: 0.10)], from: CGPoint(x: 512, y: 300), to: CGPoint(x: 512, y: 100))
        c.restoreGState()

        // 一圈很淡的边
        c.addPath(path); c.setStrokeColor(CGColor(gray: 0, alpha: 0.10)); c.setLineWidth(2); c.strokePath()
    }

    // MARK: 1/2 团子大头

    private static func headIcon(_ c: CGContext, cream: Bool) {
        if cream {
            linear(c, [hex(0xFBF6EE), hex(0xF0E2D0)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 100))
            radial(c, [hex(0xFFFFFF, 0.9), hex(0xFFFFFF, 0)], at: CGPoint(x: 512, y: 540), r: 380)
        } else {
            linear(c, [hex(0xEE9C78), hex(0xB4583A)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 100))
            radial(c, [hex(0xFFE3D2, 0.55), hex(0xFFE3D2, 0)], at: CGPoint(x: 512, y: 560), r: 400)
        }
        paw(c, center: CGPoint(x: 790, y: 790), size: 110, angle: -18, color: cream ? hex(0xB4583A, 0.22) : hex(0xFFFFFF, 0.28))
        paw(c, center: CGPoint(x: 236, y: 236), size: 80, angle: 14, color: cream ? hex(0xB4583A, 0.16) : hex(0xFFFFFF, 0.20))
        head(c, center: CGPoint(x: 512, y: 500), width: 500, outline: 20)
    }

    // MARK: 3 照片 → 团子

    private static func photoIcon(_ c: CGContext) {
        linear(c, [hex(0xFBF6EE), hex(0xF0E2D0)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 100))
        // 拍立得，斜放在左上
        c.saveGState()
        c.translateBy(x: 372, y: 600); c.rotate(by: 9 * .pi / 180)
        let card = CGRect(x: -190, y: -220, width: 380, height: 440)
        shadow(c, dy: 10, blur: 24, alpha: 0.22)
        c.addPath(CGPath(roundedRect: card, cornerWidth: 22, cornerHeight: 22, transform: nil))
        c.setFillColor(hex(0xFFFFFF)); c.fillPath()
        c.setShadow(offset: .zero, blur: 0, color: nil)
        let photo = CGRect(x: -160, y: -120, width: 320, height: 310)
        c.saveGState()
        c.addPath(CGPath(roundedRect: photo, cornerWidth: 10, cornerHeight: 10, transform: nil)); c.clip()
        linear(c, [hex(0x9CC7EA), hex(0xF3D8B0)], from: CGPoint(x: 0, y: photo.maxY), to: CGPoint(x: 0, y: photo.minY))
        c.setFillColor(hex(0x5E6B78, 0.85))
        c.fillEllipse(in: CGRect(x: -52, y: 10, width: 104, height: 104))
        c.fillEllipse(in: CGRect(x: -120, y: -200, width: 240, height: 220))
        c.restoreGState()
        c.restoreGState()
        // 一闪一闪
        sparkle(c, at: CGPoint(x: 640, y: 770), r: 44, color: hex(0xE8A33A))
        sparkle(c, at: CGPoint(x: 706, y: 690), r: 24, color: hex(0xE8A33A, 0.8))
        // 团子从照片里跳出来，在右下
        head(c, center: CGPoint(x: 630, y: 400), width: 400, outline: 18)
    }

    // MARK: 4 爪印

    private static func pawIcon(_ c: CGContext) {
        linear(c, [hex(0xEE9C78), hex(0xB4583A)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 100))
        radial(c, [hex(0xFFE3D2, 0.5), hex(0xFFE3D2, 0)], at: CGPoint(x: 512, y: 560), r: 420)
        c.saveGState()
        shadow(c, dy: 10, blur: 22, alpha: 0.18)
        paw(c, center: CGPoint(x: 512, y: 500), size: 520, angle: 0, color: hex(0xFFFFFF))
        c.restoreGState()
    }

    // MARK: 5 从屏幕边探头

    private static func peekIcon(_ c: CGContext) {
        // 「桌面」：暖色的天
        linear(c, [hex(0xFDEBDC), hex(0xF6C9AE)], from: CGPoint(x: 512, y: 924), to: CGPoint(x: 512, y: 330))
        // 屏幕底边（像程序坞）
        let edge: CGFloat = 340
        // 团子的头：下巴藏在边后面
        c.saveGState()
        c.clip(to: CGRect(x: 0, y: edge, width: 1024, height: 1024))
        head(c, center: CGPoint(x: 512, y: edge + 176), width: 480, outline: 20)
        c.restoreGState()
        linear(c, [hex(0xD36F4C), hex(0xB4583A)], from: CGPoint(x: 512, y: edge), to: CGPoint(x: 512, y: 100), clip: CGRect(x: 0, y: 0, width: 1024, height: edge))
        c.setFillColor(hex(0xFFFFFF, 0.25)); c.fill(CGRect(x: 0, y: edge - 6, width: 1024, height: 6))
        // 两只小手扒着边（在脸两侧）
        for x in [282.0, 742.0] {
            let r = CGRect(x: x - 50, y: edge - 30, width: 100, height: 78)
            c.saveGState()
            shadow(c, dy: 4, blur: 10, alpha: 0.18)
            c.setFillColor(hex(0xFFFFFF)); c.fillEllipse(in: r.insetBy(dx: -12, dy: -12))
            c.restoreGState()
            c.setFillColor(DefaultPetColors.skin); c.fillEllipse(in: r)
        }
        paw(c, center: CGPoint(x: 512, y: 214), size: 110, angle: 0, color: hex(0xFFFFFF, 0.35))
    }

    // MARK: - 零件

    /// 团子的头：白色贴纸边 + 一点投影 + 矢量的脸
    private static func head(_ c: CGContext, center: CGPoint, width: CGFloat, outline: CGFloat) {
        let k = width / 256                       // 头在 300 格子里宽 256（22…278），高 18…290
        c.saveGState()
        c.translateBy(x: center.x, y: center.y)
        c.scaleBy(x: k, y: k)
        c.translateBy(x: -150, y: -154)
        let o = outline / k
        let outlinePath = CGMutablePath()
        outlinePath.addEllipse(in: DefaultPet.headFace.insetBy(dx: -o, dy: -o))
        outlinePath.addEllipse(in: DefaultPet.headHair.insetBy(dx: -o, dy: -o))
        c.saveGState()
        shadow(c, dy: 8, blur: 22, alpha: 0.22, base: true)
        c.addPath(outlinePath); c.setFillColor(hex(0xFFFFFF)); c.fillPath(using: .winding)
        c.restoreGState()
        DefaultPet.drawHead(c)
        // 头发上一道高光
        c.saveGState()
        c.addEllipse(in: DefaultPet.headHair); c.clip()
        c.setFillColor(CGColor(gray: 1, alpha: 0.14))
        c.fillEllipse(in: CGRect(x: 70, y: 232, width: 120, height: 40))
        c.restoreGState()
        c.restoreGState()
    }

    /// 爪印：一个大肉垫 + 四个小肉垫，size 是整体宽度
    private static func paw(_ c: CGContext, center: CGPoint, size: CGFloat, angle: CGFloat, color: CGColor) {
        c.saveGState()
        c.translateBy(x: center.x, y: center.y)
        c.rotate(by: angle * .pi / 180)
        c.scaleBy(x: size / 100, y: size / 100)
        c.setFillColor(color)
        // 大肉垫：上圆下宽，底边中间微微凹一点
        let pad = CGMutablePath()
        pad.move(to: CGPoint(x: 0, y: 12))
        pad.addCurve(to: CGPoint(x: 34, y: -16), control1: CGPoint(x: 20, y: 12), control2: CGPoint(x: 34, y: 0))
        pad.addCurve(to: CGPoint(x: 16, y: -40), control1: CGPoint(x: 34, y: -32), control2: CGPoint(x: 28, y: -40))
        pad.addCurve(to: CGPoint(x: 0, y: -36), control1: CGPoint(x: 8, y: -40), control2: CGPoint(x: 4, y: -36))
        pad.addCurve(to: CGPoint(x: -16, y: -40), control1: CGPoint(x: -4, y: -36), control2: CGPoint(x: -8, y: -40))
        pad.addCurve(to: CGPoint(x: -34, y: -16), control1: CGPoint(x: -28, y: -40), control2: CGPoint(x: -34, y: -32))
        pad.addCurve(to: CGPoint(x: 0, y: 12), control1: CGPoint(x: -34, y: 0), control2: CGPoint(x: -20, y: 12))
        pad.closeSubpath()
        c.addPath(pad); c.fillPath()
        let toes: [(CGFloat, CGFloat, CGFloat)] = [(-42, 12, -22), (-15, 34, -7), (15, 34, 7), (42, 12, 22)]
        for (x, y, a) in toes {
            c.saveGState()
            c.translateBy(x: x, y: y); c.rotate(by: a * .pi / 180)
            c.fillEllipse(in: CGRect(x: -11, y: -14, width: 22, height: 28))
            c.restoreGState()
        }
        c.restoreGState()
    }

    /// 投影的位移和模糊是按设备像素算的，不跟着坐标缩放走；这里按「1024 画布上的像素」给，换算成实际输出尺寸。
    /// base = true：当前坐标系里还有别的缩放（比如画头时），只按输出尺寸换算
    private static func shadow(_ c: CGContext, dy: CGFloat, blur: CGFloat, alpha: CGFloat, base: Bool = false) {
        let t = c.ctm
        let s = base ? outScale : hypot(t.a, t.b)
        c.setShadow(offset: CGSize(width: 0, height: -dy * s), blur: blur * s, color: CGColor(gray: 0, alpha: alpha))
    }
    nonisolated(unsafe) private static var outScale: CGFloat = 1

    private static func sparkle(_ c: CGContext, at p: CGPoint, r: CGFloat, color: CGColor) {
        let s = CGMutablePath()
        s.move(to: CGPoint(x: p.x, y: p.y + r))
        s.addQuadCurve(to: CGPoint(x: p.x + r, y: p.y), control: CGPoint(x: p.x + r * 0.18, y: p.y + r * 0.18))
        s.addQuadCurve(to: CGPoint(x: p.x, y: p.y - r), control: CGPoint(x: p.x + r * 0.18, y: p.y - r * 0.18))
        s.addQuadCurve(to: CGPoint(x: p.x - r, y: p.y), control: CGPoint(x: p.x - r * 0.18, y: p.y - r * 0.18))
        s.addQuadCurve(to: CGPoint(x: p.x, y: p.y + r), control: CGPoint(x: p.x - r * 0.18, y: p.y + r * 0.18))
        c.addPath(s); c.setFillColor(color); c.fillPath()
    }

    private static func linear(_ c: CGContext, _ colors: [CGColor], from: CGPoint, to: CGPoint, clip: CGRect? = nil) {
        guard let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: colors as CFArray, locations: nil) else { return }
        c.saveGState()
        if let clip { c.clip(to: clip) }
        c.drawLinearGradient(g, start: from, end: to, options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
        c.restoreGState()
    }

    private static func radial(_ c: CGContext, _ colors: [CGColor], at p: CGPoint, r: CGFloat) {
        guard let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: colors as CFArray, locations: nil) else { return }
        c.drawRadialGradient(g, startCenter: p, startRadius: 0, endCenter: p, endRadius: r, options: [])
    }

    private static func hex(_ v: UInt32, _ a: CGFloat = 1) -> CGColor {
        CGColor(srgbRed: CGFloat((v >> 16) & 0xFF) / 255, green: CGFloat((v >> 8) & 0xFF) / 255,
                blue: CGFloat(v & 0xFF) / 255, alpha: a)
    }

    private enum DefaultPetColors { static let skin = PetDefaults.skin.cg }

    // MARK: - 命令行

    /// `DeskPet --render-icon <目录> [概念]`：出 1024 大图和各尺寸小图（不给概念就全部出，用来比较）
    static func renderCommand(outDir: String, only: String?) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let list = only.flatMap(Concept.init(rawValue:)).map { [$0] } ?? Concept.allCases
        for k in list {
            let big = render(k)
            Bitmap.writePNG(big, to: dir.appendingPathComponent("\(k.rawValue)-1024.png"))
            for px in [512, 256, 128, 64, 32, 16] {
                // 小尺寸直接按那个像素数重画（线条比缩小的更干净）
                Bitmap.writePNG(render(k, px: px), to: dir.appendingPathComponent("\(k.rawValue)-\(px).png"))
            }
        }
        print("已输出到 \(dir.path)：\(list.map(\.rawValue).joined(separator: ", "))")
    }

    /// `DeskPet --render-iconset <X.iconset>`：按 iconutil 要的文件名出全套尺寸（每个尺寸都按像素数重画）
    static func iconsetCommand(outDir: String) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.removeItem(at: dir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for pt in [16, 32, 128, 256, 512] {
            Bitmap.writePNG(render(chosen, px: pt), to: dir.appendingPathComponent("icon_\(pt)x\(pt).png"))
            Bitmap.writePNG(render(chosen, px: pt * 2), to: dir.appendingPathComponent("icon_\(pt)x\(pt)@2x.png"))
        }
        print("已输出 \(dir.path)（\(chosen.rawValue)）")
    }
}
