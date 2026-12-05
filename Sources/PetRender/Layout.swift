import QuartzCore
import PetCore

/// 全局尺寸常量（单位：点）
package enum K {
    /// 桌宠窗口大小。窗口跟着桌宠移动，只比桌宠本身大一圈（留给气泡和特效）
    package static let winW: CGFloat = 320
    package static let winH: CGFloat = 300
    /// 脚底距离窗口底边的距离
    package static let feetY: CGFloat = 14
}

/// 每帧传给骨骼（rig）的状态
package struct RigState {
    package var mode: PetMode
    package var t: Double           // 全局时间
    package var modeTime: Double    // 进入当前状态后的时间
    package var facing: CGFloat     // 1 向右，-1 向左
    package var walkPhase: Double
    package var squash: CGFloat     // 1 = 正常，<1 = 被压扁
    package var swing: CGFloat      // 被拖拽时的左右甩动 -1...1
    package var reveal: CGFloat     // 躲边时探出来的程度 0...1

    package init(mode: PetMode, t: Double, modeTime: Double, facing: CGFloat, walkPhase: Double,
                 squash: CGFloat, swing: CGFloat, reveal: CGFloat = 0) {
        self.mode = mode; self.t = t; self.modeTime = modeTime; self.facing = facing
        self.walkPhase = walkPhase; self.squash = squash; self.swing = swing; self.reveal = reveal
    }
}

/// 桌宠的"骨骼"：每副骨架（`BodySkeleton`）一个实现。坐标原点 = 脚底中心，y 向上
@MainActor package protocol PetRig: AnyObject {
    var root: CALayer { get }
    /// 身体可点击区域（相对脚底）
    var hitRect: CGRect { get }
    /// 头部区域（相对脚底），用来判断"摸头"
    var headRect: CGRect { get }
    func setAssets(_ a: PetAssets)
    func update(_ s: RigState)
}

@MainActor package enum RigFactory {
    package static func make(_ style: PetStyle, _ assets: PetAssets) -> PetRig {
        let t = style.template
        switch t.skeleton {
        case .biped: return ChibiRig(assets: assets, template: t)
        case .cat: return CatRig(assets: assets, template: t)
        case .blob: return MochiRig(assets: assets, template: t)
        case .paper: return PaperRig(assets: assets)
        }
    }
}
