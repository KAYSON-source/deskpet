import AppKit
import PetCore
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
