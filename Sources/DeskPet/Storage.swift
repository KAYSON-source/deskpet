import Foundation
import CoreGraphics

struct PetConfig: Codable {
    var style: PetStyle = .chibi
    var shirt: RGB?
    var skin: RGB?
    var hasFace = false
    var algo: Int?          // 生成素材时用的抠图算法版本
    var autoHide: Bool?     // 不用时自动躲到侧边（默认开）
}

/// 存在 ~/Library/Application Support/DeskPet/
enum Storage {
    static let dir: URL = {
        let d = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("DeskPet", isDirectory: true)
        try? FileManager.default.createDirectory(at: d, withIntermediateDirectories: true)
        return d
    }()
    private static var configURL: URL { dir.appendingPathComponent("config.json") }
    private static var headURL: URL { dir.appendingPathComponent("head.png") }
    private static var bodyURL: URL { dir.appendingPathComponent("body.png") }

    static func loadConfig() -> PetConfig {
        guard let d = try? Data(contentsOf: configURL), let c = try? JSONDecoder().decode(PetConfig.self, from: d) else {
            return PetConfig()
        }
        return c
    }

    static func saveConfig(_ c: PetConfig) {
        if let d = try? JSONEncoder().encode(c) { try? d.write(to: configURL) }
    }

    static func setStyle(_ s: PetStyle) {
        var c = loadConfig(); c.style = s; saveConfig(c)
    }

    static func saveAssets(_ a: PetAssets) {
        ImageKit.writePNG(a.head, to: headURL)
        ImageKit.writePNG(a.body, to: bodyURL)
        var c = loadConfig()
        c.shirt = a.shirt; c.skin = a.skin; c.hasFace = a.hasFace; c.algo = Matting.version
        saveConfig(c)
    }

    static func loadAssets() -> PetAssets? {
        guard let h = ImageKit.loadCG(headURL), let b = ImageKit.loadCG(bodyURL) else { return nil }
        let c = loadConfig()
        return PetAssets(head: h, body: b, shirt: c.shirt ?? DefaultPet.shirt, skin: c.skin ?? DefaultPet.skin, hasFace: c.hasFace)
    }

    /// 保存原图副本：以后算法升级了可以自动重新抠图，不用再上传
    static var sourceURL: URL { dir.appendingPathComponent("source.img") }
    static func saveSource(_ url: URL) {
        try? FileManager.default.removeItem(at: sourceURL)
        try? FileManager.default.copyItem(at: url, to: sourceURL)
    }

    static func clearAssets() {
        try? FileManager.default.removeItem(at: sourceURL)
        try? FileManager.default.removeItem(at: headURL)
        try? FileManager.default.removeItem(at: bodyURL)
    }
}
