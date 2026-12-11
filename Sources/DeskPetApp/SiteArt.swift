import AppKit
import PetCore
import PetRender
import PetStudio

/// 7.6 下载页的配图：全用默认的团子（画出来的，不是谁的照片），透明底、裁掉空白。
/// `Tufty --render-site-art <目录>`，出来的图放进 site/img/
@MainActor enum SiteArt {
    struct Shot {
        let name: String
        let style: PetStyle
        let mode: PetMode
        var prop: Prop? = nil
        var perched = false
        var modeTime: Double = 2
        var variant = 0
    }

    /// 画进图里的字跟着语言（TUFTY_LANG=en 画英语那份，放 site/img/en/）
    static var shots: [Shot] { [
        Shot(name: "wave", style: .hoodie, mode: .happy, modeTime: 0.3),
        Shot(name: "perched", style: .hoodie, mode: .sitting, perched: true, modeTime: 1),
        Shot(name: "file", style: .hoodie, mode: .idle, prop: .file(name: Tr.s("site.art.file"), path: "/tmp/x")),
        Shot(name: "sign", style: .hoodie, mode: .idle, prop: .sign(Tr.s("site.art.sign"))),
        Shot(name: "fan", style: .hoodie, mode: .idle, prop: .fan),
        Shot(name: "typing", style: .hoodie, mode: .sitting, prop: .keyboard),
        Shot(name: "sleep", style: .hoodie, mode: .sleeping, modeTime: 3),
        Shot(name: "cat", style: .cat, mode: .sitting, modeTime: 1),
        Shot(name: "mochi", style: .mochi, mode: .happy, modeTime: 0.3),
        Shot(name: "suit", style: .suit, mode: .idle),
        Shot(name: "lying", style: .hoodie, mode: .lying, modeTime: 1.5),
        Shot(name: "walk", style: .hoodie, mode: .walking, modeTime: 0.5),
    ] }

    static func renderCommand(outDir: String) {
        let dir = URL(fileURLWithPath: outDir, isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let assets = DefaultPet.make()
        var lines: [String] = []
        for s in shots {
            let img = SheetRenderer.single(assets, style: s.style, mode: s.mode, prop: s.prop, perched: s.perched,
                                           modeTime: s.modeTime, variant: s.variant, scale: 3)
            Bitmap.writePNG(ImageKit.trim(img) ?? img, to: dir.appendingPathComponent("\(s.name).png"))
            // 脚底那条线（坐在窗口上时 = 窗口顶边）离图片底边多远，占图片高度的几成：网页里按这个对齐
            if let r = ImageKit.alphaBounds(ImageKit.pixels(img)) {
                let line = CGFloat(img.height) - K.feetY * 3          // 从上往下数的像素
                let below = (r.maxY - line) / r.height
                lines.append("\(s.name)  脚底线在离底边 \(String(format: "%.3f", below)) 处")
            }
        }
        print(lines.joined(separator: "\n"))
        print("✅ 已画 \(shots.count) 张到 \(dir.path)")
    }
}
