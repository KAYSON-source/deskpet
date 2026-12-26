import AppKit
import PetCore

/// 一个部件画好的图。rect 是这张图在部件自己坐标系里的范围，原点就是它转动 / 伸缩的支点（胯、肩、下摆中心）
struct ChibiSprite {
    let image: CGImage
    let rect: CGRect
}

/// 一个部件的两张图：白色贴纸底（white）和上色的本体（color）
struct StickerPair {
    let color: ChibiSprite
    let white: ChibiSprite

    func offset(_ d: CGPoint) -> StickerPair {
        StickerPair(color: ChibiSprite(image: color.image, rect: color.rect.offsetBy(dx: d.x, dy: d.y)),
                    white: ChibiSprite(image: white.image, rect: white.rect.offsetBy(dx: d.x, dy: d.y)))
    }
}

/// 画「贴纸风」身体部件的共用工具：彩色本体 + 往外加粗一圈的白色贴纸底，和照片头的白边一个风格。
/// 所有身体（Q版人、猫、团子）都用它，所以描边粗细、线稿粗细、投影处处一致
enum StickerArt {
    static let scale: CGFloat = 2
    static let photoScale: CGFloat = 3
    static let outline: CGFloat = 3.2        // 白色描边宽度
    static let line: CGFloat = 1.3           // 内部线稿宽度

    // 贴纸底下的投影（加在白色底那一组图层上）
    static let shadowOpacity: Float = 0.22
    static let shadowOffset = CGSize(width: 0, height: -0.8)
    static let shadowRadius: CGFloat = 1.4

    /// 一个部件：彩色本体画在 paths 周围，白色底是 paths 往外加粗 outline
    static func pair(_ paths: [CGPath], scale: CGFloat = StickerArt.scale, _ draw: (CGContext) -> Void) -> StickerPair {
        StickerPair(color: sprite(around: paths, pad: line, scale: scale, draw), white: white(paths, scale: scale))
    }

    /// 把若干路径周围（外扩 pad）画成一张图
    static func sprite(around paths: [CGPath], pad: CGFloat, scale: CGFloat = StickerArt.scale, _ draw: (CGContext) -> Void) -> ChibiSprite {
        let box = paths.reduce(CGRect.null) { $0.union($1.boundingBox) }.insetBy(dx: -(pad + 1), dy: -(pad + 1)).integral
        let img = Bitmap.render(Int(box.width * scale), Int(box.height * scale)) { c in
            c.scaleBy(x: scale, y: scale)
            c.translateBy(x: -box.minX, y: -box.minY)
            c.setLineJoin(.round)
            c.setLineCap(.round)
            draw(c)
        }
        return ChibiSprite(image: img, rect: box)
    }

    /// 白色贴纸底：轮廓往外加粗 outline
    static func white(_ paths: [CGPath], scale: CGFloat = StickerArt.scale) -> ChibiSprite {
        sprite(around: paths, pad: outline, scale: scale) { c in
            c.setFillColor(.white)
            c.setStrokeColor(.white)
            c.setLineWidth(outline * 2)
            for p in paths { c.addPath(p); c.drawPath(using: .fillStroke) }
        }
    }

    /// 一组路径（摆成某个姿势后）连描边和投影一共占多大地方
    static func inkBounds(_ paths: [CGPath]) -> CGRect {
        let box = paths.reduce(CGRect.null) { $0.union($1.boundingBox) }
        let shadow = shadowRadius * 2
        return box.insetBy(dx: -(outline + shadow), dy: -(outline + shadow))
            .offsetBy(dx: shadowOffset.width, dy: shadowOffset.height)
    }

    static func stroke(_ p: CGPath, _ color: CGColor, _ c: CGContext, width: CGFloat = line) {
        c.addPath(p)
        c.setStrokeColor(color)
        c.setLineWidth(width)
        c.strokePath()
    }

    static func fill(_ p: CGPath, _ color: CGColor, _ c: CGContext) {
        c.addPath(p)
        c.setFillColor(color)
        c.fillPath()
    }

    /// 在 path 里面从上到下铺渐变
    static func gradient(_ p: CGPath, _ g: CGGradient, _ c: CGContext) {
        let box = p.boundingBox
        c.saveGState()
        c.addPath(p); c.clip()
        c.drawLinearGradient(g, start: CGPoint(x: 0, y: box.maxY), end: CGPoint(x: 0, y: box.minY), options: [])
        c.restoreGState()
    }

    static func gradient(_ top: CGColor, _ bottom: CGColor) -> CGGradient {
        CGGradient(colorsSpace: Bitmap.sRGB, colors: [top, bottom] as CFArray, locations: [0, 1])!
    }

    /// 头在身体上投下的软影子（以 center 为中心的扁椭圆）
    static func neckShadow(at center: CGPoint, radius: CGFloat = 30, _ c: CGContext) {
        let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: [CGColor(gray: 0, alpha: 0.24), CGColor(gray: 0, alpha: 0)] as CFArray,
                           locations: [0, 1])!
        c.saveGState()
        c.translateBy(x: center.x, y: center.y)
        c.scaleBy(x: 1, y: 0.42)
        c.drawRadialGradient(g, startCenter: .zero, startRadius: 0, endCenter: .zero, endRadius: radius, options: [])
        c.restoreGState()
    }

    /// 一小块柔和的暖色影子（下巴落在脖子上、袖口落在手背上）
    static func softShadow(at center: CGPoint, width: CGFloat, height: CGFloat, alpha: CGFloat, _ c: CGContext) {
        let shade = CGColor(red: 0.24, green: 0.09, blue: 0.08, alpha: alpha)
        let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: [shade, shade.copy(alpha: alpha * 0.55)!, shade.copy(alpha: 0)!] as CFArray,
                           locations: [0, 0.55, 1])!
        c.saveGState()
        c.translateBy(x: center.x, y: center.y)
        c.scaleBy(x: 1, y: height / width)
        c.drawRadialGradient(g, startCenter: .zero, startRadius: 0, endCenter: .zero, endRadius: width, options: [])
        c.restoreGState()
    }

    static func photoShadow(at center: CGPoint, radius: CGFloat = 30, _ c: CGContext) {
        let g = CGGradient(colorsSpace: Bitmap.sRGB, colors: [CGColor(red: 0.32, green: 0.14, blue: 0.11, alpha: 0.35), CGColor(red: 0.32, green: 0.14, blue: 0.11, alpha: 0)] as CFArray,
                           locations: [0, 1])!
        c.saveGState()
        c.translateBy(x: center.x, y: center.y)
        c.scaleBy(x: 1, y: 0.5)
        c.drawRadialGradient(g, startCenter: .zero, startRadius: 0, endCenter: .zero, endRadius: radius, options: [])
        c.restoreGState()
    }
}

/// 颜色小工具
enum Tone {
    static let white = RGB(r: 1, g: 1, b: 1)
    static let black = RGB(r: 0, g: 0, b: 0)

    static func luminance(_ c: RGB) -> Double { 0.299 * c.r + 0.587 * c.g + 0.114 * c.b }
    static func distance(_ a: RGB, _ b: RGB) -> Double {
        ((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b)).squareRoot()
    }
    static func mix(_ a: RGB, _ b: RGB, _ t: Double) -> RGB {
        RGB(r: a.r + (b.r - a.r) * t, g: a.g + (b.g - a.g) * t, b: a.b + (b.b - a.b) * t)
    }
    /// 加（k > 1）减饱和度，明暗不变
    static func vivid(_ c: RGB, _ k: Double) -> RGB {
        let l = luminance(c)
        func f(_ v: Double) -> Double { min(1, max(0, l + (v - l) * k)) }
        return RGB(r: f(c.r), g: f(c.g), b: f(c.b))
    }
    /// 线稿颜色：深色用偏亮的线，浅色用加深的线
    static func line(for c: RGB) -> RGB {
        luminance(c) < 0.22 ? mix(c, white, 0.38) : mix(c.scaled(0.62), black, 0.08)
    }
}

/// 身体的一个部件：白色贴纸底 + 彩色本体两张图层，总是摆在同一个位置
@MainActor final class StickerPart {
    let white = CALayer(), color = CALayer()

    init() {
        for l in [white, color] { l.contentsScale = StickerArt.scale }
    }

    func set(_ p: StickerPair) {
        Self.apply(p.color, to: color)
        Self.apply(p.white, to: white)
    }

    /// 图层的锚点 = 部件的支点（图片坐标原点），这样旋转 / 伸缩都绕着胯、肩、下摆
    private static func apply(_ s: ChibiSprite, to l: CALayer) {
        l.contentsScale = CGFloat(s.image.width) / s.rect.width
        l.contents = s.image
        l.bounds = CGRect(origin: .zero, size: s.rect.size)
        l.anchorPoint = CGPoint(x: -s.rect.minX / s.rect.width, y: -s.rect.minY / s.rect.height)
    }

    var isHidden: Bool {
        get { color.isHidden }
        set {
            guard color.isHidden != newValue else { return }
            white.isHidden = newValue
            color.isHidden = newValue
        }
    }

    // 两层只在这里定位。保存原始值，避免从 CALayer 读回时的浮点舍入。
    private var lastPivot: CGPoint?
    private var lastTransform: CGAffineTransform?

    func place(_ pivot: CGPoint, _ t: CGAffineTransform) {
        if lastPivot != pivot {
            white.position = pivot
            color.position = pivot
            lastPivot = pivot
        }
        if lastTransform != t {
            white.setAffineTransform(t)
            color.setAffineTransform(t)
            lastTransform = t
        }
    }
}

/// 贴纸风身体的图层组：白色底一组（带投影）叠在所有彩色部件下面，所以描边是一整圈连起来的
@MainActor final class StickerBody {
    let whites = CALayer(), colors = CALayer()

    /// parts 从后往前排
    init(_ parts: [StickerPart]) {
        whites.shadowColor = .black
        whites.shadowOpacity = StickerArt.shadowOpacity
        whites.shadowOffset = StickerArt.shadowOffset
        whites.shadowRadius = StickerArt.shadowRadius
        for p in parts {
            whites.addSublayer(p.white)
            colors.addSublayer(p.color)
        }
    }

    func add(to root: CALayer) {
        root.addSublayer(whites)
        root.addSublayer(colors)
    }
}

/// 照片里抠出的头，所有带头的造型共用：按最大 128×124 等比放，绕脖子转
@MainActor final class HeadLayer {
    let layer = CALayer()
    private(set) var size = CGSize(width: 110, height: 110)
    private var face: FaceFrames?
    private var shown = 0                 // 现在显示的是第几张表情（0 = 原图）
    private var image: CGImage?
    private var dressing: AccessoryLayers!
    /// 戴着的帽子、眼镜、脖子上的（挂在头的图层上，跟着头转）
    var outfit = Outfit() { didSet { if outfit != oldValue { redress() } } }
    var outfitShown: Outfit { dressing.shown }
    /// 有表情图时，现在显示的是第几张
    var faceShown: Int? { face == nil ? nil : shown }

    init() {
        layer.anchorPoint = CGPoint(x: 0.5, y: 0)
        layer.contentsGravity = .resizeAspect
        layer.minificationFilter = .trilinear
        dressing = AccessoryLayers(host: layer, neckScale: 0.72)
    }

    private func redress() {
        guard let image else { return }
        dressing.update(outfit: outfit, image: image, anchors: face?.anchors, size: size)
    }

    func set(_ img: CGImage, face: FaceFrames? = nil, maxW: CGFloat = 128, maxH: CGFloat = 124) {
        let iw = CGFloat(img.width), ih = CGFloat(img.height)
        let s = min(maxW / iw, maxH / ih)
        size = CGSize(width: iw * s, height: ih * s)
        layer.bounds = CGRect(origin: .zero, size: size)
        layer.contents = img
        self.face = face
        shown = 0
        image = img
        redress()
    }

    /// 按现在的状态换表情（眨眼、闭眼睡觉、嚼、说话……）。没有表情图就一直是原图；只在换了的时候才换图层内容
    func express(_ s: RigState) {
        guard let face else { return }
        let (e, m) = Expression.pick(s)
        let k = e.rawValue * 3 + m.rawValue
        guard k != shown else { return }
        shown = k
        layer.contents = face.images[k]
    }

    /// 头部区域（脖子在 neckY）
    func rect(neckY: CGFloat) -> CGRect { CGRect(x: -size.width / 2, y: neckY, width: size.width, height: size.height) }
}
