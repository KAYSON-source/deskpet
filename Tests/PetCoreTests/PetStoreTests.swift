import Foundation
import CoreGraphics
import Testing
@testable import PetCore

/// 每个测试一个独立的临时目录
private func makeStore() -> PetStore {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)")
    return PetStore(root: dir)
}

private func image(_ w: Int, _ h: Int) -> CGImage {
    Bitmap.render(w, h) { c in
        c.setFillColor(CGColor(srgbRed: 1, green: 0, blue: 0, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: w, height: h))
    }
}

private func assets(shirt: RGB = RGB(r: 0.1, g: 0.2, b: 0.3)) -> PetAssets {
    PetAssets(head: image(4, 6), body: image(8, 10), shirt: shirt, skin: RGB(r: 0.9, g: 0.8, b: 0.7), hasFace: true)
}

private func exists(_ u: URL) -> Bool { FileManager.default.fileExists(atPath: u.path) }

// MARK: - 设置

@Test func settingsDefaultWhenMissing() {
    let s = makeStore().loadSettings()
    #expect(s == AppSettings(autoHide: true, activePetIDs: []))
}

@Test func settingsRoundTrip() throws {
    let store = makeStore()
    let s = AppSettings(autoHide: false, activePetIDs: [UUID(), UUID()], disabledSensors: ["x"], petsHidden: true,
                        themeID: "sakura")
    try store.saveSettings(s)
    #expect(store.loadSettings() == s)
}

@Test func settingsToleratesMissingAndUnknownKeys() throws {
    let store = makeStore()
    try #"{"someFutureKey": 42}"#.data(using: .utf8)!.write(to: store.root.appendingPathComponent("settings.json"))
    #expect(store.loadSettings() == AppSettings())
    #expect(store.loadSettings().petsHidden == false)    // 旧版设置文件里没有这一项：默认不隐藏
    #expect(store.loadSettings().themeID == "mist")      // 也没有风格：用默认的雾蓝
}

// MARK: - 桌宠

@Test func createAndLoadPet() throws {
    let store = makeStore()
    let photo = store.root.appendingPathComponent("photo.jpg")
    try Data("fake photo".utf8).write(to: photo)

    let p = try store.createPet(name: "小明", style: .paper, assets: assets(), algo: 2, sourcePhoto: photo)

    #expect(store.listPets() == [p])
    #expect(store.profile(p.id) == p)
    #expect(p.name == "小明" && p.style == .paper && p.algo == 2 && p.hasFace)
    let a = try #require(store.loadAssets(p))
    #expect(a.head.width == 4 && a.head.height == 6)
    #expect(a.body.width == 8 && a.body.height == 10)
    #expect(a.shirt == RGB(r: 0.1, g: 0.2, b: 0.3))
    let src = try #require(store.sourcePhotoURL(p.id))
    #expect(try Data(contentsOf: src) == Data("fake photo".utf8))
}

@Test func listPetsIsSortedAndSkipsCorruptProfiles() throws {
    let store = makeStore()
    let later = try store.createPet(name: "B", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil,
                                    createdAt: Date(timeIntervalSince1970: 2_000))
    let earlier = try store.createPet(name: "A", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil,
                                      createdAt: Date(timeIntervalSince1970: 1_000))
    let broken = store.root.appendingPathComponent("pets/not-a-pet")
    try FileManager.default.createDirectory(at: broken, withIntermediateDirectories: true)
    try Data("garbage".utf8).write(to: broken.appendingPathComponent("profile.json"))

    #expect(store.listPets().map(\.name) == ["A", "B"])
    #expect(store.listPets().map(\.id) == [earlier.id, later.id])
}

@Test func updateAssetsReplacesImagesAndColors() throws {
    let store = makeStore()
    let p = try store.createPet(name: "A", style: .hoodie, assets: assets(), algo: 1, sourcePhoto: nil)
    let newShirt = RGB(r: 0.5, g: 0.5, b: 0.5)
    var updated = assets(shirt: newShirt)
    updated.head = image(20, 30)

    let q = try store.updateAssets(p.id, assets: updated, algo: 2)

    #expect(q.algo == 2 && q.shirt == newShirt && q.name == "A")
    let a = try #require(store.loadAssets(q))
    #expect(a.head.width == 20)
}

@Test func deletePetTakesItOffTheDesk() throws {
    let store = makeStore()
    let p = try store.createPet(name: "A", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil)
    let q = try store.createPet(name: "B", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil)
    try store.saveSettings(AppSettings(autoHide: true, activePetIDs: [p.id, q.id]))

    try store.deletePet(p.id, toTrash: false)

    #expect(store.listPets() == [q])
    #expect(store.loadSettings().activePetIDs == [q.id])
}

@Test func oldSingleActivePetSettingIsUnderstood() throws {
    let store = makeStore()
    let id = UUID()
    try #"{"autoHide": false, "activePetID": "\#(id.uuidString)"}"#.data(using: .utf8)!
        .write(to: store.root.appendingPathComponent("settings.json"))
    #expect(store.loadSettings() == AppSettings(autoHide: false, activePetIDs: [id]))
}

// MARK: - 旧版迁移

private func writeLegacy(in root: URL, config: String?, images: Bool, source: Bool) throws {
    if let config { try config.data(using: .utf8)!.write(to: root.appendingPathComponent("config.json")) }
    if images {
        Bitmap.writePNG(image(4, 6), to: root.appendingPathComponent("head.png"))
        Bitmap.writePNG(image(8, 10), to: root.appendingPathComponent("body.png"))
    }
    if source { try Data("original".utf8).write(to: root.appendingPathComponent("source.img")) }
}

@Test func migrationTurnsLegacyPetIntoFirstPet() throws {
    let store = makeStore()
    let root = store.root
    try writeLegacy(in: root, config: """
        {"style":"paper","shirt":{"r":0.2,"g":0.4,"b":0.6},"skin":{"r":1,"g":0.9,"b":0.8},
         "hasFace":true,"algo":2,"autoHide":false}
        """, images: true, source: true)

    let p = try #require(try store.migrateLegacyIfNeeded())

    // 档案内容来自旧 config
    #expect(p.style == .paper && p.algo == 2 && p.hasFace && p.name == "我的桌宠")
    #expect(p.shirt == RGB(r: 0.2, g: 0.4, b: 0.6))
    // 设置搬过来了，并且它是当前桌宠
    #expect(store.loadSettings() == AppSettings(autoHide: false, activePetIDs: [p.id]))
    // 图片和原图都在新位置
    #expect(store.listPets() == [p])
    #expect(store.loadAssets(p)?.head.width == 4)
    #expect(store.sourcePhotoURL(p.id) != nil)
    // 旧文件从根目录挪进了备份
    for f in ["config.json", "head.png", "body.png", "source.img"] {
        #expect(!exists(root.appendingPathComponent(f)))
        #expect(exists(root.appendingPathComponent("legacy-backup/\(f)")))
    }
    // 再调用一次什么都不发生
    #expect(try store.migrateLegacyIfNeeded() == nil)
    #expect(store.listPets().count == 1)
}

@Test func migrationWithOnlyConfigKeepsSettings() throws {
    let store = makeStore()
    try writeLegacy(in: store.root, config: #"{"style":"chibi","hasFace":false,"autoHide":false}"#, images: false, source: false)

    #expect(try store.migrateLegacyIfNeeded() == nil)
    #expect(store.listPets().isEmpty)
    #expect(store.loadSettings().autoHide == false)
    #expect(!exists(store.root.appendingPathComponent("config.json")))
}

@Test func migrationDoesNotOverrideExistingSettings() throws {
    let store = makeStore()
    try store.saveSettings(AppSettings(autoHide: true))
    try writeLegacy(in: store.root, config: #"{"autoHide":false}"#, images: true, source: false)

    let p = try #require(try store.migrateLegacyIfNeeded())

    #expect(store.loadSettings() == AppSettings(autoHide: true, activePetIDs: [p.id]))
    #expect(p.style == .hoodie)   // 旧 config 没写风格就用默认
}

@Test func migrationWithoutLegacyFilesIsNoop() throws {
    let store = makeStore()
    #expect(try store.migrateLegacyIfNeeded() == nil)
    #expect(!exists(store.root.appendingPathComponent("legacy-backup")))
    #expect(!exists(store.root.appendingPathComponent("settings.json")))
}

@Test func settingsKeepDisabledSensors() throws {
    let store = makeStore()
    try store.saveSettings(AppSettings(disabledSensors: ["idle"]))
    #expect(store.loadSettings().disabledSensors == ["idle"])
}

/// 新桌宠的默认名字不会和已有的撞
@Test func defaultNamesNeverCollide() {
    #expect(PetStore.nextDefaultName(taken: []) == "桌宠 1")
    #expect(PetStore.nextDefaultName(taken: ["我的桌宠"]) == "桌宠 2")
    // 有过 桌宠 2、桌宠 3，删掉了 桌宠 2：下一只不能又叫 桌宠 3
    #expect(PetStore.nextDefaultName(taken: ["我的桌宠", "桌宠 3"]) == "桌宠 4")
}

// MARK: - 性格、修图记录（1.3）

@Test func personalityAndEditsAreSaved() throws {
    let store = makeStore()
    let edits = CutoutEdits(strokes: [CutoutStroke(erase: true, radius: 0.03, points: [CGPoint(x: 0.2, y: 0.3)])],
                            headBox: CGRect(x: 0.1, y: 0.1, width: 0.4, height: 0.3))
    let p = try store.createPet(name: "小美", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil,
                                personality: .tsundere, edits: edits)
    #expect(store.profile(p.id)?.personality == .tsundere)
    #expect(store.loadEdits(p.id) == edits)
    // 改回没修过：文件删掉，读出来是空的
    try store.saveEdits(p.id, CutoutEdits())
    #expect(store.loadEdits(p.id).isEmpty)
    #expect(!exists(store.root.appendingPathComponent("pets/\(p.id.uuidString)/edits.json")))
    // 没修过的桌宠也能读（空）
    let q = try store.createPet(name: "小王", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil)
    #expect(store.loadEdits(q.id).isEmpty)
    #expect(store.profile(q.id)?.personality == nil && store.profile(q.id)?.temper == .easygoing)
}

/// 旧档案没有性格；以后的新性格旧版本认不出来：都按随和，整只桌宠照样读得出来
@Test func unknownPersonalityFallsBackToEasygoing() throws {
    let store = makeStore()
    let p = try store.createPet(name: "小李", style: .hoodie, assets: assets(), algo: 2, sourcePhoto: nil, personality: .lively)
    let u = store.root.appendingPathComponent("pets/\(p.id.uuidString)/profile.json")
    let text = try String(contentsOf: u, encoding: .utf8).replacingOccurrences(of: "\"lively\"", with: "\"grumpy\"")
    try text.write(to: u, atomically: true, encoding: .utf8)
    #expect(store.profile(p.id)?.temper == .easygoing)
    #expect(store.listPets().count == 1)
}

// MARK: - 改名搬家（DeskPet → Tufty）

private func listing(_ root: URL) -> [String: Data] {
    var out: [String: Data] = [:]
    for sub in FileManager.default.subpaths(atPath: root.path) ?? [] {
        let u = root.appendingPathComponent(sub)
        var d: ObjCBool = false
        FileManager.default.fileExists(atPath: u.path, isDirectory: &d)
        if !d.boolValue { out[sub] = try? Data(contentsOf: u) }
    }
    return out
}

/// 旧文件夹整个复制到新名字：一个字节不差，旧的原样留着；新的已经有了就不再搬
@Test func moveFromOldNameCopiesEverything() throws {
    let base = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)")
    let old = base.appendingPathComponent(PetStore.oldFolderName), new = base.appendingPathComponent(PetStore.folderName)
    let store = PetStore(root: old)
    let p = try store.createPet(name: "阿呆", style: .hoodie, assets: assets(), algo: 3, sourcePhoto: nil)
    var s = store.loadSettings(); s.activePetIDs = [p.id]; s.tagalongOn = true
    try store.saveSettings(s)
    let before = listing(old)

    #expect(try PetStore.moveFromOldName(old: old, new: new))
    #expect(listing(new) == before)
    #expect(listing(old) == before)                         // 旧的没动
    let moved = PetStore(root: new)
    #expect(moved.listPets().map(\.name) == ["阿呆"])
    #expect(moved.loadSettings() == s)
    #expect(moved.loadAssets(p) != nil)
    // 临时文件夹没留下
    let leftovers = try FileManager.default.contentsOfDirectory(atPath: base.path).filter { $0.contains("moving") }
    #expect(leftovers.isEmpty)

    // 第二次：新的已经在了，不再覆盖（之后在新文件夹里的改动不会被旧的冲掉）
    try moved.saveProfile({ var q = p; q.name = "改了"; return q }())
    #expect(try !PetStore.moveFromOldName(old: old, new: new))
    #expect(moved.listPets().map(\.name) == ["改了"])
}

/// 没有旧文件夹（新用户）：什么都不做
@Test func moveFromOldNameNothingToMove() throws {
    let base = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)")
    let old = base.appendingPathComponent(PetStore.oldFolderName), new = base.appendingPathComponent(PetStore.folderName)
    #expect(try !PetStore.moveFromOldName(old: old, new: new))
    #expect(!exists(new))
}

/// 复制到一半失败（这里用一个读不了的文件模拟）：新文件夹不出现、临时的清掉、旧的还在
@Test func moveFromOldNameFailureLeavesNothingHalfDone() throws {
    let base = FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)")
    let old = base.appendingPathComponent(PetStore.oldFolderName), new = base.appendingPathComponent(PetStore.folderName)
    let store = PetStore(root: old)
    _ = try store.createPet(name: "阿呆", style: .hoodie, assets: assets(), algo: 3, sourcePhoto: nil)
    let locked = old.appendingPathComponent("locked.json")
    try Data("{}".utf8).write(to: locked)
    try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: locked.path)
    defer { try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: locked.path) }

    #expect(throws: (any Error).self) { try PetStore.moveFromOldName(old: old, new: new) }
    #expect(!exists(new))
    let leftovers = try FileManager.default.contentsOfDirectory(atPath: base.path).filter { $0.contains("moving") }
    #expect(leftovers.isEmpty)
    #expect(PetStore(root: old).listPets().map(\.name) == ["阿呆"])
}
