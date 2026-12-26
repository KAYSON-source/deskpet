import CoreGraphics
import PetCore

/// 图片处理小工具：裁透明边、缩放、贴纸描边、取色、emoji 转图片
package enum ImageKit {
    /// RGBA 像素，第 0 行是图片顶部
    package struct Pixels {
        let w: Int, h: Int
        var data: [UInt8]
    }

    package static func pixels(_ img: CGImage) -> Pixels {
        let w = img.width, h = img.height
        var data = [UInt8](repeating: 0, count: w * h * 4)
        data.withUnsafeMutableBytes { p in
            let c = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                              space: Bitmap.sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
            c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
        return Pixels(w: w, h: h, data: data)
    }

    /// 像素 → 图片（RGBA 预乘）
    static func image(_ px: Pixels) -> CGImage {
        var data = px.data
        return data.withUnsafeMutableBytes { p in
            CGContext(data: p.baseAddress, width: px.w, height: px.h, bitsPerComponent: 8, bytesPerRow: px.w * 4,
                      space: Bitmap.sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!.makeImage()!
        }
    }

    /// 不透明像素的包围盒（左上角为原点的像素坐标）
    package static func alphaBounds(_ px: Pixels, threshold: UInt8 = 12) -> CGRect? {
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

    package static func trim(_ img: CGImage) -> CGImage? {
        guard let r = alphaBounds(pixels(img)) else { return nil }
        return img.cropping(to: r)
    }

    static func scaled(_ img: CGImage, maxSide: CGFloat) -> CGImage {
        let s = maxSide / CGFloat(max(img.width, img.height))
        if s >= 1 { return img }
        let w = max(1, Int(CGFloat(img.width) * s)), h = max(1, Int(CGFloat(img.height) * s))
        return Bitmap.render(w, h) { c in
            c.interpolationQuality = .high
            c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
    }

    /// 给抠图加一圈白色"贴纸"描边 + 淡淡的投影，抠得不完美的边缘也会显得干净可爱
    static func sticker(_ img: CGImage, outline r: CGFloat, neck: Bool = false) -> CGImage {
        let w = img.width, h = img.height
        let rect = CGRect(x: 0, y: 0, width: w, height: h)
        let silhouette = Bitmap.render(w, h) { c in
            c.draw(img, in: rect)
            c.setBlendMode(.sourceIn)
            c.setFillColor(CGColor(gray: 1, alpha: 1))
            c.fill(rect)
        }
        let pad = Int(r * 2)
        return Bitmap.render(w + pad * 2, h + pad * 2) { c in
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
            // 仅淡化下巴正中的白边，照片本身最后原样覆盖。衣领在这里和下巴接合。
            if neck {
                c.saveGState()
                c.setBlendMode(.destinationOut)
                let center = CGPoint(x: o + CGFloat(w) / 2, y: o)
                let fade = CGGradient(colorsSpace: CGColorSpaceCreateDeviceGray(),
                                      colors: [CGColor(gray: 0, alpha: 0.94), CGColor(gray: 0, alpha: 0)] as CFArray,
                                      locations: [0, 1])!
                let radius = min(CGFloat(w) * 0.24, CGFloat(h) * 0.23)
                c.drawRadialGradient(fade, startCenter: center, startRadius: radius * 0.58,
                                     endCenter: center, endRadius: radius, options: .drawsBeforeStartLocation)
                c.restoreGState()
            }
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

    /// 脸部受光面的肤色：按亮度排序，取 60%–85% 这一段的平均。阴影、嘴唇、眉眼、胡子落在前面，高光落在后面
    static func skinColor(_ px: Pixels, in rect: CGRect) -> RGB? {
        let r = rect.intersection(CGRect(x: 0, y: 0, width: px.w, height: px.h)).integral
        guard !r.isNull, r.width >= 4, r.height >= 4 else { return nil }
        // 每种亮度（0–255）记一格：个数和三个颜色的总和，省得排序几十万个像素
        var count = [Int](repeating: 0, count: 256), sum = [SIMD3<Double>](repeating: .zero, count: 256), total = 0
        for y in stride(from: Int(r.minY), to: min(px.h, Int(r.maxY)), by: 2) {
            for x in stride(from: Int(r.minX), to: min(px.w, Int(r.maxX)), by: 2) {
                let i = (y * px.w + x) * 4
                guard px.data[i + 3] > 220 else { continue }
                let c = SIMD3(Double(px.data[i]), Double(px.data[i + 1]), Double(px.data[i + 2]))
                guard c.x > c.y, c.y > c.z * 0.92 else { continue }      // 皮肤总是红 > 绿 > 蓝，排除镜片反光和白背景
                let l = min(255, Int(0.299 * c.x + 0.587 * c.y + 0.114 * c.z))
                count[l] += 1; sum[l] += c; total += 1
            }
        }
        guard total > 60 else { return nil }
        let low = total * 60 / 100, high = total * 85 / 100
        var seen = 0, picked = 0.0, all = SIMD3<Double>.zero
        for l in 0..<256 where count[l] > 0 {
            let take = Double(max(0, min(high, seen + count[l]) - max(low, seen)))
            if take > 0 { all += sum[l] / Double(count[l]) * take; picked += take }
            seen += count[l]
        }
        guard picked > 0 else { return nil }
        let c = all / picked / 255
        return RGB(r: c.x, g: c.y, b: c.z)
    }
}
