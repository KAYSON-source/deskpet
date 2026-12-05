import AppKit

/// 气泡的样子（App 按用户选的界面风格设置，见 `Bubble.style`）。
///
/// 气泡一直是浅色纸面，不跟深色模式变：桌宠贴纸本身是白边的，浅色气泡和它是一套；
/// 深色壁纸上浅色气泡也最显眼（比较过深色气泡，在黑色壁纸上轮廓看不清、几种风格也分不出来）
package struct BubbleStyle: Sendable, Equatable {
    /// 底色、文字、描边（sRGB 十六进制）
    package var fill: UInt32
    package var ink: UInt32
    package var edge: UInt32
    package var cornerRadius: CGFloat
    package var rounded: Bool
    /// 中文用的字体（PostScript 名，比如圆体）；nil 或者没装 = 苹方
    package var cjkFont: String?

    package init(fill: UInt32, ink: UInt32, edge: UInt32, cornerRadius: CGFloat, rounded: Bool, cjkFont: String? = nil) {
        self.fill = fill; self.ink = ink; self.edge = edge
        self.cornerRadius = cornerRadius; self.rounded = rounded; self.cjkFont = cjkFont
    }

    /// 没设置风格时：白底深灰字，没有描边
    package static let plain = BubbleStyle(fill: 0xFFFFFF, ink: 0x262626, edge: 0xFFFFFF, cornerRadius: 12, rounded: false)
}

/// 对话气泡（到时间由控制器的 tick 隐藏）
@MainActor package final class Bubble {
    /// 所有气泡共用的样子。改了以后，下一句话就用新样子
    package static var style = BubbleStyle.plain

    package let container = CALayer()
    private let shape = CAShapeLayer()
    private let text = CATextLayer()
    private var hideAt = 0.0

    package init() {
        container.opacity = 0
        container.shadowColor = CGColor(gray: 0, alpha: 1)
        container.shadowOpacity = 0.18
        container.shadowRadius = 4
        container.shadowOffset = CGSize(width: 0, height: -1)
        shape.lineWidth = 1
        shape.lineJoin = .round
        text.contentsScale = 2
        text.isWrapped = true
        text.alignmentMode = .center
        container.addSublayer(shape)
        container.addSublayer(text)
    }

    package func show(_ s: String, anchorX: CGFloat, bottomY: CGFloat, until: Double,
              visMin: CGFloat = 0, visMax: CGFloat = K.winW, maxY: CGFloat = K.winH) {
        let st = Bubble.style
        var font = NSFont.systemFont(ofSize: 13, weight: .medium)
        var desc = font.fontDescriptor
        if st.rounded, let d = desc.withDesign(.rounded) { desc = d }
        if let name = st.cjkFont, NSFont(name: name, size: 13) != nil {
            desc = desc.addingAttributes([.cascadeList: [NSFontDescriptor(name: name, size: 13)]])
        }
        font = NSFont(descriptor: desc, size: 13) ?? font
        let attr = NSAttributedString(string: s, attributes: [
            .font: font, .foregroundColor: Bubble.color(st.ink, 1)
        ])
        let br = attr.boundingRect(with: NSSize(width: 176, height: 300), options: [.usesLineFragmentOrigin, .usesFontLeading])
        let tw = ceil(br.width) + 4, th = ceil(br.height) + 2
        let w = tw + 22, h = th + 14, tail: CGFloat = 7
        let x = max(visMin + 2, min(visMax - w - 2, anchorX - w / 2))
        let y = min(bottomY + 4, maxY - h - tail - 2)

        CATransaction.begin()
        CATransaction.setDisableActions(true)
        container.frame = CGRect(x: x, y: y, width: w, height: h + tail)
        shape.path = Bubble.outline(width: w, height: h, tail: tail, radius: st.cornerRadius, tailX: anchorX - x)
        shape.fillColor = Bubble.color(st.fill, 0.97)
        shape.strokeColor = Bubble.color(st.edge, 0.55)
        text.string = attr
        text.frame = CGRect(x: 11, y: tail + 7, width: tw, height: th)
        CATransaction.commit()
        container.opacity = 1
        hideAt = until
    }

    package func hide() { container.opacity = 0 }

    /// 气泡外框：圆角矩形 + 下面的小尖角，一笔画完（描边时尖角和矩形之间不会多出一条线）
    nonisolated package static func outline(width w: CGFloat, height h: CGFloat, tail: CGFloat, radius: CGFloat, tailX: CGFloat) -> CGPath {
        let r = min(radius, h / 2, w / 2)
        let half: CGFloat = 7
        // 尖角不能压到圆角上；气泡太窄放不下时就放正中间
        let lo = r + half + 1, hi = w - r - half - 1
        let tx = lo <= hi ? min(max(tailX, lo), hi) : w / 2
        let top = tail + h
        let p = CGMutablePath()
        p.move(to: CGPoint(x: tx + half, y: tail))
        p.addArc(tangent1End: CGPoint(x: w, y: tail), tangent2End: CGPoint(x: w, y: top), radius: r)
        p.addArc(tangent1End: CGPoint(x: w, y: top), tangent2End: CGPoint(x: 0, y: top), radius: r)
        p.addArc(tangent1End: CGPoint(x: 0, y: top), tangent2End: CGPoint(x: 0, y: tail), radius: r)
        p.addArc(tangent1End: CGPoint(x: 0, y: tail), tangent2End: CGPoint(x: w, y: tail), radius: r)
        p.addLine(to: CGPoint(x: tx - half, y: tail))
        p.addLine(to: CGPoint(x: tx, y: 0.5))
        p.closeSubpath()
        return p
    }

    private static func color(_ hex: UInt32, _ a: CGFloat) -> CGColor {
        CGColor(srgbRed: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
                blue: CGFloat(hex & 0xFF) / 255, alpha: a)
    }

    package func tick(_ t: Double) {
        if container.opacity > 0 && t > hideAt { container.opacity = 0 }
    }
}
