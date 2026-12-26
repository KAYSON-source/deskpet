import CoreGraphics
import QuartzCore
import Foundation
import Testing
import PetCore
@testable import PetRender

/// 所有动作里会用到的角度范围都扫一遍：手、脚、描边、投影都要在桌宠窗口里（超出就会被切掉一块）
@Test func everyPoseFitsInsideWindow() {
    let window = CGRect(x: 0, y: 0, width: K.winW, height: K.winH)
    var worst = CGRect.null
    for armL in stride(from: -3.2, through: 3.2, by: 0.1) {
        for leg in stride(from: -0.8, through: 0.8, by: 0.2) {
            for lift in [0.0, 7.0] {
                for sy in [0.94, 1.0, 1.06] {
                    let p = ChibiPose(legL: leg, legR: -leg, liftL: lift, liftR: 0, armL: armL, armR: -armL, torsoSY: sy)
                    worst = worst.union(ChibiBodyPainter.inkBounds(p).offsetBy(dx: K.winW / 2, dy: K.feetY))
                }
            }
        }
    }
    #expect(window.contains(worst), "窗口 \(window) 装不下 \(worst)")
}

/// 每张部件图都和它的范围一样大，而且白色贴纸底比彩色本体大一圈（四周都露出描边）
@Test func spritesMatchTheirRects() {
    let sp = ChibiBodyPainter(shirt: PetDefaults.shirt, skin: PetDefaults.skin).sprites()
    let pairs = [(sp.torso, sp.torsoWhite), (sp.legL, sp.legLWhite), (sp.legR, sp.legRWhite), (sp.arm, sp.armWhite)]
    for (color, white) in pairs {
        for s in [color, white] {
            #expect(s.image.width == Int(s.rect.width * ChibiBodyPainter.scale))
            #expect(s.image.height == Int(s.rect.height * ChibiBodyPainter.scale))
        }
        #expect(white.rect.insetBy(dx: 1, dy: 1).contains(color.rect))
    }
}

/// 每帧只允许复用创建时的图像（含预生成手型），回到待机时每层必须恢复原图。
@MainActor @Test(arguments: BodyCatalog.all.map(\.id))
func animatingDoesNotRedraw(_ style: PetStyle) {
    let px = Bitmap.render(8, 8) { $0.setFillColor(.white); $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    let rig = RigFactory.make(style, PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true))
    func images() -> [CGImage] {
        func all(_ l: CALayer) -> [CALayer] { [l] + (l.sublayers ?? []).flatMap(all) }
        return all(rig.root).compactMap { $0.contents }.map { $0 as! CGImage }
    }
    let before = images()
    #expect(before.count >= 1)
    let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .falling, .eating, .excited, .docked,
                            .sitting, .lying, .rolling, .stretching]
    let cached = (rig as? ChibiRig)?.arms.values.flatMap { [$0.color.image, $0.white.image] } ?? []
    for (i, m) in (modes + [.idle]).enumerated() {
        rig.update(RigState(mode: m, t: Double(i) * 0.37, modeTime: 0.2, facing: 1, walkPhase: Double(i), squash: 1, swing: 0.2,
                            reveal: 1, perched: i % 2 == 0, variant: i))
        let frame = images()
        #expect(frame.count == before.count)
        for (base, current) in zip(before, frame) where base !== current {
            #expect(cached.contains { $0 === current })
        }
    }
    let after = images()
    #expect(after.count == before.count && zip(before, after).allSatisfy { $0 === $1 })
}

/// 大头Q版的部件数没变：5 个部件 × 白底 / 彩色 + 头
@MainActor @Test func chibiRigHasTenBodyLayers() {
    let px = Bitmap.render(8, 8) { $0.setFillColor(.white); $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    let rig = ChibiRig(assets: PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true))
    #expect(rig.root.sublayers!.flatMap { $0.sublayers ?? [] }.compactMap { $0.contents }.count == 10)
}

/// 猫猫：动作里用到的角度范围都扫一遍，爪子、尾巴、描边、投影都要在窗口里
@Test func everyCatPoseFitsInsideWindow() {
    let window = CGRect(x: 0, y: 0, width: K.winW, height: K.winH)
    var worst = CGRect.null
    for paw in stride(from: -2.8, through: 2.8, by: 0.2) {
        for tail in stride(from: -0.9, through: 0.8, by: 0.1) {   // 拖着甩的时候最低 -0.9
            for lift in [-3.0, 0.0, 7.0] {
                for sy in [0.9, 1.0, 1.03] {
                    let p = CatPose(pawL: paw, pawR: -paw, liftL: lift, liftR: 0, hindL: lift, hindR: 0, tail: tail, bodySY: sy)
                    worst = worst.union(CatBodyPainter.inkBounds(p).offsetBy(dx: K.winW / 2, dy: K.feetY))
                }
            }
        }
    }
    #expect(window.contains(worst), "窗口 \(window) 装不下 \(worst)")
}

/// 团子：拉长、压扁、小手抬到最高都在窗口里
@Test func everyMochiPoseFitsInsideWindow() {
    let window = CGRect(x: 0, y: 0, width: K.winW, height: K.winH)
    var worst = CGRect.null
    for hand in stride(from: -0.6, through: 2.4, by: 0.2) {
        for (sx, sy) in [(0.9, 1.12), (1.0, 1.0), (1.12, 0.86)] {
            for foot in [-3.0, 0.0, 2.0] {
                let p = MochiPose(sx: sx, sy: sy, handL: hand, handR: hand, footL: foot, footR: foot)
                worst = worst.union(MochiBodyPainter.inkBounds(p).offsetBy(dx: K.winW / 2, dy: K.feetY))
            }
        }
    }
    #expect(window.contains(worst), "窗口 \(window) 装不下 \(worst)")
}

/// 团子的颜色：黑白灰 → 樱花粉；肤色、棕色 → 糯米白（不会像光着身子）；其它按色相挑最接近的粉彩色
@Test func mochiColorsArePastel() {
    typealias M = MochiBodyPainter
    #expect(M.pastel(RGB(r: 0.12, g: 0.12, b: 0.14)) == M.sakura)
    #expect(M.pastel(RGB(r: 0.95, g: 0.95, b: 0.94)) == M.sakura)
    #expect(M.pastel(RGB(r: 0.62, g: 0.5, b: 0.44)) == M.rice)
    #expect(M.pastel(RGB(r: 0.86, g: 0.22, b: 0.24)) == M.sakura)
    #expect(M.pastel(RGB(r: 0.25, g: 0.33, b: 0.55)) == M.sky)
    #expect(M.pastel(RGB(r: 0.45, g: 0.7, b: 0.45)) == M.matcha)
    #expect(M.pastel(RGB(r: 0.96, g: 0.78, b: 0.3)) == M.lemon)
}

/// 西装：领带和外套颜色太近时调亮（藏青衬衫配藏青西装也看得见领带）
@Test func suitTieStandsOutFromJacket() {
    let jacket = RGB(r: 0.20, g: 0.23, b: 0.31)
    let pal = ChibiPalette(outfit: .suit, main: jacket, accent: RGB(r: 0.22, g: 0.26, b: 0.36), skin: PetDefaults.skin)
    let tieLum = pal.accent.components!.prefix(3).reduce(0, +) / 3
    #expect(tieLum > 0.45)
}

/// 颜色规则：蓝色系衣服换卡其裤；深色衣服用浅色线稿
@Test func paletteKeepsPartsDistinguishable() {
    let navy = ChibiPalette(shirt: RGB(r: 0.25, g: 0.33, b: 0.55), skin: PetDefaults.skin)
    let red = ChibiPalette(shirt: RGB(r: 0.86, g: 0.22, b: 0.24), skin: PetDefaults.skin)
    #expect(navy.pantsTop != red.pantsTop)               // 一个卡其、一个牛仔蓝
    let black = ChibiPalette(shirt: RGB(r: 0.1, g: 0.1, b: 0.1), skin: PetDefaults.skin)
    let lineLum = black.shirtLine.components!.prefix(3).reduce(0, +) / 3
    #expect(lineLum > 0.3)                               // 黑衣服的线稿是亮的
}

@MainActor @Test func photoHandsFollowActionAndReturnToRest() {
    let px = Bitmap.render(8, 8) { $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    let assets = PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)
    for style in [PetStyle.hoodie, .suit, .uniform] {
        let rig = ChibiRig(assets: assets, template: BodyCatalog.template(style))
        func check(_ mode: PetMode, _ left: PhotoHand, _ right: PhotoHand, prop: PropKind? = nil, facing: CGFloat = 1) {
            rig.update(RigState(mode: mode, t: 0.45, modeTime: 0.1, facing: facing, walkPhase: 0,
                                squash: 1, swing: 0, reveal: 1, holding: prop))
            #expect(rig.hands.0 == left)
            #expect(rig.hands.1 == right)
        }
        check(.idle, .rest, .rest)
        check(.happy, .open, .open)
        check(.eating, .grip, .grip)
        check(.docked, .open, .rest, facing: -1)
        check(.docked, .rest, .open)
        check(.happy, .grip, .rest, prop: .fan)
        check(.happy, .rest, .grip, prop: .sign)
        check(.idle, .grip, .grip, prop: .book)
        check(.idle, .open, .open, prop: .keyboard)
        check(.idle, .rest, .rest)
    }
}

/// 头和领口之间露出的是脖子（皮肤色），不是空的，也没有衣服轮廓线横穿过去
@Test func neckFillsGapBetweenHeadAndCollar() {
    for (outfit, main) in [(BodyOutfit.hoodie, RGB(r: 0.3, g: 0.4, b: 0.6)), (.suit, RGB(r: 0.2, g: 0.23, b: 0.31)), (.tracksuit, RGB(r: 0.97, g: 0.97, b: 0.96))] {
        let pal = ChibiPalette(outfit: outfit, main: main, accent: RGB(r: 0.2, g: 0.36, b: 0.72), skin: PetDefaults.skin)
        let torso = ChibiBodyPainter(pal).sprites().torso
        let k = ChibiBodyPainter.scale
        let px = Bitmap.render(torso.image.width, torso.image.height) {
            $0.draw(torso.image, in: CGRect(x: 0, y: 0, width: torso.image.width, height: torso.image.height))
        }
        let data = px.dataProvider!.data! as Data
        for y: CGFloat in stride(from: 53, through: 62, by: 0.5) {
            let row = px.height - 1 - Int((y - ChibiBodyPainter.hemY - torso.rect.minY) * k), col = Int(-torso.rect.minX * k)
            let i = row * px.bytesPerRow + col * 4
            let (a, b, c, d) = (data[i], data[i + 1], data[i + 2], data[i + 3])
            #expect(max(a, d) > 250)                                  // 不透明
            #expect(max(a, b, c) > 90 && a != c, "\(outfit) y=\(y)")   // 有颜色，不是黑线
        }
    }
}

/// 三种手型都有拇指（比拳头本身宽），张手时拇指在外侧朝上
@Test func photoHandsKeepReadableThumb() {
    #expect(PhotoHand.rest.path.boundingBoxOfPath.maxX > 5.2)
    #expect(PhotoHand.grip.path.boundingBoxOfPath.maxX > 5)
    var out = CGAffineTransform(rotationAngle: -1.6)                  // 左手往外抬平
    let open = PhotoHand.open.path.copy(using: &out)!.boundingBoxOfPath
    #expect(open.maxY > 7)
}
