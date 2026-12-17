// Run without a window or a display link. This measures model time, not wall time.
import Foundation
import PetCore
import PetStage

precondition(PetStore.offscreenTest && PetStore.isTestCopy)
func simulate(_ scale: CGFloat, _ hz: Int, _ seed: UInt64) {
  let area = CGRect(x: -1440, y: 30, width: 1440, height: 870)
  let shape = CGRect(x: -50 * scale, y: 0, width: 100 * scale, height: 150 * scale)
  let brain = PetBrain(rng: PetRandom(seed: seed))
  let body = PetBody()
  body.scale = scale
  body.place(at: CGPoint(x: area.midX, y: area.midY))
  brain.start()
  func apply() {
    for e in brain.drain() {
      switch e {
      case .squash(let strength): body.impulse(strength)
      case .hop(let speed): body.hop(speed)
      case .jump(let point): body.jump(to: point)
      case .undock: body.undock()
      case .chooseDockSide: body.prepareDock(side: body.feet.x < area.midX ? -1 : 1)
      default: break
      }
    }
  }
  let dt = 1.0 / Double(hz)
  let frames = 86400 * hz
  var changes = 0
  for minute in 0..<1440 {
    autoreleasepool {
      if minute % 60 == 0 { brain.react(to: .userAway) }
      if minute % 60 == 10 { brain.react(to: .userBack) }
      if minute % 60 > 10 && minute % 5 == 0 { brain.petted() }
      apply()
      for _ in 0..<(60 * hz) {
        let before = brain.mode
        brain.tick(BrainInput(dt: dt, feetX: body.feet.x, area: area))
        apply()
        for e in body.step(
          dt: dt, now: brain.t, mode: brain.mode, goal: brain.goal,
          walkSpeed: brain.walkSpeed, wantsReveal: brain.wantsReveal, area: area, shape: shape)
        {
          brain.handle(e)
        }
        apply()
        if before != brain.mode { changes += 1 }
        precondition(body.feet.x.isFinite && body.feet.y.isFinite && body.squash.isFinite)
        precondition((0...100).contains(brain.hunger) && (0...100).contains(brain.stats.affection))
        precondition(area.insetBy(dx: -200, dy: -200).contains(body.feet))
      }
    }
  }
  precondition(abs(brain.t - 86400) < 0.01 && changes > 24)
  print("scale", scale, "Hz", hz, "frames", frames, "changes", changes)
}
simulate(0.7, 30, 101)
simulate(1.0, 60, 102)
simulate(1.5, 30, 103)
