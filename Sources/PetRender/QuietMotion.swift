import CoreGraphics
import Foundation
import PetCore

extension RigState {
    /// 不随发呆计时重启。沿用每只宠物的眨眼偏移，不消耗行为随机数。
    var quietGesture: (turn: CGFloat, lift: CGFloat) {
        guard mode == .idle, !hungry, !awaitingFood, !talking, holding == nil else { return (0, 0) }
        let phase = (max(t, modeTime) + blinkSeed).truncatingRemainder(dividingBy: 25)
        let focus = max(0, 1 - hypot(look.x, look.y) * 2)
        let strength = focus * ease(0.55)
        guard strength > 0 else { return (0, 0) }
        func pulse(_ center: Double, _ radius: Double) -> CGFloat {
            let d = abs(phase - center) / radius
            guard d < 1 else { return 0 }
            return strength * (0.5 + 0.5 * cos(.pi * d))
        }
        let left = pulse(2.4, 0.86), right = pulse(17.5, 1.08)
        let rise = pulse(9.2, 1.15)
        return (left - right, rise - 0.32 * pulse(10.45, 0.52))
    }

    var breathTime: Double {
        let clock = t + blinkSeed
        return clock + 0.18 * sin(clock * 0.73)
    }
}

/// 留住上次真正画出的姿势，连续中断时从中间态接续。碰撞、抓取和道具优先。
struct PoseBlend<Frame> {
    private var mode: PetMode?
    private var start: Frame?
    private var current: Frame?

    mutating func sample(_ s: RigState, _ target: Frame,
                         mix: (Frame, CGFloat) -> Frame) -> Frame {
        switch s.mode {
        case .idle, .walking, .sitting, .sleeping, .lying, .stretching: break
        default:
            self = Self()
            return target
        }
        if mode != s.mode {
            start = current
            mode = s.mode
        }
        let duration = s.mode == .walking ? 0.16 : s.mode == .sleeping ? 0.32 : 0.24
        let k = s.ease(duration)
        if let start, k < 1 {
            let result = mix(start, k)
            current = result
            return result
        }
        start = nil
        current = target
        return target
    }
}
