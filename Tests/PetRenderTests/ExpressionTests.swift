import CoreGraphics
import QuartzCore
import Testing
import PetCore
@testable import PetRender

private func state(_ m: PetMode, t: Double = 10, modeTime: Double = 1, talking: Bool = false, seed: Double = 0) -> RigState {
    RigState(mode: m, t: t, modeTime: modeTime, facing: 1, walkPhase: 0, squash: 1, swing: 0, talking: talking, blinkSeed: seed)
}

/// 9 张纯色小图当表情（只看换的是哪张）
private func faceAssets() -> PetAssets {
    let imgs = (0..<9).map { i in
        Bitmap.render(60, 60) { $0.setFillColor(CGColor(gray: CGFloat(i) / 9, alpha: 1)); $0.fill(CGRect(x: 0, y: 0, width: 60, height: 60)) }
    }
    return PetAssets(head: imgs[0], body: imgs[0], shirt: RGB(r: 0.3, g: 0.4, b: 0.8), skin: RGB(r: 1, g: 0.85, b: 0.75),
                     hasFace: true, face: FaceFrames(images: imgs))
}

/// 眨眼：常常睁着（大约 95% 的时间），但每 4 秒里至少眨一次；一次很短
@Test func blinkIsRegularAndShort() {
    var closedOrHalf = 0, total = 0
    var t = 0.0
    var lastBlink = -1.0, longestGap = 0.0, run = 0.0, longestRun = 0.0
    while t < 120 {
        let e = Expression.blink(t)
        total += 1
        if e != .open {
            closedOrHalf += 1
            if lastBlink >= 0 { longestGap = max(longestGap, t - lastBlink) }
            lastBlink = t; run += 0.01; longestRun = max(longestRun, run)
        } else { run = 0 }
        t += 0.01
    }
    let frac = Double(closedOrHalf) / Double(total)
    #expect(frac > 0.02 && frac < 0.1, "眨眼时间占 \(frac)")
    #expect(longestGap < 7.3, "最长 \(longestGap) 秒没眨眼")
    #expect(longestRun <= 0.22, "一次眨眼 \(longestRun) 秒")
}

/// 几只桌宠错开眨眼：种子不同，同一时刻不一定一样
@Test func blinkSeedShiftsTiming() {
    var differ = 0
    for i in 0..<2000 {
        let t = Double(i) * 0.01
        if Expression.blink(t) != Expression.blink(t + 37.3) { differ += 1 }
    }
    #expect(differ > 10)
}

/// 每种状态的表情
@Test func expressionPerMode() {
    #expect(Expression.pick(state(.sleeping)) == (.closed, .closed))
    #expect(Expression.pick(state(.happy)).1 == .big)
    #expect(Expression.pick(state(.dragging, modeTime: 0.2)) == (.open, .big))
    #expect(Expression.pick(state(.dragging, modeTime: 2)).1 == .small)
    #expect(Expression.pick(state(.falling)).1 == .big)
    #expect(Expression.pick(state(.rolling)) == (.closed, .small))
    // 伸懒腰伸到最开：打哈欠
    #expect(Expression.pick(state(.stretching, modeTime: 0.95)) == (.closed, .big))
    #expect(Expression.pick(state(.idle)).1 == .closed)
}

/// 吃东西：嘴一张一合
@Test func eatingChews() {
    let mouths = Set(stride(from: 0.0, to: 1, by: 0.02).map { Expression.pick(state(.eating, modeTime: $0)).1 })
    #expect(mouths == [.closed, .small])
}

/// 说话：嘴动；不说话就闭着
@Test func talkingMovesMouth() {
    let talk = stride(from: 10.0, to: 11, by: 0.02).map { Expression.pick(state(.idle, t: $0, talking: true)).1 }
    #expect(Set(talk) == [.closed, .small])
    let quiet = stride(from: 10.0, to: 11, by: 0.02).map { Expression.pick(state(.idle, t: $0)).1 }
    #expect(Set(quiet) == [.closed])
}

/// 三副带照片头的骨架都跟着换表情；没有表情图时不换（faceShown 是 nil）
@MainActor @Test func rigsShowExpressions() {
    let a = faceAssets()
    for style in [PetStyle.hoodie, .cat, .mochi] {
        let rig = RigFactory.make(style, a)
        rig.update(state(.sleeping))
        #expect(rig.faceShown == 6, "\(style) 睡觉应该闭眼闭嘴")
        rig.update(state(.happy, t: 1.8))
        #expect(rig.faceShown.map { $0 % 3 } == 2, "\(style) 开心应该张大嘴")
    }
    var plain = a
    plain.face = nil
    let rig = RigFactory.make(.hoodie, plain)
    rig.update(state(.sleeping))
    #expect(rig.faceShown == nil)
    #expect(RigFactory.make(.paper, a).faceShown == nil)    // 纸片人用的是全身照的表情
    // 纸片人：全身照有表情图时跟着换
    var paperAssets = a
    paperAssets.bodyFace = a.face
    let paper = RigFactory.make(.paper, paperAssets)
    paper.update(state(.sleeping))
    #expect(paper.faceShown == 6)
    paper.update(state(.happy, t: 1.8))
    #expect(paper.faceShown.map { $0 % 3 } == 2)
}
