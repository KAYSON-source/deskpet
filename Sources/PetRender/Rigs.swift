import AppKit
import PetCore

/// 大头Q版小人（卫衣 / 西装 / 校服）：照片里抠出的头 + 程序画的小身体
@MainActor final class ChibiRig: PetRig {
    let root = CALayer()
    private let headL = HeadLayer()
    private var head: CALayer { headL.layer }
    /// 身体：每个部件一张图层，由 Core Animation 转动 / 移动（每帧不画图）。
    /// 白色贴纸底单独一组叠在所有彩色部件下面，这一组带投影，所以描边是一整圈连起来的，和照片头的贴纸风格一致
    private let torso = StickerPart(), legL = StickerPart(), legR = StickerPart(), armL = StickerPart(), armR = StickerPart()
    private let neckY: CGFloat = 50
    private let template: BodyTemplate

    var headRect: CGRect { headL.rect(neckY: neckY) }
    var hitRect: CGRect { CGRect(x: -38, y: 0, width: 76, height: neckY + 8) }

    init(assets: PetAssets, template: BodyTemplate = BodyCatalog.template(.hoodie)) {
        self.template = template
        // 从后往前：腿 → 身体 → 手臂
        StickerBody([legL, legR, torso, armL, armR]).add(to: root)
        head.position = CGPoint(x: 0, y: neckY)       // 绕脖子转
        root.addSublayer(head)
        setAssets(assets)
        pose(ChibiPose())
    }

    func setAssets(_ a: PetAssets) {
        headL.set(a.head)
        let pal = ChibiPalette(outfit: template.outfit, main: template.main.resolve(shirt: a.shirt),
                               accent: template.accent.resolve(shirt: a.shirt), skin: a.skin)
        let sp = ChibiBodyPainter(pal).sprites()
        torso.set(StickerPair(color: sp.torso, white: sp.torsoWhite))
        legL.set(StickerPair(color: sp.legL, white: sp.legLWhite))
        legR.set(StickerPair(color: sp.legR, white: sp.legRWhite))
        armL.set(StickerPair(color: sp.arm, white: sp.armWhite))
        armR.set(StickerPair(color: sp.arm, white: sp.armWhite))
    }

    /// 把身体各部件摆成这个姿势
    private func pose(_ p: ChibiPose) {
        typealias P = ChibiBodyPainter
        torso.place(P.torsoPivot, CGAffineTransform(scaleX: 1, y: p.torsoSY))
        legL.place(P.hipPivot(side: -1, lift: p.liftL), CGAffineTransform(rotationAngle: p.legL))
        legR.place(P.hipPivot(side: 1, lift: p.liftR), CGAffineTransform(rotationAngle: p.legR))
        armL.place(P.shoulderPivot(side: -1, torsoSY: p.torsoSY), CGAffineTransform(rotationAngle: p.armL))
        armR.place(P.shoulderPivot(side: 1, torsoSY: p.torsoSY), CGAffineTransform(rotationAngle: p.armR))
    }

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(t * 2.4))   // 呼吸
        var legA: CGFloat = 0, aL: CGFloat = -0.14, aR: CGFloat = 0.14
        var tilt: CGFloat = 0, bob: CGFloat = 0, headDY: CGFloat = 0, torsoSY: CGFloat = 1
        var liftL: CGFloat = 0, liftR: CGFloat = 0, walkLean: CGFloat = 0, lean: CGFloat = 0

        switch s.mode {
        case .idle:
            aL = -0.14 - br * 0.05; aR = 0.14 + br * 0.05
            tilt = CGFloat(sin(t * 0.9)) * 0.05; torsoSY = 1 + br * 0.025; headDY = br * 1.0
        case .walking:
            let p = CGFloat(sin(s.walkPhase))
            // 两条腿轮流抬起（正面视角下比剪刀式摆腿自然，不会交叉）
            liftL = max(0, p) * 7; liftR = max(0, -p) * 7
            walkLean = -s.facing * 0.12
            aL = -0.12 - p * 0.45; aR = 0.12 - p * 0.45
            bob = abs(p) * 3
            tilt = -s.facing * 0.07 + p * 0.03
        case .sleeping:
            let b2 = CGFloat(sin(t * 1.3))
            tilt = 0.38; headDY = -4 + b2 * 1.2; torsoSY = 1 + b2 * 0.03
            aL = -0.06; aR = 0.06
        case .dragging:
            let w = CGFloat(sin(t * 10))
            legA = w * 0.35 + s.swing * 0.5
            aL = -2.3 + w * 0.35; aR = 2.3 + w * 0.35
            tilt = -s.swing * 0.35
        case .falling:
            let w = CGFloat(sin(t * 14))
            aL = -2.1 + w * 0.2; aR = 2.1 - w * 0.2; legA = -0.25
        case .eating:
            let c = abs(CGFloat(sin(s.modeTime * 13)))
            headDY = -c * 5
            aL = 1.15 + c * 0.12; aR = -1.15 - c * 0.12     // 两只手捧在胸前
            tilt = CGFloat(sin(s.modeTime * 6)) * 0.05
        case .happy:
            let w = CGFloat(sin(t * 12))
            aL = -2.5 + w * 0.35; aR = 2.5 + w * 0.35
            tilt = CGFloat(sin(t * 9)) * 0.13
            bob = abs(CGFloat(sin(t * 9))) * 7
        case .excited:
            let w = CGFloat(sin(t * 9))
            aL = -1.1 + w * 0.15; aR = 1.1 - w * 0.15
            bob = abs(CGFloat(sin(t * 8))) * 3
            tilt = CGFloat(sin(t * 5)) * 0.06
        case .docked:
            // 身子往屏幕里歪，像从墙后面探头
            lean = -s.facing * 0.16
            tilt = -s.facing * 0.12 + CGFloat(sin(t * 0.9)) * 0.03
            torsoSY = 1 + br * 0.025
            if s.reveal > 0.5 {   // 探出头时，靠里的那只手挥一挥
                let wave = -1.8 + CGFloat(sin(t * 12)) * 0.35
                if s.facing < 0 { aL = wave } else { aR = -wave }
            }
        }

        pose(ChibiPose(legL: legA + walkLean, legR: -legA + walkLean, liftL: liftL, liftR: liftR,
                       armL: aL, armR: aR, torsoSY: torsoSY))
        head.position = CGPoint(x: 0, y: neckY + headDY)
        head.setAffineTransform(CGAffineTransform(rotationAngle: tilt))
        // 落地挤压：变矮的同时变宽，以脚底为支点
        root.setAffineTransform(CGAffineTransform(translationX: 0, y: bob).rotated(by: lean).scaledBy(x: 2 - s.squash, y: s.squash))
    }
}

/// 路线 B：纸片人 —— 整张抠图，靠挤压拉伸、弹跳、摇摆动起来
@MainActor final class PaperRig: PetRig {
    let root = CALayer()
    private let img = CALayer()
    private var size = CGSize(width: 150, height: 190)

    var headRect: CGRect { CGRect(x: -size.width * 0.4, y: size.height * 0.6, width: size.width * 0.8, height: size.height * 0.4) }
    var hitRect: CGRect { CGRect(x: -size.width / 2, y: 0, width: size.width, height: size.height) }

    init(assets: PetAssets) {
        img.anchorPoint = CGPoint(x: 0.5, y: 0)
        img.position = .zero
        img.contentsGravity = .resizeAspect
        img.minificationFilter = .trilinear
        root.addSublayer(img)
        setAssets(assets)
    }

    func setAssets(_ a: PetAssets) {
        let iw = CGFloat(a.body.width), ih = CGFloat(a.body.height)
        let s = min(150 / iw, 190 / ih)
        size = CGSize(width: iw * s, height: ih * s)
        img.bounds = CGRect(origin: .zero, size: size)
        img.contents = a.body
    }

    func update(_ s: RigState) {
        CATransaction.begin(); CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        let t = s.t
        let br = CGFloat(sin(t * 2.4))
        var hop: CGFloat = 0, rot: CGFloat = 0, sx: CGFloat = 1, sy: CGFloat = 1

        switch s.mode {
        case .idle:
            sy = 1 + br * 0.025; sx = 1 - br * 0.015; rot = CGFloat(sin(t * 0.8)) * 0.03
        case .walking:
            // 一蹦一蹦地走：落地瞬间压扁
            let p = s.walkPhase * 0.5
            let up = abs(CGFloat(sin(p)))
            hop = up * 14
            let contact = 1 - up
            sy = 1 - contact * 0.08; sx = 1 + contact * 0.06
            rot = -s.facing * 0.06 + CGFloat(sin(p * 2)) * 0.03
        case .sleeping:
            rot = 0.18; sy = 0.94 + CGFloat(sin(t * 1.3)) * 0.02
        case .dragging:
            rot = -s.swing * 0.5 + CGFloat(sin(t * 8)) * 0.08
            sy = 1.06; sx = 0.95
        case .falling:
            sy = 1.05; rot = CGFloat(sin(t * 12)) * 0.1
        case .eating:
            let c = abs(CGFloat(sin(s.modeTime * 13)))
            sy = 1 - c * 0.07; sx = 1 + c * 0.05
        case .happy:
            hop = abs(CGFloat(sin(t * 9))) * 16; rot = CGFloat(sin(t * 9)) * 0.1
        case .excited:
            sy = 1 + abs(CGFloat(sin(t * 8))) * 0.06; rot = CGFloat(sin(t * 5)) * 0.05
        case .docked:
            rot = -s.facing * 0.2 + CGFloat(sin(t * 0.9)) * 0.02
            sy = 1 + br * 0.02
            if s.reveal > 0.5 { hop = abs(CGFloat(sin(t * 7))) * 5 }
        }

        sy *= s.squash
        sx *= 2 - s.squash
        root.setAffineTransform(CGAffineTransform(translationX: 0, y: hop).rotated(by: rot).scaledBy(x: sx, y: sy))
    }
}
