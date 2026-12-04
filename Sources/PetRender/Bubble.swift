import AppKit

/// 对话气泡（到时间由控制器的 tick 隐藏）
@MainActor package final class Bubble {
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
        shape.fillColor = CGColor(gray: 1, alpha: 0.97)
        text.contentsScale = 2
        text.isWrapped = true
        text.alignmentMode = .center
        container.addSublayer(shape)
        container.addSublayer(text)
    }

    package func show(_ s: String, anchorX: CGFloat, bottomY: CGFloat, until: Double,
              visMin: CGFloat = 0, visMax: CGFloat = K.winW) {
        let font = NSFont.systemFont(ofSize: 13, weight: .medium)
        let attr = NSAttributedString(string: s, attributes: [
            .font: font, .foregroundColor: NSColor(calibratedWhite: 0.15, alpha: 1)
        ])
        let br = attr.boundingRect(with: NSSize(width: 176, height: 300), options: [.usesLineFragmentOrigin, .usesFontLeading])
        let tw = ceil(br.width) + 4, th = ceil(br.height) + 2
        let w = tw + 22, h = th + 14, tail: CGFloat = 7
        let x = max(visMin + 2, min(visMax - w - 2, anchorX - w / 2))
        let y = min(bottomY + 4, K.winH - h - tail - 2)

        CATransaction.begin()
        CATransaction.setDisableActions(true)
        container.frame = CGRect(x: x, y: y, width: w, height: h + tail)
        let path = CGMutablePath()
        path.addRoundedRect(in: CGRect(x: 0, y: tail, width: w, height: h), cornerWidth: 12, cornerHeight: 12)
        let tx = min(max(anchorX - x, 16), w - 16)
        path.move(to: CGPoint(x: tx - 7, y: tail + 1))
        path.addLine(to: CGPoint(x: tx, y: 0))
        path.addLine(to: CGPoint(x: tx + 7, y: tail + 1))
        path.closeSubpath()
        shape.path = path
        text.string = attr
        text.frame = CGRect(x: 11, y: tail + 7, width: tw, height: th)
        CATransaction.commit()
        container.opacity = 1
        hideAt = until
    }

    package func hide() { container.opacity = 0 }

    package func tick(_ t: Double) {
        if container.opacity > 0 && t > hideAt { container.opacity = 0 }
    }
}
