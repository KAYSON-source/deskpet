import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

// 第 5 阶段「分享」：把一只桌宠存成一个 .tufty 文件（桌宠包），朋友双击就能导入。
// 改名前（1.0 之前）叫 .deskpet：照样能打开，内容格式一样。
// 文件就是一段 JSON：版本号、名字造型这些、抠好的头和身子（PNG 转成 base64）。不是压缩包，
// 没有路径、没有能运行的东西；读的时候每一项都重新检查、整理，认不出的退回默认。
// 永远不带：原照片、属性、聊天记录、台词本、设置、API Key

package struct PetPack: Equatable, Sendable {
    // MARK: 格式

    package static let fileExtension = "tufty"
    /// 改名前的扩展名，还能打开
    package static let oldFileExtension = "deskpet"
    /// App 声明的文件类型（Info.plist 里的 UTExportedTypeDeclarations）；旧的那个在 UTImportedTypeDeclarations
    package static let typeIdentifier = "io.github.kayson-source.tufty.pet"
    package static let oldTypeIdentifier = "local.deskpet.pet"
    /// 文件开头的「这是桌宠包」（改名后不变，旧文件新文件都认）
    package static let magic = "deskpet"
    /// 现在的版本。读到比这个新的：说明要先更新 Tufty
    package static let version = 1

    /// 文件最大多少（两张 PNG 一般几百 KB）
    package static let maxBytes = 8 * 1024 * 1024
    /// 图片每边最多多少像素、最少多少
    package static let maxSide = 2048, minSide = 16
    /// 留言最多几个字
    package static let maxNote = 40
    /// 名字最多几个字（和「我的桌宠」里改名一样）
    package static let maxName = 12

    // MARK: 内容

    /// 这只桌宠最早是谁家的哪一只（导入时查重用；转发也不变）
    package var origin: UUID
    package var name: String
    package var style: PetStyle
    package var shirt: RGB
    package var skin: RGB
    package var hasFace: Bool
    package var personality: PetPersonality?
    package var outfit: Outfit?
    /// 人设：只带口头禅、说话风格、例句；称呼和「你们的关系」是发的人和它之间的事，不带
    package var persona: PetPersona?
    /// 留言（「这是你！」）
    package var note: String
    package var sentAt: Date
    /// 抠好的头、全身（PNG）
    package var head: Data
    package var body: Data

    package init(origin: UUID, name: String, style: PetStyle, shirt: RGB, skin: RGB, hasFace: Bool,
                 personality: PetPersonality?, outfit: Outfit?, persona: PetPersona?, note: String, sentAt: Date,
                 head: Data, body: Data) {
        self.origin = origin; self.name = name; self.style = style; self.shirt = shirt; self.skin = skin
        self.hasFace = hasFace; self.personality = personality; self.outfit = outfit; self.persona = persona
        self.note = note; self.sentAt = sentAt; self.head = head; self.body = body
    }

    /// 从一只桌宠做一个包。withPersona = 带上人设（口头禅、说话风格、例句）
    package static func make(profile p: PetProfile, head: Data, body: Data, withPersona: Bool, note: String,
                             now: Date = Date()) -> PetPack {
        let persona = withPersona ? sharedPersona(p.voice) : nil
        return PetPack(origin: p.origin ?? p.id, name: cleanName(p.name), style: BodyCatalog.known(p.style),
                       shirt: p.shirt, skin: p.skin, hasFace: p.hasFace, personality: p.personality,
                       outfit: p.outfit.flatMap { $0.isEmpty ? nil : $0 }, persona: persona,
                       note: cleanNote(note), sentAt: Date(timeIntervalSince1970: now.timeIntervalSince1970.rounded(.down)),
                       head: head, body: body)
    }

    /// 导入后变成的档案（新的 id，记下 origin）
    package func profile(id: UUID = UUID(), now: Date = Date()) -> PetProfile {
        var p = PetProfile(id: id, name: name, style: style, shirt: shirt, skin: skin, hasFace: hasFace, algo: nil,
                           createdAt: Date(timeIntervalSince1970: now.timeIntervalSince1970.rounded(.down)),
                           personality: personality, outfit: outfit, persona: persona)
        p.origin = origin
        return p
    }

    // MARK: 写

    package func encoded() throws -> Data {
        let w = Wire(format: Self.magic, version: Self.version, origin: origin.uuidString, name: name,
                     style: style.rawValue, shirt: shirt, skin: skin, hasFace: hasFace,
                     personality: personality?.rawValue, outfit: outfit, persona: persona,
                     note: note.isEmpty ? nil : note, sentAt: sentAt,
                     head: head.base64EncodedString(), body: body.base64EncodedString())
        let e = JSONEncoder()
        e.outputFormatting = [.sortedKeys]
        e.dateEncodingStrategy = .iso8601
        return try e.encode(w)
    }

    // MARK: 读

    package enum ReadError: Error, Equatable, Sendable {
        case tooBig          // 文件太大
        case notAPack        // 不是桌宠包（或者坏了）
        case tooNew(Int)     // 新版本做的
        case badImage        // 图片坏了、不是 PNG、尺寸不对

        /// 给人看的一句
        package var message: String {
            switch self {
            case .tooBig: return Tr.s("pack.error.tooBig")
            case .notAPack: return Tr.s("pack.error.notAPack")
            case .tooNew: return Tr.s("pack.error.tooNew")
            case .badImage: return Tr.s("pack.error.badImage")
            }
        }
    }

    /// 读一个桌宠包：检查、整理每一项。坏的、不是桌宠包的直接报错，什么都不导入
    package static func read(_ data: Data) throws(ReadError) -> PetPack {
        guard data.count <= maxBytes else { throw .tooBig }
        let d = JSONDecoder()
        d.dateDecodingStrategy = .iso8601
        guard let w = try? d.decode(Wire.self, from: data), w.format == magic, let v = w.version, v >= 1 else { throw .notAPack }
        guard v <= version else { throw .tooNew(v) }
        guard let origin = w.origin.flatMap(UUID.init(uuidString:)) else { throw .notAPack }
        guard let head = w.head.flatMap({ Data(base64Encoded: $0) }), let body = w.body.flatMap({ Data(base64Encoded: $0) }),
              checkPNG(head) != nil, checkPNG(body) != nil else { throw .badImage }

        let persona = w.persona.flatMap(sharedPersona)
        let outfit = w.outfit.flatMap { $0.isEmpty ? nil : $0 }
        return PetPack(origin: origin, name: cleanName(w.name ?? ""), style: BodyCatalog.known(PetStyle(rawValue: w.style ?? "")),
                       shirt: cleanColor(w.shirt, PetDefaults.shirt), skin: cleanColor(w.skin, PetDefaults.skin),
                       hasFace: w.hasFace ?? false, personality: w.personality.flatMap(PetPersonality.init(rawValue:)),
                       outfit: outfit, persona: persona, note: cleanNote(w.note ?? ""),
                       sentAt: w.sentAt ?? Date(timeIntervalSince1970: 0), head: head, body: body)
    }

    /// 读文件：先看大小再读，太大的不读进内存
    package static func read(contentsOf url: URL) throws(ReadError) -> PetPack {
        let size = (try? url.resourceValues(forKeys: [.fileSizeKey]))?.fileSize
        guard let size else { throw .notAPack }
        guard size <= maxBytes else { throw .tooBig }
        guard let data = try? Data(contentsOf: url) else { throw .notAPack }
        return try read(data)
    }

    /// 是真的 PNG、尺寸在范围内：返回解出来的图；不然 nil。先看头信息里的尺寸再解码（防止超大图把内存吃光）
    package static func checkPNG(_ data: Data) -> CGImage? {
        guard data.count > 8, data.prefix(8) == Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
              let src = CGImageSourceCreateWithData(data as CFData, [kCGImageSourceShouldCache: false] as CFDictionary),
              CGImageSourceGetType(src) as String? == UTType.png.identifier, CGImageSourceGetCount(src) == 1,
              let props = CGImageSourceCopyPropertiesAtIndex(src, 0, nil) as? [CFString: Any],
              let w = props[kCGImagePropertyPixelWidth] as? Int, let h = props[kCGImagePropertyPixelHeight] as? Int,
              (minSide...maxSide).contains(w), (minSide...maxSide).contains(h),
              let img = CGImageSourceCreateImageAtIndex(src, 0, nil), img.width == w, img.height == h
        else { return nil }
        return img
    }

    /// 解出来的素材（读的时候已经检查过，这里不会失败；万一失败就是 nil）
    package func assets() -> PetAssets? {
        guard let h = Self.checkPNG(head), let b = Self.checkPNG(body) else { return nil }
        return PetAssets(head: h, body: b, shirt: shirt, skin: skin, hasFace: hasFace)
    }

    // MARK: 整理

    /// 包里的人设：只留口头禅、说话风格、例句，每条一行、按上限截；什么都没有就是 nil
    package static func sharedPersona(_ p: PetPersona) -> PetPersona? {
        let c = PetPersona(catchphrases: p.catchphrases.map(oneLine), style: oneLine(p.style),
                           examples: p.examples.map(oneLine)).cleaned()
        return c.isEmpty ? nil : c
    }

    /// 名字：一行、去掉控制字符、最多 12 个字；空的叫「朋友的桌宠」
    package static func cleanName(_ s: String) -> String {
        let t = String(oneLine(s).prefix(maxName))
        return t.isEmpty ? Tr.s("pack.defaultName") : t
    }

    /// 留言：一行、最多 40 个字
    package static func cleanNote(_ s: String) -> String { String(oneLine(s).prefix(maxNote)) }

    /// 换行、制表这些控制字符换成空格，去首尾空白
    static func oneLine(_ s: String) -> String {
        let scalars = s.unicodeScalars.map { CharacterSet.controlCharacters.contains($0) ? " " : Character($0) }
        return String(scalars).trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// 颜色：每个分量 0…1；不是数字就用默认
    static func cleanColor(_ c: RGB?, _ fallback: RGB) -> RGB {
        guard let c, c.r.isFinite, c.g.isFinite, c.b.isFinite else { return fallback }
        return RGB(r: min(1, max(0, c.r)), g: min(1, max(0, c.g)), b: min(1, max(0, c.b)))
    }

    /// 文件里的样子。每一项都是可选的，读的时候自己判断
    private struct Wire: Codable {
        var format: String?
        var version: Int?
        var origin: String?
        var name: String?
        var style: String?
        var shirt: RGB?
        var skin: RGB?
        var hasFace: Bool?
        var personality: String?
        var outfit: Outfit?
        var persona: PetPersona?
        var note: String?
        var sentAt: Date?
        var head: String?
        var body: String?
    }
}

extension PetPack {
    /// 预览用的一句：「卫衣 · 活泼 · 戴着毛线帽」
    package var summary: String {
        var parts = [BodyCatalog.template(style).name]
        if let p = personality { parts.append(p.title) }
        if let o = outfit, !o.isEmpty { parts.append(o.summary) }
        return parts.joined(separator: " · ")
    }

    /// 包里带了什么（给收的人看）
    package var contents: [String] {
        var out = [Tr.s("pack.contents.looks"), Tr.s("pack.contents.basics")]
        if personality != nil { out.append(Tr.s("pack.contents.personality")) }
        if outfit != nil { out.append(Tr.s("pack.contents.outfit")) }
        if persona != nil { out.append(Tr.s("pack.contents.persona")) }
        return out
    }
}
