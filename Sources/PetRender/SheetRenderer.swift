import AppKit
import PetCore

/// 不开窗口，把 A/B 两种风格的几个动作渲染到一张图里（外观检查 / 回归对比用）
@MainActor package enum SheetRenderer {
    package static func render(_ assets: PetAssets) -> CGImage {
        let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .falling, .eating, .excited, .docked]
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * modes.count, H = ch * sc * 2
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))

        for (row, style) in [PetStyle.chibi, .paper].enumerated() {
            for (col, m) in modes.enumerated() {
                let rig = RigFactory.make(style, assets)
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
        return sheet.makeImage()!
    }

    /// 大头Q版在各种衣服颜色下的样子（照片里取的颜色可能是黑、白、红、蓝……），检查配色是否都好看
    package static func paletteSheet(_ assets: PetAssets) -> CGImage {
        let shirts: [RGB] = [
            RGB(r: 0.55, g: 0.74, b: 0.96), RGB(r: 0.12, g: 0.12, b: 0.14), RGB(r: 0.95, g: 0.95, b: 0.94),
            RGB(r: 0.86, g: 0.22, b: 0.24), RGB(r: 0.25, g: 0.33, b: 0.55), RGB(r: 0.96, g: 0.78, b: 0.3),
            RGB(r: 0.45, g: 0.7, b: 0.45), RGB(r: 0.95, g: 0.7, b: 0.78),
        ]
        let cw = 200, ch = 240, sc = 2
        let sheet = Bitmap.context(cw * sc * shirts.count, ch * sc)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: cw * sc * shirts.count, height: ch * sc))
        for (i, shirt) in shirts.enumerated() {
            var a = assets
            a.shirt = shirt
            let rig = RigFactory.make(.chibi, a)
            let host = CALayer()
            host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
            rig.root.position = CGPoint(x: CGFloat(cw) / 2, y: 12)
            host.addSublayer(rig.root)
            rig.update(RigState(mode: .idle, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 0, squash: 1, swing: 0))
            sheet.saveGState()
            sheet.translateBy(x: CGFloat(i * cw * sc), y: 0)
            sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
            host.render(in: sheet)
            sheet.restoreGState()
        }
        return sheet.makeImage()!
    }
}
