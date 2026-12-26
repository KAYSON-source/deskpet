import AppKit
import CoreImage
import Vision
import PetCore

enum MattingError: LocalizedError {
    case cannotLoad, noSubject
    var errorDescription: String? {
        switch self {
        case .cannotLoad: return Tr.s("matting.error.cannotLoad")
        case .noSubject: return Tr.s("matting.error.noSubject")
        }
    }
}

/// 本地抠图：macOS 自带的 Vision 框架找人，再按照片颜色精修头发边缘（MatteRefine），照片不会离开这台电脑
package enum Matting {
    /// 改了抠图算法就 +1，已上传的照片会在启动时自动重新抠
    package static let version = 8

    /// 自动抠图，不做任何手动修改（= analyze + render）
    package static func process(url: URL) throws -> PetAssets {
        try render(analyze(url: url), edits: CutoutEdits())
    }

    /// 第一步：读图、跑 Vision，找出人和脸。结果交给修图界面或直接 render
    package static func analyze(url: URL) throws -> CutoutDraft {
        // 1. 读图（自动转正方向），太大的先缩小
        guard var ci = CIImage(contentsOf: url, options: [.applyOrientationProperty: true]) else {
            throw MattingError.cannotLoad
        }
        let side = max(ci.extent.width, ci.extent.height)
        if side > 1600 { ci = ci.transformed(by: CGAffineTransform(scaleX: 1600 / side, y: 1600 / side)) }
        ci = ci.transformed(by: CGAffineTransform(translationX: -ci.extent.minX, y: -ci.extent.minY))
        let ctx = CIContext()
        guard let src = ctx.createCGImage(ci, from: ci.extent.integral, format: .RGBA8, colorSpace: Bitmap.sRGB) else {
            throw MattingError.cannotLoad
        }

        // 2. 同时跑"前景实例分割"、"人像分割（精细档）"和"人脸检测"
        let handler = VNImageRequestHandler(cgImage: src, options: [:])
        let maskReq = VNGenerateForegroundInstanceMaskRequest()
        let personReq = VNGeneratePersonSegmentationRequest()
        personReq.qualityLevel = .accurate
        personReq.outputPixelFormat = kCVPixelFormatType_OneComponent8
        let faceReq = VNDetectFaceLandmarksRequest()   // 人脸框 + 76 个关键点（含下巴轮廓）
        try handler.perform([maskReq, personReq, faceReq])
        guard let obs = maskReq.results?.first, !obs.allInstances.isEmpty else { throw MattingError.noSubject }

        // 3. 合照里只保留"最大那张脸"所在的那个人
        let face = faceReq.results?.max { area($0.boundingBox) < area($1.boundingBox) }
        var instances = obs.allInstances
        if let f = face {
            let label = labelAt(obs.instanceMask, nx: f.boundingBox.midX, ny: f.boundingBox.midY)
            if label > 0, instances.contains(label) { instances = IndexSet(integer: label) }
        }
        let W = src.width, H = src.height
        // 靠得很近的两个人常被前景分割当作一个物体。仅合照额外请求逐人分割。
        try Task.checkCancellation()
        let isolated = try individualMask(main: face, faces: faceReq.results ?? [], handler: handler)
        let instBuf = try isolated ?? obs.generateScaledMaskForImage(forInstances: instances, from: handler)
        let inst = plane(CIImage(cvPixelBuffer: instBuf), W, H, ctx)
        let person = isolated != nil ? nil : personReq.results?.first.map { r -> MatteRefine.Plane in
            let p = CIImage(cvPixelBuffer: r.pixelBuffer)
            return plane(p.transformed(by: CGAffineTransform(scaleX: CGFloat(W) / p.extent.width, y: CGFloat(H) / p.extent.height)),
                         W, H, ctx)
        }
        // 4. 精修边缘（头发）、去掉发丝缝里的背景色
        let masked = refine(src, coarse: coarseMask(instance: inst, person: person))
        let faceInfo = face.map { f -> CutoutDraft.Face in
            var contour: [CGPoint]?
            if let c = f.landmarks?.faceContour, c.pointCount >= 5 {
                contour = c.pointsInImage(imageSize: CGSize(width: masked.width, height: masked.height))
            }
            return CutoutDraft.Face(box: f.boundingBox, contour: contour)
        }
        let draft = CutoutDraft(source: src, masked: masked, face: faceInfo)
        guard ImageKit.alphaBounds(draft.maskedPx) != nil else { throw MattingError.noSubject }
        return draft
    }

    /// 第二步：按手动修改（擦掉/补回、头部框）生成素材。没有修改时和以前的自动抠图结果完全一样
    package static func render(_ d: CutoutDraft, edits: CutoutEdits) throws -> PetAssets {
        let mask = edits.strokes.isEmpty ? nil : MaskPainter.replay(edits.strokes, on: d.autoMask, w: d.w, h: d.h)
        try Task.checkCancellation()
        let masked = d.masked(with: mask)
        let px = mask == nil ? d.maskedPx : ImageKit.pixels(masked)
        guard let bodyBox = ImageKit.alphaBounds(px), let bodyCrop = masked.cropping(to: bodyBox) else {
            throw MattingError.noSubject
        }

        try Task.checkCancellation()
        // 4. 全身（给 B 纸片人用）
        let scaled = ImageKit.scaled(bodyCrop, maxSide: 640)
        let paper = paperBase(scaled, pixels: px, box: bodyBox, face: d.face?.box, strokes: edits.strokes)
        let body = ImageKit.sticker(paper, outline: 10)
        try Task.checkCancellation()
        // 5. 头（给 A 大头Q版用）
        let head = headSticker(d, masked: masked, box: edits.headBox) ?? body
        var skin = DefaultPet.skin
        var shirt = DefaultPet.shirt

        if let b = d.face?.box {
            let W = CGFloat(px.w), H = CGFloat(px.h)
            let fx = b.minX * W, fw = b.width * W, fh = b.height * H
            let top = (1 - b.maxY) * H, chin = (1 - b.minY) * H
            let skinC = ImageKit.averageColor(px, in: CGRect(x: fx + 0.3 * fw, y: top + 0.45 * fh, width: 0.4 * fw, height: 0.25 * fh))
            // 手和脖子的颜色：取整张脸的受光面。skinC 那一小块盖着鼻影和嘴唇，偏红偏暗，只留给下面排除皮肤用
            skin = ImageKit.skinColor(px, in: CGRect(x: fx + 0.12 * fw, y: top + 0.28 * fh, width: 0.76 * fw, height: 0.55 * fh)) ?? skinC ?? skin
            // 衣服颜色：取肩膀一带，跳过和肤色接近的像素（脖子、手臂）
            shirt = ImageKit.averageColor(px, in: CGRect(x: fx - 0.8 * fw, y: chin + 0.6 * fh, width: 2.6 * fw, height: 1.2 * fh),
                                          excluding: skinC, tolerance: 0.16) ?? shirt
        } else {
            shirt = ImageKit.averageColor(px, in: CGRect(x: bodyBox.minX, y: bodyBox.midY,
                                                         width: bodyBox.width, height: bodyBox.height / 2)) ?? shirt
        }
        return PetAssets(head: head, body: body, shirt: shirt, skin: skin, hasFace: d.hasFace)
    }

    /// 头部贴纸。有人脸：只要脸 + 头发，下巴以下（脖子、衣服）全部切掉；
    /// 没人脸：手动框了就按框裁，没框就返回 nil（= 整个人当头）
    static func headSticker(_ d: CutoutDraft, masked: CGImage, box: CGRect?) -> CGImage? {
        guard let rect = box.map(d.pixelRect) ?? d.autoHeadRect, rect.width >= 2, rect.height >= 2,
              let hc = masked.cropping(to: rect) else { return nil }
        let cut: CGImage
        if let f = d.face {
            let clip = headClipPath(face: f, imageW: CGFloat(d.w), imageH: CGFloat(d.h), crop: rect, silhouette: box == nil ? d.maskedPx : nil)
            cut = Bitmap.render(hc.width, hc.height) { c in
                c.addPath(clip)
                c.clip()
                c.draw(hc, in: CGRect(x: 0, y: 0, width: hc.width, height: hc.height))
            }
        } else {
            cut = hc
        }
        guard let ht = ImageKit.trim(cut) else { return nil }
        return ImageKit.sticker(ImageKit.scaled(ht, maxSide: 440), outline: 9, neck: d.hasFace)
    }

    private static func area(_ r: CGRect) -> CGFloat { r.width * r.height }

    // MARK: 边缘精修

    /// 粗蒙版：人像分割的边缘比前景实例细得多（头发不是一坨），但它不分是谁、也不认动物和东西。
    /// 所以只取选中那个实例（往外放宽一圈）范围里的人像分割；
    /// 人像分割在这个实例里几乎没东西（拍的是猫、玩偶……）时，用前景实例
    static func coarseMask(instance: MatteRefine.Plane, person: MatteRefine.Plane?) -> MatteRefine.Plane {
        guard let person else { return instance }
        let w = instance.w, h = instance.h
        let grow = max(6, max(w, h) / 40)
        let hard = MatteRefine.Plane(w: w, h: h, v: instance.v.map { $0 >= 0.5 ? 1 : 0 })
        let near = MatteRefine.boxMean(hard, grow)
        var out = MatteRefine.Plane(w: w, h: h)
        var instArea: Float = 0, personArea: Float = 0
        for i in 0..<out.v.count {
            instArea += hard.v[i]
            if near.v[i] > 0.001 { out.v[i] = person.v[i] }
            personArea += out.v[i] >= 0.5 ? 1 : 0
        }
        return personArea >= instArea * 0.3 ? out : instance
    }

    /// 粗蒙版 → 抠好的图（RGBA 预乘）：边缘带里按颜色重算透明度，再估计发丝本来的颜色
    package static func refine(_ src: CGImage, coarse: MatteRefine.Plane) -> CGImage {
        let (R, G, B, _) = MatteRefine.planes(ImageKit.pixels(src))
        let band = max(4, max(src.width, src.height) / 110)
        let alpha = MatteRefine.colorMatte(r: R, g: G, b: B, coarse: coarse, band: band,
                                           spread: 2, lo: 0.1, hi: 0.92, hardFallback: true, connected: true)
        let (fr, fg, fb) = MatteRefine.estimateForeground(r: R, g: G, b: B, alpha: alpha)
        return MatteRefine.compose(r: fr, g: fg, b: fb, alpha: alpha)
    }

    /// Vision 的灰度蒙版（CIImage）→ W×H 的 0…1 浮点图，第 0 行是顶部
    static func plane(_ img: CIImage, _ W: Int, _ H: Int, _ ctx: CIContext) -> MatteRefine.Plane {
        let c = Bitmap.context(W, H)
        if let cg = ctx.createCGImage(img, from: CGRect(x: 0, y: 0, width: W, height: H)) {
            c.interpolationQuality = .high
            c.draw(cg, in: CGRect(x: 0, y: 0, width: W, height: H))
        }
        let px = ImageKit.pixels(c.makeImage()!)
        var v = [Float](repeating: 0, count: W * H)
        for i in 0..<v.count { v[i] = Float(px.data[i * 4]) / 255 }
        return MatteRefine.Plane(w: W, h: H, v: v)
    }

    /// 头部保留区域（裁剪框内的局部坐标，y 向上）：
    /// 中央沿下颌去掉脖子，两侧按发梢的高度收边。保留原蒙版中的透明间隙。
    private static func headClipPath(face f: CutoutDraft.Face, imageW W: CGFloat, imageH H: CGFloat, crop: CGRect, silhouette: ImageKit.Pixels?) -> CGPath {
        let w = crop.width, h = crop.height
        let fh = f.box.height * H
        let bottomY = H - crop.maxY                       // 裁剪框底边在整图（y 向上）中的位置
        func local(_ p: CGPoint) -> CGPoint { CGPoint(x: p.x - crop.minX, y: p.y - bottomY) }

        let path = CGMutablePath()
        if let contour = f.contour, contour.count >= 5 {
            var pts = contour.map(local)
            if let a = pts.first, let z = pts.last, a.x > z.x { pts.reverse() }
            // 以脸中心为基准把轮廓往外放一点点，避免把下巴边缘切掉
            let c = local(CGPoint(x: f.box.midX * W, y: f.box.midY * H))
            pts = pts.map { CGPoint(x: c.x + ($0.x - c.x) * 1.05, y: c.y + ($0.y - c.y) * 1.05) }
            // 从下巴向两侧各走到离下巴约 8% 脸高的位置，之后向外平滑延伸。
            // 直接从太阳穴连到画框会切掉耳下短发。以最低点为基准也能适应偏头。
            let chin = pts.indices.min { pts[$0].y < pts[$1].y }!
            let floor = pts[chin].y + 0.08 * fh
            // 用原分割图，避免涂一笔后整张脸跳变。手选头框沿用原延伸曲线。
            let chinY = H - bottomY - pts[chin].y
            func side(_ step: Int) -> (index: Int, end: CGPoint, control: CGPoint) {
                var index = chin
                func followJaw(until limit: CGFloat) {
                    while pts.indices.contains(index + step), pts[index + step].y <= limit { index += step }
                }
                followJaw(until: floor)
                let outer: CGFloat = step < 0 ? 0 : w
                let fallback = (index, CGPoint(x: outer, y: floor + 0.10 * fh),
                                CGPoint(x: pts[index].x * 0.6 + outer * 0.4, y: floor))
                guard let px = silhouette else { return fallback }
                // 脸颊高度的连续前景决定头宽，避免将下方突然伸出的衣领当成头发。
                let row = Int(chinY - 0.38 * fh)
                var x = Int(c.x + crop.minX)
                func solid(_ col: Int, _ y: Int) -> Bool {
                    (0..<px.h).contains(y) && (0..<px.w).contains(col)
                        && px.data[(y * px.w + col) * 4 + 3] > 64
                }
                guard solid(x, row) else { return fallback }
                while solid(x, row) { x += step }
                let direction = CGFloat(step)
                let temple = pts[step < 0 ? 0 : pts.count - 1].x
                let breadth = max(0, (CGFloat(x) - crop.minX - temple) * direction)
                let edge = temple + direction * breadth
                // 无侧发时多沿下颌走一段。有侧发但发梢已经悬空时保留完整发梢。
                if breadth < 0.10 * fh {
                    followJaw(until: floor + 0.17 * fh)
                }
                if breadth < 0.04 * fh, index != chin {
                    // 贴耳短发下方常有高衣领。向下颌收拢，避免把肩线带进头像。
                    let stop = min(w, max(0, temple + direction * 0.03 * fh))
                    return (index, CGPoint(x: stop, y: floor + 0.41 * fh),
                            CGPoint(x: pts[index].x * 0.55 + stop * 0.45, y: max(floor, pts[index].y)))
                } else if breadth >= 0.10 * fh, !solid(Int(crop.minX + edge - direction * 0.14 * fh), Int(chinY)) {
                    // 蓬松的悬空发梢按弧线收口，窄发和手动框沿用原曲线。
                    if breadth > fh * 0.40, abs(outer - pts[index].x) > 0.4 * fh {
                        return (index, CGPoint(x: outer, y: floor + 0.32 * fh),
                                CGPoint(x: outer, y: floor - 0.04 * fh))
                    }
                    return fallback
                }
                let cap = min(w, max(0, edge + direction * fh * 0.025))
                return (index, CGPoint(x: cap, y: floor + 0.3 * fh),
                        CGPoint(x: cap, y: max(floor, pts[index].y)))
            }
            let left = side(-1), right = side(1)
            path.move(to: CGPoint(x: 0, y: left.end.y))
            path.addLine(to: left.end)
            path.addQuadCurve(to: pts[left.index], control: left.control)
            for point in pts[left.index...right.index].dropFirst() { path.addLine(to: point) }
            path.addQuadCurve(to: right.end, control: right.control)
            path.addLine(to: CGPoint(x: w, y: right.end.y))
        } else {
            // 没拿到关键点：退回到"下巴处画一条弧线"
            let chin = local(CGPoint(x: f.box.midX * W, y: f.box.minY * H - 0.03 * fh))
            path.move(to: CGPoint(x: 0, y: chin.y + 0.45 * fh))
            path.addQuadCurve(to: CGPoint(x: w, y: chin.y + 0.45 * fh), control: CGPoint(x: chin.x, y: chin.y - 0.45 * fh))
        }
        path.addLine(to: CGPoint(x: w, y: h))
        path.addLine(to: CGPoint(x: 0, y: h))
        path.closeSubpath()
        return path
    }

    /// 保持与原先相同的主脸选择。无法可靠分离时保留原路径，仍可手工修图。
    private static func individualMask(main: VNFaceObservation?, faces: [VNFaceObservation], handler: VNImageRequestHandler) throws -> CVPixelBuffer? {
        guard faces.count > 1, let main else { return nil }
        let request = VNGeneratePersonInstanceMaskRequest()
        guard (try? handler.perform([request])) != nil, let obs = request.results?.first,
              obs.allInstances.count > 1 else { return nil }
        try Task.checkCancellation()
        let id = labelAt(obs.instanceMask, nx: main.boundingBox.midX, ny: main.boundingBox.midY)
        guard id > 0, obs.allInstances.contains(id),
              !faces.contains(where: { $0 !== main && labelAt(obs.instanceMask, nx: $0.boundingBox.midX, ny: $0.boundingBox.midY) == id })
        else { return nil }
        return try? obs.generateScaledMaskForImage(forInstances: IndexSet(integer: id), from: handler)
    }

    /// 读取实例分割图在某个归一化坐标处的实例编号
    private static func labelAt(_ pb: CVPixelBuffer, nx: CGFloat, ny: CGFloat) -> Int {
        CVPixelBufferLockBaseAddress(pb, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(pb, .readOnly) }
        guard let base = CVPixelBufferGetBaseAddress(pb) else { return 0 }
        let w = CVPixelBufferGetWidth(pb), h = CVPixelBufferGetHeight(pb), bpr = CVPixelBufferGetBytesPerRow(pb)
        let x = min(w - 1, max(0, Int(nx * CGFloat(w))))
        let y = min(h - 1, max(0, Int((1 - ny) * CGFloat(h))))
        return Int(base.load(fromByteOffset: y * bpr + x, as: UInt8.self))
    }
}

extension Matting {
    /// 仅处理照片底边截断的半身像。保留原图和编辑蒙版，最后再统一生成白边。
    static func paperBase(_ image: CGImage, pixels px: ImageKit.Pixels, box: CGRect,
                          face: CGRect?, strokes: [CutoutStroke]) -> CGImage {
        let height = CGFloat(px.h)
        guard let face, box.maxY >= height - 2, box.width >= 32,
              face.height * height >= box.height * 0.2 else { return image }
        let room = box.maxY - (1 - face.minY) * height
        // 近景只露出很少的衣服。弧线过深会和肩线相交，形成尖角。
        let closeUp = min(1, max(0, (0.65 - room / box.width) / 0.29))
        let depth = min(box.width * 0.44, box.height * 0.29, room * (0.65 - 0.29 * closeUp))
        guard depth >= 8 else { return image }
        // 原有笔刷保护区不能随弧线变浅而缩小。
        let protectedDepth = min(box.width * 0.44, box.height * 0.29, room * 0.65)
        for stroke in strokes {
            let radius = stroke.radius * Double(max(px.w, px.h))
            if stroke.points.contains(where: { $0.y * height + radius >= box.maxY - protectedDepth }) {
                return image
            }
        }
        // 两只脚、衣角等不连续的触底区域不算平切。
        let row = (Int(box.maxY) - 1) * px.w
        var run = 0, longest = 0
        for x in Int(box.minX)..<Int(box.maxX) {
            run = px.data[(row + x) * 4 + 3] >= 100 ? run + 1 : 0
            longest = max(longest, run)
        }
        guard CGFloat(longest) >= box.width * 0.45 else { return image }
        let w = CGFloat(image.width), h = CGFloat(image.height)
        let d = depth * h / box.height
        // 头发宽于肩膀或合照局部串色时，按衣服的连续轮廓定位弧底。
        // 只收明显外突的一侧，左右可独立；完整半身像沿用原弧度。
        func inset(_ left: Bool) -> CGFloat {
            let offsets = [0.55, 0.72, 0.89].map { fraction -> Int in
                let y = Int(box.maxY - depth * fraction) - 1
                let start = left ? Int(box.minX) : Int(box.maxX) - 1
                for i in 0..<Int(box.width) {
                    let x = start + (left ? i : -i)
                    if px.data[(y * px.w + x) * 4 + 3] >= 160 { return i }
                }
                return 0
            }
            let fraction = CGFloat(offsets.sorted()[1]) / box.width
            guard fraction > 0.12, fraction < 0.36 else { return 0 }
            return (fraction - 0.012) * w
        }
        let l = inset(true), r = w - inset(false)
        let span = r - l
        let bend = span * 0.018 * closeUp
        let rise = d * (0.18 + 0.06 * closeUp)
        return Bitmap.render(image.width, image.height) { c in
            c.move(to: CGPoint(x: 0, y: h))
            c.addLine(to: CGPoint(x: 0, y: d))
            c.addLine(to: CGPoint(x: l, y: d))
            c.addCurve(to: CGPoint(x: (l + r) / 2, y: 0), control1: CGPoint(x: l + bend, y: rise),
                       control2: CGPoint(x: l + span * 0.28, y: 0))
            c.addCurve(to: CGPoint(x: r, y: d), control1: CGPoint(x: r - span * 0.28, y: 0),
                       control2: CGPoint(x: r - bend, y: rise))
            c.addLine(to: CGPoint(x: w, y: d))
            c.addLine(to: CGPoint(x: w, y: h))
            c.closePath()
            c.clip()
            c.draw(image, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
    }
}
