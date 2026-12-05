import CoreGraphics

/// 透明度蒙版的精修：粗蒙版（Vision 给的，边缘糊、头发一坨）→ 贴着照片里真实边缘的细蒙版，
/// 再把头发缝里透出来的背景色去掉。全是普通的数值计算，照片不离开这台电脑
package enum MatteRefine {
    /// 一张浮点图：w × h × channels，第 0 行是顶部
    package struct Plane {
        package var w: Int, h: Int
        package var v: [Float]
        package init(w: Int, h: Int, v: [Float]) { self.w = w; self.h = h; self.v = v }
        package init(w: Int, h: Int, fill: Float = 0) { self.init(w: w, h: h, v: [Float](repeating: fill, count: w * h)) }
        subscript(x: Int, y: Int) -> Float { v[y * w + x] }
    }

    // MARK: 盒式模糊（O(N)，和半径无关）

    /// 每个像素换成以它为中心 (2r+1)² 方框里的平均值（边上按实际落在图里的像素数平均）
    package static func boxMean(_ p: Plane, _ r: Int) -> Plane {
        let w = p.w, h = p.h
        var tmp = [Float](repeating: 0, count: w * h)
        var out = [Float](repeating: 0, count: w * h)
        p.v.withUnsafeBufferPointer { src in
            tmp.withUnsafeMutableBufferPointer { t in
                // 横向
                var row = [Double](repeating: 0, count: w + 1)
                for y in 0..<h {
                    let o = y * w
                    for x in 0..<w { row[x + 1] = row[x] + Double(src[o + x]) }
                    for x in 0..<w {
                        let a = max(0, x - r), b = min(w - 1, x + r)
                        t[o + x] = Float((row[b + 1] - row[a]) / Double(b - a + 1))
                    }
                }
            }
        }
        tmp.withUnsafeBufferPointer { t in
            out.withUnsafeMutableBufferPointer { o in
                var col = [Double](repeating: 0, count: h + 1)
                for x in 0..<w {
                    for y in 0..<h { col[y + 1] = col[y] + Double(t[y * w + x]) }
                    for y in 0..<h {
                        let a = max(0, y - r), b = min(h - 1, y + r)
                        o[y * w + x] = Float((col[b + 1] - col[a]) / Double(b - a + 1))
                    }
                }
            }
        }
        return Plane(w: w, h: h, v: out)
    }

    private static func zip2(_ a: Plane, _ b: Plane, _ f: (Float, Float) -> Float) -> Plane {
        var o = [Float](repeating: 0, count: a.v.count)
        for i in 0..<o.count { o[i] = f(a.v[i], b.v[i]) }
        return Plane(w: a.w, h: a.h, v: o)
    }

    // MARK: 彩色引导滤波（He et al. 2010）

    /// 以照片（r, g, b 三张 0…1 的图）为向导，把粗蒙版 p 修成跟着照片边缘走的蒙版。
    /// r：窗口半径（像素），eps：越小越贴边（也越容易把背景纹理带进来）
    package static func guidedFilter(r R: Plane, g G: Plane, b B: Plane, p: Plane, radius: Int, eps: Float) -> Plane {
        let n = p.v.count
        let mR = boxMean(R, radius), mG = boxMean(G, radius), mB = boxMean(B, radius), mP = boxMean(p, radius)
        func prod(_ a: Plane, _ b: Plane) -> Plane { zip2(a, b, *) }
        let rr = boxMean(prod(R, R), radius), rg = boxMean(prod(R, G), radius), rb = boxMean(prod(R, B), radius)
        let gg = boxMean(prod(G, G), radius), gb = boxMean(prod(G, B), radius), bb = boxMean(prod(B, B), radius)
        let rp = boxMean(prod(R, p), radius), gp = boxMean(prod(G, p), radius), bp = boxMean(prod(B, p), radius)

        var aR = Plane(w: p.w, h: p.h), aG = Plane(w: p.w, h: p.h), aB = Plane(w: p.w, h: p.h), bP = Plane(w: p.w, h: p.h)
        for i in 0..<n {
            let mr = mR.v[i], mg = mG.v[i], mb = mB.v[i], mp = mP.v[i]
            // 协方差矩阵 Σ + eps·I（对称 3×3）
            let s00 = rr.v[i] - mr * mr + eps, s01 = rg.v[i] - mr * mg, s02 = rb.v[i] - mr * mb
            let s11 = gg.v[i] - mg * mg + eps, s12 = gb.v[i] - mg * mb, s22 = bb.v[i] - mb * mb + eps
            let cr = rp.v[i] - mr * mp, cg = gp.v[i] - mg * mp, cb = bp.v[i] - mb * mp
            // 3×3 求逆（伴随矩阵 / 行列式）
            let i00 = s11 * s22 - s12 * s12, i01 = s02 * s12 - s01 * s22, i02 = s01 * s12 - s02 * s11
            let i11 = s00 * s22 - s02 * s02, i12 = s01 * s02 - s00 * s12, i22 = s00 * s11 - s01 * s01
            let det = s00 * i00 + s01 * i01 + s02 * i02
            let inv = det != 0 ? 1 / det : 0
            let ar = (i00 * cr + i01 * cg + i02 * cb) * inv
            let ag = (i01 * cr + i11 * cg + i12 * cb) * inv
            let ab = (i02 * cr + i12 * cg + i22 * cb) * inv
            aR.v[i] = ar; aG.v[i] = ag; aB.v[i] = ab
            bP.v[i] = mp - ar * mr - ag * mg - ab * mb
        }
        let maR = boxMean(aR, radius), maG = boxMean(aG, radius), maB = boxMean(aB, radius), mbP = boxMean(bP, radius)
        var q = Plane(w: p.w, h: p.h)
        for i in 0..<n {
            q.v[i] = min(1, max(0, maR.v[i] * R.v[i] + maG.v[i] * G.v[i] + maB.v[i] * B.v[i] + mbP.v[i]))
        }
        return q
    }

    // MARK: 按颜色算边缘带里的透明度

    /// 粗蒙版二值化后，边界两侧 band 像素宽的一条带是「不确定区」；带外直接用粗蒙版。
    /// 带里每个像素：在附近（band×3 的范围）分别求「确定是人」和「确定是背景」像素的平均颜色 F、B，
    /// 再看这个像素的颜色落在 B→F 这条线上的哪儿：α = (I−B)·(F−B) / |F−B|²。
    /// F 和 B 颜色太接近（分不清）的地方，退回粗蒙版
    /// - spread: 求 F、B 平均色的范围是 band 的几倍（越小越「本地」，背景有阴影 / 渐变时不容易错）
    /// - lo, hi: 最后把 α 从 [lo, hi] 拉到 [0, 1]：低于 lo 的淡影（背景阴影被误算成一点点人）归零，高于 hi 的算全实
    /// - hardFallback: 颜色分不清的地方退回「二值化后轻轻模糊」的蒙版，而不是原来糊糊的粗蒙版
    package static func colorMatte(r R: Plane, g G: Plane, b B: Plane, coarse: Plane, band: Int,
                                   spread: Int = 3, lo: Float = 0, hi: Float = 1, hardFallback: Bool = false,
                                   connected: Bool = false) -> Plane {
        let w = coarse.w, h = coarse.h, n = coarse.v.count
        let hard = Plane(w: w, h: h, v: coarse.v.map { $0 >= 0.5 ? 1 : 0 })
        // 离边界的距离：用盒式平均判断「附近 band 以内有没有另一边的像素」
        let near = boxMean(hard, band)
        var fgK = Plane(w: w, h: h), bgK = Plane(w: w, h: h), unknown = [Bool](repeating: false, count: n)
        for i in 0..<n {
            let m = near.v[i]
            if m > 0.999 { fgK.v[i] = 1 } else if m < 0.001 { bgK.v[i] = 1 } else { unknown[i] = true }
        }
        let rad = band * spread
        let wF = boxMean(fgK, rad), wB = boxMean(bgK, rad)
        func avg(_ c: Plane, _ k: Plane, _ wk: Plane) -> Plane {
            let s = boxMean(zip2(c, k, *), rad)
            return zip2(s, wk) { $1 > 1e-4 ? $0 / $1 : -1 }
        }
        let fR = avg(R, fgK, wF), fG = avg(G, fgK, wF), fB = avg(B, fgK, wF)
        let bR = avg(R, bgK, wB), bG = avg(G, bgK, wB), bB = avg(B, bgK, wB)
        let fallback = hardFallback ? boxMean(hard, 1) : coarse
        var out = hardFallback ? hard : coarse
        for i in 0..<n where unknown[i] {
            out.v[i] = fallback.v[i]
            guard fR.v[i] >= 0, bR.v[i] >= 0 else { continue }   // 附近没有确定的人 / 背景
            let dr = fR.v[i] - bR.v[i], dg = fG.v[i] - bG.v[i], db = fB.v[i] - bB.v[i]
            let d2 = dr * dr + dg * dg + db * db
            let proj = ((R.v[i] - bR.v[i]) * dr + (G.v[i] - bG.v[i]) * dg + (B.v[i] - bB.v[i]) * db) / max(d2, 1e-6)
            let a = min(1, max(0, proj))
            let conf = d2 / (d2 + 0.02)            // 前景背景颜色差得越多越信颜色
            out.v[i] = conf * a + (1 - conf) * fallback.v[i]
        }
        if lo > 0 || hi < 1 {
            for i in 0..<n where unknown[i] { out.v[i] = min(1, max(0, (out.v[i] - lo) / (hi - lo))) }
        }
        if connected { keepConnected(&out, seeds: fgK) }
        return out
    }

    /// 只留下和「确定是人」的区域连着的那些半透明像素：和人隔着一道全透明缝的一条条
    /// （背景里的阴影、门框、原图自带的白边）去掉。8 邻接，α > 0.02 算连着
    static func keepConnected(_ a: inout Plane, seeds: Plane) {
        let w = a.w, h = a.h, n = a.v.count
        var seen = [Bool](repeating: false, count: n)
        var stack: [Int] = []
        stack.reserveCapacity(4096)
        for i in 0..<n where seeds.v[i] > 0 && a.v[i] > 0.02 { seen[i] = true; stack.append(i) }
        while let i = stack.popLast() {
            let x = i % w, y = i / w
            for dy in -1...1 {
                let yy = y + dy
                guard yy >= 0, yy < h else { continue }
                for dx in -1...1 {
                    let xx = x + dx
                    guard xx >= 0, xx < w else { continue }
                    let j = yy * w + xx
                    if !seen[j] && a.v[j] > 0.02 { seen[j] = true; stack.append(j) }
                }
            }
        }
        for i in 0..<n where !seen[i] { a.v[i] = 0 }
    }

    // MARK: 去掉头发缝里的背景色（Forte & Pitié 2021，「模糊融合」前景色估计）

    /// 已知照片 I 和透明度 α，估计前景（人）本来的颜色 F：半透明的头发边上，照片颜色 = α·F + (1-α)·背景，
    /// 直接拿照片颜色当 F 就会带着一圈背景色。做两遍（大半径一遍、小半径一遍）
    package static func estimateForeground(r R: Plane, g G: Plane, b B: Plane, alpha a: Plane) -> (Plane, Plane, Plane) {
        var F = (R, G, B)
        var Bk = (R, G, B)
        for radius in [45, 3] {
            (F, Bk) = blurFusion(I: (R, G, B), F: F, B: Bk, alpha: a, radius: radius)
        }
        return F
    }

    private static func blurFusion(I: (Plane, Plane, Plane), F: (Plane, Plane, Plane), B: (Plane, Plane, Plane),
                                   alpha a: Plane, radius: Int) -> ((Plane, Plane, Plane), (Plane, Plane, Plane)) {
        let n = a.v.count
        let inv = Plane(w: a.w, h: a.h, v: a.v.map { 1 - $0 })
        let blurA = boxMean(a, radius), blurInv = boxMean(inv, radius)
        func one(_ i: Plane, _ f: Plane, _ b: Plane) -> (Plane, Plane) {
            let bf = boxMean(zip2(f, a, *), radius), bb = boxMean(zip2(b, inv, *), radius)
            var fo = Plane(w: a.w, h: a.h), bo = Plane(w: a.w, h: a.h)
            for k in 0..<n {
                let fBlur = bf.v[k] / (blurA.v[k] + 1e-5)
                let bBlur = bb.v[k] / (blurInv.v[k] + 1e-5)
                let al = a.v[k]
                let resid = i.v[k] - al * fBlur - (1 - al) * bBlur
                fo.v[k] = min(1, max(0, fBlur + al * resid))
                bo.v[k] = min(1, max(0, bBlur + (1 - al) * resid))
            }
            return (fo, bo)
        }
        let (f0, b0) = one(I.0, F.0, B.0), (f1, b1) = one(I.1, F.1, B.1), (f2, b2) = one(I.2, F.2, B.2)
        return ((f0, f1, f2), (b0, b1, b2))
    }

    // MARK: 和位图互转

    /// RGBA8（预乘）位图 → r, g, b（反预乘后的 0…1）和 α
    static func planes(_ px: ImageKit.Pixels, unpremultiply: Bool = false) -> (Plane, Plane, Plane, Plane) {
        let n = px.w * px.h
        var r = [Float](repeating: 0, count: n), g = r, b = r, a = r
        px.data.withUnsafeBufferPointer { d in
            for i in 0..<n {
                let al = Float(d[i * 4 + 3]) / 255
                let k: Float = unpremultiply && al > 0 ? 1 / al : 1
                r[i] = min(1, Float(d[i * 4]) / 255 * k)
                g[i] = min(1, Float(d[i * 4 + 1]) / 255 * k)
                b[i] = min(1, Float(d[i * 4 + 2]) / 255 * k)
                a[i] = al
            }
        }
        return (Plane(w: px.w, h: px.h, v: r), Plane(w: px.w, h: px.h, v: g), Plane(w: px.w, h: px.h, v: b), Plane(w: px.w, h: px.h, v: a))
    }

    /// 前景色 + 透明度 → RGBA8 预乘位图
    package static func compose(r: Plane, g: Plane, b: Plane, alpha a: Plane) -> CGImage {
        let n = a.v.count
        var out = [UInt8](repeating: 0, count: n * 4)
        for i in 0..<n {
            let al = a.v[i]
            out[i * 4] = UInt8((r.v[i] * al * 255).rounded())
            out[i * 4 + 1] = UInt8((g.v[i] * al * 255).rounded())
            out[i * 4 + 2] = UInt8((b.v[i] * al * 255).rounded())
            out[i * 4 + 3] = UInt8((al * 255).rounded())
        }
        return ImageKit.image(ImageKit.Pixels(w: a.w, h: a.h, data: out))
    }
}
