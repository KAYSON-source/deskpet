import AppKit

/// 调试用：不开窗口，把 A/B 两种风格的几个动作渲染到一张 sheet.png 里
@MainActor enum Snapshot {
    static func run(outDir: String, photo: String?) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        var assets = DefaultPet.make()
        if let photo {
            do {
                assets = try Matting.process(url: URL(fileURLWithPath: photo))
                print("抠图成功，检测到人脸: \(assets.hasFace)")
            } catch {
                print("抠图失败: \(error.localizedDescription)")
            }
            ImageKit.writePNG(assets.head, to: dir.appendingPathComponent("head.png"))
            ImageKit.writePNG(assets.body, to: dir.appendingPathComponent("body.png"))
        }

        let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .eating, .docked]
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * modes.count, H = ch * sc * 2
        let sheet = ImageKit.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))

        for (row, style) in [PetStyle.chibi, .paper].enumerated() {
            for (col, m) in modes.enumerated() {
                let rig = PetController.makeRig(style, assets)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
                host.addSublayer(rig.root)
                rig.update(RigState(mode: m, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 1.3, squash: 1, swing: 0.3, reveal: 1))
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(col * cw * sc), y: CGFloat((1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        let out = dir.appendingPathComponent("sheet.png")
        ImageKit.writePNG(sheet.makeImage()!, to: out)
        print("已写入 \(out.path)")
    }
}
