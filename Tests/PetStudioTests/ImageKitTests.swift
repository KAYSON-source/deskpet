import CoreGraphics
import Foundation
import Testing
import PetCore
@testable import PetStudio

/// 100×80 透明画布，中间画一块 40×20 的实心色块（左上角原点：x 30…70，y 20…40）
private func blob(_ color: CGColor = CGColor(srgbRed: 0.2, green: 0.4, blue: 0.9, alpha: 1)) -> CGImage {
    Bitmap.render(100, 80) { c in
        c.setFillColor(color)
        c.fill(CGRect(x: 30, y: 80 - 40, width: 40, height: 20))   // CG 坐标原点在左下
    }
}

private func alpha(_ px: ImageKit.Pixels, _ x: Int, _ y: Int) -> UInt8 { px.data[(y * px.w + x) * 4 + 3] }

@Test func alphaBoundsAndTrimFindTheSubject() throws {
    let px = ImageKit.pixels(blob())
    #expect(ImageKit.alphaBounds(px) == CGRect(x: 30, y: 20, width: 40, height: 20))
    let t = try #require(ImageKit.trim(blob()))
    #expect(t.width == 40 && t.height == 20)
    #expect(ImageKit.trim(Bitmap.render(10, 10) { _ in }) == nil)   // 全透明：什么都没有
}

@Test func scaledOnlyShrinks() {
    let big = Bitmap.render(400, 200) { _ in }
    let s = ImageKit.scaled(big, maxSide: 100)
    #expect(s.width == 100 && s.height == 50)
    #expect(ImageKit.scaled(blob(), maxSide: 500).width == 100)      // 小图不放大
}

/// 贴纸描边：画布四周各加 2r，原来透明、紧挨着主体的地方变成不透明的白边
@Test func stickerAddsWhiteOutline() {
    let r: CGFloat = 4
    let st = ImageKit.sticker(blob(), outline: r)
    #expect(st.width == 100 + 16 && st.height == 80 + 16)
    let px = ImageKit.pixels(st)
    // 色块左边缘外 2 像素（原图 x=28, y=30）→ 现在在 (28+8, 30+8)，应该是白边
    let i = ((30 + 8) * px.w + (28 + 8)) * 4
    #expect(px.data[i + 3] > 240)
    #expect(px.data[i] > 240 && px.data[i + 1] > 240 && px.data[i + 2] > 240)
    // 色块中心还是原来的蓝色
    let c = ((30 + 8) * px.w + (50 + 8)) * 4
    #expect(px.data[c + 2] > 200 && px.data[c] < 80)
    // 离得很远的角落还是透明的（只有一点点投影）
    #expect(alpha(px, 0, 0) < 10)
}

@Test func averageColorSkipsExcludedColor() throws {
    // 左半块肤色、右半块红衣服
    let skin = RGB(r: 1.0, g: 0.85, b: 0.72), shirt = RGB(r: 0.85, g: 0.1, b: 0.1)
    let img = Bitmap.render(60, 40) { c in
        c.setFillColor(skin.cg); c.fill(CGRect(x: 0, y: 0, width: 30, height: 40))
        c.setFillColor(shirt.cg); c.fill(CGRect(x: 30, y: 0, width: 30, height: 40))
    }
    let px = ImageKit.pixels(img)
    let got = try #require(ImageKit.averageColor(px, in: CGRect(x: 0, y: 0, width: 60, height: 40), excluding: skin))
    #expect(abs(got.r - shirt.r) < 0.03 && abs(got.g - shirt.g) < 0.03)
    #expect(ImageKit.averageColor(ImageKit.pixels(Bitmap.render(20, 20) { _ in }), in: CGRect(x: 0, y: 0, width: 20, height: 20)) == nil)
}

/// 手的颜色取自脸的受光面：鼻影、嘴唇、镜片反光、高光都不能把它带偏；没有皮肤的地方返回 nil
@Test func skinColorIgnoresShadowLipsAndGlare() throws {
    let skin = RGB(r: 0.88, g: 0.69, b: 0.60)
    let img = Bitmap.render(100, 100) { c in
        func box(_ r: Double, _ g: Double, _ b: Double, _ rect: CGRect) {
            c.setFillColor(RGB(r: r, g: g, b: b).cg); c.fill(rect)
        }
        box(skin.r, skin.g, skin.b, CGRect(x: 0, y: 0, width: 100, height: 100))
        box(0.62, 0.40, 0.33, CGRect(x: 0, y: 0, width: 100, height: 25))      // 阴影
        box(0.75, 0.30, 0.30, CGRect(x: 0, y: 25, width: 100, height: 15))     // 嘴唇
        box(0.85, 0.90, 0.98, CGRect(x: 0, y: 40, width: 100, height: 10))     // 镜片反光（偏蓝）
        box(1.0, 0.95, 0.90, CGRect(x: 0, y: 95, width: 100, height: 5))       // 高光
    }
    let all = CGRect(x: 0, y: 0, width: 100, height: 100)
    let got = try #require(ImageKit.skinColor(ImageKit.pixels(img), in: all))
    #expect(abs(got.r - skin.r) < 0.02 && abs(got.g - skin.g) < 0.02 && abs(got.b - skin.b) < 0.02)
    let gray = Bitmap.render(100, 100) { c in c.setFillColor(CGColor(gray: 0.5, alpha: 1)); c.fill(all) }
    #expect(ImageKit.skinColor(ImageKit.pixels(gray), in: all) == nil)
    #expect(ImageKit.skinColor(ImageKit.pixels(img), in: CGRect(x: 500, y: 500, width: 50, height: 50)) == nil)
}
