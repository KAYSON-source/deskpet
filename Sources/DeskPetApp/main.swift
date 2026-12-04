import AppKit

let args = CommandLine.arguments

// 调试模式：把两种风格的各个动作渲染成一张图，方便不启动 App 就检查外观
//   DeskPet --snapshot <输出目录> [--photo <照片路径>]
if let i = args.firstIndex(of: "--snapshot") {
    let out = i + 1 < args.count ? args[i + 1] : "."
    let photo = args.firstIndex(of: "--photo").flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil }
    MainActor.assumeIsolated { SnapshotCommand.run(outDir: out, photo: photo) }
    exit(0)
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    app.run()
}
