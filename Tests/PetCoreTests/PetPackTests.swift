import CoreGraphics
import Foundation
import ImageIO
import Testing
import UniformTypeIdentifiers
@testable import PetCore

private let t0 = Date(timeIntervalSince1970: 1_800_000_000)

private func store() -> PetStore {
    PetStore(root: FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)"))
}

private func image(_ w: Int, _ h: Int, _ red: Double = 1) -> CGImage {
    Bitmap.render(w, h) { c in
        c.setFillColor(CGColor(srgbRed: red, green: 0.3, blue: 0.2, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: w, height: h))
    }
}

private func encode(_ img: CGImage, _ type: UTType = .png) -> Data {
    let d = NSMutableData()
    let dst = CGImageDestinationCreateWithData(d, type.identifier as CFString, 1, nil)!
    CGImageDestinationAddImage(dst, img, nil)
    CGImageDestinationFinalize(dst)
    return d as Data
}

/// 一只有人设、装扮、性格的桌宠
private func makePet(_ s: PetStore) throws -> PetProfile {
    let a = PetAssets(head: image(40, 50), body: image(60, 80, 0.5), shirt: RGB(r: 0.1, g: 0.2, b: 0.3),
                      skin: RGB(r: 0.9, g: 0.8, b: 0.7), hasFace: true)
    var p = try s.createPet(name: "阿呆", style: .cat, assets: a, algo: 3, sourcePhoto: nil, personality: .lively)
    p.outfit = Outfit(hat: .beanie)
    p.persona = PetPersona(nickname: "老板", catchphrases: ["绝了", "绝了", "冲"], style: "说话很快\n爱用感叹号",
                           relationship: "大学室友", examples: ["走 吃饭去"])
    try s.saveProfile(p)
    try s.saveStats(p.id, PetStats())
    return p
}

/// 改一改文件里的 JSON 再读
private func tweak(_ data: Data, _ change: (inout [String: Any]) -> Void) -> Data {
    var obj = try! JSONSerialization.jsonObject(with: data) as! [String: Any]
    change(&obj)
    return try! JSONSerialization.data(withJSONObject: obj)
}

/// 存了再读一模一样；不带的东西确实没有；人设只带口头禅、风格、例句
@Test func petPackRoundTrip() throws {
    let s = store()
    let p = try makePet(s)
    let pack = try #require(s.makePack(p.id, withPersona: true, note: " 这是你！\n哈哈 ", now: t0))
    let data = try pack.encoded()
    let back = try PetPack.read(data)
    #expect(back == pack)
    #expect(back.origin == p.id && back.name == "阿呆" && back.style == .cat && back.personality == .lively)
    #expect(back.outfit == Outfit(hat: .beanie) && back.note == "这是你！ 哈哈")
    #expect(back.persona == PetPersona(catchphrases: ["绝了", "冲"], style: "说话很快\n爱用感叹号".replacingOccurrences(of: "\n", with: " "),
                                       examples: ["走 吃饭去"]))
    // 文件里没有称呼、关系、属性、原图、算法版本
    let text = String(decoding: data, as: UTF8.self)
    for word in ["老板", "大学室友", "algo", "stats", "hunger", "source", "createdAt"] { #expect(!text.contains(word), "\(word)") }
    #expect(text.hasPrefix("{") && text.contains("\"format\":\"deskpet\"") && text.contains("\"version\":1"))
    // 不带人设
    let plain = try #require(s.makePack(p.id, withPersona: false, note: "", now: t0))
    #expect(try PetPack.read(plain.encoded()).persona == nil)
    #expect(!String(decoding: try plain.encoded(), as: UTF8.self).contains("绝了"))
    #expect(pack.contents.contains("人设（口头禅、说话风格）") && !plain.contents.contains("人设（口头禅、说话风格）"))
    #expect(pack.summary == "猫猫 · 活泼 · 毛线帽")
}

/// 导入：新的 id、记下来源；图片能读；没有属性、原图；再导一次能认出来；转发出去来源不变
@Test func petPackImport() throws {
    let a = store(), b = store()
    let p = try makePet(a)
    let pack = try #require(a.makePack(p.id, withPersona: true, note: "", now: t0))
    #expect(b.samePets(origin: pack.origin).isEmpty)
    let q = try b.importPet(pack, now: t0)
    #expect(q.id != p.id && q.origin == p.id && q.name == "阿呆" && q.algo == nil && q.createdAt == t0)
    #expect(q.persona?.nickname == "" && q.persona?.catchphrases == ["绝了", "冲"])
    #expect(b.profile(q.id) == q)
    let assets = try #require(b.loadAssets(q))
    #expect(assets.head.width == 40 && assets.body.height == 80 && assets.shirt == p.shirt)
    #expect(b.loadStats(q.id) == nil && b.sourcePhotoURL(q.id) == nil)
    #expect(b.samePets(origin: pack.origin).map(\.id) == [q.id])
    #expect(a.samePets(origin: pack.origin).map(\.id) == [p.id])          // 自己导自己做的那只也认得
    // 朋友再转发：来源还是最早那只
    let again = try #require(b.makePack(q.id, withPersona: true, note: "", now: t0))
    #expect(again.origin == p.id)
}

/// 坏文件：什么都不导入，说清楚原因
@Test func petPackRejectsBadFiles() throws {
    let s = store()
    let p = try makePet(s)
    let good = try #require(s.makePack(p.id, withPersona: true, note: "", now: t0)).encoded()

    func err(_ d: Data) -> PetPack.ReadError? {
        do { _ = try PetPack.read(d); return nil } catch { return error }
    }
    #expect(err(Data("随便一段字".utf8)) == .notAPack)
    #expect(err(Data()) == .notAPack)
    #expect(err(Data(#"{"format":"别的","version":1}"#.utf8)) == .notAPack)
    #expect(err(tweak(good) { $0["format"] = nil }) == .notAPack)
    #expect(err(tweak(good) { $0["version"] = 0 }) == .notAPack)
    #expect(err(tweak(good) { $0["version"] = 99 }) == .tooNew(99))
    #expect(PetPack.ReadError.tooNew(99).message.contains("更新"))
    #expect(err(tweak(good) { $0["origin"] = "../../etc" }) == .notAPack)
    #expect(err(tweak(good) { $0["head"] = nil }) == .badImage)
    #expect(err(tweak(good) { $0["head"] = "不是base64" }) == .badImage)
    #expect(err(tweak(good) { $0["head"] = Data("假的 PNG".utf8).base64EncodedString() }) == .badImage)
    #expect(err(tweak(good) { $0["body"] = encode(image(30, 30), .jpeg).base64EncodedString() }) == .badImage)   // 不是 PNG
    #expect(err(tweak(good) { $0["body"] = encode(image(4, 30)).base64EncodedString() }) == .badImage)            // 太小
    #expect(err(tweak(good) { $0["body"] = encode(image(3000, 20)).base64EncodedString() }) == .badImage)         // 太大
    #expect(err(Data(count: PetPack.maxBytes + 1)) == .tooBig)
    // 太大的文件不读进来
    let big = FileManager.default.temporaryDirectory.appendingPathComponent("big-\(UUID().uuidString).deskpet")
    FileManager.default.createFile(atPath: big.path, contents: nil)
    let h = try FileHandle(forWritingTo: big)
    try h.truncate(atOffset: UInt64(PetPack.maxBytes + 10))
    try h.close()
    defer { try? FileManager.default.removeItem(at: big) }
    #expect(throws: PetPack.ReadError.tooBig) { try PetPack.read(contentsOf: big) }
    #expect(throws: PetPack.ReadError.notAPack) { try PetPack.read(contentsOf: big.appendingPathExtension("没有")) }
    #expect(s.listPets().count == 1)
}

/// 读的时候整理每一项：名字一行、最多 12 个字；不认识的造型、性格、装扮退回默认；颜色夹到 0…1；人设过一遍上限
@Test func petPackCleansFields() throws {
    let s = store()
    let p = try makePet(s)
    let good = try #require(s.makePack(p.id, withPersona: true, note: "", now: t0)).encoded()
    let messy = tweak(good) {
        $0["name"] = "  一二三四五六\n七八九十一二三四  "
        $0["style"] = "dragon"
        $0["personality"] = "evil"
        $0["outfit"] = ["hat": "crown3000", "glasses": "shades"]
        $0["shirt"] = ["r": 7.0, "g": -1.0, "b": 0.5]
        $0["note"] = String(repeating: "长", count: 100)
        $0["persona"] = ["nickname": "坏人", "catchphrases": Array(repeating: "x", count: 1) + (1...20).map { "口头禅\($0)" },
                         "style": "a\u{0007}b", "relationship": "仇人", "examples": [String(repeating: "例", count: 99)]]
    }
    let x = try PetPack.read(messy)
    #expect(x.name == "一二三四五六 七八九十一" && x.name.count == PetPack.maxName)
    #expect(x.style == .hoodie && x.personality == nil)
    #expect(x.outfit == Outfit(glasses: .shades))
    #expect(x.shirt == RGB(r: 1, g: 0, b: 0.5))
    #expect(x.note.count == PetPack.maxNote)
    let pe = try #require(x.persona)
    #expect(pe.nickname.isEmpty && pe.relationship.isEmpty)                    // 称呼、关系不收
    #expect(pe.catchphrases.count == PetPersona.maxCatchphrases && pe.style == "a b" && pe.examples[0].count == PetPersona.maxExample)
    // 名字空的
    #expect(try PetPack.read(tweak(good) { $0["name"] = " \n " }).name == "朋友的桌宠")
    // 没有的项（旧的、手写的）：用默认
    let bare = try PetPack.read(tweak(good) {
        for k in ["name", "style", "shirt", "skin", "hasFace", "personality", "outfit", "persona", "note", "sentAt"] { $0[k] = nil }
    })
    #expect(bare.name == "朋友的桌宠" && bare.style == .hoodie && bare.shirt == PetDefaults.shirt && bare.persona == nil && bare.note == "")
}
