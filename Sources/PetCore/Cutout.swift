import CoreGraphics

/// 手动修图的一笔：擦掉（抠多了的背景）或补回（抠少了的头发、手）。
/// 坐标全部归一化（0…1，原点在照片左上角），和照片分辨率无关，所以存下来以后换了缩放比例也能原样重放
package struct CutoutStroke: Codable, Equatable, Sendable {
    /// true = 擦掉，false = 补回
    package var erase: Bool
    /// 笔刷半径，相对照片长边（0.02 = 长边的 2%）
    package var radius: Double
    package var points: [CGPoint]

    package init(erase: Bool, radius: Double, points: [CGPoint]) {
        self.erase = erase; self.radius = radius; self.points = points
    }
}

/// 一只桌宠的全部手动修改。没改过就是空的（= 完全用自动抠图结果）
package struct CutoutEdits: Codable, Equatable, Sendable {
    package var strokes: [CutoutStroke]
    /// 头部框（归一化，原点左上）。nil = 用自动找到的框；没有人脸时 nil = 整个人当头
    package var headBox: CGRect?

    package init(strokes: [CutoutStroke] = [], headBox: CGRect? = nil) {
        self.strokes = strokes; self.headBox = headBox
    }

    package var isEmpty: Bool { strokes.isEmpty && headBox == nil }
}

/// 修图界面要用的抠图编辑器（PetStudio 里实现，界面层只认这个协议，不用知道抠图细节）
@MainActor
package protocol CutoutEditing: AnyObject {
    /// 照片像素尺寸
    var imageSize: CGSize { get }
    /// 照片里找到人脸了（决定头部框默认是脸还是整个人）
    var hasFace: Bool { get }
    /// 自动找到的头部框（归一化）；没有人脸时是 nil
    var autoHeadBox: CGRect? { get }
    /// 第一次打开头部框时放在哪：有脸 = 自动框，没脸 = 人的上面一截
    var suggestedHeadBox: CGRect { get }
    /// 当前头部框；nil = 自动
    var headBox: CGRect? { get set }
    /// 当前修改（存档用）
    var edits: CutoutEdits { get }

    /// 修图预览：抠出来的人；ghost = 把被去掉的部分淡淡地画出来，方便看哪里抠多/抠少了
    func preview(ghost: Bool, fast: Bool) async -> CGImage?
    /// 当前头部框裁出来的头（带贴纸白边），给第 3 步实时预览
    func headPreview() -> CGImage?
    /// 按当前修改生成素材（耗时，在后台算）
    func makeAssets() async -> PetAssets?

    func beginStroke(erase: Bool, radius: Double, at p: CGPoint)
    func continueStroke(to p: CGPoint)
    func endStroke()
    var canUndo: Bool { get }
    var canRedo: Bool { get }
    func undo()
    func redo()
    /// 擦掉的、补回的全部还原成自动抠图的样子（头部框不动）
    func resetStrokes()
    /// 抠出来的人还剩多少（0…1，相对自动结果）。全擦光了就不让下一步
    var remainingFraction: Double { get }
}
