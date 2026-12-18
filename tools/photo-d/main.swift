import AppKit
import PetCore
import PetRender
import PetStudio

// 同一原图只抠一次，所有款式共享同一组素材、画布和脚底基线。
let assets = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
let dest = URL(fileURLWithPath: CommandLine.arguments[1])
for style in [PetStyle.hoodie, .suit, .uniform, .cat, .mochi, .paper] {
    let rig = RigFactory.make(style, assets)
    let host = CALayer()
    host.bounds = CGRect(x: 0, y: 0, width: 260, height: 260)
    rig.root.position = CGPoint(x: 130, y: 24)
    host.addSublayer(rig.root)
    for mode in [PetMode.idle, .eating, .happy] {
        rig.update(RigState(mode: mode, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 0, squash: 1, swing: 0))
        let im = Bitmap.render(780, 780) { c in
            c.scaleBy(x: 3, y: 3)
            host.render(in: c)
        }
        let suffix = mode == .idle ? "" : "-\(mode)"
        precondition(Bitmap.writePNG(im, to: dest.appendingPathComponent(style.rawValue + suffix + ".png")))
    }
}
