import CoreGraphics
import Foundation
import Testing
import PetCore
@testable import PetStudio

/// 一张 200×300 的「照片」：灰背景上一个蓝色的人（中间一块矩形），蒙版就是那块矩形
private func makeDraft(faceBox: CGRect? = nil) -> CutoutDraft {
    let w = 200, h = 300
    let src = Bitmap.render(w, h) { c in
        c.setFillColor(CGColor(gray: 0.8, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w, height: h))
        c.setFillColor(CGColor(srgbRed: 0.1, green: 0.3, blue: 0.8, alpha: 1)); c.fill(CGRect(x: 50, y: 50, width: 100, height: 200))
    }
    var mask = [UInt8](repeating: 0, count: w * h)
    for y in 50..<250 { for x in 50..<150 { mask[y * w + x] = 255 } }
    return CutoutDraft(source: src, mask: mask, faceBox: faceBox)
}

private func at(_ m: [UInt8], _ x: Int, _ y: Int, w: Int = 200) -> UInt8 { m[y * w + x] }

@MainActor @Test func brushErasesInsideAndLeavesOutside() {
    let e = CutoutEditor(draft: makeDraft())
    // 半径 = 长边 300 × 0.05 = 15 像素，点在 (100, 150)
    e.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.5))
    e.endStroke()
    #expect(at(e.mask, 100, 150) == 0)              // 中心擦干净
    #expect(at(e.mask, 100, 150 + 20) == 255)       // 半径外不动
    let edge = at(e.mask, 100, 150 + 12)            // 软边：擦了一部分
    #expect(edge > 0 && edge < 255)
    #expect(e.remainingFraction < 1 && e.remainingFraction > 0.9)
}

@MainActor @Test func brushRestoresOutsideTheAutoMask() {
    let e = CutoutEditor(draft: makeDraft())
    #expect(at(e.mask, 20, 20) == 0)
    e.beginStroke(erase: false, radius: 0.05, at: CGPoint(x: 0.1, y: 20.0 / 300))
    e.endStroke()
    #expect(at(e.mask, 20, 20) == 255)              // 背景被补回来
    #expect(e.remainingFraction > 1)
}

/// 同一笔来回涂：不会比涂一下更「重」（软边保持一样）
@MainActor @Test func goingBackAndForthInOneStrokeDoesNotHarden() {
    let once = CutoutEditor(draft: makeDraft())
    once.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.5)); once.endStroke()
    let many = CutoutEditor(draft: makeDraft())
    many.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.5))
    for _ in 0..<5 {
        many.continueStroke(to: CGPoint(x: 0.5, y: 0.52)); many.continueStroke(to: CGPoint(x: 0.5, y: 0.5))
    }
    many.endStroke()
    // 在笔画的「外侧」（x 方向）软边一样
    #expect(at(once.mask, 100 + 12, 150) == at(many.mask, 100 + 12, 150))
}

/// 拖着画出来的结果 = 存档里的笔画重放出来的结果（重新打开修图、算法升级重抠时都靠这个）
@MainActor @Test func liveStrokesMatchReplay() {
    let d = makeDraft()
    let e = CutoutEditor(draft: d)
    e.beginStroke(erase: true, radius: 0.03, at: CGPoint(x: 0.3, y: 0.3))
    for i in 1...20 { e.continueStroke(to: CGPoint(x: 0.3 + Double(i) * 0.02, y: 0.3 + Double(i) * 0.01)) }
    e.endStroke()
    e.beginStroke(erase: false, radius: 0.02, at: CGPoint(x: 0.1, y: 0.1))
    e.continueStroke(to: CGPoint(x: 0.2, y: 0.12))
    e.endStroke()
    #expect(e.mask == MaskPainter.replay(e.edits.strokes, on: d.autoMask, w: d.w, h: d.h))
    let reopened = CutoutEditor(draft: d, edits: e.edits)
    #expect(reopened.mask == e.mask)
}

@MainActor @Test func undoRedoAndReset() {
    let d = makeDraft()
    let e = CutoutEditor(draft: d)
    #expect(!e.canUndo && !e.canRedo)
    e.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.5)); e.endStroke()
    let afterOne = e.mask
    e.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.3)); e.endStroke()
    #expect(e.canUndo)
    e.undo()
    #expect(e.mask == afterOne && e.canRedo)
    e.redo()
    #expect(e.edits.strokes.count == 2 && !e.canRedo)
    e.resetStrokes()
    #expect(e.mask == d.autoMask && e.edits.strokes.isEmpty)
    #expect(e.remainingFraction == 1)
    e.undo()                                         // 「全部还原」也能撤销
    #expect(e.edits.strokes.count == 2 && e.canRedo)
    e.redo()
    #expect(e.edits.strokes.isEmpty)
    e.undo()
    // 新画一笔就清掉重做
    e.beginStroke(erase: false, radius: 0.02, at: CGPoint(x: 0.1, y: 0.1)); e.endStroke()
    #expect(!e.canRedo)
}

/// 没修过：render 用的就是自动抠图本身；擦掉下半身：全身贴纸变矮
@Test func renderFollowsEdits() throws {
    let d = makeDraft()
    let plain = try Matting.render(d, edits: CutoutEdits())
    #expect(plain.head === plain.body)               // 没有脸、没框头 → 整个人当头
    #expect(!plain.hasFace)
    #expect(plain.shirt.b > plain.shirt.r)

    var strokes: [CutoutStroke] = []
    for y in stride(from: 0.55, through: 0.85, by: 0.05) {
        strokes.append(CutoutStroke(erase: true, radius: 0.1, points: [CGPoint(x: 0.25, y: y), CGPoint(x: 0.75, y: y)]))
    }
    let cut = try Matting.render(d, edits: CutoutEdits(strokes: strokes))
    #expect(cut.body.height < plain.body.height - 40)
    #expect(cut.body.width == plain.body.width)

    // 全擦光：没东西可抠
    let all = CutoutStroke(erase: true, radius: 1.0, points: [CGPoint(x: 0.5, y: 0.5)])
    #expect(throws: MattingError.self) { try Matting.render(d, edits: CutoutEdits(strokes: [all])) }
}

/// 没有人脸时手动框头：头 = 框里那一块；有脸时默认用自动框，挪框会换内容
@MainActor @Test func headBoxDecidesTheHead() throws {
    let d = makeDraft()
    let box = CGRect(x: 0.25, y: 50.0 / 300, width: 0.5, height: 0.25)   // 人的上面一截
    let a = try Matting.render(d, edits: CutoutEdits(headBox: box))
    #expect(a.head !== a.body)
    #expect(a.head.height < a.body.height)
    let e = CutoutEditor(draft: d)
    #expect(e.headPreview() == nil)                 // 没框、没脸：没有单独的头
    #expect(e.autoHeadBox == nil)
    let s = e.suggestedHeadBox
    #expect(s.minY >= 50.0 / 300 - 0.01 && s.maxY < 0.6 && s.width > 0.2)
    e.headBox = box
    #expect(e.headPreview() != nil)

    // 有脸（Vision 坐标，原点左下）：自动框在脸周围，不会超出照片
    let fd = makeDraft(faceBox: CGRect(x: 0.35, y: 0.6, width: 0.3, height: 0.15))
    let fe = CutoutEditor(draft: fd)
    let auto = try #require(fe.autoHeadBox)
    #expect(auto.minX >= 0 && auto.maxX <= 1 && auto.minY >= 0 && auto.maxY <= 1)
    #expect(auto.contains(CGPoint(x: 0.5, y: 1 - 0.675)))   // 脸中心在框里
    #expect(fe.headPreview() != nil)
}

@Test func editsRoundTripThroughJSON() throws {
    let e = CutoutEdits(strokes: [CutoutStroke(erase: true, radius: 0.02, points: [CGPoint(x: 0.1, y: 0.2), CGPoint(x: 0.3, y: 0.4)])],
                        headBox: CGRect(x: 0.1, y: 0.1, width: 0.5, height: 0.4))
    let back = try JSONDecoder().decode(CutoutEdits.self, from: JSONEncoder().encode(e))
    #expect(back == e)
    #expect(CutoutEdits().isEmpty && !e.isEmpty)
}

@MainActor @Test func strokePreviewRestoresSharpPixelsOnRelease() async throws {
    let image = Bitmap.render(1200, 600) { c in
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: 1200, height: 600))
    }
    let editor = CutoutEditor(draft: CutoutDraft(source: image, masked: image, face: nil))
    editor.beginStroke(erase: true, radius: 0.05, at: CGPoint(x: 0.5, y: 0.5))
    let fast = await editor.preview(ghost: false, fast: true)
    #expect(fast?.width == 512 && fast?.height == 256)
    editor.endStroke()
    let sharp = await editor.preview(ghost: false, fast: false)
    let pixels = ImageKit.pixels(try #require(sharp))
    #expect(pixels.w == 1000 && pixels.h == 500)
    #expect(pixels.data[(250 * pixels.w + 500) * 4 + 3] == 0)
    let assets = await editor.makeAssets()
    #expect(assets != nil)
}
