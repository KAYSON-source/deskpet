import CoreGraphics
import Testing
import PetCore
@testable import PetStudio

/// 一张画出来的脸：肤色椭圆、两只深色眼睛、眉毛、红嘴唇。关键点直接给（不跑 Vision）
private func drawnFace() -> (CGImage, FaceRig.Landmarks) {
    let W = 200, H = 220
    // 注意：画的时候 y 向上，关键点是左上原点
    let img = Bitmap.render(W, H) { c in
        c.setFillColor(CGColor(srgbRed: 0.93, green: 0.76, blue: 0.64, alpha: 1))
        c.fillEllipse(in: CGRect(x: 20, y: 10, width: 160, height: 200))
        c.setFillColor(CGColor(gray: 0.08, alpha: 1))
        c.fillEllipse(in: CGRect(x: 52, y: 118, width: 34, height: 16))        // 左眼：中心 (69, 126) → 左上原点 y = 94
        c.fillEllipse(in: CGRect(x: 114, y: 118, width: 34, height: 16))       // 右眼：中心 (131, 126)
        c.setFillColor(CGColor(gray: 0.2, alpha: 1))
        c.fill(CGRect(x: 50, y: 150, width: 38, height: 6))                    // 眉毛（左上原点 y ≈ 64…70）
        c.fill(CGRect(x: 112, y: 150, width: 38, height: 6))
        c.setFillColor(CGColor(srgbRed: 0.75, green: 0.3, blue: 0.32, alpha: 1))
        c.fillEllipse(in: CGRect(x: 72, y: 50, width: 56, height: 20))         // 嘴唇：中心 (100, 60) → 左上 y = 160
    }
    func eye(_ cx: CGFloat) -> [CGPoint] {
        (0..<8).map { i in
            let a = CGFloat(i) / 8 * 2 * .pi
            return CGPoint(x: cx + 17 * cos(a), y: 94 - 8 * sin(a))
        }
    }
    func lips(_ ry: CGFloat) -> [CGPoint] {
        (0..<10).map { i in
            let a = CGFloat(i) / 10 * 2 * .pi
            return CGPoint(x: 100 + 28 * cos(a), y: 160 - ry * sin(a))
        }
    }
    let contour = (0...10).map { i -> CGPoint in
        let a = .pi + CGFloat(i) / 10 * .pi            // 下半个椭圆
        return CGPoint(x: 100 + 80 * cos(a), y: 110 - 100 * sin(a))
    }
    let lm = FaceRig.Landmarks(eyes: [eye(69), eye(131)],
                               brows: [[CGPoint(x: 50, y: 67), CGPoint(x: 88, y: 67)], [CGPoint(x: 112, y: 67), CGPoint(x: 150, y: 67)]],
                               outerLips: lips(10), innerLips: lips(1), contour: contour)
    return (img, lm)
}

private func rgba(_ img: CGImage, _ x: Int, _ y: Int) -> (Float, Float, Float, Float) {
    let px = ImageKit.pixels(img)
    let i = (y * px.w + x) * 4
    return (Float(px.data[i]) / 255, Float(px.data[i + 1]) / 255, Float(px.data[i + 2]) / 255, Float(px.data[i + 3]) / 255)
}

private func lum(_ c: (Float, Float, Float, Float)) -> Float { 0.3 * c.0 + 0.59 * c.1 + 0.11 * c.2 }

/// 9 张都和头一样大，第一张就是原图，外轮廓（透明度）一张都不变
@Test func faceFramesKeepOutline() throws {
    let (head, lm) = drawnFace()
    let f = try #require(FaceRig.frames(head, lm))
    #expect(f.images.count == 9)
    #expect(f.image(.open, .closed) === head)
    let a0 = ImageKit.pixels(head).data.enumerated().filter { $0.offset % 4 == 3 }.map(\.element)
    for img in f.images {
        #expect(img.width == head.width && img.height == head.height)
        let a = ImageKit.pixels(img).data.enumerated().filter { $0.offset % 4 == 3 }.map(\.element)
        #expect(a == a0)
    }
}

/// 闭眼：眼睛中间被眼皮（肤色）盖住；半闭：上半截盖住、下半截还露着
@Test func closedEyesAreCoveredBySkin() throws {
    let (head, lm) = drawnFace()
    let f = try #require(FaceRig.frames(head, lm))
    #expect(lum(rgba(head, 69, 94)) < 0.2)
    #expect(lum(rgba(f.image(.closed, .closed), 69, 94)) > 0.6, "闭眼后眼睛中间应该是皮肤")
    #expect(lum(rgba(f.image(.closed, .closed), 131, 93)) > 0.6)
    #expect(lum(rgba(f.image(.half, .closed), 69, 90)) > 0.6, "半闭：上半截盖住")
    #expect(lum(rgba(f.image(.half, .closed), 69, 99)) < 0.3, "半闭：下半截还露着")
    // 闭上后在下眼皮那儿有一道睫毛线
    let lash = (98...104).map { lum(rgba(f.image(.closed, .closed), 69, $0)) }.min()!
    #expect(lash < 0.35)
}

/// 张嘴：嘴缝那儿变成深色的嘴里，张大的比微张的开得多；下巴尖不动
@Test func mouthOpensDownward() throws {
    let (head, lm) = drawnFace()
    let f = try #require(FaceRig.frames(head, lm))
    func darkRows(_ img: CGImage) -> Int {
        (150...185).filter { y in let c = rgba(img, 100, y); return lum(c) < 0.25 }.count
    }
    #expect(darkRows(head) == 0)
    let small = darkRows(f.image(.open, .small)), big = darkRows(f.image(.open, .big))
    #expect(small >= 2, "微张：\(small) 行")
    #expect(big > small, "张大 \(big) 行，微张 \(small) 行")
    #expect(lum(rgba(f.image(.open, .big), 100, 205)) == lum(rgba(head, 100, 205)))
}

/// 脸太小（眼睛不到几个像素）就不做表情
@Test func tinyFaceHasNoExpressions() {
    let (head, lm) = drawnFace()
    var tiny = lm
    tiny.eyes = tiny.eyes.map { e in e.map { CGPoint(x: 69 + ($0.x - 69) * 0.1, y: 94 + ($0.y - 94) * 0.1) } }
    #expect(FaceRig.frames(head, tiny) == nil)
}
