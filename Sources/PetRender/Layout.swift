import QuartzCore
import PetCore

/// 全局尺寸常量（单位：点）
package enum K {
    /// 桌宠窗口大小。窗口跟着桌宠移动，只比桌宠本身大一圈（留给气泡和特效）
    package static let winW: CGFloat = 320
    package static let winH: CGFloat = 330
    /// 脚底距离窗口底边的距离（坐在窗口顶边上时腿要垂到脚底下面，所以留得多）
    package static let feetY: CGFloat = 44
}

/// 每帧传给骨骼（rig）的状态
package struct RigState {
    package var mode: PetMode
    package var t: Double           // 全局时间
    package var modeTime: Double    // 进入当前状态后的时间
    package var facing: CGFloat     // 1 向右，-1 向左
    package var look: CGPoint = .zero  // 头部相对指针的水平转向和抬头幅度
    package var walkPhase: Double
    package var squash: CGFloat     // 1 = 正常，<1 = 被压扁
    package var swing: CGFloat      // 被拖拽时的左右甩动 -1...1
    package var reveal: CGFloat     // 躲边时探出来的程度 0...1
    /// 站在别的 App 的窗口顶边上（坐下时腿垂下来）
    package var perched: Bool = false
    /// 同一个动作的第几种样子（大脑每次换动作时随机挑）
    package var variant: Int = 0
    /// 正在说话（气泡刚冒出来那一会儿）：嘴一张一合
    package var talking: Bool = false
    /// 眨眼节奏的错开量：几只桌宠不会同时眨眼
    package var hungry = false
    package var awaitingFood = false
    package var blinkSeed: Double = 0
    /// 手里拿着什么（骨骼摆出拿着的姿势：举牌、扇扇子、捧着、敲键盘）。拿不住的姿势下是 nil
    package var holding: PropKind? = nil

    package init(mode: PetMode, t: Double, modeTime: Double, facing: CGFloat, walkPhase: Double,
                 squash: CGFloat, swing: CGFloat, reveal: CGFloat = 0, perched: Bool = false, variant: Int = 0,
                 talking: Bool = false, blinkSeed: Double = 0, holding: PropKind? = nil, hungry: Bool = false, awaitingFood: Bool = false) {
        self.hungry = hungry; self.awaitingFood = awaitingFood
        self.mode = mode; self.t = t; self.modeTime = modeTime; self.facing = facing
        self.walkPhase = walkPhase; self.squash = squash; self.swing = swing; self.reveal = reveal
        self.perched = perched; self.variant = variant; self.talking = talking; self.blinkSeed = blinkSeed
        self.holding = holding
    }

    /// 一次性动作（伸懒腰）的进度包络：0 → 1（慢慢伸开）→ 保持 → 1 → 0（收回来）
    package var stretchAmount: CGFloat {
        let up = min(1, modeTime / 0.45), down = min(1, max(0, (Self.stretchLength - modeTime) / 0.4))
        let k = CGFloat(min(up, down))
        return k * k * (3 - 2 * k)
    }
    /// 伸懒腰一次多久（大脑按这个时间切回发呆）
    package static let stretchLength = PetBrain.stretchLength

    /// 打滚转了多少（弧度，朝前滚是顺时针）。按走过的路程算：walkPhase × 16 = 走了多少点
    package func rollAngle(radius: CGFloat) -> CGFloat { -facing * CGFloat(walkPhase * 16) / radius }

    /// 刚进入某个姿势的过渡 0 → 1（坐下、趴下不是一下子变过去）
    package func ease(_ seconds: Double = 0.3) -> CGFloat {
        let k = CGFloat(min(1, modeTime / seconds))
        return k * k * (3 - 2 * k)
    }
}

/// 整个桌宠的大致轮廓（打滚、侧躺时找最低点用）：头是个椭圆，身子是个方块，脚底在 y = 0
package struct Figure {
    package let points: [CGPoint]
    /// 绕着转的中心高度（整个轮廓上下的中间）
    package let center: CGFloat

    /// - head: 头图和它摆在哪（用图里不透明的部分当轮廓）；nil = 没有头（纸片人）
    /// - body: 身子的范围（脚底在 y = 0）
    /// - feetHalfWidth: 收腿翻滚时只有鞋底接地，不能把袖子最宽处当成鞋底。
    package init(head: (image: CGImage, rect: CGRect)?, body: CGRect, feetHalfWidth: CGFloat? = nil) {
        var pts = [CGPoint(x: feetHalfWidth.map { -$0 } ?? body.minX, y: 0),
                   CGPoint(x: feetHalfWidth ?? body.maxX, y: 0),
                   CGPoint(x: body.minX, y: body.maxY), CGPoint(x: body.maxX, y: body.maxY)]
        if feetHalfWidth != nil {
            pts += [CGPoint(x: body.minX, y: body.midY), CGPoint(x: body.maxX, y: body.midY)]
        }
        if let h = head { pts += Self.outline(of: h.image, in: h.rect) }
        points = pts
        let ys = pts.map(\.y)
        center = (ys.min()! + ys.max()!) / 2
    }

    /// 图里不透明部分的边缘点（缩到 48 格以内扫一遍，每行最左最右、每列最上最下），放到 rect 里
    static func outline(of img: CGImage, in rect: CGRect) -> [CGPoint] {
        let n = 48
        let w = max(1, min(n, img.width)), h = max(1, min(n, img.height))
        let c = Bitmap.context(w, h)
        c.interpolationQuality = .medium
        c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        guard let data = c.data else { return [] }
        let px = data.assumingMemoryBound(to: UInt8.self)
        func solid(_ x: Int, _ y: Int) -> Bool { px[y * c.bytesPerRow + x * 4 + 3] > 64 }   // y = 0 是最上面一行
        func point(_ x: Int, _ y: Int) -> CGPoint {
            CGPoint(x: rect.minX + (CGFloat(x) + 0.5) / CGFloat(w) * rect.width,
                    y: rect.maxY - (CGFloat(y) + 0.5) / CGFloat(h) * rect.height)
        }
        var pts: [CGPoint] = []
        for y in 0..<h {
            if let l = (0..<w).first(where: { solid($0, y) }), let r = (0..<w).last(where: { solid($0, y) }) {
                pts += [point(l, y), point(r, y)]
            }
        }
        for x in 0..<w {
            if let t = (0..<h).first(where: { solid(x, $0) }), let b = (0..<h).last(where: { solid(x, $0) }) {
                pts += [point(x, t), point(x, b)]
            }
        }
        return pts.isEmpty ? [CGPoint(x: rect.minX, y: rect.minY), CGPoint(x: rect.maxX, y: rect.maxY)] : pts
    }

    /// 绕中心转 angle，再上下挪一挪让最低点刚好贴地。angle = 0 时就是原样
    package func grounded(_ angle: CGFloat, extra: [CGPoint] = []) -> CGAffineTransform {
        guard angle != 0 else { return .identity }
        let turn = CGAffineTransform(rotationAngle: angle).translatedBy(x: 0, y: -center)
        var low = points.reduce(CGFloat.infinity) { min($0, $1.applying(turn).y) }
        for point in extra { low = min(low, point.applying(turn).y) }
        return CGAffineTransform(translationX: 0, y: -low).rotated(by: angle).translatedBy(x: 0, y: -center)
    }
}

/// 桌宠的"骨骼"：每副骨架（`BodySkeleton`）一个实现。坐标原点 = 脚底中心，y 向上
@MainActor package protocol PetRig: AnyObject {
    var root: CALayer { get }
    /// 需要额外预留的下落高度，单位为未缩放的点。
    var fallingHeight: CGFloat? { get }
    /// 身体可点击区域（相对脚底）
    var hitRect: CGRect { get }
    /// 头部区域（相对脚底），用来判断"摸头"
    var headRect: CGRect { get }
    func setAssets(_ a: PetAssets)
    func update(_ s: RigState)
    /// 照片头现在显示的是第几张表情（眼睛 × 3 + 嘴）；没有表情图时 nil
    var faceShown: Int? { get }
    /// 戴上帽子、眼镜、脖子上的
    func setOutfit(_ o: Outfit)
    /// 现在真的戴在身上的（眼镜要找到眼睛才戴得上）
    var outfitShown: Outfit { get }
    /// 道具拿在哪（默认按头和身子的范围算，见 Props.swift）
    func propSpot(_ k: PropKind) -> PropSpot
}

extension PetRig {
    package var faceShown: Int? { nil }
    package var fallingHeight: CGFloat? { nil }
}

@MainActor package enum RigFactory {
    package static func make(_ style: PetStyle, _ assets: PetAssets) -> PetRig {
        let t = style.template
        if assets.isDango { return DangoRig(t.id) }
        switch t.skeleton {
        case .biped: return ChibiRig(assets: assets, template: t)
        case .cat: return CatRig(assets: assets, template: t)
        case .blob: return MochiRig(assets: assets, template: t)
        case .paper: return PaperRig(assets: assets)
        }
    }
}
