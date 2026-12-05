import Foundation
import PetCore

/// 照片头现在该是什么表情：眼睛（睁 / 半闭 / 闭）× 嘴（闭 / 微张 / 张大）。
/// 只看 RigState，不存状态：同一时刻同一状态永远是同一个表情（截图、测试都稳定）
package enum Expression {
    package typealias Eyes = FaceFrames.Eyes
    package typealias Mouth = FaceFrames.Mouth

    package static func pick(_ s: RigState) -> (Eyes, Mouth) {
        var eyes = blink(s.t + s.blinkSeed)
        var mouth = Mouth.closed
        switch s.mode {
        case .sleeping:
            return (.closed, .closed)
        case .eating:
            // 和 Q版小人低头嚼的节奏对上：抬头时张嘴，低头时咬下去
            mouth = abs(sin(s.modeTime * 13)) < 0.5 ? .small : .closed
        case .happy:
            mouth = .big
        case .excited:
            mouth = .small
        case .dragging, .falling:
            // 被拎起来先「啊！」一声，之后半张着嘴
            mouth = s.mode == .dragging && s.modeTime > 0.9 ? .small : .big
            eyes = .open
        case .stretching:
            // 伸懒腰顺便打个哈欠：伸到最开时闭眼张大嘴
            let k = s.stretchAmount
            if k > 0.6 { return (.closed, .big) }
            if k > 0.25 { return (.half, .small) }
        case .rolling:
            return (.closed, .small)
        default:
            break
        }
        if s.talking && mouth == .closed { mouth = talk(s.t) }
        return (eyes, mouth)
    }

    /// 眨眼：大约每 3.6 秒一次，每次时间随机错开，偶尔连眨两下。一次 0.2 秒：半闭 → 闭 → 半闭
    package static func blink(_ t: Double) -> Eyes {
        let period = 3.6
        let i = (t / period).rounded(.down)
        let start = i * period + hash(i) * (period - 0.8)
        var d = t - start
        if hash(i + 0.5) < 0.22 && d > 0.36 { d -= 0.36 }
        guard d >= 0 && d <= 0.2 else { return .open }
        return d < 0.05 || d > 0.15 ? .half : .closed
    }

    /// 说话：嘴一张一合，两个频率叠起来不那么机械
    static func talk(_ t: Double) -> Mouth {
        sin(t * 19) + 0.6 * sin(t * 31 + 1) > 0.35 ? .small : .closed
    }

    /// 0…1 的伪随机数（同一个输入永远一样）
    static func hash(_ x: Double) -> Double {
        let v = sin(x * 12.9898 + 4.1414) * 43758.5453
        return v - v.rounded(.down)
    }
}
