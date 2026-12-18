import CoreGraphics
import Foundation
import Testing
import PetCore
@testable import PetStudio

private func tempFile(_ name: String) -> URL {
    FileManager.default.temporaryDirectory.appendingPathComponent("deskpet-test-\(UUID().uuidString)-\(name)")
}

/// 读不了的文件：给出「无法读取这张图片」，不会崩
@Test func mattingRejectsUnreadableFile() throws {
    let u = tempFile("broken.jpg")
    try Data("not an image".utf8).write(to: u)
    defer { try? FileManager.default.removeItem(at: u) }
    #expect(throws: MattingError.self) { try Matting.process(url: u) }
    do { _ = try Matting.process(url: u) } catch { #expect(error.localizedDescription == "无法读取这张图片") }
}

/// 一张什么都没有的纯色图：告诉你没找到人物
@Test func mattingRejectsEmptyPhoto() throws {
    let u = tempFile("blank.png")
    Bitmap.writePNG(Bitmap.render(400, 300) { c in
        c.setFillColor(CGColor(gray: 0.95, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: 400, height: 300))
    }, to: u)
    defer { try? FileManager.default.removeItem(at: u) }
    do {
        _ = try Matting.process(url: u)
        Issue.record("纯色图不应该抠出东西")
    } catch {
        #expect(error.localizedDescription == "照片里没找到人物")
    }
}

/// 有明显主体的图（浅色背景上一个深色「小人」）：能抠出来，头和全身都带贴纸白边，取到了衣服颜色
@Test func mattingCutsOutAClearSubject() throws {
    let u = tempFile("figure.png")
    let shirt = CGColor(srgbRed: 0.15, green: 0.35, blue: 0.75, alpha: 1)
    Bitmap.writePNG(Bitmap.render(600, 800) { c in
        c.setFillColor(CGColor(gray: 0.93, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: 600, height: 800))
        c.setFillColor(CGColor(srgbRed: 0.9, green: 0.72, blue: 0.6, alpha: 1))
        c.fillEllipse(in: CGRect(x: 230, y: 520, width: 140, height: 160))          // 头
        c.setFillColor(shirt)
        c.fill(CGRect(x: 190, y: 200, width: 220, height: 330))                     // 身体
        c.setFillColor(CGColor(gray: 0.2, alpha: 1))
        c.fill(CGRect(x: 210, y: 60, width: 70, height: 150)); c.fill(CGRect(x: 320, y: 60, width: 70, height: 150))  // 腿
    }, to: u)
    defer { try? FileManager.default.removeItem(at: u) }
    let a: PetAssets
    do { a = try Matting.process(url: u) } catch {
        // 有的系统版本不把几何图形当成「主体」：这种情况跳过，不算抠图坏了
        withKnownIssue("Vision 没把合成图形识别成主体：\(error.localizedDescription)") { throw error }
        return
    }
    #expect(a.body.width > 100 && a.body.height > 100)
    #expect(a.head.width > 20 && a.head.height > 20)
    #expect(!a.hasFace)                                    // 画出来的小人没有真的脸
    #expect(a.shirt.b > a.shirt.r)                         // 衣服是蓝的
}

/// 已分割的短发垂到下巴两边。中央仍须沿下颌裁去脖子。
@Test func bobPreservesSideLocksAndCutsNeck() throws {
    let image = Bitmap.render(240, 240) { c in
        c.setFillColor(CGColor(gray: 0.22, alpha: 1))
        c.fill(CGRect(x: 26, y: 77, width: 188, height: 147))
        c.setFillColor(CGColor(red: 0.8, green: 0.42, blue: 0.25, alpha: 1))
        c.fill(CGRect(x: 107, y: 0, width: 26, height: 100))
    }
    let points = [CGPoint(x: 65, y: 145), CGPoint(x: 85, y: 86), CGPoint(x: 120, y: 68),
                  CGPoint(x: 155, y: 86), CGPoint(x: 175, y: 145)]
    for contour in [points, Array(points.reversed())] {
        let face = CutoutDraft.Face(box: CGRect(x: 0.25, y: 0.28, width: 0.5, height: 0.5), contour: contour)
        let draft = CutoutDraft(source: image, masked: image, face: face)
        let head = try #require(Matting.headSticker(draft, masked: image, box: nil))
        let p = ImageKit.pixels(head)
        for x in [32, p.w - 32] {
            let i = ((p.h - 34) * p.w + x) * 4
            #expect(p.data[i + 3] > 240 && p.data[i] < 100)
        }
        #expect(head.height < 197)
    }
}

/// 连帽衫在下颌侧边突然横向展开，不能把衣领裁进头像。纸片人保留整件衣服。
@Test func raisedCollarStaysOutOfHead() throws {
    let image = Bitmap.render(300, 300) { c in
        c.setFillColor(CGColor(gray: 0.55, alpha: 1))
        c.fillEllipse(in: CGRect(x: 82, y: 78, width: 136, height: 186))
        c.fill(CGRect(x: 113, y: 0, width: 74, height: 116))
        c.setFillColor(CGColor(red: 0, green: 0, blue: 1, alpha: 1))
        c.fill(CGRect(x: 24, y: 0, width: 90, height: 115))
    }
    let face = CutoutDraft.Face(box: CGRect(x: 0.3, y: 0.27, width: 0.4, height: 0.4),
        contour: [CGPoint(x: 92, y: 164), CGPoint(x: 110, y: 98), CGPoint(x: 150, y: 80),
                  CGPoint(x: 190, y: 98), CGPoint(x: 208, y: 164)])
    let assets = try Matting.render(CutoutDraft(source: image, masked: image, face: face), edits: CutoutEdits())
    #expect(assets.head.width < 185)
    #expect(assets.body.width > 210)
}

@Test func profileMakesRoomBehindTheEar() throws {
    let image = Bitmap.render(400, 300) { _ in }
    for direction in [-1.0, 1.0] {
        let contour = [-60.0, -40, 0, 40, 85].map { CGPoint(x: 200 + direction * $0, y: 140) }
        let face = CutoutDraft.Face(box: CGRect(x: 0.35, y: 0.25, width: 0.3, height: 0.4), contour: contour)
        let draft = CutoutDraft(source: image, masked: image, face: face)
        let rect = try #require(draft.autoHeadRect)
        #expect(rect.width > 290 && rect.width <= 320)
        #expect((rect.midX - 200) * direction > 20)
    }
}

@Test func paperOnlyRoundsWideTruncatedPortraits() {
    let image = Bitmap.render(100, 140) { c in
        c.setFillColor(.white)
        c.fill(CGRect(x: 0, y: 0, width: 100, height: 140))
    }
    let px = ImageKit.pixels(image)
    let box = CGRect(x: 0, y: 0, width: 100, height: 140)
    let face = CGRect(x: 0.3, y: 0.5, width: 0.4, height: 0.35)
    let rounded = Matting.paperBase(image, pixels: px, box: box, face: face, strokes: [])
    let rgba = ImageKit.pixels(rounded).data
    func alpha(_ x: Int, _ y: Int) -> UInt8 { rgba[(y * 100 + x) * 4 + 3] }
    #expect(alpha(1, 139) == 0)
    #expect(alpha(98, 139) == 0)
    #expect(alpha(50, 138) == 255)
    #expect(alpha(1, 1) == 255)
    #expect(Matting.paperBase(image, pixels: px, box: box, face: nil, strokes: []) === image)
    #expect(Matting.paperBase(image, pixels: px, box: box.insetBy(dx: 0, dy: 8), face: face, strokes: []) === image)
    #expect(Matting.paperBase(image, pixels: px, box: box, face: CGRect(x: 0.4, y: 0.8, width: 0.1, height: 0.1), strokes: []) === image)
    for erase in [true, false] {
        let edit = CutoutStroke(erase: erase, radius: 0.05, points: [CGPoint(x: 0.2, y: 0.68)])
        #expect(Matting.paperBase(image, pixels: px, box: box, face: face, strokes: [edit]) === image)
    }
}

@Test func paperPreservesSeparatedFeetAtPhotoEdge() {
    let image = Bitmap.render(100, 140) { c in
        for x in [0, 70] { c.fill(CGRect(x: x, y: 0, width: 30, height: 140)) }
    }
    let px = ImageKit.pixels(image)
    let face = CGRect(x: 0.3, y: 0.6, width: 0.4, height: 0.25)
    #expect(Matting.paperBase(image, pixels: px, box: ImageKit.alphaBounds(px)!, face: face, strokes: []) === image)
}

@Test func paperCloseUpKeepsShouldersAndExistingBrushProtection() {
    let image = Bitmap.render(200, 200) { $0.fill(CGRect(x: 0, y: 0, width: 200, height: 200)) }
    let px = ImageKit.pixels(image)
    let box = CGRect(x: 0, y: 0, width: 200, height: 200)
    let face = CGRect(x: 0.3, y: 0.3, width: 0.4, height: 0.45)
    let base = Matting.paperBase(image, pixels: px, box: box, face: face, strokes: [])
    let data = ImageKit.pixels(base).data
    for x in [0, 199] {
        #expect(data[(175 * 200 + x) * 4 + 3] == 255)
        #expect(data[(199 * 200 + x) * 4 + 3] == 0)
    }
    let stroke = CutoutStroke(erase: false, radius: 0.01, points: [CGPoint(x: 0.1, y: 0.84)])
    #expect(Matting.paperBase(image, pixels: px, box: box, face: face, strokes: [stroke]) === image)
}

@Test func paperBaseFollowsEachShoulderIndependently() {
    for mirrored in [true, false] {
        let image = Bitmap.render(200, 320) { c in
            c.fill(CGRect(x: 0, y: 200, width: 200, height: 120))
            c.fill(CGRect(x: mirrored ? 50 : 0, y: 0, width: 150, height: 220))
            // 合照侧面残留一小块相邻的衣服。
            c.fill(CGRect(x: 0, y: 0, width: 200, height: 30))
        }
        let px = ImageKit.pixels(image)
        let box = CGRect(x: 0, y: 0, width: 200, height: 320)
        let face = CGRect(x: 0.3, y: 0.5, width: 0.4, height: 0.32)
        let base = Matting.paperBase(image, pixels: px, box: box, face: face, strokes: [])
        let data = ImageKit.pixels(base).data
        func alpha(_ x: Int, _ y: Int) -> UInt8 {
            data[(y * 200 + (mirrored ? 199 - x : x)) * 4 + 3]
        }
        #expect(alpha(155, 293) == 0)
        #expect(alpha(75, 317) == 255)
        #expect(alpha(190, 60) == 255)
    }
}
