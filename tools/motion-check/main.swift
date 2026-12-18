import AppKit
import ImageIO
import PetCore
import PetStage
import PetRender
import PetStudio

// 使用真实骨架和 PetBody。轨迹只传给模型，不发送系统事件。
precondition(PetStore.isTestCopy)
let dest = URL(fileURLWithPath: CommandLine.arguments[1])
let photo = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
let area = CGRect(x: 0, y: 0, width: 1400, height: 900)
let shape = CGRect(x: -65, y: 0, width: 130, height: 185)
let dt = 0.01

func label(_ c: CGContext, _ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat) {
    let attrs: [NSAttributedString.Key: Any] = [
        .font: NSFont.systemFont(ofSize: size, weight: .semibold),
        .foregroundColor: NSColor(srgbRed: 0.15, green: 0.24, blue: 0.36, alpha: 1)
    ]
    c.textPosition = CGPoint(x: x, y: y)
    CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: attrs)), c)
}

for (index, key) in ["walk", "look", "drag"].enumerated() {
    let body = PetBody()
    body.place(at: CGPoint(x: 700, y: 0))
    var assets = photo
    assets.isDango = index != 1
    let rig = RigFactory.make(PetStyle.hoodie, assets)
    let host = CALayer()
    host.bounds = CGRect(x: 0, y: 0, width: 420, height: 410)
    host.addSublayer(rig.root)
    let count = 80
    #if MOTION_V2
    var gaze = PointerLook()
    let old = URL(fileURLWithPath: CommandLine.arguments[2])
    let file = dest.appendingPathComponent(key + ".gif")
    let gif = CGImageDestinationCreateWithURL(file as CFURL, "com.compuserve.gif" as CFString, count, nil)!
    CGImageDestinationSetProperties(gif, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
    #endif
    var mode: PetMode = index == 0 ? .walking : .idle
    var since = 0.0
    if index == 2 { body.beginDrag(mouse: CGPoint(x: 700, y: 105), now: 0) }
    for tick in 0..<(count * 4) {
        let t = Double(tick) * dt
        let cursor = CGPoint(x: 700 + 142 * sin(t * 2.4), y: 137 + 112 * sin(t * 3.1))
        if index == 2 {
            if tick < 176 {
                mode = .dragging
                let lift = min(1, t / 0.55)
                let p = CGPoint(x: 700 + 96 * sin(t * 7.1) * sin(t * .pi / 1.76),
                                y: 105 + 167 * lift * (2 - lift))
                body.dragMoved(mouse: p, now: t)
            } else if tick == 176 {
                _ = body.release(mouse: CGPoint(x: 700, y: 272), now: t, area: area, shape: shape) { _ in false }
                mode = .falling
                since = t
            }
        }
        let events = body.step(dt: dt, now: t, mode: mode, goal: .wander(1150), walkSpeed: 74, area: area, shape: shape)
        if events.contains(where: { if case .landed(_, true) = $0 { return true }; return false }) {
            mode = .idle
            since = t
        }
        var s = RigState(mode: mode, t: t, modeTime: t - since, facing: body.facing, walkPhase: body.walkPhase,
                         squash: body.squash, swing: body.swing)
        #if MOTION_V2
        if index == 1 {
            s.look = gaze.sample(dx: cursor.x - 700, dy: cursor.y - 104, dt: dt, enabled: true)
        }
        #endif
        rig.update(s)
        if tick % 4 != 0 { continue }
        let frame = tick / 4
        let x = body.feet.x - 700 + (index == 0 ? 90 : 210)
        rig.root.position = CGPoint(x: x, y: body.feet.y + 26)
        let picture = Bitmap.render(420, 410) { c in
            c.setFillColor(CGColor(red: 0.94, green: 0.96, blue: 0.99, alpha: 1))
            c.fill(host.bounds)
            c.setFillColor(CGColor(red: 0.77, green: 0.84, blue: 0.92, alpha: 1))
            c.fill(CGRect(x: 14, y: 22, width: 392, height: 1))
            let radius = 38 - body.feet.y / 9
            c.fillEllipse(in: CGRect(x: x - radius, y: 18, width: radius * 2, height: 9))
            host.render(in: c)
            if index == 1 {
                c.setFillColor(CGColor(red: 0.21, green: 0.44, blue: 0.81, alpha: 1))
                c.fillEllipse(in: CGRect(x: cursor.x - 497, y: cursor.y + 19, width: 14, height: 14))
            }
        }
        let name = "\(key)-\(frame).png"
        #if MOTION_V2
        try autoreleasepool {
            guard let previous = Bitmap.loadCG(old.appendingPathComponent(name)) else { throw CocoaError(.fileReadUnknown) }
            let height = [236, 302, 410][index]
            let out = Bitmap.render(844, height + 52) { c in
                c.setFillColor(CGColor(red: 1, green: 0.98, blue: 0.94, alpha: 1))
                c.fill(CGRect(x: 0, y: 0, width: 844, height: height + 52))
                c.saveGState()
                c.clip(to: CGRect(x: 0, y: 0, width: 844, height: height))
                c.draw(previous, in: host.bounds)
                c.draw(picture, in: host.bounds.offsetBy(dx: 424, dy: 0))
                c.restoreGState()
                label(c, "原版  ·  409", 24, CGFloat(height + 19), 18)
                label(c, "新版  ·  Tufty", 448, CGFloat(height + 19), 18)
                label(c, ["走路与重心", "视线跟随蓝点", "拖拽与落地"][index], 688, CGFloat(height + 19), 16)
            }
            CGImageDestinationAddImage(gif, out, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFDelayTime: 0.04]] as CFDictionary)
            if frame == [8, 12, 16][index] { precondition(Bitmap.writePNG(out, to: dest.appendingPathComponent(key + ".png"))) }
        }
        #else
        precondition(Bitmap.writePNG(picture, to: dest.appendingPathComponent(name)))
        #endif
    }
    #if MOTION_V2
    precondition(CGImageDestinationFinalize(gif))
    let src = CGImageSourceCreateWithURL(file as CFURL, nil)!
    precondition(CGImageSourceGetCount(src) == count)
    for i in 0..<count { autoreleasepool { precondition(CGImageSourceCreateImageAtIndex(src, i, nil) != nil) } }
    #endif
}
