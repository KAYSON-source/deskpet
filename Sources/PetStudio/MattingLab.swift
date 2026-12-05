import AppKit
import CoreImage
import Vision
import PetCore

/// 开发用：同一张照片用几种抠图办法各抠一遍，头部区域放大了贴在深色 / 洋红 / 白底上并排比较
package enum MattingLab {
    package static func compare(url: URL, outDir: String) throws {
        guard var ci = CIImage(contentsOf: url, options: [.applyOrientationProperty: true]) else { throw MattingError.cannotLoad }
        let side = max(ci.extent.width, ci.extent.height)
        if side > 1600 { ci = ci.transformed(by: CGAffineTransform(scaleX: 1600 / side, y: 1600 / side)) }
        ci = ci.transformed(by: CGAffineTransform(translationX: -ci.extent.minX, y: -ci.extent.minY))
        let ctx = CIContext()
        guard let src = ctx.createCGImage(ci, from: ci.extent.integral, format: .RGBA8, colorSpace: Bitmap.sRGB) else {
            throw MattingError.cannotLoad
        }
        let W = src.width, H = src.height
        let handler = VNImageRequestHandler(cgImage: src, options: [:])
        let fgReq = VNGenerateForegroundInstanceMaskRequest()
        let personReq = VNGeneratePersonSegmentationRequest()
        personReq.qualityLevel = .accurate
        personReq.outputPixelFormat = kCVPixelFormatType_OneComponent8
        let faceReq = VNDetectFaceRectanglesRequest()
        try handler.perform([fgReq, personReq, faceReq])

        // 粗蒙版 1：前景实例（现在用的）
        guard let obs = fgReq.results?.first else { throw MattingError.noSubject }
        let fgBuf = try obs.generateScaledMaskForImage(forInstances: obs.allInstances, from: handler)
        let fg = Matting.plane(CIImage(cvPixelBuffer: fgBuf), W, H, ctx)
        // 粗蒙版 2：人像分割（精细档）
        guard let pb = personReq.results?.first?.pixelBuffer else { throw MattingError.noSubject }
        let pci = CIImage(cvPixelBuffer: pb)
        let person = Matting.plane(pci.transformed(by: CGAffineTransform(scaleX: CGFloat(W) / pci.extent.width,
                                                                  y: CGFloat(H) / pci.extent.height)), W, H, ctx)
        print("人像分割原始分辨率 \(Int(pci.extent.width))×\(Int(pci.extent.height))，照片 \(W)×\(H)")

        let (R, G, B, _) = MatteRefine.planes(ImageKit.pixels(src))
        let band = max(4, Int(Double(max(W, H)) / 110))
        let rad = max(3, Int(Double(max(W, H)) / 160))
        // 前三个只是对照；最后一个就是 App 里真正用的（Matting.refine）
        var variants: [(String, MatteRefine.Plane, Bool)] = [
            ("A-旧-前景实例", fg, false),
            ("B-人像分割精细", person, false),
            ("C-人像+引导滤波+去背景色", MatteRefine.guidedFilter(r: R, g: G, b: B, p: person, radius: rad, eps: 1e-3), true),
            ("D-人像+颜色算边v1+去背景色", MatteRefine.colorMatte(r: R, g: G, b: B, coarse: person, band: band), true),
        ]
        let final = ImageKit.pixels(Matting.refine(src, coarse: Matting.coarseMask(instance: fg, person: person)))
        variants.append(("Z-现在用的", MatteRefine.planes(final).3, false))
        let finalRGB = MatteRefine.planes(final, unpremultiply: true)

        // 整张的粗蒙版，看看有没有离开人的小块
        let dirURL = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dirURL, withIntermediateDirectories: true)
        let one = MatteRefine.Plane(w: W, h: H, fill: 1)
        let coarse = Matting.coarseMask(instance: fg, person: person)
        for (n, m) in [("mask-fg", fg), ("mask-person", person), ("mask-coarse", coarse), ("mask-final", variants.last!.1)] {
            Bitmap.writePNG(MatteRefine.compose(r: m, g: m, b: m, alpha: one), to: dirURL.appendingPathComponent("\(n).png"))
        }

        // 头部区域
        var crop = CGRect(x: 0, y: 0, width: W, height: H)
        if let f = faceReq.results?.max(by: { $0.boundingBox.width < $1.boundingBox.width })?.boundingBox {
            let fw = f.width * CGFloat(W), fh = f.height * CGFloat(H)
            crop = CGRect(x: f.minX * CGFloat(W) - 0.7 * fw, y: (1 - f.maxY) * CGFloat(H) - 1.0 * fh, width: fw * 2.4, height: fh * 2.2)
                .intersection(crop).integral
        }
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for (name, a, decon) in variants {
            let (fr, fgc, fb) = name.hasPrefix("Z") ? (finalRGB.0, finalRGB.1, finalRGB.2)
                : decon ? MatteRefine.estimateForeground(r: R, g: G, b: B, alpha: a) : (R, G, B)
            let cut = MatteRefine.compose(r: fr, g: fgc, b: fb, alpha: a)
            guard let hc = cut.cropping(to: crop) else { continue }
            let bgs: [CGColor] = [CGColor(srgbRed: 0.12, green: 0.12, blue: 0.14, alpha: 1), CGColor(srgbRed: 0.9, green: 0.1, blue: 0.7, alpha: 1),
                                  CGColor(srgbRed: 0.35, green: 0.75, blue: 0.95, alpha: 1)]
            let z = 2
            let tile = Bitmap.render(hc.width * z * (bgs.count + 2), hc.height * z) { c in
                c.interpolationQuality = .none
                // 第一格：透明度本身
                let am = MatteRefine.compose(r: a, g: a, b: a, alpha: MatteRefine.Plane(w: W, h: H, fill: 1)).cropping(to: crop)!
                c.draw(am, in: CGRect(x: 0, y: 0, width: hc.width * z, height: hc.height * z))
                // 最后一格：淡的透明度放大 6 倍，看有没有鬼影
                let boost = MatteRefine.Plane(w: W, h: H, v: a.v.map { min(1, $0 * 6) })
                let bm = MatteRefine.compose(r: boost, g: boost, b: boost, alpha: MatteRefine.Plane(w: W, h: H, fill: 1)).cropping(to: crop)!
                c.draw(bm, in: CGRect(x: (bgs.count + 1) * hc.width * z, y: 0, width: hc.width * z, height: hc.height * z))
                for (i, bg) in bgs.enumerated() {
                    let r = CGRect(x: (i + 1) * hc.width * z, y: 0, width: hc.width * z, height: hc.height * z)
                    c.setFillColor(bg); c.fill(r)
                    c.draw(hc, in: r)
                }
            }
            Bitmap.writePNG(tile, to: dir.appendingPathComponent("\(name).png"))
            // 最终贴纸（和 App 里一样：裁出头 + 白边），只是不按下巴切
            if let t = ImageKit.trim(hc) {
                Bitmap.writePNG(ImageKit.sticker(ImageKit.scaled(t, maxSide: 380), outline: 8),
                                to: dir.appendingPathComponent("sticker-\(name).png"))
            }
        }
    }
}
