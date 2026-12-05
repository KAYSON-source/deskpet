import CoreGraphics
import Foundation
import Testing
@testable import PetStudio

private typealias Plane = MatteRefine.Plane

/// 合成一张「带发丝的头」：浅色渐变背景上一个深色圆（头），圆边上往外伸出 16 根半透明的细发丝。
/// 返回照片 (r, g, b)、真实透明度、和一个像人像分割那样糊成一坨的粗蒙版
private struct HairScene {
    let w = 200, h = 200
    let cx: Float = 100, cy: Float = 100
    let headR: Float = 50, hairEnd: Float = 70
    let strands = 16
    var r: Plane, g: Plane, b: Plane, truth: Plane, coarse: Plane

    init() {
        r = Plane(w: w, h: h); g = Plane(w: w, h: h); b = Plane(w: w, h: h)
        truth = Plane(w: w, h: h); coarse = Plane(w: w, h: h)
        for y in 0..<h {
            for x in 0..<w {
                let i = y * w + x
                let dx = Float(x) + 0.5 - cx, dy = Float(y) + 0.5 - cy
                let d = (dx * dx + dy * dy).squareRoot()
                // 头：边缘 1 像素抗锯齿
                var a = min(1, max(0, headR - d + 0.5))
                // 发丝：沿 16 个方向的射线，宽约 1.5 像素，最多 0.7 不透明
                if d > headR - 2 && d < hairEnd {
                    let ang = atan2(dy, dx)
                    let step = 2 * Float.pi / Float(strands)
                    let k = (ang / step).rounded() * step
                    let off = abs(-sin(k) * dx + cos(k) * dy)         // 到最近那根射线的距离
                    a = max(a, 0.7 * min(1, max(0, 1.2 - off)))
                }
                truth.v[i] = a
                // 背景：从左上的米白渐变到右下略暗；头发是深棕
                let t = (Float(x) + Float(y)) / Float(w + h)
                let bg = (0.92 - 0.12 * t, 0.88 - 0.12 * t, 0.82 - 0.1 * t)
                let fg: (Float, Float, Float) = (0.12, 0.08, 0.06)
                r.v[i] = a * fg.0 + (1 - a) * bg.0
                g.v[i] = a * fg.1 + (1 - a) * bg.1
                b.v[i] = a * fg.2 + (1 - a) * bg.2
                // 粗蒙版：头外 3 像素到 16 像素之间慢慢淡出（发丝整个糊在一圈软边里）
                coarse.v[i] = min(1, max(0, (headR + 16 - d) / 13))
            }
        }
    }

    func dist(_ i: Int) -> Float {
        let x = Float(i % w) + 0.5 - cx, y = Float(i / w) + 0.5 - cy
        return (x * x + y * y).squareRoot()
    }

    func refined() -> Plane {
        MatteRefine.colorMatte(r: r, g: g, b: b, coarse: coarse, band: 12,
                               spread: 2, lo: 0.1, hi: 0.92, hardFallback: true, connected: true)
    }
}

/// 盒式平均：常数图不变；一个点被平均到 3×3 里
@Test func boxMeanAveragesNeighbourhood() {
    let flat = MatteRefine.boxMean(Plane(w: 7, h: 5, fill: 0.4), 2)
    #expect(flat.v.allSatisfy { abs($0 - 0.4) < 1e-5 })
    var dot = Plane(w: 5, h: 5)
    dot.v[12] = 9
    let m = MatteRefine.boxMean(dot, 1)
    #expect(abs(m[2, 2] - 1) < 1e-5)
    #expect(abs(m[1, 1] - 1) < 1e-5)
    #expect(m[0, 0] == 0)
}

/// 发丝场景：按颜色算出来的透明度比粗蒙版准得多，发丝之间的背景透出来、发丝本身留下
@Test func colorMatteRecoversHairStrands() {
    let s = HairScene()
    let a = s.refined()
    var errCoarse: Float = 0, errRefined: Float = 0, count: Float = 0
    for i in 0..<a.v.count where s.dist(i) > 44 && s.dist(i) < 76 {
        errCoarse += abs(s.coarse.v[i] - s.truth.v[i])
        errRefined += abs(a.v[i] - s.truth.v[i])
        count += 1
    }
    errCoarse /= count; errRefined /= count
    #expect(errRefined < errCoarse * 0.4, "边缘带平均误差：精修 \(errRefined)，粗蒙版 \(errCoarse)")

    // 正右方（角度 0）有一根发丝；往上偏半根发丝的间距处是背景
    let onStrand = 100 * s.w + 162                      // 距中心 62
    let gapY = 100 - Int((62 * sin(Float.pi / 16)).rounded())
    let between = gapY * s.w + 100 + Int((62 * cos(Float.pi / 16)).rounded())
    #expect(a.v[onStrand] > 0.35, "发丝上 α = \(a.v[onStrand])")
    #expect(a.v[between] < 0.1, "发丝之间 α = \(a.v[between])")
}

/// 离边远的地方不动：头里面全实，背景全透明
@Test func colorMatteKeepsInteriorAndBackground() {
    let s = HairScene()
    let a = s.refined()
    for i in 0..<a.v.count {
        if s.dist(i) < 35 { #expect(a.v[i] == 1) }
        if s.dist(i) > 90 { #expect(a.v[i] == 0) }
    }
}

/// 和人隔着一道全透明缝的半透明东西去掉，连着的留下
@Test func keepConnectedDropsDetachedSpecks() {
    var a = Plane(w: 30, h: 10)
    var seeds = Plane(w: 30, h: 10)
    for y in 2..<8 { for x in 2..<8 { a.v[y * 30 + x] = 1; seeds.v[y * 30 + x] = 1 } }
    for x in 8..<12 { a.v[5 * 30 + x] = 0.3 }            // 连着人的一根发丝
    for y in 3..<6 { for x in 20..<24 { a.v[y * 30 + x] = 0.4 } }   // 隔开的一块
    MatteRefine.keepConnected(&a, seeds: seeds)
    #expect(a.v[5 * 30 + 11] == 0.3)
    #expect(a.v[4 * 30 + 21] == 0)
    #expect(a.v[4 * 30 + 4] == 1)
}

/// 去背景色：半透明处的照片颜色混着背景，估计出来的前景色要回到真正的发色附近
@Test func estimateForegroundRemovesBackgroundTint() {
    let s = HairScene()
    let (fr, fg, fb) = MatteRefine.estimateForeground(r: s.r, g: s.g, b: s.b, alpha: s.truth)
    let i = 100 * s.w + 162                              // 发丝上（α ≈ 0.7 × 覆盖率）
    let photo = (s.r.v[i], s.g.v[i], s.b.v[i])
    let est = (fr.v[i], fg.v[i], fb.v[i])
    func d(_ p: (Float, Float, Float)) -> Float {
        let x = p.0 - 0.12, y = p.1 - 0.08, z = p.2 - 0.06
        return (x * x + y * y + z * z).squareRoot()
    }
    #expect(d(est) < d(photo) * 0.5, "估计色离发色 \(d(est))，照片色离发色 \(d(photo))")
}

/// 粗蒙版：只要选中的那个人附近的人像分割（合照里别人不算）；拍的不是人时退回前景实例
@Test func coarseMaskFollowsChosenInstance() {
    let w = 120, h = 60
    var inst = Plane(w: w, h: h), person = Plane(w: w, h: h)
    for y in 10..<50 {
        for x in 10..<40 { inst.v[y * w + x] = 1; person.v[y * w + x] = 0.9 }   // 选中的人
        for x in 80..<110 { person.v[y * w + x] = 1 }                            // 旁边另一个人
    }
    let m = Matting.coarseMask(instance: inst, person: person)
    #expect(m.v[30 * w + 25] == 0.9)
    #expect(m.v[30 * w + 95] == 0)
    // 人像分割几乎是空的（猫、玩偶）：直接用前景实例
    let cat = Matting.coarseMask(instance: inst, person: Plane(w: w, h: h))
    #expect(cat.v == inst.v)
    #expect(Matting.coarseMask(instance: inst, person: nil).v == inst.v)
}
