import CoreGraphics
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

/// 动起来的时候只是转动、移动图层，不重画任何部件图（每帧画图会让 CPU 占用翻几倍）
@MainActor @Test func animatingDoesNotRedraw() {
    let px = Bitmap.render(8, 8) { $0.setFillColor(.white); $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    let rig = ChibiRig(assets: PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true))
    func images() -> [CGImage] {
        rig.root.sublayers!.flatMap { $0.sublayers ?? [] }.compactMap { $0.contents }.map { $0 as! CGImage }
    }
    let before = images()
    #expect(before.count == 10)
    let modes: [PetMode] = [.idle, .walking, .happy, .sleeping, .dragging, .falling, .eating, .excited, .docked]
    for (i, m) in modes.enumerated() {
        rig.update(RigState(mode: m, t: Double(i) * 0.37, modeTime: 0.2, facing: 1, walkPhase: Double(i), squash: 1, swing: 0.2, reveal: 1))
    }
    let after = images()
    #expect(after.count == before.count && zip(before, after).allSatisfy { $0 === $1 })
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
