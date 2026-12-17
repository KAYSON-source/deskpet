import AppKit
import PetCore
import PetStage
import PetStudio
import PetUI

precondition(PetStore.offscreenTest && PetStore.isTestCopy)
_ = NSApplication.shared
let assets = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
let stage = Stage(bus: EventBus())
final class FixedPointer: PointerSource {
  func read(now: Double) -> PointerInput { PointerInput(CGPoint(x: 250, y: 250)) }
  func stop() {}
}
stage.tagalongPointer = { FixedPointer() }
stage.testFullscreen = false
stage.windowPlay = false
stage.autoHide = false
let model = DPMenuModel()
let panel = DPMenuPanelWindow(model: model)
let styles: [PetStyle] = [.hoodie, .suit, .uniform, .cat, .mochi, .paper]
guard let duration = Int(CommandLine.arguments[2]), duration >= 5, duration % 5 == 0,
  let rounds = Int(CommandLine.arguments[3]), rounds > 0
else {
  fatalError("Expected phase seconds (multiple of 5) and positive round count")
}
let start = CACurrentMediaTime()
func cpu() -> Double {
  var r = rusage()
  getrusage(RUSAGE_SELF, &r)
  return Double(r.ru_utime.tv_sec + r.ru_stime.tv_sec) + Double(
    r.ru_utime.tv_usec + r.ru_stime.tv_usec) / 1e6
}
func footprint() -> UInt64 {
  var info = task_vm_info_data_t()
  var count = mach_msg_type_number_t(MemoryLayout.size(ofValue: info) / 4)
  let result = withUnsafeMutablePointer(to: &info) {
    $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
      task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &count)
    }
  }
  precondition(result == KERN_SUCCESS)
  return info.phys_footprint
}
@MainActor func run(_ name: String, _ seconds: Int, action: (Int) -> Void = { _ in }) {
  let t = CACurrentMediaTime()
  var last = t
  var c = cpu()
  var previous = t
  var maxGap = 0.0
  for i in 1...(seconds * 10) {
    autoreleasepool {
      action(i)
      let end = t + Double(i) / 10
      while CACurrentMediaTime() < end {
        RunLoop.main.run(until: Date(timeIntervalSinceNow: max(0, end - CACurrentMediaTime())))
      }
      let now = CACurrentMediaTime()
      maxGap = max(maxGap, now - previous)
      previous = now
      if i % 50 == 0 {
        let current = cpu()
        let line = String(
          format: "%@,%.1f,%.2f,%.2f,%d,%d,%d,%.0f\n", name, now - start,
          100 * (current - c) / (now - last), Double(footprint()) / 1_048_576, NSApp.windows.count,
          stage.foodCount, stage.actors.count, maxGap * 1000)
        FileHandle.standardOutput.write(Data(line.utf8))
        last = now
        c = current
        maxGap = 0
      }
    }
  }
}
@MainActor func add(_ s: PetStyle) {
  stage.add(id: UUID(), name: "QA", assets: assets, style: s)
}
print("phase,elapsed_s,cpu_pct,footprint_mib,windows,food,pets,max_tick_ms")
fflush(nil)
stage.start()
if CommandLine.arguments.contains("--steady") {
  autoreleasepool { for s in styles { add(s) } }
  run("steady", duration)
  precondition(stage.actors.count == styles.count)
  autoreleasepool { for pet in stage.actors { stage.remove(pet) } }
  run("removed", 15)
  exit(0)
}
for _ in 0..<rounds {
  run("empty", 10)
  autoreleasepool { add(.hoodie) }
  run("one", duration)
  autoreleasepool { for s in styles.dropFirst() { add(s) } }
  run("six", duration)
  model.update(
    pets: styles.enumerated().map { i, style in
      DPPetInfo(
        name: "QA-\(i)", head: assets.head, hunger: 80, affection: 60, status: .onDesk, style: style
      )
    }, concealed: false)
  run("panel", 20) { i in
    if i % 2 == 1 {
      panel.show(below: nil, focus: false)
      precondition(panel.isShown)
    } else {
      panel.close()
      precondition(!panel.isShown)
    }
  }
  run("churn", 20) { i in
    if i % 2 == 1 {
      add(styles[(i / 2) % 6])
      stage.setFollower(stage.actors.last)
    } else {
      stage.remove(stage.actors.last!)
    }
    stage.screensDidChange()
  }
  run("feed", 10) { _ in
    stage.spawnFood(near: stage.actors.first)
    precondition(stage.foodCount <= 12)
  }
  run("settle", duration)
  autoreleasepool { stage.setConcealed(true) }
  run("hidden", duration)
  autoreleasepool { stage.setConcealed(false) }
  run("toggle", 20) { i in stage.setConcealed(i % 2 == 1) }
  run("restored", duration)
  autoreleasepool { for pet in stage.actors { stage.remove(pet) } }
  run("removed", 15)
  precondition(
    stage.actors.isEmpty && stage.follower == nil && stage.foodCount == 0 && !panel.isShown)
}
