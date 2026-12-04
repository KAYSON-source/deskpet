import AppKit
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers

/// 图片处理小工具：裁透明边、缩放、贴纸描边、取色、emoji 转图片
enum ImageKit {
    static let sRGB = CGColorSpace(name: CGColorSpace.sRGB)!

    static func context(_ w: Int, _ h: Int) -> CGContext {
        CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                  space: sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    }

    static func render(_ w: Int, _ h: Int, _ draw: (CGContext) -> Void) -> CGImage {
        let c = context(w, h)
        draw(c)
        return c.makeImage()!
    }

    /// RGBA 像素，第 0 行是图片顶部
    struct Pixels {
        let w: Int, h: Int
        var data: [UInt8]
    }

    static func pixels(_ img: CGImage) -> Pixels {
        let w = img.width, h = img.height
        var data = [UInt8](repeating: 0, count: w * h * 4)
        data.withUnsafeMutableBytes { p in
            let c = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                              space: sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
            c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
        return Pixels(w: w, h: h, data: data)
    }

    /// 不透明像素的包围盒（左上角为原点的像素坐标）
    static func alphaBounds(_ px: Pixels, threshold: UInt8 = 12) -> CGRect? {
        var minX = px.w, minY = px.h, maxX = -1, maxY = -1
        px.data.withUnsafeBufferPointer { d in
            for y in 0..<px.h {
                let row = y * px.w * 4
                var hit = false
                for x in 0..<px.w where d[row + x * 4 + 3] > threshold {
                    if x < minX { minX = x }
                    if x > maxX { maxX = x }
                    hit = true
                }
                if hit {
                    if y < minY { minY = y }
                    maxY = y
                }
            }
        }
        guard maxX >= 0 else { return nil }
        return CGRect(x: minX, y: minY, width: maxX - minX + 1, height: maxY - minY + 1)
    }

    static func trim(_ img: CGImage) -> CGImage? {
        guard let r = alphaBounds(pixels(img)) else { return nil }
        return img.cropping(to: r)
    }

    static func scaled(_ img: CGImage, maxSide: CGFloat) -> CGImage {
        let s = maxSide / CGFloat(max(img.width, img.height))
        if s >= 1 { return img }
        let w = max(1, Int(CGFloat(img.width) * s)), h = max(1, Int(CGFloat(img.height) * s))
        return render(w, h) { c in
            c.interpolationQuality = .high
            c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
    }

    /// 给抠图加一圈白色"贴纸"描边 + 淡淡的投影，抠得不完美的边缘也会显得干净可爱
    static func sticker(_ img: CGImage, outline r: CGFloat) -> CGImage {
        let w = img.width, h = img.height
        let rect = CGRect(x: 0, y: 0, width: w, height: h)
        let silhouette = render(w, h) { c in
            c.draw(img, in: rect)
            c.setBlendMode(.sourceIn)
            c.setFillColor(CGColor(gray: 1, alpha: 1))
            c.fill(rect)
        }
        let pad = Int(r * 2)
        return render(w + pad * 2, h + pad * 2) { c in
            let o = CGFloat(pad)
            c.setShadow(offset: CGSize(width: 0, height: -1.5), blur: r * 1.2, color: CGColor(gray: 0, alpha: 0.28))
            c.beginTransparencyLayer(auxiliaryInfo: nil)
            for radius in [r, r * 0.5] {
                for i in 0..<28 {
                    let a = Double(i) / 28 * 2 * Double.pi
                    c.draw(silhouette, in: CGRect(x: o + CGFloat(cos(a)) * radius, y: o + CGFloat(sin(a)) * radius,
                                                  width: CGFloat(w), height: CGFloat(h)))
                }
            }
            c.endTransparencyLayer()
            c.setShadow(offset: .zero, blur: 0, color: nil)
            c.draw(img, in: CGRect(x: o, y: o, width: CGFloat(w), height: CGFloat(h)))
        }
    }

    /// 某个区域（左上角原点像素坐标）内不透明像素的平均颜色
    /// excluding：跳过和这个颜色很接近的像素（比如取衣服颜色时跳过皮肤）
    static func averageColor(_ px: Pixels, in rect: CGRect, excluding ex: RGB? = nil, tolerance: Double = 0.15) -> RGB? {
        let r = rect.intersection(CGRect(x: 0, y: 0, width: px.w, height: px.h)).integral
        guard !r.isNull, r.width >= 1, r.height >= 1 else { return nil }
        var sr = 0.0, sg = 0.0, sb = 0.0, n = 0.0
        let tol2 = tolerance * tolerance * 255 * 255
        for y in Int(r.minY)..<min(px.h, Int(r.maxY)) {
            for x in stride(from: Int(r.minX), to: min(px.w, Int(r.maxX)), by: 2) {
                let i = (y * px.w + x) * 4
                if px.data[i + 3] > 220 {
                    if let e = ex {
                        let dr = Double(px.data[i]) - e.r * 255, dg = Double(px.data[i + 1]) - e.g * 255, db = Double(px.data[i + 2]) - e.b * 255
                        if (dr * dr + dg * dg + db * db) / 3 < tol2 { continue }
                    }
                    sr += Double(px.data[i]); sg += Double(px.data[i + 1]); sb += Double(px.data[i + 2]); n += 1
                }
            }
        }
        guard n > 20 else { return nil }
        return RGB(r: sr / n / 255, g: sg / n / 255, b: sb / n / 255)
    }

    @MainActor static func emoji(_ s: String, px: Int) -> CGImage {
        render(px, px) { c in
            let g = NSGraphicsContext(cgContext: c, flipped: false)
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = g
            let str = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: CGFloat(px) * 0.78)])
            let b = str.size()
            str.draw(at: NSPoint(x: (CGFloat(px) - b.width) / 2, y: (CGFloat(px) - b.height) / 2))
            NSGraphicsContext.restoreGraphicsState()
        }
    }

    static func writePNG(_ img: CGImage, to url: URL) {
        guard let d = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil) else { return }
        CGImageDestinationAddImage(d, img, nil)
        CGImageDestinationFinalize(d)
    }

    static func loadCG(_ url: URL) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateImageAtIndex(s, 0, nil)
    }
}
