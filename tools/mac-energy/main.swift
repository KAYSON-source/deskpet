import AppKit
import CryptoKit
import PetCore
import PetRender
import PetStudio

precondition(PetStore.offscreenTest && PetStore.isTestCopy)
_ = NSApplication.shared
let stage = Stage(bus: EventBus())
stage.testFullscreen = false
stage.windowPlay = false
stage.autoHide = false
let dango = DefaultPet.make()
let photo = try Matting.process(url: URL(fileURLWithPath: "docs/qa/photo-a/source.png"))
let styles: [PetStyle] = [.hoodie, .suit, .uniform, .cat, .mochi, .paper]
let screenArea = NSScreen.screens.first?.visibleFrame ?? .zero
func requireDisplay(_ active: Bool) {
  if !active {
    FileHandle.standardError.write(
      Data("No live display callbacks. Discard this run and retry with the display awake.\n".utf8))
    exit(2)
  }
}
if CommandLine.arguments.last != "art" {
  requireDisplay(!screenArea.isEmpty && CGDisplayIsAsleep(CGMainDisplayID()) == 0)
}
var frames: [Double] = []
func metrics() -> (Double, Double, Double, Double) {
  var usage = rusage()
  getrusage(RUSAGE_SELF, &usage)
  let cpu =
    Double(usage.ru_utime.tv_sec + usage.ru_stime.tv_sec) + Double(
      usage.ru_utime.tv_usec + usage.ru_stime.tv_usec) / 1e6
  var info = rusage_info_v6()
  let ok = withUnsafeMutablePointer(to: &info) { p in
    p.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) {
      proc_pid_rusage(getpid(), RUSAGE_INFO_V6, $0)
    }
  }
  precondition(ok == 0)
  var power = task_power_info_v2_data_t()
  var n = mach_msg_type_number_t(MemoryLayout.size(ofValue: power) / 4)
  let result = withUnsafeMutablePointer(to: &power) { p in
    p.withMemoryRebound(to: integer_t.self, capacity: Int(n)) {
      task_info(mach_task_self_, task_flavor_t(TASK_POWER_INFO_V2), $0, &n)
    }
  }
  precondition(result == KERN_SUCCESS)
  return (
    cpu, Double(info.ri_energy_nj), Double(info.ri_instructions),
    Double(power.gpu_energy.task_gpu_utilisation)
  )
}
@MainActor func spin(_ seconds: Double) {
  let end = CACurrentMediaTime() + seconds
  while CACurrentMediaTime() < end {
    autoreleasepool {
      RunLoop.main.run(
        until: Date(timeIntervalSinceNow: min(0.1, max(0, end - CACurrentMediaTime()))))
    }
  }
}
@MainActor func measure(_ name: String) {
  spin(1)
  frames.removeAll(keepingCapacity: true)
  placementWrites = 0
  let start = CACurrentMediaTime()
  let a = metrics()
  spin(6)
  if name != "displaySleep" && name != "hidden" { requireDisplay(!frames.isEmpty) }
  let b = metrics()
  let t = CACurrentMediaTime() - start
  let gaps = zip(frames, frames.dropFirst()).map { ($1 - $0) * 1000 }.sorted()
  let p95 = gaps.isEmpty ? 0 : gaps[Int(Double(gaps.count - 1) * 0.95)]
  let line = String(
    format: "%@,%.2f,%.2f,%.2f,%.0f,%.2f,%.2f,%d,%.2f\n", name, 100 * (b.0 - a.0) / t,
    (b.1 - a.1) / 1e6 / t, (b.2 - a.2) / 1e6 / t, b.3 - a.3, Double(frames.count) / t, p95,
    gaps.filter { $0 > 50 }.count, Double(placementWrites) / Double(max(1, frames.count)))
  FileHandle.standardOutput.write(Data(line.utf8))
}
@MainActor func populate(_ assets: PetAssets, _ count: Int) {
  for p in stage.actors { stage.remove(p) }
  for style in styles.prefix(count) {
    stage.add(id: UUID(), name: "QA", assets: assets, style: style)
  }
  for (p, x) in zip(stage.actors, Stage.spread(count: count, in: screenArea)) {
    p.recoverOnScreen(at: CGPoint(x: x, y: screenArea.minY))
  }
  spin(2)
}
@MainActor func pose(_ mode: PetMode) {
  for pet in stage.actors { pet.force(mode, duration: 60) }
}
if CommandLine.arguments.last == "art" {
  for assets in [dango, photo] {
    for style in styles {
      for img in [
        SheetRenderer.render(assets, styles: [style]),
        SheetRenderer.actionSheet(assets, styles: [style]),
      ] {
        print(SHA256.hash(data: img.dataProvider!.data! as Data))
      }
    }
  }
  exit(0)
}
// "response" invokes the same recall command as the menu, without posting input.
if CommandLine.arguments.last == "response" {
  stage.start()
  populate(dango, 1)
  let pet = stage.actors[0]
  let point = CGPoint(x: screenArea.midX, y: screenArea.minY)
  for i in 0..<30 {
    pet.recoverOnScreen(at: point)
    pet.force(.idle, duration: 30)
    spin(0.40 + Double(i % 7) * 0.005)
    precondition(stage.calm)
    frames.removeAll(keepingCapacity: true)
    let request = CACurrentMediaTime()
    pet.recall(to: CGPoint(x: point.x + 30, y: point.y + 100))
    let immediate = !stage.calm
    spin(0.16)
    requireDisplay(!frames.isEmpty)
    precondition(pet.feet.y < point.y + 100)
    print(i, immediate, (frames[0] - request) * 1000)
  }
  exit(0)
}
// Opt in to a visible, click-through trial only on a separate display.
if CommandLine.arguments.last == "secondary" {
  guard
    let external = NSScreen.screens.dropFirst().first(where: {
      !$0.frame.intersects(screenArea) && $0.visibleFrame.width > 800
        && $0.visibleFrame.height > 480
    })
  else { fatalError("No separate display for visible testing") }
  let work = external.visibleFrame
  let observer = NotificationCenter.default.addObserver(
    forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main
  ) { _ in exit(2) }
  stage.start()
  for (index, style) in styles.prefix(3).enumerated() {
    let p = stage.add(id: UUID(), name: "QA", assets: dango, style: style)
    p.recoverOnScreen(at: CGPoint(x: work.midX + CGFloat(index - 1) * 185, y: work.minY))
    p.force(.idle, duration: 60)
    precondition(
      !p.windowFrame.intersects(screenArea) && work.contains(p.feet) && p.panel.ignoresMouseEvents)
    p.panel.alphaValue = 1
  }
  measure("visibleIdle")
  pose(.excited)
  measure("visibleActive")
  stage.setConcealed(true)
  measure("hidden")
  NotificationCenter.default.removeObserver(observer)
  exit(0)
}
guard let rounds = Int(CommandLine.arguments.last!), rounds > 0 else {
  fatalError("Expected a positive round count or art")
}
stage.start()
print(
  "scene,cpu_pct,energy_mW,Mins_per_s,gpu_counter_delta,fps,p95_ms,gaps_over_50ms,placement_writes_per_frame"
)
fflush(nil)
for _ in 0..<rounds {
  populate(dango, 1)
  pose(.idle)
  measure("idle")
  pose(.sleeping)
  measure("sleep")
  let center = NSWorkspace.shared.notificationCenter
  center.post(name: NSWorkspace.screensDidSleepNotification, object: NSWorkspace.shared)
  measure("displaySleep")
  center.post(name: NSWorkspace.screensDidWakeNotification, object: NSWorkspace.shared)
  pose(.idle)
  measure("wake")
  populate(photo, 6)
  pose(.idle)
  measure("six")
  pose(.sleeping)
  measure("sixSleep")
  pose(.idle)
  stage.actors[0].force(.excited, duration: 60)
  measure("mixed")
  pose(.excited)
  measure("active")
  for (p, x) in zip(stage.actors, Stage.spread(count: 6, in: screenArea)) {
    p.recoverOnScreen(at: CGPoint(x: x, y: screenArea.minY))
    p.force(
      .walking, duration: 60,
      walkTo: x < screenArea.midX ? screenArea.maxX - 70 : screenArea.minX + 70)
  }
  measure("walk")
  stage.setConcealed(true)
  measure("hidden")
  stage.setConcealed(false)
  spin(0.25)
  requireDisplay(!frames.isEmpty)
}
