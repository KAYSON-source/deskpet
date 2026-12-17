import AppKit
import PetCore
import PetRender

/// 透明、无边框、置顶、不抢焦点的小窗口（跟班的窗口在它基础上改成点不到）
class PetPanel: NSPanel {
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
        rigHost.bounds = .zero
        layoutPet(scale: 1)

        L.addSublayer(groundShadow)
        L.addSublayer(rigHost)
        L.addSublayer(fx)
        L.addSublayer(bubble.container)
        registerForDraggedTypes([.fileURL])
    }

    required init?(coder: NSCoder) { fatalError() }

    /// 按桌宠大小摆好影子和骨骼（窗口大小由控制器先改好）。骨骼整体缩放，原点（脚底中心）不动
    func layoutPet(scale s: CGFloat) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        let feet = CGPoint(x: bounds.width / 2, y: K.feetY)
        groundShadow.bounds = CGRect(x: 0, y: 0, width: 84 * s, height: 16 * s)
        groundShadow.position = feet
        rigHost.position = feet
        rigHost.setAffineTransform(CGAffineTransform(scaleX: s, y: s))
        fx.frame = bounds
        CATransaction.commit()
    }

    override var isFlipped: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    private var lastShadow: (visible: Bool, scale: CGFloat)?
    func updateShadow(visible: Bool, scale: CGFloat) {
        if let lastShadow, lastShadow.visible == visible && (!visible || lastShadow.scale == scale) { return }
        lastShadow = (visible, scale)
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

    override func mouseDown(with event: NSEvent) {
        // 双击：打开聊天框（第二下不再算拖 / 戳）
        if event.clickCount >= 2, controller?.doubleClicked() == true { return }
        controller?.beginDrag()
    }
    override func mouseDragged(with event: NSEvent) { controller?.dragMoved() }
    override func mouseUp(with event: NSEvent) { controller?.endDrag() }
    override func rightMouseDown(with event: NSEvent) {
        if let m = controller?.contextMenu() { NSMenu.popUpContextMenu(m, with: event, for: self) }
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
