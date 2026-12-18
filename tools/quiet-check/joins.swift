import AppKit
import PetCore
import PetRender
import PetStudio

// 比较状态切换前后的根图层。以脚底和头顶附近的三个点测量瞬移，不含表情贴图。
@MainActor
func checkJoins(_ assets: PetAssets) {
    let probes = [CGPoint.zero, CGPoint(x: -50, y: 145), CGPoint(x: 50, y: 145)]
    for builtin in [false, true] {
        var source = assets
        source.isDango = builtin
        for style in BodyCatalog.all.map(\.id) {
            let rig = RigFactory.make(style, source)
            for mode: PetMode in [.walking, .sitting, .sleeping, .lying] {
                for v in 0...1 {
                    var state = RigState(mode: mode, t: 4, modeTime: 1, facing: 1, walkPhase: 1.5,
                                         squash: 1, swing: 0, variant: v)
                    rig.update(state)
                    let before = rig.root.affineTransform()
                    state.mode = .idle
                    state.modeTime = 0
                    rig.update(state)
                    let after = rig.root.affineTransform()
                    let delta = probes.map { point in
                        let a = point.applying(before), b = point.applying(after)
                        return hypot(a.x - b.x, a.y - b.y)
                    }.max()!
                    print("\(builtin),\(style.rawValue),\(mode),\(v),\(delta)")
                }
            }
        }
    }
}
