import AppKit
import PetCore

/// 不开窗口，把每种造型的几个动作渲染到一张图里（外观检查 / 回归对比用）。一行一种造型，按 BodyCatalog 的顺序
@MainActor package enum SheetRenderer {
    /// 默认角色按 DangoFace 声明顺序输出 4×3，便于跨平台对照。
    package static func dangoFaces() -> CGImage {
        Bitmap.render(1360, 900) { c in
            c.scaleBy(x: 2, y: 2)
            for (i, face) in DangoFace.allCases.enumerated() {
                c.saveGState()
                c.translateBy(x: CGFloat(i % 4 * 170 + 85), y: CGFloat((2 - i / 4) * 150 + 16))
                let pair = DangoSprites.head(face)
                c.draw(pair.white.image, in: pair.white.rect)
                c.draw(pair.color.image, in: pair.color.rect)
                c.restoreGState()
            }
        }
    }

    package static func render(_ assets: PetAssets, styles: [PetStyle] = BodyCatalog.all.map(\.id)) -> CGImage {
        let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .falling, .eating, .excited, .docked]
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * modes.count, H = ch * sc * styles.count
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))

        for (row, style) in styles.enumerated() {
            for (col, m) in modes.enumerated() {
                let rig = RigFactory.make(style, assets)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
                host.addSublayer(rig.root)
                rig.update(RigState(mode: m, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 1.3, squash: 1, swing: 0.3, reveal: 1))
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(col * cw * sc), y: CGFloat((styles.count - 1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        return sheet.makeImage()!
    }

    /// 新动作一览：站着（对照）、坐在地上、坐在窗口顶边上（画了一截窗口）、趴着（两种样子）、打滚（两个角度）、伸懒腰。一行一种造型
    package static func actionSheet(_ assets: PetAssets, styles: [PetStyle] = BodyCatalog.all.map(\.id)) -> CGImage {
        typealias Cell = (mode: PetMode, modeTime: Double, phase: Double, perched: Bool, variant: Int)
        let cells: [Cell] = [(.idle, 0.1, 0, false, 0), (.sitting, 1, 0, false, 0), (.sitting, 1, 0, true, 0),
                             (.lying, 1.5, 0, false, 0), (.lying, 1.5, 0, false, 1),
                             (.rolling, 0.2, 5, false, 0), (.rolling, 0.2, 14, false, 0), (.stretching, 0.95, 0, false, 0)]
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * cells.count, H = ch * sc * styles.count
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))
        for (row, style) in styles.enumerated() {
            for (col, c) in cells.enumerated() {
                let rig = RigFactory.make(style, assets)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
                host.addSublayer(rig.root)
                rig.update(RigState(mode: c.mode, t: 0.45, modeTime: c.modeTime, facing: 1, walkPhase: c.phase,
                                    squash: 1, swing: 0, perched: c.perched, variant: c.variant))
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(col * cw * sc), y: CGFloat((styles.count - 1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                if c.perched {   // 一截别的 App 的窗口：顶边在脚底那条线
                    let win = CGRect(x: 20, y: -10, width: K.winW - 40, height: K.feetY + 10)
                    sheet.setFillColor(CGColor(gray: 0.98, alpha: 1)); sheet.fill(win)
                    sheet.setFillColor(CGColor(gray: 0.9, alpha: 1)); sheet.fill(CGRect(x: win.minX, y: win.maxY - 12, width: win.width, height: 12))
                }
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        return sheet.makeImage()!
    }

    /// 单独一个姿势，透明底（下载页的配图用）。scale = 放大几倍
    package static func single(_ assets: PetAssets, style: PetStyle, mode: PetMode, prop: Prop? = nil,
                               perched: Bool = false, modeTime: Double = 2, t: Double = 0.45, variant: Int = 0,
                               facing: CGFloat = 1, scale: Int = 4) -> CGImage {
        let cw = Int(K.winW), ch = Int(K.winH)
        let ctx = Bitmap.context(cw * scale, ch * scale)
        let rig = RigFactory.make(style, assets)
        let host = CALayer()
        host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
        let feet = CALayer()
        feet.position = CGPoint(x: K.winW / 2, y: K.feetY)
        host.addSublayer(feet)
        feet.addSublayer(rig.root)
        let layers = PropLayers()
        layers.attach(to: rig, host: feet)
        rig.update(RigState(mode: mode, t: t, modeTime: modeTime, facing: facing, walkPhase: 1.3, squash: 1, swing: 0,
                            perched: perched, variant: variant, holding: prop?.kind))
        if let prop { layers.update(prop, mode: mode, t: t) }
        ctx.scaleBy(x: CGFloat(scale), y: CGFloat(scale))
        host.render(in: ctx)
        return ctx.makeImage()!
    }

    /// 颜色取自照片的造型（卫衣、西装的领带、团子）在各种衣服颜色下的样子（照片里取的颜色可能是黑、白、红、蓝……），
    /// 检查配色是否都好看。第一行是卫衣（和以前的 palettes.png 一样）
    package static func paletteSheet(_ assets: PetAssets, styles: [PetStyle] = [.hoodie, .suit, .mochi]) -> CGImage {
        let shirts: [RGB] = [
            RGB(r: 0.55, g: 0.74, b: 0.96), RGB(r: 0.12, g: 0.12, b: 0.14), RGB(r: 0.95, g: 0.95, b: 0.94),
            RGB(r: 0.86, g: 0.22, b: 0.24), RGB(r: 0.25, g: 0.33, b: 0.55), RGB(r: 0.96, g: 0.78, b: 0.3),
            RGB(r: 0.45, g: 0.7, b: 0.45), RGB(r: 0.95, g: 0.7, b: 0.78),
        ]
        let cw = 200, ch = 240, sc = 2
        let W = cw * sc * shirts.count, H = ch * sc * styles.count
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))
        for (row, style) in styles.enumerated() {
            for (i, shirt) in shirts.enumerated() {
                var a = assets
                a.shirt = shirt
                let rig = RigFactory.make(style, a)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                rig.root.position = CGPoint(x: CGFloat(cw) / 2, y: 12)
                host.addSublayer(rig.root)
                rig.update(RigState(mode: .idle, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 0, squash: 1, swing: 0))
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(i * cw * sc), y: CGFloat((styles.count - 1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        return sheet.makeImage()!
    }

    /// 装扮一览：一行一种造型，一列一套装扮（第一列什么都不戴）
    package nonisolated static let sampleOutfits: [Outfit] = [
        Outfit(),
        Outfit(hat: .beanie, glasses: .round),
        Outfit(hat: .cap, glasses: .shades, neck: .bowtie),
        Outfit(hat: .party, glasses: .heart, neck: .scarf),
        Outfit(hat: .crown, neck: .bell),
    ]

    package static func outfitSheet(_ assets: PetAssets, outfits: [Outfit] = sampleOutfits,
                                    styles: [PetStyle] = [.hoodie, .suit, .cat, .mochi, .paper]) -> CGImage {
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * outfits.count, H = ch * sc * styles.count
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))
        for (row, style) in styles.enumerated() {
            for (col, o) in outfits.enumerated() {
                let rig = RigFactory.make(style, assets)
                rig.setOutfit(o)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
                host.addSublayer(rig.root)
                rig.update(RigState(mode: .idle, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 0, squash: 1, swing: 0))
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(col * cw * sc), y: CGFloat((styles.count - 1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        return sheet.makeImage()!
    }

    /// 道具一览：一行一种造型，一列一种道具（扇子、牌子、文件站着拿；书、键盘坐着）
    package nonisolated static let sampleProps: [Prop] = [
        .fan, .sign("10:30\n产品评审"), .file(name: "旅行照片.zip", path: "/tmp/旅行照片.zip"), .book, .keyboard,  // tr:keep 开发用的道具一览图（--snapshot）
    ]

    package static func propSheet(_ assets: PetAssets, props: [Prop] = sampleProps,
                                  styles: [PetStyle] = [.hoodie, .cat, .mochi, .paper], t: Double = 0.45) -> CGImage {
        let cw = Int(K.winW), ch = Int(K.winH), sc = 2
        let W = cw * sc * props.count, H = ch * sc * styles.count
        let sheet = Bitmap.context(W, H)
        sheet.setFillColor(CGColor(srgbRed: 0.86, green: 0.89, blue: 0.93, alpha: 1))
        sheet.fill(CGRect(x: 0, y: 0, width: W, height: H))
        for (row, style) in styles.enumerated() {
            for (col, prop) in props.enumerated() {
                let rig = RigFactory.make(style, assets)
                let host = CALayer()
                host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
                let feet = CALayer()
                feet.position = CGPoint(x: K.winW / 2, y: K.feetY)
                host.addSublayer(feet)
                feet.addSublayer(rig.root)
                let props = PropLayers()
                props.attach(to: rig, host: feet)
                let mode: PetMode = prop.kind == .book || prop.kind == .keyboard ? .sitting : .idle
                rig.update(RigState(mode: mode, t: t, modeTime: 2, facing: 1, walkPhase: 0, squash: 1, swing: 0,
                                    holding: prop.kind))
                props.update(prop, mode: mode, t: t)
                sheet.saveGState()
                sheet.translateBy(x: CGFloat(col * cw * sc), y: CGFloat((styles.count - 1 - row) * ch * sc))
                sheet.scaleBy(x: CGFloat(sc), y: CGFloat(sc))
                host.render(in: sheet)
                sheet.restoreGState()
            }
        }
        return sheet.makeImage()!
    }
}
