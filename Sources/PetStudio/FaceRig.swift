import CoreGraphics
import Vision
import PetCore

/// 照片头的表情：在抠好的头图上找眼睛、眉毛、嘴、下巴，把照片本身变形成眨眼、张嘴的样子。
///
/// - 闭眼：眼睛上方的眼皮（眼睛和眉毛之间那块皮肤）往下拉，盖住眼睛，盖到哪儿画一道睫毛线
/// - 张嘴：上嘴唇不动，下嘴唇往下挪（下巴不动，中间压扁一点），空出来的地方画嘴里（深色、舌头、张大时露上牙）
///
/// 全在本机算，只用头图本身（老桌宠没有原照片也行）。找不到脸、或者脸太小，就没有表情
package enum FaceRig {
    /// 头图上的关键点（像素，左上原点，y 向下）
    package struct Landmarks: Sendable {
        package var eyes: [[CGPoint]]           // 两只眼睛的轮廓
        package var brows: [[CGPoint]]          // 眉毛（可能没有）
        package var outerLips: [CGPoint]
        package var innerLips: [CGPoint]
        package var contour: [CGPoint]          // 脸的轮廓（下巴），可能为空
    }

    /// 眼睛：睁 / 半闭 / 闭，嘴：闭 / 微张 / 张大
    static let eyeClosure: [Float] = [0, 0.55, 1]
    static let mouthOpening: [Float] = [0, 0.42, 1]

    package static func frames(for head: CGImage) -> FaceFrames? {
        guard let lm = detect(head) else { return nil }
        return frames(head, lm)
    }

    // MARK: 找关键点

    static func detect(_ head: CGImage) -> Landmarks? {
        let W = head.width, H = head.height
        // 贴纸是透明底：先铺在白底上（和白色描边一个颜色），Vision 认得更稳
        let flat = Bitmap.render(W, H) { c in
            c.setFillColor(CGColor(gray: 1, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: W, height: H))
            c.draw(head, in: CGRect(x: 0, y: 0, width: W, height: H))
        }
        let req = VNDetectFaceLandmarksRequest()
        try? VNImageRequestHandler(cgImage: flat, options: [:]).perform([req])
        guard let face = req.results?.max(by: { $0.boundingBox.width < $1.boundingBox.width }),
              let l = face.landmarks,
              let le = l.leftEye, let re = l.rightEye, let ol = l.outerLips, let il = l.innerLips else { return nil }
        let size = CGSize(width: W, height: H)
        func pts(_ r: VNFaceLandmarkRegion2D?) -> [CGPoint] {
            guard let r, r.pointCount > 0 else { return [] }
            return r.pointsInImage(imageSize: size).map { CGPoint(x: $0.x, y: CGFloat(H) - $0.y) }   // 转成左上原点
        }
        return Landmarks(eyes: [pts(le), pts(re)], brows: [pts(l.leftEyebrow), pts(l.rightEyebrow)].filter { !$0.isEmpty },
                         outerLips: pts(ol), innerLips: pts(il), contour: pts(l.faceContour))
    }

    // MARK: 几何

    /// 一个五官的局部坐标：s 沿着两个角的连线，t 垂直于它、往上为正
    struct Frame {
        let cx: Float, cy: Float
        let ux: Float, uy: Float        // 沿两个角
        var nx: Float { uy }            // 往上（图像 y 向下）
        var ny: Float { -ux }
        let half: Float                 // 两角距离的一半

        init(corners a: CGPoint, _ b: CGPoint) {
            let (l, r) = a.x <= b.x ? (a, b) : (b, a)
            cx = Float(l.x + r.x) / 2; cy = Float(l.y + r.y) / 2
            let dx = Float(r.x - l.x), dy = Float(r.y - l.y)
            let len = max(1e-3, (dx * dx + dy * dy).squareRoot())
            ux = dx / len; uy = dy / len; half = len / 2
        }

        func local(_ x: Float, _ y: Float) -> (s: Float, t: Float) {
            let dx = x - cx, dy = y - cy
            return (dx * ux + dy * uy, dx * nx + dy * ny)
        }

        func world(_ s: Float, _ t: Float) -> (x: Float, y: Float) {
            (cx + s * ux + t * nx, cy + s * uy + t * ny)
        }

        func t(_ p: CGPoint) -> Float { local(Float(p.x), Float(p.y)).t }
        func s(_ p: CGPoint) -> Float { local(Float(p.x), Float(p.y)).s }

        /// 一块 s∈[s0,s1]、t∈[t0,t1] 的区域在图上的外接框（像素，已截到图里）
        func bounds(_ s0: Float, _ s1: Float, _ t0: Float, _ t1: Float, w: Int, h: Int) -> (Int, Int, Int, Int) {
            let cs = [world(s0, t0), world(s0, t1), world(s1, t0), world(s1, t1)]
            let x0 = max(0, Int(cs.map(\.x).min()!.rounded(.down)) - 1), x1 = min(w - 1, Int(cs.map(\.x).max()!.rounded(.up)) + 1)
            let y0 = max(0, Int(cs.map(\.y).min()!.rounded(.down)) - 1), y1 = min(h - 1, Int(cs.map(\.y).max()!.rounded(.up)) + 1)
            return (x0, x1, y0, y1)
        }
    }

    /// 眼睛：上眼皮高 up、下眼皮深 down（正数），上面可以往下拉的眼皮皮肤有 skin 那么高
    struct Eye {
        let f: Frame
        let up: Float, down: Float, skin: Float
        let reach: Float                 // 变形范围的半宽（比两个眼角稍宽一点）
        let lash: (Float, Float, Float)
        let lashWidth: Float
    }

    /// 嘴：上下唇的缝在中间离两嘴角连线 seam 高；下巴尖在 chin（负数）；最多张开 open
    struct Mouth {
        let f: Frame
        let reach: Float
        let seam: Float, chin: Float, open: Float
        let lift: Float                  // 上唇以上能往上挤的那段有多高（从嘴缝算）
    }

    static func eyeGeometry(_ pts: [CGPoint], brows: [CGPoint]?, px: ImageKit.Pixels) -> Eye? {
        guard pts.count >= 4, let l = pts.min(by: { $0.x < $1.x }), let r = pts.max(by: { $0.x < $1.x }) else { return nil }
        let f = Frame(corners: l, r)
        guard f.half >= 3 else { return nil }
        let ts = pts.map(f.t)
        // Vision 的眼睛轮廓常常比真的眼皮小一圈：上下各放宽一点，免得闭眼后上面还露一条眼白
        let up = max(1.5, ts.max()! * 1.2 + 0.8), down = max(1, -ts.min()! * 1.15 + 0.6)
        var skin = (up + down) * 1.1
        if let brows, !brows.isEmpty {
            let low = brows.map(f.t).min()!
            if low > up + 1 { skin = max((up + down) * 0.7, (low - up) * 0.8) }
        }
        // 睫毛颜色：眼睛范围里最暗的那些像素，再压暗一点
        var lum: [(Float, Float, Float, Float)] = []
        let (x0, x1, y0, y1) = f.bounds(-f.half, f.half, -down, up, w: px.w, h: px.h)
        for y in y0...y1 {
            for x in x0...x1 {
                let i = (y * px.w + x) * 4
                let a = Float(px.data[i + 3]) / 255
                guard a > 0.9 else { continue }
                let r = Float(px.data[i]) / 255 / a, g = Float(px.data[i + 1]) / 255 / a, b = Float(px.data[i + 2]) / 255 / a
                lum.append((0.3 * r + 0.59 * g + 0.11 * b, r, g, b))
            }
        }
        lum.sort { $0.0 < $1.0 }
        let dark = lum.prefix(max(1, lum.count / 7))
        let n = Float(dark.count)
        var lash: (Float, Float, Float) = (0.12, 0.09, 0.08)
        if !dark.isEmpty {
            lash = (dark.reduce(0) { $0 + $1.1 } / n * 0.6, dark.reduce(0) { $0 + $1.2 } / n * 0.6, dark.reduce(0) { $0 + $1.3 } / n * 0.6)
        }
        return Eye(f: f, up: up, down: down, skin: skin, reach: f.half * 1.15, lash: lash,
                   lashWidth: max(0.9, (up + down) * 0.1))
    }

    static func mouthGeometry(outer: [CGPoint], inner: [CGPoint], contour: [CGPoint]) -> Mouth? {
        guard outer.count >= 4, let l = outer.min(by: { $0.x < $1.x }), let r = outer.max(by: { $0.x < $1.x }) else { return nil }
        let f = Frame(corners: l, r)
        guard f.half >= 4 else { return nil }
        // 上下唇的缝：内唇轮廓中间那段的平均高度
        let mid = inner.filter { abs(f.s($0)) < f.half * 0.5 }
        let seam = mid.isEmpty ? 0 : mid.map(f.t).reduce(0, +) / Float(mid.count)
        let lipBottom = outer.map(f.t).min()!
        // 下巴尖：脸轮廓里嘴正下方最低的点；没有就按下唇往下估
        let below = contour.filter { abs(f.s($0)) < f.half * 0.5 }.map(f.t)
        var chin = below.min() ?? (lipBottom - (seam - lipBottom) * 1.6)
        chin = min(chin, lipBottom - 2)
        let open = min(f.half * 0.5, (seam - chin) * 0.5)
        guard open >= 1.5 else { return nil }
        let lipTop = outer.map(f.t).max()!
        return Mouth(f: f, reach: f.half * 1.04, seam: seam, chin: chin, open: open, lift: max(3, (lipTop - seam) * 1.9))
    }

    // MARK: 变形

    static func frames(_ head: CGImage, _ lm: Landmarks) -> FaceFrames? {
        let px = ImageKit.pixels(head)
        func brow(for eye: [CGPoint]) -> [CGPoint]? {
            guard !eye.isEmpty else { return nil }
            let ex = eye.map(\.x).reduce(0, +) / CGFloat(eye.count)
            return lm.brows.min { abs($0.map(\.x).reduce(0, +) / CGFloat($0.count) - ex) < abs($1.map(\.x).reduce(0, +) / CGFloat($1.count) - ex) }
        }
        let eyes = lm.eyes.compactMap { eyeGeometry($0, brows: brow(for: $0), px: px) }
        guard eyes.count == 2, let mouth = mouthGeometry(outer: lm.outerLips, inner: lm.innerLips, contour: lm.contour) else { return nil }
        var images: [CGImage] = []
        for k in eyeClosure {
            var withEyes = px
            if k > 0 { for e in eyes { closeEye(e, k, src: px, dst: &withEyes) } }
            for m in mouthOpening {
                if k == 0 && m == 0 { images.append(head); continue }
                var out = withEyes
                if m > 0 { openMouth(mouth, m, src: withEyes, dst: &out) }
                images.append(ImageKit.image(out))
            }
        }
        return FaceFrames(images: images, anchors: anchors(lm, mouth: mouth))
    }

    @inline(__always) static func smooth(_ x: Float) -> Float { let k = min(1, max(0, x)); return k * k * (3 - 2 * k) }
    @inline(__always) static func mix(_ a: (Float, Float, Float), _ b: (Float, Float, Float), _ k: Float) -> (Float, Float, Float) {
        (a.0 + (b.0 - a.0) * k, a.1 + (b.1 - a.1) * k, a.2 + (b.2 - a.2) * k)
    }

    /// 五官位置：两眼中心、下巴尖、脸宽（给眼镜、帽子、围巾定位）
    static func anchors(_ lm: Landmarks, mouth: Mouth) -> FaceAnchors? {
        let centers = lm.eyes.filter { !$0.isEmpty }.map { e in
            CGPoint(x: e.map(\.x).reduce(0, +) / CGFloat(e.count), y: e.map(\.y).reduce(0, +) / CGFloat(e.count))
        }.sorted { $0.x < $1.x }
        guard centers.count == 2 else { return nil }
        let d = hypot(centers[1].x - centers[0].x, centers[1].y - centers[0].y)
        var chin: CGPoint
        if let low = lm.contour.max(by: { $0.y < $1.y }), !lm.contour.isEmpty {
            chin = low
        } else {
            let p = mouth.f.world(0, mouth.chin)
            chin = CGPoint(x: CGFloat(p.x), y: CGFloat(p.y))
        }
        let xs = lm.contour.map(\.x)
        let width = xs.count >= 2 ? max(xs.max()! - xs.min()!, d * 1.6) : d * 2.3
        return FaceAnchors(leftEye: centers[0], rightEye: centers[1], chin: chin, faceWidth: width)
    }

    /// 双线性取样（预乘 RGBA），出界取边上的
    @inline(__always)
    static func sample(_ p: ImageKit.Pixels, _ x: Float, _ y: Float) -> (Float, Float, Float, Float) {
        let fx = min(max(x - 0.5, 0), Float(p.w - 1)), fy = min(max(y - 0.5, 0), Float(p.h - 1))
        let x0 = Int(fx), y0 = Int(fy), x1 = min(x0 + 1, p.w - 1), y1 = min(y0 + 1, p.h - 1)
        let ax = fx - Float(x0), ay = fy - Float(y0)
        var out: (Float, Float, Float, Float) = (0, 0, 0, 0)
        for (xx, yy, wgt) in [(x0, y0, (1 - ax) * (1 - ay)), (x1, y0, ax * (1 - ay)), (x0, y1, (1 - ax) * ay), (x1, y1, ax * ay)] {
            let i = (yy * p.w + xx) * 4
            out.0 += Float(p.data[i]) * wgt; out.1 += Float(p.data[i + 1]) * wgt
            out.2 += Float(p.data[i + 2]) * wgt; out.3 += Float(p.data[i + 3]) * wgt
        }
        return out
    }

    /// 写回一个像素，透明度保持原图这个位置的（变形只动脸里面，外轮廓一点不变）
    @inline(__always)
    static func put(_ p: inout ImageKit.Pixels, _ x: Int, _ y: Int, _ c0: (Float, Float, Float, Float)) {
        let i = (y * p.w + x) * 4
        let a = Float(p.data[i + 3])
        let k: Float = c0.3 > 0 ? a / c0.3 : 0
        let c = (c0.0 * k, c0.1 * k, c0.2 * k, a)
        p.data[i] = UInt8(min(255, max(0, c.0.rounded()))); p.data[i + 1] = UInt8(min(255, max(0, c.1.rounded())))
        p.data[i + 2] = UInt8(min(255, max(0, c.2.rounded()))); p.data[i + 3] = UInt8(min(255, max(0, c.3.rounded())))
    }

    /// 把不透明的颜色 col（0…1）按 cover 盖到预乘像素 c 上
    @inline(__always)
    static func over(_ c: (Float, Float, Float, Float), _ col: (Float, Float, Float), _ cover: Float) -> (Float, Float, Float, Float) {
        let k = min(1, max(0, cover))
        return (c.0 * (1 - k) + col.0 * 255 * k, c.1 * (1 - k) + col.1 * 255 * k,
                c.2 * (1 - k) + col.2 * 255 * k, c.3 * (1 - k) + 255 * k)
    }

    /// 闭眼 k（0 睁开，1 闭上）：眼皮的下沿从上眼皮移到 lid = up − k(up + down)，
    /// 眼皮上面那块皮肤 [up, up+skin] 拉长铺满 [lid, up+skin]，下沿画睫毛线
    static func closeEye(_ e: Eye, _ k: Float, src: ImageKit.Pixels, dst: inout ImageKit.Pixels) {
        let f = e.f
        let (x0, x1, y0, y1) = f.bounds(-e.reach, e.reach, -e.down - 3, e.up + e.skin + 1, w: src.w, h: src.h)
        for y in y0...y1 {
            for x in x0...x1 {
                let (s, t) = f.local(Float(x) + 0.5, Float(y) + 0.5)
                guard abs(s) < e.reach else { continue }
                let q = 1 - (s / e.reach) * (s / e.reach)          // 眼睛中间 1，两角 0（眼睛是橄榄形）
                let up = e.up * q, down = e.down * q
                let top = up + e.skin
                let lid = up - k * (up + down)
                guard t >= lid - 2, t <= top else { continue }
                var c: (Float, Float, Float, Float)
                if t >= lid {
                    let ts = up + (t - lid) * (top - up) / max(top - lid, 1e-3)
                    let (sx, sy) = f.world(s, ts)
                    c = sample(src, sx, sy)
                } else {
                    c = sample(src, Float(x) + 0.5, Float(y) + 0.5)
                }
                // 睫毛线：中间粗、眼角细；只在闭到一半以上时画
                if k >= 0.5 {
                    let w = e.lashWidth * (0.35 + 0.65 * q.squareRoot()) * (0.6 + 0.4 * k)
                    let d = abs(t - lid)
                    c = over(c, e.lash, (w + 0.7 - d) / 1.2 * 0.82)
                }
                put(&dst, x, y, c)
            }
        }
    }

    /// 张嘴 k（0 闭，1 张到最大）：嘴缝往上下分开（下巴往下多、上唇往上少），
    /// 上唇到鼻子下面、下唇到下巴尖这两段各自压扁一点（外轮廓不动），空出来的地方画嘴里
    static func openMouth(_ m: Mouth, _ k: Float, src: ImageKit.Pixels, dst: inout ImageKit.Pixels) {
        let f = m.f
        let (x0, x1, y0, y1) = f.bounds(-m.reach, m.reach, m.chin - 1, max(m.seam, 0) + m.lift + 1, w: src.w, h: src.h)
        let big = k > 0.7
        for y in y0...y1 {
            for x in x0...x1 {
                let (s, t) = f.local(Float(x) + 0.5, Float(y) + 0.5)
                guard abs(s) < m.reach else { continue }
                let q = 1 - (s / m.reach) * (s / m.reach)
                let seam = m.seam * q                      // 嘴角处缝贴着两角连线
                let ceil = seam + m.lift
                let o = m.open * k * pow(q, 0.85)
                let top = seam + o * 0.28, bottom = seam - o * 0.72
                guard t <= ceil, t >= m.chin else { continue }
                let ts: Float
                if t >= top {
                    ts = seam + (t - top) * (ceil - seam) / max(ceil - top, 1e-3)
                } else if t <= bottom {
                    ts = m.chin + (t - m.chin) * (seam - m.chin) / max(bottom - m.chin, 1e-3)
                } else {
                    ts = seam
                }
                let (sx, sy) = f.world(s, ts)
                var c = sample(src, sx, sy)
                // 嘴里：深色腔（上唇底下更暗），中间靠下是舌头，张大时上面露一排牙；边上 1 像素多软过渡
                if o > 0.3 && t <= top + 1 && t >= bottom - 1 {
                    let v = (top - t) / max(o, 1e-3)               // 0 上唇 → 1 下唇
                    let side = abs(s) / m.reach
                    var col = mix((0.15, 0.04, 0.045), (0.3, 0.09, 0.1), smooth(v / 0.6) * (1 - side))
                    let tongue = smooth((v - 0.5) / 0.4) * max(0, 1 - side / 0.7)
                    col = mix(col, (0.6, 0.27, 0.28), tongue * 0.85)
                    if big {
                        let teethH = 0.3 - 0.15 * side * side       // 中间的牙露得多，两边少
                        if v < teethH && side < 0.6 {
                            let shade = 0.72 + 0.22 * (1 - smooth((side - 0.25) / 0.35))
                            let edge = smooth((teethH - v) * o / 1.4) * smooth((0.6 - side) / 0.08)
                            col = mix(col, (0.9 * shade, 0.87 * shade, 0.8 * shade), edge)
                        }
                    }
                    let cover = min(1, (top + 1 - t) / 1.5, (t - (bottom - 1)) / 1.5)
                    c = over(c, col, cover)
                }
                put(&dst, x, y, c)
            }
        }
    }
}
