import CoreGraphics
import Foundation
import Testing
import PetCore
@testable import PetUI

/// 假的修图编辑器：只记数，不真的抠图
@MainActor private final class FakeEditor: CutoutEditing {
    var imageSize = CGSize(width: 400, height: 600)
    var hasFace: Bool
    var autoHeadBox: CGRect? { hasFace ? CGRect(x: 0.3, y: 0.1, width: 0.4, height: 0.3) : nil }
    var suggestedHeadBox = CGRect(x: 0.25, y: 0.05, width: 0.5, height: 0.3)
    var headBox: CGRect?
    var strokes: [CutoutStroke]
    var redoStack: [CutoutStroke] = []
    var active: CutoutStroke?
    var remainingFraction = 1.0
    var edits: CutoutEdits { CutoutEdits(strokes: strokes, headBox: headBox) }

    init(hasFace: Bool = true, edits: CutoutEdits = CutoutEdits()) {
        self.hasFace = hasFace; self.strokes = edits.strokes; self.headBox = edits.headBox
    }
    var draw: ((Bool, Bool) async -> CGImage?)?
    func preview(ghost: Bool, fast: Bool) async -> CGImage? {
        await draw?(ghost, fast)
    }
    func headPreview() -> CGImage? { nil }
    var builds = 0
    var delayed: CheckedContinuation<Void, Never>?
    var pauseFirst = false
    var fail = false
    func makeAssets() async -> PetAssets? {
        builds += 1
        let attempt = builds
        if pauseFirst && attempt == 1 {
            await withCheckedContinuation { delayed = $0 }
        }
        if fail { return nil }
        let img = Bitmap.render(4 * attempt, 4) { _ in }
        return PetAssets(head: img, body: img, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: hasFace)
    }
    func beginStroke(erase: Bool, radius: Double, at p: CGPoint) { active = CutoutStroke(erase: erase, radius: radius, points: [p]) }
    func continueStroke(to p: CGPoint) { active?.points.append(p) }
    func endStroke() {
        guard let a = active else { return }
        strokes.append(a); active = nil; redoStack = []
        remainingFraction += a.erase ? -0.1 : 0.1
    }
    var canUndo: Bool { !strokes.isEmpty }
    var canRedo: Bool { !redoStack.isEmpty }
    func undo() { if let s = strokes.popLast() { redoStack.append(s); remainingFraction += s.erase ? 0.1 : -0.1 } }
    func redo() { if let s = redoStack.popLast() { strokes.append(s); remainingFraction += s.erase ? -0.1 : 0.1 } }
    func resetStrokes() { strokes = []; remainingFraction = 1 }
}

@MainActor private func waitFor(_ cond: () -> Bool) async {
    for _ in 0..<200 where !cond() { try? await Task.sleep(for: .milliseconds(10)) }
}

@MainActor @Test func wizardWalksThroughAllSteps() async {
    let m = DPCreateModel(defaultName: "桌宠 3", analyze: { _ in FakeEditor() })
    var created: DPNewPet?
    m.onCreate = { created = $0 }
    #expect(m.step == .photo && !m.canAdvance && m.name == "桌宠 3")
    m.load(URL(fileURLWithPath: "/tmp/x.jpg"))
    await waitFor { !m.analyzing }
    #expect(m.step == .touchUp && m.style == .hoodie)
    m.strokeBegan(at: CGPoint(x: 0.5, y: 0.5)); m.strokeMoved(to: CGPoint(x: 0.6, y: 0.5))
    #expect(!m.canAdvance)                           // 正在画的时候不能翻页
    m.strokeEnded()
    #expect(m.canUndo && m.canAdvance)
    m.next(); #expect(m.step == .head && m.headBox != nil && !m.headBoxIsCustom)
    m.next(); #expect(m.step == .outfit)
    m.next(); #expect(m.step == .identity && m.isLast)
    m.name = "  阿花 "
    m.personality = .clingy
    m.next()
    await waitFor { created != nil }
    #expect(created?.name == "阿花" && created?.personality == .clingy && created?.edits.strokes.count == 1)
}

@MainActor @Test func wizardWithoutFacePrefersPaperAndOptionalHeadBox() async {
    let m = DPCreateModel(analyze: { _ in FakeEditor(hasFace: false) })
    m.load(URL(fileURLWithPath: "/tmp/x.jpg"))
    await waitFor { !m.analyzing }
    #expect(m.style == .paper)
    m.next()
    #expect(m.headBox == nil)                        // 没脸又没框：整个人当头
    m.useHeadBox(true)
    #expect(m.headBoxIsCustom && m.headBox == CGRect(x: 0.25, y: 0.05, width: 0.5, height: 0.3))
    m.useHeadBox(false)
    #expect(m.headBox == nil)
}

@MainActor @Test func analyzeErrorStaysOnPhotoStep() async {
    struct Nope: LocalizedError { var errorDescription: String? { "照片里没找到人物" } }
    let m = DPCreateModel(analyze: { _ in throw Nope() })
    m.load(URL(fileURLWithPath: "/tmp/x.jpg"))
    await waitFor { !m.analyzing }
    #expect(m.step == .photo && m.error == "照片里没找到人物" && !m.canAdvance)
}

@MainActor @Test func editModeOnlyAsksWhenSomethingChanged() async {
    let saved = CutoutEdits(strokes: [CutoutStroke(erase: true, radius: 0.02, points: [.zero])])
    let m = DPCreateModel(mode: .edit(id: UUID(), name: "小胖"), analyze: { _ in FakeEditor(edits: saved) })
    #expect(m.steps == [.touchUp, .head] && m.name == "小胖")
    var closed = false
    m.onClose = { closed = true }
    m.load(URL(fileURLWithPath: "/tmp/x.jpg"))
    await waitFor { !m.analyzing }
    #expect(m.step == .touchUp && m.canUndo)
    m.requestCancel()
    #expect(closed && !m.confirmingCancel)           // 读回来的修改不算「改过」
    closed = false
    m.undo()
    m.requestCancel()
    #expect(!closed && m.confirmingCancel)
}

@Test func headBoxIsClampedAndPhotoMappingIsExact() {
    let c = DPCreateModel.clamp(CGRect(x: 0.9, y: -0.2, width: 0.5, height: 0.001))
    #expect(c.minX >= 0 && c.maxX <= 1 && c.minY == 0 && c.height == DPCreateModel.minHeadSide)
    let fit = DPCreateModel.fitRect(CGSize(width: 400, height: 600), in: CGSize(width: 600, height: 600))
    #expect(fit == CGRect(x: 100, y: 0, width: 400, height: 600))
    #expect(DPCreateModel.normalize(CGPoint(x: 300, y: 300), in: fit) == CGPoint(x: 0.5, y: 0.5))
    #expect(DPCreateModel.normalize(CGPoint(x: 100, y: 0), in: fit) == .zero)
}

@MainActor @Test func delayedRenderCannotOverwriteNewerEdits() async {
    let editor = FakeEditor()
    editor.pauseFirst = true
    let model = DPCreateModel(analyze: { _ in editor }, portrait: { a, _ in a.head })
    model.load(URL(fileURLWithPath: "/test.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    await waitFor { editor.delayed != nil }
    let box = CGRect(x: 0.2, y: 0.1, width: 0.4, height: 0.5)
    for _ in 0..<50 { model.setHeadBox(box, final: false) }
    #expect(editor.builds == 1 && model.assets == nil)
    model.setHeadBox(box, final: true)
    await waitFor { !model.rendering }
    editor.delayed?.resume()
    await Task.yield()
    #expect(model.assets?.head.width == 8)
    #expect(model.portraits[.hoodie]?.width == 8)
    #expect(editor.builds == 2)
}

@MainActor @Test func immediateSaveAwaitsOneHighResolutionJob() async {
    let editor = FakeEditor()
    editor.pauseFirst = true
    var saved: [CutoutEdits] = []
    let model = DPCreateModel(mode: .edit(id: UUID(), name: "A"), analyze: { _ in editor })
    model.onSave = { _, edits, _ in saved.append(edits) }
    model.load(URL(fileURLWithPath: "/edit.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    let box = CGRect(x: 0.1, y: 0.1, width: 0.4, height: 0.5)
    model.setHeadBox(box, final: true)
    model.next()
    model.next()
    await waitFor { editor.delayed != nil }
    #expect(saved.isEmpty)
    model.resetHeadBox()
    editor.delayed?.resume()
    await waitFor { !saved.isEmpty }
    #expect(saved.count == 1 && saved.first?.headBox == box)
    #expect(editor.builds == 1)
}

@MainActor @Test func onlyVisibleStylesRenderAndSelectionWins() async {
    let editor = FakeEditor()
    var order: [PetStyle] = []
    let model = DPCreateModel(analyze: { _ in editor }, portrait: { a, style in
        order.append(style)
        return a.head
    })
    model.load(URL(fileURLWithPath: "/styles.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    await waitFor { !model.rendering }
    #expect(order == [.hoodie])
    model.next()
    model.style = .cat
    await waitFor { !model.rendering }
    #expect(order.prefix(2).elementsEqual([.hoodie, .cat]))
    #expect(order.count == BodyCatalog.all.count && model.portraits.count == order.count)
    model.next()
    model.back()
    #expect(editor.builds == 1 && order.count == BodyCatalog.all.count)
}

@MainActor @Test func closingCancelsPendingAssets() async {
    let editor = FakeEditor()
    editor.pauseFirst = true
    let model = DPCreateModel(analyze: { _ in editor })
    model.load(URL(fileURLWithPath: "/closed.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    await waitFor { editor.delayed != nil }
    model.stopRendering()
    editor.delayed?.resume()
    await Task.yield()
    #expect(model.assets == nil && model.portraits.isEmpty && !model.rendering)
}

@MainActor @Test func failedRenderCannotSaveStaleAssetsAndCanRetry() async {
    let editor = FakeEditor()
    let model = DPCreateModel(mode: .edit(id: UUID(), name: "A"), analyze: { _ in editor })
    var savedWidth: Int?
    model.onSave = { _, _, assets in savedWidth = assets.head.width }
    model.load(URL(fileURLWithPath: "/retry.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    await waitFor { model.assets != nil }
    editor.fail = true
    model.setHeadBox(editor.suggestedHeadBox, final: true)
    model.next()
    await waitFor { !model.finishing }
    #expect(model.error != nil && savedWidth == nil && model.assets == nil)
    editor.fail = false
    model.next()
    await waitFor { savedWidth != nil }
    #expect(savedWidth == 12)
}

@MainActor @Test func stationaryDragRefinesOnceAndReleaseReusesIt() async {
    let editor = FakeEditor()
    let model = DPCreateModel(analyze: { _ in editor }, portrait: { a, _ in a.head })
    model.load(URL(fileURLWithPath: "/pause.jpg"))
    await waitFor { !model.analyzing }
    model.next()
    await waitFor { !model.rendering }
    model.setHeadBox(editor.suggestedHeadBox, final: false)
    #expect(model.assets == nil)
    await waitFor { model.portraits[.hoodie] != nil }
    #expect(editor.builds == 2)
    model.setHeadBox(editor.suggestedHeadBox, final: true)
    await waitFor { !model.rendering }
    #expect(editor.builds == 2 && model.assets != nil)
}

@MainActor @Test func sameURLReloadRejectsLateCanvasFrame() async {
    let old = FakeEditor(), fresh = FakeEditor()
    var gate: CheckedContinuation<Void, Never>?
    var returned = false
    old.draw = { _, _ in
        await withCheckedContinuation { gate = $0 }
        returned = true
        return Bitmap.render(12, 12) { _ in }
    }
    fresh.draw = { _, _ in Bitmap.render(24, 24) { _ in } }
    var editors = [old, fresh]
    let model = DPCreateModel(analyze: { _ in editors.removeFirst() })
    let url = URL(fileURLWithPath: "/same.jpg")
    model.load(url)
    await waitFor { gate != nil }
    model.back()
    model.load(url)
    await waitFor { model.preview?.width == 24 }
    gate?.resume()
    await waitFor { returned }
    #expect(returned && model.preview?.width == 24)
}

@MainActor @Test func manyBrushEventsCoalesceAndFinishSharp() async {
    let editor = FakeEditor()
    var gate: CheckedContinuation<Void, Never>?
    var frames = [Bool]()
    editor.draw = { _, fast in
        frames.append(fast)
        if fast && gate == nil { await withCheckedContinuation { gate = $0 } }
        return Bitmap.render(fast ? 12 : 24, 12) { _ in }
    }
    let model = DPCreateModel(analyze: { _ in editor })
    model.load(URL(fileURLWithPath: "/brush.jpg"))
    await waitFor { model.preview != nil }
    model.strokeBegan(at: .zero)
    await waitFor { gate != nil }
    for i in 0..<100 { model.strokeMoved(to: CGPoint(x: CGFloat(i) / 100, y: 0.3)) }
    model.strokeEnded()
    gate?.resume()
    await waitFor { frames.count >= 3 }
    #expect(frames == [false, true, false])
    #expect(model.preview?.width == 24 && editor.strokes.first?.points.count == 101)
}
