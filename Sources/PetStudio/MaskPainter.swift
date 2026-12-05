import CoreGraphics
import PetCore

/// 在蒙版上画一笔：软边圆笔刷，沿路径每隔一小段盖一个章。
///
/// 一笔里的覆盖度取「所有章里最大的那个」，最后才作用到蒙版上一次：
/// 所以同一笔来回涂也不会越涂越硬，涂得快慢（章密不密）结果都一样
struct MaskPainter {
    let w: Int, h: Int
    let erase: Bool
    /// 笔刷半径（像素）
    let r: Double
    /// 这一笔开始前的蒙版
    private let before: [UInt8]
    /// 这一笔的覆盖度（0…255）
    private var cov: [UInt8]
    private var last: CGPoint?

    init(stroke erase: Bool, radius: Double, w: Int, h: Int, mask: [UInt8]) {
        self.w = w; self.h = h; self.erase = erase
        self.r = max(1, radius * Double(max(w, h)))
        self.before = mask
        self.cov = [UInt8](repeating: 0, count: w * h)
    }

    /// 笔刷画到这个点（归一化坐标）。返回这次改动的像素范围，蒙版已经就地更新
    @discardableResult
    mutating func add(_ n: CGPoint, to mask: inout [UInt8]) -> CGRect? {
        let p = CGPoint(x: n.x * CGFloat(w), y: n.y * CGFloat(h))
        var dabs: [CGPoint] = []
        if let a = last {
            let d = hypot(p.x - a.x, p.y - a.y)
            let step = max(1, r * 0.25)
            let k = Int((Double(d) / step).rounded(.up))
            if k > 0 { for i in 1...k { let t = CGFloat(i) / CGFloat(k); dabs.append(CGPoint(x: a.x + (p.x - a.x) * t, y: a.y + (p.y - a.y) * t)) } }
        } else {
            dabs = [p]
        }
        last = p
        var dirty: CGRect?
        for c in dabs {
            if let rect = stamp(c) { dirty = dirty.map { $0.union(rect) } ?? rect }
        }
        if let dirty { apply(dirty, to: &mask) }
        return dirty
    }

    /// 盖一个章：更新覆盖度，返回影响到的像素范围
    private mutating func stamp(_ c: CGPoint) -> CGRect? {
        let x0 = max(0, Int((Double(c.x) - r).rounded(.down))), x1 = min(w - 1, Int((Double(c.x) + r).rounded(.up)))
        let y0 = max(0, Int((Double(c.y) - r).rounded(.down))), y1 = min(h - 1, Int((Double(c.y) + r).rounded(.up)))
        guard x0 <= x1, y0 <= y1 else { return nil }
        let r2 = r * r
        cov.withUnsafeMutableBufferPointer { cv in
            for y in y0...y1 {
                let dy = Double(y) + 0.5 - Double(c.y)
                for x in x0...x1 {
                    let dx = Double(x) + 0.5 - Double(c.x)
                    let d2 = dx * dx + dy * dy
                    guard d2 < r2 else { continue }
                    let v = Self.weight(d2.squareRoot() / r)
                    let i = y * w + x
                    if v > cv[i] { cv[i] = v }
                }
            }
        }
        return CGRect(x: x0, y: y0, width: x1 - x0 + 1, height: y1 - y0 + 1)
    }

    /// 笔刷软边：中间一半实心，外面一半平滑过渡到 0
    static func weight(_ d: Double) -> UInt8 {
        if d <= 0.5 { return 255 }
        if d >= 1 { return 0 }
        let t = (1 - d) / 0.5
        return UInt8((t * t * (3 - 2 * t) * 255).rounded())
    }

    private func apply(_ rect: CGRect, to mask: inout [UInt8]) {
        let x0 = Int(rect.minX), x1 = Int(rect.maxX), y0 = Int(rect.minY), y1 = Int(rect.maxY)
        mask.withUnsafeMutableBufferPointer { m in
            for y in y0..<y1 {
                for x in x0..<x1 {
                    let i = y * w + x
                    let c = UInt32(cov[i])
                    guard c > 0 else { continue }
                    let b = UInt32(before[i])
                    m[i] = erase ? UInt8((b * (255 - c) + 127) / 255) : UInt8(b + ((255 - b) * c + 127) / 255)
                }
            }
        }
    }

    /// 把存下来的修改从头重放一遍
    static func replay(_ strokes: [CutoutStroke], on auto: [UInt8], w: Int, h: Int) -> [UInt8] {
        var mask = auto
        for s in strokes {
            var p = MaskPainter(stroke: s.erase, radius: s.radius, w: w, h: h, mask: mask)
            for pt in s.points { p.add(pt, to: &mask) }
        }
        return mask
    }
}
