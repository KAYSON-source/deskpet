import AppKit
import PetCore
import PetRender

/// 一个食物：独立的小透明窗口，会掉到地上，可以用鼠标拖去喂桌宠
@MainActor final class FoodItem {
    let panel: PetPanel
    let view: FoodView
    var pos: CGPoint            // 底部中心（屏幕坐标）
    var vy: CGFloat = 0
    var onGround = false
    var held = false

    init(image: CGImage, at p: CGPoint, stage: Stage) {
        pos = p
        panel = PetPanel(size: NSSize(width: 56, height: 56))
        view = FoodView(image: image)
        panel.contentView = view
        view.item = self
        view.stage = stage
        applyPosition()
        if PetStore.offscreenTest { panel.alphaValue = 0; panel.ignoresMouseEvents = true }
        panel.orderFrontRegardless()
    }

    func applyPosition() { panel.setFrameOrigin(NSPoint(x: pos.x - 28, y: pos.y - 4)) }
    func remove() { panel.orderOut(nil) }
}

@MainActor final class FoodView: NSView {
    weak var item: FoodItem?
    weak var stage: Stage?
    private var grab = CGVector.zero

    init(image: CGImage) {
        super.init(frame: NSRect(x: 0, y: 0, width: 56, height: 56))
        wantsLayer = true
        let l = CALayer()
        l.contents = image
        l.contentsGravity = .resizeAspect
        l.frame = CGRect(x: 6, y: 4, width: 44, height: 44)
        layer?.addSublayer(l)
    }

    required init?(coder: NSCoder) { fatalError() }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        guard let it = item else { return }
        let m = NSEvent.mouseLocation
        grab = CGVector(dx: it.pos.x - m.x, dy: it.pos.y - m.y)
        it.held = true
        it.onGround = false
    }

    override func mouseDragged(with event: NSEvent) {
        guard let it = item else { return }
        let m = NSEvent.mouseLocation
        it.pos = CGPoint(x: m.x + grab.dx, y: m.y + grab.dy)
        it.applyPosition()
    }

    override func mouseUp(with event: NSEvent) {
        guard let it = item else { return }
        it.held = false
        it.vy = 0
        stage?.foodReleased(it)
    }
}
