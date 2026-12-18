import Foundation
import PetCore
import PetStage

@main struct Measures {
    static func main() {
        let screen = CGRect(x: 0, y: 0, width: 1440, height: 900)
        let shape = CGRect(x: -60, y: 0, width: 120, height: 180)
        print("Hz,minimumHeight,peakRebound,lastOutside1pctMs,heightAt100ms")
        for hz in [30, 60, 120] {
            let b = PetBody()
            b.place(at: CGPoint(x: 720, y: 0))
            // 同样的向下脉冲，仅比较弹簧积分，不混入不同帧率下碰撞发生的时刻。
            b.impulse(-6)
            var lo = 1.0, hi = 1.0, last = 0.0, sample = 1.0
            for tick in 1...(hz * 2) {
                let t = Double(tick) / Double(hz)
                _ = b.step(dt: 1 / Double(hz), now: t, mode: .idle, area: screen, shape: shape)
                lo = min(lo, b.squash)
                hi = max(hi, b.squash)
                if abs(b.squash - 1) > 0.01 { last = t }
                if tick == hz / 10 { sample = b.squash }
            }
            print(String(format: "%d,%.5f,%.5f,%.1f,%.5f", hz, lo, hi, last * 1000, sample))
        }
    }
}
