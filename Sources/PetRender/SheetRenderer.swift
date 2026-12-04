import AppKit
import PetCore

/// 不开窗口，把 A/B 两种风格的几个动作渲染到一张图里（外观检查 / 回归对比用）
@MainActor package enum SheetRenderer {
    package static func render(_ assets: PetAssets) -> CGImage {
        let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .eating, .docked]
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
}
