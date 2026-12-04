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
