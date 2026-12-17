import AppKit
import CoreText
import UniformTypeIdentifiers
import PetCore

// MARK: - 画道具

/// 道具：小团扇、牌子、叼来的文件、小键盘、书。和装扮一样是程序画的贴纸风（彩色本体 + 白色贴纸底 + 线稿）。
/// 每件画在自己的坐标系里（点，y 向上），原点就是拿着的位置：扇子 / 牌子 = 握柄底端，文件 / 书 = 正中下方，键盘 = 底边中间（放在地上）
enum PropArt {
    private static func rgb(_ r: Double, _ g: Double, _ b: Double, _ a: Double = 1) -> CGColor {
        CGColor(srgbRed: r, green: g, blue: b, alpha: a)
    }
    private static func line(_ r: Double, _ g: Double, _ b: Double) -> CGColor { Tone.line(for: RGB(r: r, g: g, b: b)).cg }
    private static func fill(_ c: CGContext, _ p: CGPath, _ col: CGColor) { c.addPath(p); c.setFillColor(col); c.fillPath() }
    private static func stroke(_ c: CGContext, _ p: CGPath, _ col: CGColor, _ w: CGFloat) {
        c.addPath(p); c.setStrokeColor(col); c.setLineWidth(w); c.strokePath()
    }
    private static func rect(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, r: CGFloat = 0) -> CGPath {
        r > 0 ? CGPath(roundedRect: CGRect(x: x, y: y, width: w, height: h), cornerWidth: r, cornerHeight: r, transform: nil)
              : CGPath(rect: CGRect(x: x, y: y, width: w, height: h), transform: nil)
    }
    private static let wood = (fill: rgb(0.78, 0.56, 0.34), line: line(0.78, 0.56, 0.34))

    /// 画一件道具。file 的图标由外面给（访达里的文件图标）
    @MainActor static func sprite(_ p: Prop, icon: CGImage? = nil) -> ChibiSprite {
        switch p {
        case .fan: return fan()
        case .sign(let text): return sign(text)
        case .file(let name, _): return file(name: name, icon: icon)
        case .keyboard: return keyboard()
        case .book: return book()
        }
    }

    /// 小团扇：圆扇面 + 扇骨 + 木柄
    static func fan() -> ChibiSprite {
        let handle = rect(-1.8, 0, 3.6, 17, r: 1.8)
        let face = CGPath(ellipseIn: CGRect(x: -15, y: 15, width: 30, height: 30), transform: nil)
        return AccessoryArt.render([handle, face]) { c in
            fill(c, handle, wood.fill)
            stroke(c, handle, wood.line, 1.1)
            fill(c, face, rgb(0.74, 0.89, 0.98))
            // 扇面上一朵小花
            c.saveGState(); c.addPath(face); c.clip()
            for k in 0..<5 {
                let a = CGFloat(k) / 5 * 2 * .pi + 0.3
                fill(c, CGPath(ellipseIn: CGRect(x: 6 + cos(a) * 3.4 - 2.6, y: 34 + sin(a) * 3.4 - 2.6, width: 5.2, height: 5.2), transform: nil),
                     rgb(1, 0.66, 0.76))
            }
            fill(c, CGPath(ellipseIn: CGRect(x: 4.6, y: 32.6, width: 2.8, height: 2.8), transform: nil), rgb(1, 0.86, 0.4))
            // 扇骨：从柄头散开
            let ribs = CGMutablePath()
            for k in 0..<7 {
                let a = CGFloat.pi * (0.18 + 0.64 * CGFloat(k) / 6)
                ribs.move(to: CGPoint(x: 0, y: 16)); ribs.addLine(to: CGPoint(x: cos(a) * 30, y: 16 + sin(a) * 30))
            }
            stroke(c, ribs, rgb(0.55, 0.74, 0.88), 0.7)
            c.restoreGState()
            stroke(c, face, line(0.6, 0.78, 0.92), 1.3)
        }
    }

    /// 举着的牌子：木棍 + 米色板子，上面写一两行字（第一行大一点、红色，比如会议时间）
    static func sign(_ text: String) -> ChibiSprite {
        let lines = text.split(separator: "\n", omittingEmptySubsequences: false).map(String.init).prefix(2)
        let first = TextArt(lines.first ?? "", size: 15, weight: .heavy, color: rgb(0.86, 0.28, 0.24), maxWidth: 104)
        let second = lines.count > 1 ? TextArt(lines[lines.index(after: lines.startIndex)], size: 12, weight: .bold,
                                              color: rgb(0.3, 0.24, 0.2), maxWidth: 104) : nil
        let textW = max(first.width, second?.width ?? 0)
        let w = min(118, max(64, textW + 18))
        let h: CGFloat = second == nil ? 32 : 48
        let stick = rect(-2, 0, 4, 34, r: 2)
        // 棍子握在板子靠左的地方：板子往外伸，不挡脸
        let left: CGFloat = -14
        let board = rect(left, 30, w, h, r: 7)
        return AccessoryArt.render([stick, board]) { c in
            fill(c, stick, wood.fill)
            stroke(c, stick, wood.line, 1.1)
            fill(c, board, rgb(1, 0.97, 0.88))
            stroke(c, board, line(0.84, 0.66, 0.42), 1.6)
            // 两颗钉子
            for x in [left + 6, left + w - 6] {
                fill(c, CGPath(ellipseIn: CGRect(x: x - 1.6, y: 30 + h - 7.6, width: 3.2, height: 3.2), transform: nil), rgb(0.7, 0.55, 0.38))
            }
            if let second {
                first.draw(in: c, centerX: left + w / 2, baselineY: 30 + h - 21)
                second.draw(in: c, centerX: left + w / 2, baselineY: 30 + 9)
            } else {
                first.draw(in: c, centerX: left + w / 2, baselineY: 30 + h / 2 - 5)
            }
        }
    }

    /// 叼来的文件：文件图标（白底圆角贴纸）+ 下面一个小名牌
    static func file(name: String, icon: CGImage?) -> ChibiSprite {
        let label = TextArt(name, size: 9, weight: .semibold, color: rgb(0.25, 0.25, 0.28), maxWidth: 74)
        let tagW = label.width + 10
        let card = rect(-19, 2, 38, 38, r: 8)
        let tag = rect(-tagW / 2, -13, tagW, 14, r: 7)
        return AccessoryArt.render([card, tag]) { c in
            if let icon {
                c.interpolationQuality = .high
                c.draw(icon, in: CGRect(x: -17, y: 4, width: 34, height: 34))
            } else {
                // 没有图标：画一张折了角的纸
                let paper = CGMutablePath()
                paper.move(to: CGPoint(x: -11, y: 6)); paper.addLine(to: CGPoint(x: 11, y: 6))
                paper.addLine(to: CGPoint(x: 11, y: 28)); paper.addLine(to: CGPoint(x: 4, y: 35))
                paper.addLine(to: CGPoint(x: -11, y: 35)); paper.closeSubpath()
                fill(c, paper, rgb(0.97, 0.97, 0.99))
                stroke(c, paper, rgb(0.6, 0.62, 0.7), 1.2)
            }
            fill(c, tag, rgb(1, 1, 1))
            stroke(c, tag, rgb(0.78, 0.8, 0.86), 0.9)
            label.draw(in: c, centerX: 0, baselineY: -9.2)
        }
    }

    /// 小键盘：放在地上，三排小键 + 一条空格
    static func keyboard() -> ChibiSprite {
        let w: CGFloat = 78, h: CGFloat = 22
        let base = rect(-w / 2, 0, w, h, r: 5)
        return AccessoryArt.render([base]) { c in
            fill(c, base, rgb(0.92, 0.93, 0.96))
            stroke(c, base, line(0.62, 0.64, 0.72), 1.4)
            let keyW: CGFloat = 5.6, gap: CGFloat = 1.5
            for row in 0..<3 {
                let n = 10 - row
                let rowW = CGFloat(n) * keyW + CGFloat(n - 1) * gap
                for k in 0..<n {
                    let x = -rowW / 2 + CGFloat(k) * (keyW + gap)
                    let key = rect(x, CGFloat(15 - row * 4) - 1.6, keyW, 3.4, r: 0.9)
                    fill(c, key, (row + k) % 7 == 3 ? rgb(1, 0.72, 0.8) : rgb(1, 1, 1))
                    stroke(c, key, rgb(0.7, 0.72, 0.8), 0.5)
                }
            }
            let space = rect(-15, 2.6, 30, 3.4, r: 1)
            fill(c, space, rgb(1, 1, 1))
            stroke(c, space, rgb(0.7, 0.72, 0.8), 0.5)
        }
    }

    /// 打开的书：红色封皮 + 两页，书页上几行字
    static func book() -> ChibiSprite {
        let cover = CGMutablePath()
        cover.move(to: CGPoint(x: -27, y: 3)); cover.addLine(to: CGPoint(x: 0, y: 0)); cover.addLine(to: CGPoint(x: 27, y: 3))
        cover.addLine(to: CGPoint(x: 27, y: 31)); cover.addLine(to: CGPoint(x: 0, y: 28)); cover.addLine(to: CGPoint(x: -27, y: 31))
        cover.closeSubpath()
        func page(_ s: CGFloat) -> CGPath {
            let p = CGMutablePath()
            p.move(to: CGPoint(x: 0, y: 2.5)); p.addLine(to: CGPoint(x: s * 24.5, y: 5))
            p.addLine(to: CGPoint(x: s * 24.5, y: 31)); p.addQuadCurve(to: CGPoint(x: 0, y: 29.5), control: CGPoint(x: s * 12, y: 33.5))
            p.closeSubpath()
            return p
        }
        return AccessoryArt.render([cover]) { c in
            fill(c, cover, rgb(0.86, 0.36, 0.34))
            stroke(c, cover, line(0.86, 0.36, 0.34), 1.3)
            for s in [CGFloat(-1), 1] {
                let p = page(s)
                fill(c, p, rgb(1, 0.99, 0.95))
                stroke(c, p, rgb(0.78, 0.72, 0.64), 0.8)
                let text = CGMutablePath()
                for k in 0..<4 {
                    let y = 10 + CGFloat(k) * 4.6
                    text.move(to: CGPoint(x: s * 4, y: y)); text.addLine(to: CGPoint(x: s * (k == 3 ? 13 : 20), y: y + 1))
                }
                stroke(c, text, rgb(0.72, 0.7, 0.72), 1)
            }
        }
    }
}

/// 一行字（CoreText）：量好宽度，太长就缩小字号，再长就截断加「…」
struct TextArt {
    let line: CTLine
    let width: CGFloat

    init(_ s: String, size: CGFloat, weight: NSFont.Weight, color: CGColor, maxWidth: CGFloat) {
        func make(_ str: String, _ sz: CGFloat) -> CTLine {
            let font = NSFont.systemFont(ofSize: sz, weight: weight)
            return CTLineCreateWithAttributedString(NSAttributedString(string: str, attributes: [
                .font: font, .foregroundColor: NSColor(cgColor: color) ?? .black,
            ]))
        }
        func w(_ l: CTLine) -> CGFloat { CGFloat(CTLineGetTypographicBounds(l, nil, nil, nil)) }
        var sz = size, l = make(s, sz)
        while w(l) > maxWidth && sz > size * 0.75 { sz -= 0.5; l = make(s, sz) }
        if w(l) > maxWidth {
            let ellipsis = make("…", sz)
            l = CTLineCreateTruncatedLine(l, Double(maxWidth), .middle, ellipsis) ?? l
        }
        line = l
        width = w(l)
    }

    func draw(in c: CGContext, centerX: CGFloat, baselineY: CGFloat) {
        c.saveGState()
        c.textMatrix = .identity
        c.textPosition = CGPoint(x: centerX - width / 2, y: baselineY)
        CTLineDraw(line, c)
        c.restoreGState()
    }
}

// MARK: - 拿在哪

/// 一件道具挂在身上哪儿（相对脚底，y 向上；在骨骼的 root 图层里，跟着身子一起动）
package struct PropSpot: Equatable {
    package var at: CGPoint
    /// 基础角度（弧度，逆时针为正）
    package var angle: CGFloat = 0
    /// 放在地上（不跟着身子弹：键盘）
    package var grounded = false
    package init(at: CGPoint, angle: CGFloat = 0, grounded: Bool = false) {
        self.at = at; self.angle = angle; self.grounded = grounded
    }
}

extension PetRig {
    package func propSpot(_ k: PropKind) -> PropSpot { defaultPropSpot(k) }

    /// 默认的位置：按头和身子的范围算（四副骨架各自可以改）。
    /// 扇子握在左手（脸左边），牌子举在右边（板子往外伸），文件和书捧在胸前，键盘放在脚前面的地上
    package func defaultPropSpot(_ k: PropKind) -> PropSpot {
        let head = headRect, body = hitRect
        switch k {
        case .fan: return PropSpot(at: CGPoint(x: body.minX - 13, y: head.minY + 2), angle: 0.3)
        case .sign: return PropSpot(at: CGPoint(x: body.maxX + 12, y: max(16, head.minY * 0.55)), angle: -0.06)
        case .file: return PropSpot(at: CGPoint(x: 0, y: max(14, head.minY * 0.5)))
        case .book: return PropSpot(at: CGPoint(x: 0, y: max(8, head.minY * 0.3)))
        case .keyboard: return PropSpot(at: CGPoint(x: 0, y: -14), grounded: true)
        }
    }
}

// MARK: - 图层

/// 桌宠的道具图层：一个挂在身上（跟着骨骼一起动），一个放在地上（键盘）。
/// 每帧 update：道具换了就重画，姿势不对（睡着、被拎着……）就先藏起来；扇子一直扇、牌子轻轻晃
@MainActor package final class PropLayers {
    private let held = CALayer(), ground = CALayer()
    private var current: Prop?
    private var icon: CGImage?
    private weak var rig: PetRig?

    package init() {
        for l in [held, ground] {
            l.contentsScale = AccessoryArt.scale
            l.isHidden = true
            l.shadowColor = .black
            l.shadowOpacity = StickerArt.shadowOpacity * 0.8
            l.shadowOffset = StickerArt.shadowOffset
            l.shadowRadius = StickerArt.shadowRadius
        }
    }

    /// 挂到骨骼上（换造型后要重新挂）。地上的放在 host（骨骼外面那层，不跟着身子弹），在身子前面
    package func attach(to rig: PetRig, host: CALayer) {
        self.rig = rig
        held.removeFromSuperlayer(); ground.removeFromSuperlayer()
        rig.root.addSublayer(held)
        host.addSublayer(ground)
        let p = current
        current = nil
        if let p { show(p) }
    }

    /// 正在显示的道具（自测用）
    package var shown: Prop? { held.isHidden && ground.isHidden ? nil : current }

    package func update(_ p: Prop?, mode: PetMode, t: Double) {
        guard p != nil || current != nil else { return }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        if p != current { show(p) }
        guard let p, let rig else { held.isHidden = true; ground.isHidden = true; return }
        let visible = p.kind.shown(in: mode)
        let spot = rig.propSpot(p.kind)
        let layer = spot.grounded ? ground : held
        (spot.grounded ? held : ground).isHidden = true
        layer.isHidden = !visible
        guard visible else { return }
        var angle = spot.angle
        var dy: CGFloat = 0
        switch p.kind {
        case .fan: angle += CGFloat(sin(t * 11)) * 0.3                  // 一直扇
        case .sign: angle += CGFloat(sin(t * 2.2)) * 0.05; dy = CGFloat(sin(t * 4.4)) * 1.5
        case .file, .book: dy = CGFloat(sin(t * 2.4)) * 0.8
        case .keyboard: break
        }
        layer.position = CGPoint(x: spot.at.x, y: spot.at.y + dy)
        layer.setAffineTransform(CGAffineTransform(rotationAngle: angle))
    }

    private func show(_ p: Prop?) {
        current = p
        guard let p else { held.isHidden = true; ground.isHidden = true; return }
        if case .file(_, let path) = p { icon = Self.icon(for: path) }
        let sprite = PropArt.sprite(p, icon: icon)
        for l in [held, ground] {
            l.contents = sprite.image
            l.bounds = CGRect(origin: .zero, size: sprite.rect.size)
            l.anchorPoint = CGPoint(x: -sprite.rect.minX / sprite.rect.width, y: -sprite.rect.minY / sprite.rect.height)
        }
    }

    /// 文件在访达里的图标：文件还在就用它自己的（图片会是缩略图样式），不在了就按扩展名
    static func icon(for path: String) -> CGImage? {
        let ws = NSWorkspace.shared
        let img: NSImage
        if FileManager.default.fileExists(atPath: path) {
            img = ws.icon(forFile: path)
        } else {
            let ext = (path as NSString).pathExtension
            img = ws.icon(for: UTType(filenameExtension: ext) ?? .data)
        }
        var r = CGRect(x: 0, y: 0, width: 128, height: 128)
        return img.cgImage(forProposedRect: &r, context: nil, hints: nil)
    }
}
