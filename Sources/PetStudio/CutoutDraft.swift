import CoreGraphics
import PetCore

/// 一张照片自动分析完的结果：原图、自动抠出来的人、脸在哪。
/// 手动修图（CutoutEdits）都在它上面叠加，随时可以「全部还原」回到这里
package struct CutoutDraft: @unchecked Sendable {   // 里面只有不可变的图片和数组
    /// 原图（转正、缩到长边 ≤1600），和 masked 一样大
    package let source: CGImage
    /// 自动抠图结果（RGBA 预乘，背景透明）
    let masked: CGImage
    let maskedPx: ImageKit.Pixels
    let sourcePx: ImageKit.Pixels
    /// 自动抠图的透明度（第 0 行是顶部）
    let autoMask: [UInt8]
    let face: Face?

    struct Face {
        /// Vision 的人脸框：归一化，原点左下
        let box: CGRect
        /// 脸部轮廓点（像素，原点左下，还没往外放大）；没拿到关键点时 nil
        let contour: [CGPoint]?
    }

    var w: Int { maskedPx.w }
    var h: Int { maskedPx.h }
    var hasFace: Bool { face != nil }

    init(source: CGImage, masked: CGImage, face: Face?) {
        let mp = ImageKit.pixels(masked)
        // 原图统一成和抠图一样大（Vision 输出的尺寸理论上一样，保险起见）
        let src = (source.width == mp.w && source.height == mp.h) ? source
            : Bitmap.render(mp.w, mp.h) { c in
                c.interpolationQuality = .high
                c.draw(source, in: CGRect(x: 0, y: 0, width: mp.w, height: mp.h))
            }
        self.source = src
        self.masked = masked
        self.maskedPx = mp
        self.sourcePx = ImageKit.pixels(src)
        var a = [UInt8](repeating: 0, count: mp.w * mp.h)
        mp.data.withUnsafeBufferPointer { d in
            for i in 0..<a.count { a[i] = d[i * 4 + 3] }
        }
        self.autoMask = a
        self.face = face
    }

    /// 测试用：直接给一张原图和一张蒙版（不跑 Vision）
    package init(source: CGImage, mask: [UInt8], faceBox: CGRect? = nil) {
        let sp = ImageKit.pixels(source)
        precondition(mask.count == sp.w * sp.h)
        let masked = CutoutDraft.compose(sourcePx: sp, maskedPx: nil, autoMask: nil, mask: mask)
        self.init(source: source, masked: masked, face: faceBox.map { Face(box: $0, contour: nil) })
    }

    // MARK: 头部框

    /// 自动头部框（像素，原点左上）：脸往上留出头发，左右留出耳朵和头发，下面到下巴
    var autoHeadRect: CGRect? {
        guard let b = face?.box else { return nil }
        let W = CGFloat(w), H = CGFloat(h)
        let fx = b.minX * W, fw = b.width * W, fh = b.height * H
        let top = (1 - b.maxY) * H, chin = (1 - b.minY) * H
        let y0 = top - 0.9 * fh
        // 侧脸的检测框常偏向鼻尖，另一侧按实际轮廓给后脑留出空间。
        let xs = face?.contour?.map(\.x) ?? []
        func allowance(_ overhang: CGFloat) -> CGFloat {
            min(0.55 * fw, 2.4 * max(0, overhang))
        }
        let left = fx - 0.55 * fw - allowance(fx - (xs.min() ?? fx))
        let right = fx + 1.55 * fw + allowance((xs.max() ?? fx) - fx - fw)
        return CGRect(x: left, y: y0, width: right - left, height: chin + 0.1 * fh - y0)
            .intersection(CGRect(x: 0, y: 0, width: W, height: H)).integral
    }

    /// 归一化（0…1，原点左上）↔ 像素
    func normalized(_ r: CGRect) -> CGRect {
        CGRect(x: r.minX / CGFloat(w), y: r.minY / CGFloat(h), width: r.width / CGFloat(w), height: r.height / CGFloat(h))
    }

    func pixelRect(_ n: CGRect) -> CGRect {
        CGRect(x: n.minX * CGFloat(w), y: n.minY * CGFloat(h), width: n.width * CGFloat(w), height: n.height * CGFloat(h))
            .intersection(CGRect(x: 0, y: 0, width: w, height: h)).integral
    }

    // MARK: 合成

    /// 按一张蒙版把人抠出来。和自动结果一样的像素直接用 Vision 的（保证没修过的地方一模一样），
    /// 改过的像素用原图颜色 × 新透明度
    static func compose(sourcePx sp: ImageKit.Pixels, maskedPx mp: ImageKit.Pixels?, autoMask: [UInt8]?, mask: [UInt8]) -> CGImage {
        var out = [UInt8](repeating: 0, count: sp.w * sp.h * 4)
        sp.data.withUnsafeBufferPointer { s in
            out.withUnsafeMutableBufferPointer { o in
                for i in 0..<mask.count {
                    let m = mask[i]
                    if let mp, let am = autoMask, am[i] == m {
                        let j = i * 4
                        o[j] = mp.data[j]; o[j + 1] = mp.data[j + 1]; o[j + 2] = mp.data[j + 2]; o[j + 3] = mp.data[j + 3]
                        continue
                    }
                    guard m > 0 else { continue }
                    let j = i * 4, mm = UInt32(m)
                    o[j] = UInt8((UInt32(s[j]) * mm + 127) / 255)
                    o[j + 1] = UInt8((UInt32(s[j + 1]) * mm + 127) / 255)
                    o[j + 2] = UInt8((UInt32(s[j + 2]) * mm + 127) / 255)
                    o[j + 3] = UInt8((UInt32(s[j + 3]) * mm + 127) / 255)
                }
            }
        }
        return ImageKit.image(ImageKit.Pixels(w: sp.w, h: sp.h, data: out))
    }

    /// 按修改后的蒙版抠出来的人（没修过就是自动结果本身）
    func masked(with mask: [UInt8]?) -> CGImage {
        guard let mask, mask != autoMask else { return masked }
        return Self.compose(sourcePx: sourcePx, maskedPx: maskedPx, autoMask: autoMask, mask: mask)
    }
}
