import AppKit
import PetCore
import PetRender
import PetStudio

/// 读取 photo-stress 的合成样本，按固定足底和时间检查动作是否越出画布。
@main struct FrameCheck {
    @MainActor static func main() throws {
        precondition(PetStore.isTestCopy && CommandLine.arguments.count == 2)
        let folder = URL(fileURLWithPath: CommandLine.arguments[1])
        let frame = CGRect(x: 0, y: 0, width: 260, height: 260)
        var count = 0
        for i in 0...9 {
            let url = i == 9 ? URL(fileURLWithPath: "docs/qa/photo-a/source.png")
                             : folder.appendingPathComponent("input-\(i).png")
            let assets = try Matting.process(url: url)
            for style in [PetStyle.hoodie, .suit, .uniform, .cat, .mochi, .paper] {
                let rig = RigFactory.make(style, assets)
                let host = CALayer()
                host.bounds = frame
                rig.root.position = CGPoint(x: 130, y: 24)
                host.addSublayer(rig.root)
                for mode in [PetMode.idle, .eating, .happy] {
                    rig.update(RigState(mode: mode, t: 0.45, modeTime: 0.1, facing: 1,
                                        walkPhase: 0, squash: 1, swing: 0))
                    let im = Bitmap.render(780, 780) { c in
                        c.scaleBy(x: 3, y: 3)
                        host.render(in: c)
                    }
                    let ctx = Bitmap.context(780, 780)
                    ctx.draw(im, in: CGRect(x: 0, y: 0, width: 780, height: 780))
                    defer { withExtendedLifetime(ctx) {} }
                    let bytes = ctx.data!.assumingMemoryBound(to: UInt8.self)
                    var ink = 0
                    for y in 0..<780 {
                        for x in 0..<780 where bytes[y * ctx.bytesPerRow + x * 4 + 3] > 12 {
                            precondition(x > 0 && x < 779 && y > 0 && y < 779, "edge: \(i) \(style) \(mode)")
                            ink += 1
                        }
                    }
                    precondition(ink > 0)
                    count += 1
                }
            }
        }
        print("Nonempty frames clear of canvas edges: \(count)")
    }
}
