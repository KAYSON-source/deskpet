import AppKit
import ImageIO
import PetCore
import PetStage
import PetRender
import PetStudio

// 使用真实骨架和 PetBrain。轨迹只传给模型，不发送系统事件。
precondition(PetStore.isTestCopy)
let dest = URL(fileURLWithPath: CommandLine.arguments[1])
let photo = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
func label(_ c: CGContext, _ text: String, _ x: CGFloat, _ y: CGFloat, _ size: CGFloat) {
    let attrs: [NSAttributedString.Key: Any] = [
        .font: NSFont.systemFont(ofSize: size, weight: .semibold),
        .foregroundColor: NSColor(srgbRed: 0.15, green: 0.24, blue: 0.36, alpha: 1)
    ]
    c.textPosition = CGPoint(x: x, y: y)
    CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: attrs)), c)
}

if CommandLine.arguments.contains("--joins") { checkJoins(photo); exit(0) }
measure()
let sequence = choices(.lively, seed: 1, seconds: 17)
precondition(sequence.count >= 3 && sequence[0] == .walking && sequence[1] == .walking)
for (index, key) in ["idle", "rise", "repeat"].enumerated() {
    var assets = photo
    assets.isDango = index != 1
    let rig = RigFactory.make(PetStyle.hoodie, assets)
    let host = CALayer()
    host.bounds = CGRect(x: 0, y: 0, width: 420, height: 410)
    host.addSublayer(rig.root)
    let count = 120
    #if QUIET_NEW
    let old = URL(fileURLWithPath: CommandLine.arguments[2])
    let file = dest.appendingPathComponent(key + ".gif")
    let gif = CGImageDestinationCreateWithURL(file as CFURL, "com.compuserve.gif" as CFString, count, nil)!
    CGImageDestinationSetProperties(gif, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
    #endif
    for frame in 0..<count {
        let t = Double(frame) * 0.04
        let segment = frame / 40
        let local = Double(frame % 40) * 0.04
        let mode: PetMode
        let age: Double
        var clock = t
        var x: CGFloat = 210
        if index == 0 {
            mode = .idle
            age = t + 0.6
            clock = t + 7
        } else if index == 1 {
            let cues: [(Double, PetMode)] = [(0, .walking), (0.92, .idle), (1.36, .sitting),
                (2.32, .idle), (2.96, .sleeping), (3.96, .idle)]
            let cue = cues.last { $0.0 <= t }!
            mode = cue.1
            age = t - cue.0
            x = 157 + min(t, 0.92) * 95
        } else {
            // 压缩选择间隔，只回放每次选择的一秒及到达后的停顿。
            mode = local < 1 ? sequence[segment] : .idle
            age = local < 1 ? local : local - 1
            if sequence[segment] == .walking {
                x += (min(1,local) - 0.5) * 92 * (segment == 1 ? -1 : 1)
            } else { x -= 46 }
        }
        let facing: CGFloat = index == 2 && segment == 1 ? -1 : 1
        rig.update(RigState(mode: mode, t: clock, modeTime: age, facing: facing,
                            walkPhase: age * 6.8, squash: 1, swing: 0))
        rig.root.position = CGPoint(x: x, y: 26)
        let picture = Bitmap.render(420, 410) { c in
            c.setFillColor(CGColor(red: 0.94, green: 0.96, blue: 0.99, alpha: 1))
            c.fill(host.bounds)
            c.setFillColor(CGColor(red: 0.77, green: 0.84, blue: 0.92, alpha: 1))
            c.fill(CGRect(x: 14, y: 22, width: 392, height: 1))
            let radius: CGFloat = 38
            c.fillEllipse(in: CGRect(x: x - radius, y: 18, width: radius * 2, height: 9))
            host.render(in: c)
            if index == 2 {
                let action = sequence[segment] == .walking ? "散步" : "停留"
                label(c, "第 \(segment + 1) 次  ·  " + action, 16, 222, 15)
            }
        }
        let name = "\(key)-\(frame).png"
        #if QUIET_NEW
        try autoreleasepool {
            guard let previous = Bitmap.loadCG(old.appendingPathComponent(name)) else { throw CocoaError(.fileReadUnknown) }
            let height = 250
            let out = Bitmap.render(844, height + 52) { c in
                c.setFillColor(CGColor(red: 1, green: 0.98, blue: 0.94, alpha: 1))
                c.fill(CGRect(x: 0, y: 0, width: 844, height: height + 52))
                c.saveGState()
                c.clip(to: CGRect(x: 0, y: 0, width: 844, height: height))
                c.draw(previous, in: host.bounds)
                c.draw(picture, in: host.bounds.offsetBy(dx: 424, dy: 0))
                c.restoreGState()
                label(c, "原版  ·  412", 24, CGFloat(height + 19), 18)
                label(c, "新版  ·  Tufty", 448, CGFloat(height + 19), 18)
                label(c, ["待机 · 轻舒展", "停步 · 起身 · 醒来", "自主选择回放"][index], 688, CGFloat(height + 19), 16)
            }
            CGImageDestinationAddImage(gif, out, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFDelayTime: 0.04]] as CFDictionary)
            if frame == [55, 59, 96][index] { precondition(Bitmap.writePNG(out, to: dest.appendingPathComponent(key + ".png"))) }
        }
        #else
        precondition(Bitmap.writePNG(picture, to: dest.appendingPathComponent(name)))
        #endif
    }
    #if QUIET_NEW
    precondition(CGImageDestinationFinalize(gif))
    let src = CGImageSourceCreateWithURL(file as CFURL, nil)!
    precondition(CGImageSourceGetCount(src) == count)
    for i in 0..<count { autoreleasepool { precondition(CGImageSourceCreateImageAtIndex(src, i, nil) != nil) } }
    #endif
}
