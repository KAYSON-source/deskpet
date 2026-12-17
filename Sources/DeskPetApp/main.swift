import AppKit
import PetCore
import PetStage
import PetStudio

let args = CommandLine.arguments
if args.contains(where: { $0.hasPrefix("--self-test-") || $0 == "--crash-for-test" }), !PetStore.isTestCopy {
    fputs("Tufty self-tests require an isolated data directory\n", stderr)
    exit(2)
}

// 内置场景的文案断言使用中文。普通运行和语言预览仍遵循用户设置。
if args.contains(where: { $0.hasPrefix("--self-test-") }),
   !(args.contains("--self-test-pets") && args.contains("--visibility-only")) {
    setenv("TUFTY_LANG", "zh-Hans", 1)
}

// 调试模式：把两种造型（A/B）的各个动作渲染成一张图，方便不启动 App 就检查外观
//   Tufty --snapshot <输出目录> [--photo <照片路径> | --pet <桌宠名字或 id>]
if let i = args.firstIndex(of: "--snapshot") {
    let out = i + 1 < args.count ? args[i + 1] : "."
    func value(_ flag: String) -> String? { args.firstIndex(of: flag).flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil } }
    MainActor.assumeIsolated { SnapshotCommand.run(outDir: out, photo: value("--photo"), pet: value("--pet")) }
    exit(0)
}

// 调试模式：离屏渲染「界面样板」页（浅色、深色各一张），不开窗口检查界面
//   Tufty --ui-sample <输出目录>
if let i = args.firstIndex(of: "--ui-sample") {
    let out = i + 1 < args.count ? args[i + 1] : "."
    MainActor.assumeIsolated { SnapshotCommand.uiSample(outDir: out) }
    exit(0)
}

// 调试模式：画 App 图标（Tufty --render-icon <输出目录> [head|headCream|photo|paw|peek]）
if let i = args.firstIndex(of: "--render-icon") {
    let out = i + 1 < args.count ? args[i + 1] : "."
    let only = i + 2 < args.count && !args[i + 2].hasPrefix("--") ? args[i + 2] : nil
    MainActor.assumeIsolated { AppIconArt.renderCommand(outDir: out, only: only) }
    exit(0)
}

// 设计用：Tufty --render-peek-sheet <目录>：平面风格「探头」图标的几版变化 + 对比图
if let i = args.firstIndex(of: "--render-peek-sheet"), i + 1 < args.count {
    MainActor.assumeIsolated { AppIconFlat.sheetCommand(outDir: args[i + 1]) }
    exit(0)
}

if let i = args.firstIndex(of: "--render-peek-iconset"), i + 3 < args.count {
    AppIconFlat.iconsetCommand(id: args[i + 1], scheme: args[i + 2], outDir: args[i + 3])
    exit(0)
}

// 下载页用：Tufty --render-site-art <目录>：团子的几个姿势（透明底）
if let i = args.firstIndex(of: "--render-site-art"), i + 1 < args.count {
    MainActor.assumeIsolated { SiteArt.renderCommand(outDir: args[i + 1]) }
    exit(0)
}

// 打包用（make_dmg.sh）：Tufty --render-dmg-background <目录>：安装包窗口的背景图
if let i = args.firstIndex(of: "--render-dmg-background"), i + 1 < args.count {
    MainActor.assumeIsolated { DMGArt.renderCommand(outDir: args[i + 1]) }
    exit(0)
}

// 打包用（make_dmg.sh）：Tufty --dmg-layout <挂着的卷> <App 名.app>：写安装包窗口的 .DS_Store
if let i = args.firstIndex(of: "--dmg-layout"), i + 2 < args.count {
    DMGLayout.writeCommand(volume: args[i + 1], appName: args[i + 2])
    exit(0)
}

// 打包用：Tufty --render-iconset <AppIcon.iconset>（make_icon.sh 调用）
if let i = args.firstIndex(of: "--render-iconset"), i + 1 < args.count {
    MainActor.assumeIsolated { AppIconArt.iconsetCommand(outDir: args[i + 1]) }
    exit(0)
}

// 调试模式：执行旧数据迁移并列出所有桌宠（配合 DESKPET_DATA_DIR 可以在副本上试）
//   Tufty --list-pets
if args.contains("--list-pets") {
    let store = PetStore(root: PetStore.defaultRoot())
    do {
        if let m = try store.migrateLegacyIfNeeded() { print("已迁移旧数据 → \(m.name) (\(m.id))") }
    } catch { print("迁移失败: \(error)") }
    let settings = store.loadSettings()
    print("数据目录: \(store.root.path)")
    print("自动躲边: \(settings.autoHide)")
    for p in store.listPets() {
        let mark = settings.activePetIDs.contains(p.id) ? "▶" : " "
        let size = store.loadAssets(p).map { "头 \($0.head.width)x\($0.head.height), 身 \($0.body.width)x\($0.body.height)" } ?? "素材缺失"
        print("\(mark) \(p.name)  造型=\(p.style.rawValue)  算法=v\(p.algo.map(String.init) ?? "-")  人脸=\(p.hasFace)  原图=\(store.sourcePhotoURL(p.id) != nil)  \(size)")
        if let st = store.loadStats(p.id) {
            let now = st.caughtUp(to: Date())
            print("    饱食度 \(Int(st.hunger)) → 补算到现在 \(Int(now.hunger))  亲密度 \(Int(st.affection))  摸头 \(st.timesPetted) 次  吃了 \(st.foodsEaten) 份食物 / \(st.filesEaten) 个文件  上次保存 \(st.updatedAt)")
        }
    }
    exit(0)
}

// 开发用：几种抠图办法并排比较（头部放大贴在几种底色上）
//   Tufty --matting-lab <照片> <输出目录>
if let i = args.firstIndex(of: "--matting-lab"), i + 2 < args.count {
    do { try MattingLab.compare(url: URL(fileURLWithPath: args[i + 1]), outDir: args[i + 2]) } catch { print("失败: \(error)") }
    exit(0)
}

// 调试：列出现在能站的窗口顶边（只读窗口位置和大小，不需要任何权限）
//   Tufty --list-platforms
if args.contains("--list-platforms") {
    MainActor.assumeIsolated {
        _ = NSApplication.shared
        let wins = PlatformFinder.onScreenWindows()
        print("普通窗口 \(wins.count) 个：\(wins.map { "\($0.id) \(Int($0.frame.minX)),\(Int($0.frame.minY)) \(Int($0.frame.width))×\(Int($0.frame.height))" })")
        print("屏幕可用区域：\(NSScreen.screens.map { $0.visibleFrame })")
        for p in PlatformFinder.platforms(from: wins, areas: NSScreen.screens.map(\.visibleFrame), headroom: 200) {
            print("  窗口 \(p.window)  顶边 y=\(Int(p.y))  x=\(Int(p.minX))…\(Int(p.maxX))")
        }
    }
    exit(0)
}

// 界面语言（多语言 L2）：按设置定下来，这次运行里不再变（换语言要重开）
LanguageSetup.start(setting: PetStore(root: PetStore.defaultRoot()).loadSettings().language)

// 数据副本（自测、截图）上遇到 Objective-C 异常直接崩溃留下报告，不让 AppKit 吞掉后带着半截状态继续跑
if PetStore.isTestCopy {
    UserDefaults.standard.register(defaults: ["NSApplicationCrashOnExceptions": true])
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    app.run()
}
