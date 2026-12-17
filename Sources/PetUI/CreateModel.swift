import Foundation
import CoreGraphics
import ImageIO
import PetCore

/// 新建向导的一步
package enum DPCreateStep: Int, CaseIterable, Sendable {
    case photo, touchUp, head, outfit, identity

    package var title: String {
        switch self {
        case .photo: return Tr.s("create.step.photo")
        case .touchUp: return Tr.s("create.step.touchUp")
        case .head: return Tr.s("create.step.head")
        case .outfit: return Tr.s("create.step.outfit")
        case .identity: return Tr.s("create.step.identity")
        }
    }

    /// 每一步页脚的一句提示
    package var hint: String {
        switch self {
        case .photo: return Tr.s("create.step.photo.hint")
        case .touchUp: return Tr.s("create.step.touchUp.hint")
        case .head: return Tr.s("create.step.head.hint")
        case .outfit: return Tr.s("create.step.outfit.hint")
        case .identity: return Tr.s("create.step.identity.hint")
        }
    }
}

/// 向导走完交给 App 的东西
package struct DPNewPet: @unchecked Sendable {
    package var photo: URL
    package var edits: CutoutEdits
    package var assets: PetAssets
    package var style: PetStyle
    package var name: String
    package var personality: PetPersonality
}

/// 新建桌宠向导（也用来给已有的桌宠重新修图）的状态。
///
/// 抠图、出图都交给 App 传进来的闭包和 `CutoutEditing`，这里只管走到哪一步、能不能往下走、界面上显示什么
@MainActor package final class DPCreateModel: ObservableObject {
    package enum Mode: Equatable {
        /// 新建一只
        case create
        /// 给已有的这只重新修图（只有「修图」「头部」两步）
        case edit(id: UUID, name: String)
    }

    package let mode: Mode
    package let steps: [DPCreateStep]
    @Published package private(set) var step: DPCreateStep

    // 照片
    @Published package private(set) var photo: URL?
    @Published package private(set) var thumbnail: CGImage?
    @Published package private(set) var analyzing = false
    @Published package private(set) var error: String?
    @Published package private(set) var editor: (any CutoutEditing)?

    // 修图
    /// true = 擦掉，false = 补回
    @Published package var erase = true
    /// 笔刷半径（相对照片长边）
    @Published package var brush: Double = 0.025
    /// 把被去掉的部分淡淡地显示出来
    @Published package var ghost = true { didSet { refreshPreview() } }
    @Published package private(set) var preview: CGImage?
    @Published package private(set) var canUndo = false
    @Published package private(set) var canRedo = false
    @Published package private(set) var remaining: Double = 1
    @Published package private(set) var stroking = false

    // 头部
    @Published package private(set) var headImage: CGImage?

    // 出图（头部、造型、名字三步要看全身照）
    @Published package private(set) var assets: PetAssets?
    @Published package private(set) var rendering = false
    @Published package private(set) var portraits: [PetStyle: CGImage] = [:]
    private var loadTask: Task<Void, Never>?
    private var thumbnailTask: Task<Void, Never>?
    private var previewTask: Task<Void, Never>?
    private var assetTask: Task<PetAssets?, Never>?
    private var portraitTask: Task<Void, Never>?
    private var idleTask: Task<Void, Never>?
    private var draggingHead = false
    private var quickBrush = false
    private var previewVersion = 0
    private var previewDirty = false
    private var renderGeneration = 0

    // 造型、名字、性格
    @Published package var style: PetStyle = .hoodie {
        didSet { if style != oldValue, step == .outfit { schedulePortraits() } }
    }

    // 纸片人不使用头框，调框时仍用卫衣展示框选效果。
    package var headStyle: PetStyle { style == .paper ? .hoodie : style }
    @Published package var name: String
    @Published package var personality: PetPersonality = .easygoing
    @Published package private(set) var finishing = false
    /// 正在问「要放弃吗？」
    @Published package var confirmingCancel = false

    // 交给 App 的
    package var analyze: @MainActor (URL) async throws -> any CutoutEditing
    package var portrait: @MainActor (PetAssets, PetStyle) async -> CGImage?
    package var onCreate: (DPNewPet) -> Void = { _ in }
    package var onSave: (UUID, CutoutEdits, PetAssets) -> Void = { _, _, _ in }
    package var onClose: () -> Void = {}
    /// 弹出「选择照片」（窗口负责）
    package var pickPhoto: () -> Void = {}

    nonisolated package static let brushRange: ClosedRange<Double> = 0.006...0.08
    /// 头部框最小（相对照片）
    nonisolated package static let minHeadSide: CGFloat = 0.04

    package init(mode: Mode = .create, defaultName: String = Tr.s("create.name.default"),
                 analyze: @escaping @MainActor (URL) async throws -> any CutoutEditing,
                 portrait: @escaping @MainActor (PetAssets, PetStyle) async -> CGImage? = { _, _ in nil }) {
        self.mode = mode
        self.steps = mode == .create ? DPCreateStep.allCases : [.touchUp, .head]
        self.step = steps[0]
        if case .edit(_, let n) = mode { name = n } else { name = defaultName }
        self.analyze = analyze
        self.portrait = portrait
    }

    package var isEditing: Bool { mode != .create }
    package var index: Int { steps.firstIndex(of: step) ?? 0 }
    package var isLast: Bool { index == steps.count - 1 }
    package var isFirst: Bool { index == 0 }
    package var hasFace: Bool { editor?.hasFace ?? false }
    /// 有没有做过什么（取消时要不要问一句）
    package var hasWork: Bool {
        guard let e = editor else { return false }
        return isEditing ? e.edits != initialEdits : true
    }
    /// 打开时读回来的修改（重新修图时用来判断改没改过）
    private var initialEdits = CutoutEdits()

    // MARK: 走到哪一步

    /// 这一步能不能往下走；不能的话界面上显示原因
    package var blocker: String? {
        switch step {
        case .photo:
            if analyzing { return Tr.s("create.blocker.analyzing") }
            return editor == nil ? Tr.s("create.blocker.noPhoto") : nil
        case .touchUp:
            if editor == nil { return analyzing ? Tr.s("create.blocker.analyzing") : Tr.s("create.blocker.photoNotReady") }
            return remaining < 0.02 ? Tr.s("create.blocker.erasedAll") : nil
        case .head:
            return nil
        case .outfit:
            return nil
        case .identity:
            return DPPetsModel.cleanName(name) == nil ? Tr.s("create.blocker.noName") : nil
        }
    }

    package var canAdvance: Bool { blocker == nil && !finishing && !stroking }

    package func next() {
        guard canAdvance else { return }
        if isLast { finish(); return }
        go(steps[index + 1])
    }

    package func back() {
        guard !isFirst, !finishing, !stroking else { return }
        go(steps[index - 1])
    }

    /// 点步骤条直接跳：只能跳回走过的，或者下一步（要满足条件）
    package func jump(to s: DPCreateStep) {
        guard let i = steps.firstIndex(of: s), !finishing, !stroking else { return }
        if i < index { go(s) } else if i == index + 1 { next() }
    }

    private func go(_ s: DPCreateStep) {
        idleTask?.cancel()
        draggingHead = false
        step = s
        if s == .touchUp || s == .head { refreshPreview() }
        if s.rawValue >= DPCreateStep.head.rawValue {
            renderIfStale()
        } else {
            portraitTask?.cancel()
            portraitTask = nil
            rendering = assetTask != nil
        }
    }

    // MARK: 照片

    /// 选好（或拖进来）一张照片：开始抠图，抠好自动进入「修图」
    package func load(_ url: URL) {
        guard !analyzing, !finishing else { return }
        stopRendering()
        draggingHead = false
        photo = url
        thumbnail = nil
        headImage = nil
        error = nil
        analyzing = true
        editor = nil
        preview = nil
        thumbnailTask = Task { [weak self] in
            let image = await Self.decodeThumbnail(url)
            guard !Task.isCancelled else { return }
            self?.thumbnail = image
        }
        loadTask = Task { [weak self, analyze] in
            do {
                let e = try await analyze(url)
                guard let self, !Task.isCancelled else { return }
                adopt(e)
                if step == .photo { go(.touchUp) }
            } catch {
                guard let self, !Task.isCancelled else { return }
                self.error = (error as? LocalizedError)?.errorDescription ?? Tr.s("create.error.analyzeFailed")
            }
            if !Task.isCancelled { self?.analyzing = false }
        }
    }

    private func adopt(_ e: any CutoutEditing) {
        editor = e
        initialEdits = e.edits
        if !isEditing { style = e.hasFace ? .hoodie : .paper }   // 没找到脸的，大头Q版会把整个人当头，纸片人更合适
        syncEditor()
        if step == .touchUp { refreshPreview() }
    }

    private func syncEditor() {
        guard let e = editor else { return }
        canUndo = e.canUndo
        canRedo = e.canRedo
        remaining = e.remainingFraction
    }

    /// 同一次拖动中的相邻帧可以顺序显示。换笔、换图或切步骤后必须丢弃上一组。
    private func refreshPreview(quick: Bool = false) {
        guard let editor else { return }
        if !quick || !quickBrush { previewVersion += 1 }
        quickBrush = quick
        previewDirty = true
        // 笔刷连续移动时只保留最新请求，避免每个点都复制一份正在修改的蒙版。
        guard previewTask == nil else { return }
        previewTask = Task { [weak self] in
            while let self, !Task.isCancelled {
                let version = self.previewVersion
                self.previewDirty = false
                let fast = self.quickBrush
                let image = await editor.preview(ghost: self.step == .touchUp && self.ghost, fast: fast)
                guard !Task.isCancelled else { return }
                if version == self.previewVersion {
                    self.preview = image
                    if self.draggingHead { self.cropDraft() }
                }
                if !self.previewDirty {
                    self.previewTask = nil
                    return
                }
            }
        }
    }

    /// 暂停 150 ms 即恢复精细预览，不要求先松开鼠标。
    private func afterPause(_ refresh: @escaping @MainActor (DPCreateModel) -> Void) {
        idleTask?.cancel()
        idleTask = Task { [weak self] in
            do { try await Task.sleep(for: .milliseconds(150)) } catch { return }
            guard let self, !Task.isCancelled else { return }
            refresh(self)
        }
    }

    private func brushFrame() {
        refreshPreview(quick: true)
        afterPause { $0.refreshPreview() }
    }

    // MARK: 修图

    /// 鼠标按下（照片上的归一化坐标，原点左上）
    package func strokeBegan(at p: CGPoint) {
        guard !finishing, let e = editor else { return }
        invalidateAssets()
        stroking = true
        e.beginStroke(erase: erase, radius: brush, at: p)
        brushFrame()
    }

    package func strokeMoved(to p: CGPoint) {
        guard stroking, let e = editor else { return }
        e.continueStroke(to: p)
        brushFrame()
    }

    package func strokeEnded() {
        guard stroking, let e = editor else { return }
        idleTask?.cancel()
        e.endStroke()
        stroking = false
        changed()
    }

    package func undo() { editor?.undo(); changed() }
    package func redo() { editor?.redo(); changed() }
    package func resetStrokes() { editor?.resetStrokes(); changed() }

    /// 笔刷大小：[ 变小，] 变大
    package func nudgeBrush(_ bigger: Bool) {
        let b = bigger ? brush * 1.25 : brush / 1.25
        brush = min(max(b, Self.brushRange.lowerBound), Self.brushRange.upperBound)
    }

    private func changed() {
        syncEditor()
        refreshPreview()
        invalidateAssets()
        headImage = nil
    }

    // MARK: 头部

    /// 现在生效的头部框（显示用）：手动框的，或者自动的；没脸又没框 = nil（整个人当头）
    package var headBox: CGRect? { editor.flatMap { $0.headBox ?? $0.autoHeadBox } }
    /// 手动调过框
    package var headBoxIsCustom: Bool { editor?.headBox != nil }

    /// 拖动时只裁现有的小图，不重放笔画、不生成贴纸，松手后用完整素材替换。
    private func cropDraft() {
        guard let image = preview, let r = headBox else { headImage = nil; return }
        let pixels = r.applying(CGAffineTransform(scaleX: CGFloat(image.width), y: CGFloat(image.height)))
        headImage = image.cropping(to: pixels.integral)
    }

    package func setHeadBox(_ r: CGRect, final: Bool) {
        guard !finishing, let e = editor else { return }
        let box = Self.clamp(r)
        idleTask?.cancel()
        draggingHead = !final
        if e.headBox != box {
            e.headBox = box
            invalidateAssets()
            cropDraft()
        }
        if final {
            renderIfStale()
        } else {
            afterPause { model in
                model.draggingHead = false
                model.renderIfStale()
            }
        }
    }

    /// 没找到脸时：要不要单独框出头（不框 = 整个人当头）
    package func useHeadBox(_ on: Bool) {
        guard let e = editor else { return }
        if on { setHeadBox(e.headBox ?? e.suggestedHeadBox, final: true) } else { resetHeadBox() }
    }

    /// 回到自动框（没脸 = 不框）
    package func resetHeadBox() {
        guard !finishing, let e = editor, e.headBox != nil else { return }
        e.headBox = nil
        draggingHead = false
        invalidateAssets()
        headImage = nil
        renderIfStale()
    }

    /// 框限制在照片里，不能太小
    nonisolated package static func clamp(_ r: CGRect) -> CGRect {
        var r = r.standardized
        r.size.width = min(max(r.width, minHeadSide), 1)
        r.size.height = min(max(r.height, minHeadSide), 1)
        r.origin.x = min(max(r.minX, 0), 1 - r.width)
        r.origin.y = min(max(r.minY, 0), 1 - r.height)
        return r
    }

    // MARK: 出图

    private func invalidateAssets() {
        idleTask?.cancel()
        renderGeneration += 1
        assetTask?.cancel()
        assetTask = nil
        portraitTask?.cancel()
        portraitTask = nil
        if assets != nil { assets = nil }
        if !portraits.isEmpty { portraits = [:] }
        if rendering { rendering = false }
    }

    package func stopRendering() {
        quickBrush = false
        loadTask?.cancel()
        thumbnailTask?.cancel()
        previewTask?.cancel()
        previewTask = nil
        invalidateAssets()
    }

    private func renderIfStale() {
        guard let editor, assetTask == nil else { return }
        if assets != nil { schedulePortraits(); return }
        let version = renderGeneration
        rendering = true
        assetTask = Task { [weak self] in
            guard !Task.isCancelled else { return nil }
            let result = await editor.makeAssets()
            guard let self, !Task.isCancelled, self.renderGeneration == version else { return nil }
            self.assetTask = nil
            self.assets = result
            self.headImage = result?.head
            if result == nil {
                self.rendering = false
                self.error = Tr.s("create.error.renderFailed")
            } else {
                self.error = nil
                self.schedulePortraits()
            }
            return result
        }
    }

    // 头部和命名页只画一张。造型页按当前选择重排，已经显示的图保留。
    private func schedulePortraits() {
        guard let assets else { return }
        portraitTask?.cancel()
        let first = step == .head ? headStyle : style
        var order = [first]
        if step == .outfit { order += BodyCatalog.all.map(\.id).filter { $0 != first } }
        let pending = order.filter { portraits[$0] == nil }
        guard !pending.isEmpty, !finishing, step.rawValue >= DPCreateStep.head.rawValue else {
            rendering = false
            return
        }
        let version = renderGeneration
        rendering = true
        portraitTask = Task { [weak self, portrait] in
            for id in pending {
                guard !Task.isCancelled else { return }
                let image = await portrait(assets, id)
                guard let self, !Task.isCancelled, version == self.renderGeneration else { return }
                self.portraits[id] = image
                await Task.yield()
            }
            if !Task.isCancelled { self?.rendering = false }
        }
    }

    // MARK: 完成 / 取消

    private func finish() {
        guard let e = editor else { return }
        finishing = true
        idleTask?.cancel()
        portraitTask?.cancel()
        let version = renderGeneration
        let edits = e.edits
        // 点击时就绑定当前高清任务，避免任务先失败、保存随后又启动一次渲染。
        if assets == nil { renderIfStale() } else { rendering = false }
        let pending = assetTask
        Task { @MainActor in
            let result: PetAssets?
            if let pending { result = await pending.value } else { result = assets }
            guard version == renderGeneration else { finishing = false; return }
            guard let a = result, edits == e.edits else {
                finishing = false
                error = Tr.s("create.error.renderFailed")
                return
            }
            switch mode {
            case .create:
                guard let photo, let n = DPPetsModel.cleanName(name) else { finishing = false; return }
                onCreate(DPNewPet(photo: photo, edits: edits, assets: a, style: style, name: n, personality: personality))
            case .edit(let id, _):
                onSave(id, edits, a)
            }
        }
    }

    /// App 保存失败：停在这一步，告诉用户
    package func failed(_ message: String) {
        finishing = false
        schedulePortraits()
        error = message
    }

    /// 点「取消」或者关窗口：做过东西就先问一句
    package func requestCancel() {
        guard !finishing else { return }
        if hasWork { confirmingCancel = true } else { onClose() }
    }

    // MARK: 工具

    private nonisolated static func decodeThumbnail(_ url: URL) async -> CGImage? {
        Task.isCancelled ? nil : thumbnail(url)
    }

    nonisolated static func thumbnail(_ url: URL, maxSide: Int = 720) -> CGImage? {
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateThumbnailAtIndex(src, 0, [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: maxSide,
        ] as CFDictionary)
    }

    /// 图片按比例放进一块区域后实际占的位置
    nonisolated package static func fitRect(_ image: CGSize, in box: CGSize) -> CGRect {
        guard image.width > 0, image.height > 0, box.width > 0, box.height > 0 else { return .zero }
        let s = min(box.width / image.width, box.height / image.height)
        let w = image.width * s, h = image.height * s
        return CGRect(x: (box.width - w) / 2, y: (box.height - h) / 2, width: w, height: h)
    }

    /// 视图里的点 → 照片上的归一化坐标（可以超出 0…1：笔刷压在边上也要能擦到边）
    nonisolated package static func normalize(_ p: CGPoint, in fit: CGRect) -> CGPoint {
        guard fit.width > 0, fit.height > 0 else { return .zero }
        return CGPoint(x: (p.x - fit.minX) / fit.width, y: (p.y - fit.minY) / fit.height)
    }
}
