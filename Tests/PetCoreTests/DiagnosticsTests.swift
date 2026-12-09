import Foundation
import Testing
@testable import PetCore

private func tempDir() -> URL {
    let d = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)")
    try? FileManager.default.createDirectory(at: d, withIntermediateDirectories: true)
    return d
}

/// 照系统 .ips 的样子拼一份：第一行小 JSON，后面大 JSON
private func ips(time: String, version: String = "1.0", build: String = "120", symbol: String = "AppDelegate.boom()",
                 asi: String = "Fatal error: 测试用的崩溃",
                 proc: String = "/Applications/Tufty.app/Contents/MacOS/Tufty") -> Data {
    let head = #"{"app_name":"Tufty","timestamp":"\#(time)","app_version":"\#(version)","build_version":"\#(build)","os_version":"macOS 27.2.1 (26B131)","name":"Tufty"}"#
    let body = """
    {
      "procPath" : "\(proc)",
      "crashReporterKey" : "D8870000-SECRET",
      "bundleInfo" : {"CFBundleShortVersionString":"\(version)","CFBundleVersion":"\(build)"},
      "exception" : {"type":"EXC_BREAKPOINT","signal":"SIGTRAP"},
      "termination" : {"indicator":"Trace/BPT trap: 5"},
      "asi" : {"libswiftCore.dylib":["\(asi)"]},
      "threads" : [
        {"frames":[{"imageIndex":0,"symbol":"mach_msg"}]},
        {"triggered":true,"frames":[
          {"imageIndex":1,"symbol":"\(symbol)","sourceFile":"Crash.swift","sourceLine":12},
          {"imageIndex":1,"symbol":"main","sourceFile":"<compiler-generated>"}
        ]}
      ],
      "usedImages" : [{"name":"libsystem_kernel.dylib"},{"name":"Tufty"}]
    }
    """
    return Data((head + "\n" + body).utf8)
}

/// 读系统的崩溃记录：只拿版本、异常、原因、出事那条线程，不拿机器编号这些
@Test func crashReportParse() throws {
    let r = try #require(CrashReport.parse(ips(time: "2026-12-09 10:20:30.00 +0900"), file: "Tufty-1.ips"))
    #expect(r.appVersion == "1.0（120）")
    #expect(r.exception == "EXC_BREAKPOINT / SIGTRAP")
    #expect(r.reason.contains("Trace/BPT trap: 5") && r.reason.contains("测试用的崩溃"))
    #expect(r.frames.first == "AppDelegate.boom()  （Tufty  Crash.swift:12）")
    #expect(r.frames.last == "main  （Tufty）")
    #expect(r.os.hasPrefix("macOS 27.2.1"))
    #expect(CrashReport.parse(Data("不是崩溃记录".utf8), file: "x") == nil)
}

/// 找崩溃记录：只要这个 App 的、只要比上次看过的新的、新的在前
@Test func crashReportFind() throws {
    let dir = tempDir()
    try ips(time: "2026-12-09 10:00:00.00 +0900").write(to: dir.appendingPathComponent("Tufty-2026-12-09-100000.ips"))
    try ips(time: "2026-12-09 11:00:00.00 +0900").write(to: dir.appendingPathComponent("Tufty-2026-12-09-110000.ips"))
    try ips(time: "2026-12-09 12:00:00.00 +0900").write(to: dir.appendingPathComponent("Other-2026-12-09-120000.ips"))
    try Data("坏的".utf8).write(to: dir.appendingPathComponent("Tufty-坏的.ips"))
    let all = CrashReport.find(in: dir, app: "Tufty")
    #expect(all.map(\.file) == ["Tufty-2026-12-09-110000.ips", "Tufty-2026-12-09-100000.ips"])
    let newer = CrashReport.find(in: dir, app: "Tufty", since: all[1].time)
    #expect(newer.map(\.file) == ["Tufty-2026-12-09-110000.ips"])
    #expect(CrashReport.find(in: dir.appendingPathComponent("没有"), app: "Tufty").isEmpty)
}

/// 运行记录：一行一条，满了换新文件，只留一份旧的
@Test func diagLogRotates() {
    let log = DiagLog(dir: tempDir(), maxBytes: 300)
    for i in 0..<20 { log.write("第 \(i) 行\n换行也只算一行") }
    let t = log.tail(100)
    #expect(t.last?.hasSuffix("第 19 行 换行也只算一行") == true)
    #expect(t.count < 20)                               // 最早的已经丢了
    #expect(FileManager.default.fileExists(atPath: log.url.appendingPathExtension("1").path))
    #expect(log.tail(2).count == 2)
}

/// 报告：名字、用户名、家目录都换掉；设置只写开关
@Test func diagReportHasNoPrivateBits() throws {
    var s = AppSettings(activePetIDs: [UUID()])
    s.voice.on = true
    s.voice.engine = .claude
    s.calendarsOff = ["工作日历-张三"]
    let crash = try #require(CrashReport.parse(ips(time: "2026-12-09 10:20:30.00 +0900", asi: "Fatal error: 阿呆 的文件 /Users/kayson/Desktop/x"),
                                               file: "Tufty-1.ips"))
    let text = DiagReport.build(
        machine: .init(appVersion: "1.0（120）", os: "macOS 27.2.1", model: "Mac14,10", screens: ["1512×982 @2x"], language: "zh-Hans"),
        settings: DiagReport.settingsLines(s, petCount: 3),
        log: ["2026-12-09 10:00:00  启动 Tufty 1.0", "2026-12-09 10:00:01  保存失败 /Users/kayson/Library/Application Support/Tufty/pets/x"],
        crashes: [crash], now: Date(), home: "/Users/kayson", user: "kayson", petNames: ["阿呆", "小美", "a"])
    #expect(!text.contains("阿呆") && text.contains("（桌宠名）"))
    #expect(!text.contains("kayson"))
    #expect(text.contains("~/Library/Application Support/Tufty") && text.contains("~/Desktop/x"))
    #expect(DiagReport.redact("/Users/kayson2/x kayson", home: "/Users/kayson", user: "kayson", names: []) == "~2/x kayson")
    #expect(!text.contains("张三") && !text.contains("SECRET"))
    #expect(text.contains("会说话 开（Claude"))
    #expect(text.contains("桌宠 3 只，桌面上 1 只"))
    #expect(text.contains("AppDelegate.boom()"))
    #expect(DiagReport.fileName(now: Date()).hasSuffix(".txt"))
}

/// 看过的崩溃时间存得住；旧的设置文件没有这项也能读
@Test func seenCrashAtRoundTrips() throws {
    var s = AppSettings()
    let e = JSONEncoder(); e.dateEncodingStrategy = .iso8601
    let d = JSONDecoder(); d.dateDecodingStrategy = .iso8601
    #expect(try d.decode(AppSettings.self, from: e.encode(s)).seenCrashAt == nil)
    s.seenCrashAt = Date(timeIntervalSince1970: 1_800_000_000)
    #expect(try d.decode(AppSettings.self, from: e.encode(s)).seenCrashAt == s.seenCrashAt)
}

/// 只算同一个地方的 Tufty：装在「应用程序」里的不管开发时、自测时（路径里有 * 的也能比）
@Test func crashReportOnlyFromSamePlace() throws {
    let dir = tempDir()
    try ips(time: "2026-12-09 10:00:00.00 +0900").write(to: dir.appendingPathComponent("Tufty-a.ips"))
    try ips(time: "2026-12-09 11:00:00.00 +0900", proc: "/Users/USER/Library/Application Support/Claude/*/Tufty")
        .write(to: dir.appendingPathComponent("Tufty-b.ips"))
    let installed = CrashReport.find(in: dir, app: "Tufty", executable: "/Applications/Tufty.app/Contents/MacOS/Tufty", home: "/Users/kayson")
    #expect(installed.map(\.file) == ["Tufty-a.ips"])
    let dev = CrashReport.find(in: dir, app: "Tufty",
                               executable: "/Users/kayson/Library/Application Support/Claude/x/y/DeskPet/.build/debug/Tufty", home: "/Users/kayson")
    #expect(dev.map(\.file) == ["Tufty-b.ips"])
    #expect(CrashReport.find(in: dir, app: "Tufty").count == 2)
}
