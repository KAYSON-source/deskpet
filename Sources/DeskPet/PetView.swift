import AppKit

/// 透明、无边框、置顶、不抢焦点的小窗口
final class PetPanel: NSPanel {
    init(size: NSSize) {
        super.init(contentRect: NSRect(origin: .zero, size: size),
                   styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        isMovable = false
    }
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

/// 对话气泡（到时间由控制器的 tick 隐藏）
@MainActor final class Bubble {
    let container = CALayer()
    private let shape = CAShapeLayer()
    private let text = CATextLayer()
    private var hideAt = 0.0

    init() {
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

    func show(_ s: String, anchorX: CGFloat, bottomY: CGFloat, until: Double,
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

    func hide() { container.opacity = 0 }

    func tick(_ t: Double) {
        if container.opacity > 0 && t > hideAt { container.opacity = 0 }
    }
}

/// 桌宠窗口的内容：脚下影子 + 骨骼 + 特效 + 气泡；同时接收鼠标和拖进来的文件
@MainActor final class PetView: NSView {
    weak var controller: PetController?
    let rigHost = CALayer()
    let fx = CALayer()
    let bubble = Bubble()
    private let groundShadow = CAGradientLayer()

    override init(frame f: NSRect) {
        super.init(frame: f)
        wantsLayer = true
        let L = layer!
        L.backgroundColor = .clear

        groundShadow.type = .radial
        groundShadow.colors = [CGColor(gray: 0, alpha: 0.22), CGColor(gray: 0, alpha: 0)]
        groundShadow.startPoint = CGPoint(x: 0.5, y: 0.5)
        groundShadow.endPoint = CGPoint(x: 1, y: 1)
        groundShadow.bounds = CGRect(x: 0, y: 0, width: 84, height: 16)
        groundShadow.position = CGPoint(x: K.winW / 2, y: K.feetY)

        rigHost.bounds = .zero
        rigHost.position = CGPoint(x: K.winW / 2, y: K.feetY)
        fx.frame = bounds

        L.addSublayer(groundShadow)
        L.addSublayer(rigHost)
        L.addSublayer(fx)
        L.addSublayer(bubble.container)
        registerForDraggedTypes([.fileURL])
    }

    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    func updateShadow(visible: Bool, scale: CGFloat) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        groundShadow.opacity = visible ? 1 : 0
        groundShadow.setAffineTransform(CGAffineTransform(scaleX: scale, y: 1))
        CATransaction.commit()
    }

    /// 飘起来再消失的小 emoji（爱心、zzz、碎屑……）
    func spawnParticle(_ img: CGImage, at p: CGPoint, size: CGFloat, rise: CGFloat, dx: CGFloat, duration: Double, delay: Double) {
        let l = CALayer()
        l.contents = img
        l.contentsGravity = .resizeAspect
        l.bounds = CGRect(x: 0, y: 0, width: size, height: size)
        l.position = p
        l.opacity = 0
        fx.addSublayer(l)

        let move = CABasicAnimation(keyPath: "position")
        move.fromValue = NSValue(point: p)
        move.toValue = NSValue(point: CGPoint(x: p.x + dx, y: p.y + rise))
        let fade = CAKeyframeAnimation(keyPath: "opacity")
        fade.values = [0, 1, 1, 0]
        fade.keyTimes = [0, 0.15, 0.6, 1]
        let g = CAAnimationGroup()
        g.animations = [move, fade]
        g.duration = duration
        g.beginTime = CACurrentMediaTime() + delay
        g.fillMode = .both
        g.isRemovedOnCompletion = false
        g.timingFunction = CAMediaTimingFunction(name: .easeOut)

        CATransaction.begin()
        CATransaction.setCompletionBlock { MainActor.assumeIsolated { l.removeFromSuperlayer() } }
        l.add(g, forKey: "float")
        CATransaction.commit()
    }

    // MARK: 鼠标：拖拽 / 戳 / 右键菜单

    override func mouseDown(with event: NSEvent) { controller?.beginDrag() }
    override func mouseDragged(with event: NSEvent) { controller?.dragMoved() }
    override func mouseUp(with event: NSEvent) { controller?.endDrag() }
    override func rightMouseDown(with event: NSEvent) {
        if let m = controller?.menuProvider?() { NSMenu.popUpContextMenu(m, with: event, for: self) }
    }

    // MARK: 把文件拖给桌宠 = 喂它吃掉（移到废纸篓）

    private func op(_ s: NSDraggingInfo) -> NSDragOperation {
        let mask = s.draggingSourceOperationMask
        for o in [NSDragOperation.delete, .move, .generic, .copy] where mask.contains(o) { return o }
        return []
    }
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        controller?.fileHover(true)
        return op(sender)
    }
    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation { op(sender) }
    override func draggingExited(_ sender: NSDraggingInfo?) { controller?.fileHover(false) }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let urls = sender.draggingPasteboard.readObjects(forClasses: [NSURL.self],
                                                         options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? []
        controller?.eatFiles(urls)
        return !urls.isEmpty
    }
}
