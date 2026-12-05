import AppKit
import CoreImage
import Vision
import PetCore

enum MattingError: LocalizedError {
    case cannotLoad, noSubject
    var errorDescription: String? {
        switch self {
        case .cannotLoad: return "无法读取这张图片"
        case .noSubject: return "照片里没找到人物"
        }
    }
}

/// 本地抠图：全部用 macOS 自带的 Vision 框架，照片不会离开这台电脑
package enum Matting {
    /// 改了抠图算法就 +1，已上传的照片会在启动时自动重新抠
    package static let version = 2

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

        // 2. 同时跑"前景实例分割"和"人脸检测"
        let handler = VNImageRequestHandler(cgImage: src, options: [:])
        let maskReq = VNGenerateForegroundInstanceMaskRequest()
        let faceReq = VNDetectFaceLandmarksRequest()   // 人脸框 + 76 个关键点（含下巴轮廓）
        try handler.perform([maskReq, faceReq])
        guard let obs = maskReq.results?.first, !obs.allInstances.isEmpty else { throw MattingError.noSubject }

        // 3. 合照里只保留"最大那张脸"所在的那个人
        let face = faceReq.results?.max { area($0.boundingBox) < area($1.boundingBox) }
        var instances = obs.allInstances
        if let f = face {
            let label = labelAt(obs.instanceMask, nx: f.boundingBox.midX, ny: f.boundingBox.midY)
            if label > 0, instances.contains(label) { instances = IndexSet(integer: label) }
        }
        let buf = try obs.generateMaskedImage(ofInstances: instances, from: handler, croppedToInstancesExtent: false)
        let mci = CIImage(cvPixelBuffer: buf)
        guard let masked = ctx.createCGImage(mci, from: mci.extent, format: .RGBA8, colorSpace: Bitmap.sRGB) else {
            throw MattingError.noSubject
        }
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
        let masked = d.masked(with: mask)
        let px = mask == nil ? d.maskedPx : ImageKit.pixels(masked)
        guard let bodyBox = ImageKit.alphaBounds(px), let bodyCrop = masked.cropping(to: bodyBox) else {
            throw MattingError.noSubject
        }

        // 4. 全身（给 B 纸片人用）
        let body = ImageKit.sticker(ImageKit.scaled(bodyCrop, maxSide: 520), outline: 8)
        // 5. 头（给 A 大头Q版用）
        let head = headSticker(d, masked: masked, box: edits.headBox) ?? body
        var skin = DefaultPet.skin
        var shirt = DefaultPet.shirt

        if let b = d.face?.box {
            let W = CGFloat(px.w), H = CGFloat(px.h)
            let fx = b.minX * W, fw = b.width * W, fh = b.height * H
            let top = (1 - b.maxY) * H, chin = (1 - b.minY) * H
            let skinC = ImageKit.averageColor(px, in: CGRect(x: fx + 0.3 * fw, y: top + 0.45 * fh, width: 0.4 * fw, height: 0.25 * fh))
            skin = skinC ?? skin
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
            let clip = headClipPath(face: f, imageW: CGFloat(d.w), imageH: CGFloat(d.h), crop: rect)
            cut = Bitmap.render(hc.width, hc.height) { c in
                c.addPath(clip)
                c.clip()
                c.draw(hc, in: CGRect(x: 0, y: 0, width: hc.width, height: hc.height))
            }
        } else {
            cut = hc
        }
        guard let ht = ImageKit.trim(cut) else { return nil }
        return ImageKit.sticker(ImageKit.scaled(ht, maxSide: 380), outline: 8)
    }

    private static func area(_ r: CGRect) -> CGFloat { r.width * r.height }

    /// 头部保留区域（裁剪框内的局部坐标，y 向上）：
    /// 下巴轮廓线以上全部保留（脸、耳朵、头发），轮廓线以下切掉。
    /// 轮廓两端（太阳穴）往外斜着延伸到裁剪框边缘，保住两侧的头发，又不会碰到肩膀。
    private static func headClipPath(face f: CutoutDraft.Face, imageW W: CGFloat, imageH H: CGFloat, crop: CGRect) -> CGPath {
        let w = crop.width, h = crop.height
        let fh = f.box.height * H
        let bottomY = H - crop.maxY                       // 裁剪框底边在整图（y 向上）中的位置
        func local(_ p: CGPoint) -> CGPoint { CGPoint(x: p.x - crop.minX, y: p.y - bottomY) }

        let path = CGMutablePath()
        if let contour = f.contour {
            var pts = contour.map(local)
            if let a = pts.first, let z = pts.last, a.x > z.x { pts.reverse() }
            // 以脸中心为基准把轮廓往外放一点点，避免把下巴边缘切掉
            let c = local(CGPoint(x: f.box.midX * W, y: f.box.midY * H))
            pts = pts.map { CGPoint(x: c.x + ($0.x - c.x) * 1.05, y: c.y + ($0.y - c.y) * 1.05) }
            let first = pts.first!, last = pts.last!
            path.move(to: CGPoint(x: 0, y: first.y - 0.2 * fh))
            pts.forEach { path.addLine(to: $0) }
            path.addLine(to: CGPoint(x: w, y: last.y - 0.2 * fh))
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
