import AppKit
import PetCore
import PetRender
import PetStage
import PetStudio

precondition(PetStore.offscreenTest && PetStore.isTestCopy)
_ = NSApplication.shared
let assets = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
let stage = Stage(bus: EventBus())
let areas = NSScreen.screens.map(\.visibleFrame)
let edge = areas.min(by: { $0.minX < $1.minX })!
let start = CGPoint(x: edge.minX - 95, y: edge.midY)
var count = 0
for style: PetStyle in [.hoodie, .suit, .uniform, .cat, .mochi, .paper] {
  let pet = stage.add(id: nil, name: "QA", assets: assets, style: style)
  defer { stage.remove(pet) }
  for k in [0.7, 1, 1.5] {
    pet.setScale(k)
    for mode in 0...3 {
      pet.recall(to: start)
      precondition(pet.windowFrame.width / 2 - 95 >= 30 && pet.bodyFrame.maxX - edge.minX < 30)
      switch mode {
      case 0: stage.recoverDisplayPositions()
      case 1: stage.screensDidChange()
      case 2:
        stage.willSleep()
        stage.didWake()
      default:
        NSWorkspace.shared.notificationCenter.post(
          name: NSWorkspace.screensDidWakeNotification, object: NSWorkspace.shared)
      }
      precondition(areas[0].contains(pet.feet) && areas[0].intersects(pet.bodyFrame))
      let home = pet.feet
      stage.screensDidChange()
      precondition(pet.feet == home)
      count += 1
    }
  }
}
print("passed", count)

// 画布比默认窗口高，防止帽尖先被窗口裁掉，导致高度检查假通过。
@MainActor func fallingPeak(_ photo: PetAssets) -> CGFloat {
  let rig = RigFactory.make(.paper, photo)
  rig.setOutfit(Outfit(hat: .party))
  let host = CALayer()
  let width = Int(K.winW), height = 440
  host.bounds = CGRect(x: 0, y: 0, width: width, height: height)
  rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
  host.addSublayer(rig.root)
  let ctx = Bitmap.context(width, height)
  let pixels = ctx.data!.assumingMemoryBound(to: UInt8.self)
  var peak: CGFloat = 0
  for i in 0...60 {
    let t = Double(i) / 60
    rig.update(RigState(mode: .falling, t: t, modeTime: t, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    ctx.clear(host.bounds)
    host.render(in: ctx)
    let row = (0..<height).first { y in
      (0..<width).contains { x in pixels[y * ctx.bytesPerRow + x * 4 + 3] > 8 }
    }
    guard let row, row > 0 else { fatalError("empty or clipped") }
    peak = max(peak, CGFloat(height - row) - K.feetY)
  }
  return peak
}

let tall = Bitmap.render(150, 190) { c in
  c.setFillColor(.black)
  c.fill(CGRect(x: 0, y: 0, width: 150, height: 190))
}
var hatCount = 0
for photo in [assets, PetAssets(head: tall, body: tall, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)] {
  let peak = fallingPeak(photo)
  precondition(peak > 220)
  let pet = stage.add(id: nil, name: "QA", assets: photo, style: .paper)
  defer { stage.remove(pet) }
  pet.setOutfit(Outfit(hat: .party))
  for area in areas {
    for k in [0.7, 1.0, 1.5] {
      pet.setScale(k)
      let p = CGPoint(x: area.midX, y: area.maxY - 220 * k)
      for follow in [false, true] {
        if follow {
          stage.setFollower(pet)
          stage.tagalong?.place(at: p)
          stage.setFollower(nil)
        } else {
          pet.recall(to: p)
        }
        precondition(area.contains(pet.feet) && pet.feet.y + peak * k <= area.maxY)
        precondition(K.feetY + peak * k <= pet.windowFrame.height)
        hatCount += 1
      }
    }
  }
  print("paper peak", peak)
}
print("hat checks passed", hatCount)
