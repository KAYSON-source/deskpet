import CoreGraphics
import QuartzCore
import Testing
import PetCore
@testable import PetRender

/// 把 rig 摆成某个状态，画进一个和桌宠窗口一样大的透明图，返回画出来的东西占的范围（像素 = 点）
@MainActor private func inkBox(_ rig: PetRig, _ s: RigState) -> CGRect {
    let w = Int(K.winW), h = Int(K.winH)
    let host = CALayer()
    host.bounds = CGRect(x: 0, y: 0, width: K.winW, height: K.winH)
    rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
    host.addSublayer(rig.root)
    rig.update(s)
    let c = Bitmap.context(w, h)
    host.render(in: c)
    rig.root.removeFromSuperlayer()
    let px = c.data!.assumingMemoryBound(to: UInt8.self)
    var box = CGRect.null
    for y in 0..<h {
        for x in 0..<w where px[(y * c.bytesPerRow) + x * 4 + 3] > 8 {
            box = box.union(CGRect(x: x, y: h - 1 - y, width: 1, height: 1))
        }
    }
    return box
}

/// 一张又高又宽的头（照片能抠出的最大的头），最容易出界
@MainActor private func bigAssets() -> PetAssets {
    let head = Bitmap.render(128, 124) { $0.setFillColor(.black); $0.fill(CGRect(x: 0, y: 0, width: 128, height: 124)) }
    let body = Bitmap.render(150, 190) { $0.setFillColor(.black); $0.fill(CGRect(x: 0, y: 0, width: 150, height: 190)) }
    return PetAssets(head: head, body: body, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)
}

/// 新动作（坐、趴、打滚整整一圈、伸懒腰、坐在窗口边上晃腿）每种造型都不会被窗口切掉
@MainActor @Test(arguments: BodyCatalog.all.map(\.id))
func newActionsFitInsideWindow(_ style: PetStyle) {
    let rig = RigFactory.make(style, bigAssets())
    let window = CGRect(x: 0, y: 0, width: K.winW, height: K.winH).insetBy(dx: 1, dy: 1)
    var states: [RigState] = []
    for t in stride(from: 0.0, through: 2.0, by: 0.25) {
        for perched in [false, true] {
            states.append(RigState(mode: .sitting, t: t, modeTime: 1, facing: 1, walkPhase: 0, squash: 1, swing: 0, perched: perched))
        }
        for v in [0, 1] {
            for f: CGFloat in [-1, 1] {
                states.append(RigState(mode: .lying, t: t, modeTime: 2, facing: f, walkPhase: 0, squash: 1, swing: 0, variant: v))
            }
        }
        states.append(RigState(mode: .stretching, t: t, modeTime: 0.9, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    }
    for phase in stride(from: 0.0, through: 40.0, by: 1.0) {   // 滚一整圈多
        states.append(RigState(mode: .rolling, t: 0, modeTime: 0, facing: 1, walkPhase: phase, squash: 1, swing: 0))
    }
    var worst = CGRect.null
    for s in states { worst = worst.union(inkBox(rig, s)) }
    #expect(window.contains(worst), "\(style.rawValue)：窗口 \(window) 装不下 \(worst)")
}

/// 打滚、趴下时贴着地：最低点在脚底那条线附近（不会悬空，也不会陷到地下）
@MainActor @Test(arguments: BodyCatalog.all.map(\.id))
func rollingAndLyingStayOnTheGround(_ style: PetStyle) {
    let rig = RigFactory.make(style, bigAssets())
    var states = (0..<16).map { RigState(mode: .rolling, t: 0, modeTime: 0, facing: 1, walkPhase: Double($0) * 2.5, squash: 1, swing: 0) }
    states += [0, 1].map { RigState(mode: .lying, t: 0, modeTime: 2, facing: 1, walkPhase: 0, squash: 1, swing: 0, variant: $0) }
    for s in states {
        let bottom = inkBox(rig, s).minY
        // 描边 + 投影大约 5 点；团子、Q版的手脚会稍微伸出去一点
        #expect(abs(bottom - (K.feetY - 4)) < 12, "\(style.rawValue) \(s.mode) 相位 \(s.walkPhase)：最低点 \(bottom)")
    }
}

/// 躺下 / 打滚时，能点到的范围跟着身体转（竖着的范围转成横着的）
@MainActor @Test func hitRectFollowsLyingBody() {
    let rig = RigFactory.make(.paper, bigAssets())
    rig.update(RigState(mode: .idle, t: 0, modeTime: 0, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    let standing = rig.hitRect
    rig.update(RigState(mode: .lying, t: 0, modeTime: 2, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    let lying = rig.hitRect
    #expect(standing.height > standing.width && lying.width > lying.height)
    rig.update(RigState(mode: .sitting, t: 0, modeTime: 2, facing: 1, walkPhase: 0, squash: 1, swing: 0))
    #expect(rig.hitRect == standing)   // 别的动作不转（躲边时窗口位置靠它算，转来转去会抖）
}

/// 伸懒腰：慢慢伸开、保持、收回来，结束时回到原样
@Test func stretchEnvelope() {
    func k(_ t: Double) -> CGFloat { RigState(mode: .stretching, t: 0, modeTime: t, facing: 1, walkPhase: 0, squash: 1, swing: 0).stretchAmount }
    #expect(k(0) == 0 && k(1) == 1 && k(RigState.stretchLength) == 0)
    #expect(k(0.2) > 0 && k(0.2) < 1 && k(1.7) > 0 && k(1.7) < 1)
}

/// 侧躺 / 打滚的旋转：不转时就是原样；转任何角度，轮廓的最低点都正好贴地
@Test func groundedRotationKeepsLowestPointOnGround() {
    let oval = Bitmap.render(60, 55) { $0.setFillColor(.black); $0.fillEllipse(in: CGRect(x: 0, y: 0, width: 60, height: 55)) }
    let f = Figure(head: (oval, CGRect(x: -60, y: 50, width: 120, height: 110)), body: CGRect(x: -30, y: 0, width: 60, height: 52))
    #expect(f.points.count > 40)
    #expect(f.grounded(0) == .identity)
    for a in stride(from: -6.0, through: 6.0, by: 0.37) {
        let t = f.grounded(CGFloat(a))
        #expect(abs(f.points.map { $0.applying(t).y }.min()!) < 0.001)
    }
}

/// 默认角色用真实图层检查六套造型和十四组动作，包括说话和整圈翻滚。
@MainActor @Test(arguments: BodyCatalog.all.map(\.id))
func dangoMotionFitsWindow(_ style: PetStyle) {
    var assets = bigAssets()
    assets.isDango = true
    let rig = RigFactory.make(style, assets)
    let window = CGRect(x: 1, y: 1, width: K.winW-2, height: K.winH-2)
    let modes: [PetMode] = [.idle, .walking, .happy, .eating, .sitting, .sleeping, .stretching,
                            .happy, .dragging, .falling, .lying, .rolling, .docked, .idle]
    for (index, mode) in modes.enumerated() {
        for frame in 0..<(mode == .rolling ? 36 : 3) {
            let age = Double(frame) * 0.1 + (index == 2 ? 0.2 : 0.77)
            let phase = mode == .rolling ? Double(frame) : age * 4
            let state = RigState(mode: mode, t: age, modeTime: age, facing: frame == 0 ? -1 : 1,
                                 walkPhase: phase, squash: mode == .falling ? 1.23 : 1, swing: 0.9,
                                 reveal: 1, perched: mode == .sitting && frame == 1, talking: index == 13)
            let box = inkBox(rig, state)
            #expect(!box.isEmpty && window.contains(box), "\(style) \(mode) \(frame) \(box)")
            let visible = rig.headRect.union(rig.hitRect).offsetBy(dx: K.winW/2, dy: K.feetY)
            #expect(visible.intersects(box))
        }
    }
}

@MainActor @Test func stickerPlacementKeepsBothLayersInSync() {
    let part = StickerPart()
    let image = Bitmap.render(8, 8) { $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    let sprite = ChibiSprite(image: image, rect: CGRect(x: -4, y: -2, width: 8, height: 8))
    let pair = StickerPair(color: sprite, white: sprite)
    part.set(pair)
    let a = CGPoint(x: -3.25, y: 17)
    let b = CGPoint(x: -3.249, y: 17)
    let turn = CGAffineTransform(rotationAngle: 0.125)
    for (point, transform) in [(a, turn), (a, turn), (b, turn), (b, .identity), (a, .identity)] {
        part.place(point, transform)
        for layer in [part.white, part.color] {
            #expect(abs(layer.position.x - point.x) < 0.00001)
            #expect(abs(layer.affineTransform().a - transform.a) < 0.00001)
            #expect(abs(layer.affineTransform().b - transform.b) < 0.00001)
        }
    }
    part.isHidden = true
    part.set(pair)
    part.place(a, .identity)
    #expect(part.white.isHidden && part.color.isHidden)
    part.isHidden = false
    #expect(!part.white.isHidden && !part.color.isHidden)
}

@MainActor @Test func transparentCatGroundsVisibleEarsAfterHatRemoval() throws {
    let head = Bitmap.render(128, 128) {
        $0.setFillColor(.black)
        $0.fillEllipse(in: CGRect(x: 9, y: 9, width: 110, height: 110))
    }
    let cat = RigFactory.make(.cat, PetAssets(head: head, body: head, shirt: PetDefaults.shirt,
                                               skin: PetDefaults.skin, hasFace: true))
    let ears = try #require(cat.root.sublayers?.first { $0.name == "photo.cat.ears" })
    cat.setOutfit(Outfit(hat: .party))
    #expect(ears.isHidden)
    cat.setOutfit(Outfit())
    #expect(!ears.isHidden)
    var low = CGFloat.infinity
    for i in 0...180 {
        let state = RigState(mode: .rolling, t: 0.2, modeTime: 1, facing: 1,
                             walkPhase: Double(i) * 0.2, squash: 1, swing: 0)
        low = min(low, inkBox(cat, state).minY - K.feetY)
    }
    #expect(low > -12)
}

@MainActor @Test func interruptedChibiPoseKeepsHitRegions() {
    for style: PetStyle in [.hoodie, .suit, .uniform] {
        let rig = RigFactory.make(style, bigAssets())
        for variant in 0...1 {
            for facing: CGFloat in [-1, 1] {
                var s = RigState(mode: .sitting, t: 4, modeTime: 1, facing: facing,
                                 walkPhase: 0, squash: 1, swing: 0, variant: variant)
                rig.update(s)
                for mode: PetMode in [.lying, .idle, .sitting] {
                    let body = rig.hitRect, head = rig.headRect
                    s.mode = mode
                    s.modeTime = 0
                    rig.update(s)
                    #expect(rig.hitRect == body)
                    #expect(rig.headRect == head)
                    s.modeTime = 0.1
                    rig.update(s)
                }
            }
        }
    }
}

@MainActor @Test func eatingFistsStayApartThroughoutChew() {
    let fist = PhotoHand.grip.path
    let pivot = ChibiBodyPainter.shoulderPivot(side: -1, torsoSY: 1)
    for i in 0...100 {
        let angle = ChibiRig.eatingAngle(CGFloat(i) / 100)
        var transform = CGAffineTransform(translationX: pivot.x, y: pivot.y).rotated(by: angle)
        let left = fist.copy(using: &transform)!
        // 右手为镜像，两侧描边各占半个线宽。
        #expect(-2 * left.boundingBoxOfPath.maxX > 1.1)
    }
}
