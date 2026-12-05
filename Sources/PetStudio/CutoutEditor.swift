import CoreGraphics
import PetCore

/// 修图界面背后的编辑器：记住每一笔（可以撤销、重做、全部还原）和头部框，随时出预览
@MainActor
package final class CutoutEditor: CutoutEditing {
    package let draft: CutoutDraft
    private var strokes: [CutoutStroke]
    /// 能撤销的操作：画一笔，或者「全部还原」（记住还原前的所有笔画）
    private enum Op { case stroke(CutoutStroke), reset([CutoutStroke]) }
    private var undoStack: [Op]
    private var redoStack: [Op] = []
    private(set) var mask: [UInt8]
    private var painter: MaskPainter?
    private var active: CutoutStroke?
    package var headBox: CGRect? { didSet { headCache = nil } }

    /// 预览用的缩小原图（长边 ≤1000，拖笔刷时每帧都要画）
    private let previewSource: CGImage
    private var maskedCache: CGImage?
    private var headCache: CGImage?
    private let autoSum: Double
    package private(set) var remainingFraction: Double = 1

    package init(draft: CutoutDraft, edits: CutoutEdits = CutoutEdits()) {
        self.draft = draft
        self.strokes = edits.strokes
        self.undoStack = edits.strokes.map(Op.stroke)
        self.headBox = edits.headBox
        self.mask = edits.strokes.isEmpty ? draft.autoMask : MaskPainter.replay(edits.strokes, on: draft.autoMask, w: draft.w, h: draft.h)
        self.previewSource = ImageKit.scaled(draft.source, maxSide: 1000)
        self.autoSum = Double(draft.autoMask.reduce(0) { $0 + Int($1) })
        updateRemaining()
    }

    package var imageSize: CGSize { CGSize(width: draft.w, height: draft.h) }
    package var hasFace: Bool { draft.hasFace }
    package var autoHeadBox: CGRect? { draft.autoHeadRect.map(draft.normalized) }
    package var edits: CutoutEdits { CutoutEdits(strokes: strokes, headBox: headBox) }

    package var suggestedHeadBox: CGRect {
        if let a = autoHeadBox { return a }
        // 没有脸：取人最上面一截，做成接近正方形
        guard let b = ImageKit.alphaBounds(ImageKit.pixels(currentMasked)) else {
            return CGRect(x: 0.3, y: 0.1, width: 0.4, height: 0.3)
        }
        let side = min(b.width, b.height * 0.45)
        return draft.normalized(CGRect(x: b.midX - side / 2, y: b.minY, width: side, height: side))
    }

    // MARK: 笔刷

    package func beginStroke(erase: Bool, radius: Double, at p: CGPoint) {
        endStroke()
        var painter = MaskPainter(stroke: erase, radius: radius, w: draft.w, h: draft.h, mask: mask)
        painter.add(p, to: &mask)
        self.painter = painter
        active = CutoutStroke(erase: erase, radius: radius, points: [p])
        maskChanged()
    }

    package func continueStroke(to p: CGPoint) {
        guard painter != nil, let last = active?.points.last else { return }
        // 太近的点不记（鼠标抖一下就是好几个事件），存档也小一点
        let dx = (p.x - last.x) * CGFloat(draft.w), dy = (p.y - last.y) * CGFloat(draft.h)
        guard hypot(dx, dy) >= 1.5 else { return }
        painter!.add(p, to: &mask)
        active!.points.append(p)
        maskChanged()
    }

    package func endStroke() {
        guard let s = active else { return }
        strokes.append(s)
        undoStack.append(.stroke(s))
        redoStack.removeAll()
        active = nil
        painter = nil
        updateRemaining()
    }

    package var canUndo: Bool { !undoStack.isEmpty }
    package var canRedo: Bool { !redoStack.isEmpty }

    package func undo() {
        endStroke()
        guard let op = undoStack.popLast() else { return }
        switch op {
        case .stroke: strokes.removeLast()
        case .reset(let old): strokes = old
        }
        redoStack.append(op)
        rebuild()
    }

    package func redo() {
        guard let op = redoStack.popLast() else { return }
        switch op {
        case .stroke(let s): strokes.append(s)
        case .reset: strokes = []
        }
        undoStack.append(op)
        rebuild()
    }

    /// 全部还原也能撤销
    package func resetStrokes() {
        endStroke()
        guard !strokes.isEmpty else { return }
        undoStack.append(.reset(strokes))
        redoStack.removeAll()
        strokes = []
        rebuild()
    }

    private func rebuild() {
        mask = MaskPainter.replay(strokes, on: draft.autoMask, w: draft.w, h: draft.h)
        maskChanged()
        updateRemaining()
    }

    private func maskChanged() {
        maskedCache = nil
        headCache = nil
    }

    private func updateRemaining() {
        guard autoSum > 0 else { remainingFraction = 0; return }
        remainingFraction = Double(mask.reduce(0) { $0 + Int($1) }) / autoSum
    }

    // MARK: 预览

    private var maskImage: CGImage? {
        let data = mask.withUnsafeBufferPointer { CFDataCreate(nil, $0.baseAddress, $0.count) }
        guard let data, let provider = CGDataProvider(data: data) else { return nil }
        return CGImage(width: draft.w, height: draft.h, bitsPerComponent: 8, bitsPerPixel: 8, bytesPerRow: draft.w,
                       space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.none.rawValue),
                       provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }

    package func preview(ghost: Bool) -> CGImage? {
        guard let m = maskImage else { return nil }
        let src = previewSource
        let rect = CGRect(x: 0, y: 0, width: src.width, height: src.height)
        return Bitmap.render(src.width, src.height) { c in
            c.interpolationQuality = .medium
            if ghost {
                c.setAlpha(0.28)
                c.draw(src, in: rect)
                c.setAlpha(1)
            }
            c.clip(to: rect, mask: m)
            c.draw(src, in: rect)
        }
    }

    /// 按当前蒙版抠出来的人（全尺寸），修改之后第一次用时才算
    private var currentMasked: CGImage {
        if let m = maskedCache { return m }
        let m = draft.masked(with: strokes.isEmpty && active == nil ? nil : mask)
        maskedCache = m
        return m
    }

    package func headPreview() -> CGImage? {
        if let h = headCache { return h }
        guard headBox != nil || hasFace else { return nil }
        let h = Matting.headSticker(draft, masked: currentMasked, box: headBox)
        headCache = h
        return h
    }

    package func makeAssets() async -> PetAssets? {
        let d = draft, e = edits
        return await Task.detached(priority: .userInitiated) { try? Matting.render(d, edits: e) }.value
    }
}
