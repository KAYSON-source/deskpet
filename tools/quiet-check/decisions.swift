import Foundation
import PetCore

// 让每段散步/翻滚在一秒后到达，排除地形差异。只统计发呆超时后由大脑发起的选择。
func choices(_ personality: PetPersonality, seed: UInt64, seconds: Int) -> [PetMode] {
    let brain = PetBrain(rng: PetRandom(seed: seed))
    brain.personality = personality
    brain.autoHide = false
    var actions: [PetMode] = []
    for _ in 0..<(seconds * 20) {
        let due = brain.mode == .idle && brain.modeTime + 0.05 > brain.modeDuration
        brain.tick(BrainInput(dt: 0.05))
        if due { actions.append(brain.mode) }
        if brain.modeTime >= 1 && (brain.mode == .walking || brain.mode == .rolling) {
            brain.handle(.arrived)
        }
    }
    return actions
}

func measure() {
    print("personality,choices,thirdOrLaterWalk,thirdOrLaterIdle,consecutiveSitOrLie")
    for p in PetPersonality.allCases {
        var total = 0, walk = 0, idle = 0, rest = 0
        for seed: UInt64 in 1...40 {
            let a = choices(p, seed: seed, seconds: 600)
            total += a.count
            for i in a.indices where i > 0 && a[i] == a[i-1] {
                if a[i] == .sitting || a[i] == .lying { rest += 1 }
                if i >= 2 && a[i] == a[i-2] {
                    if a[i] == .walking { walk += 1 }
                    if a[i] == .idle { idle += 1 }
                }
            }
        }
        print("\(p.rawValue),\(total),\(walk),\(idle),\(rest)")
    }
}
