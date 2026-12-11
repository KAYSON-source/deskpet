import Foundation
import CoreGraphics

/// 多桌宠存储。目录结构：
///
///     <root>/
///     ├── settings.json
///     ├── pets/<uuid>/profile.json, stats.json, head.png, body.png, source.img
///     └── legacy-backup/          ← 旧版（单桌宠）文件迁移后备份在这里
///
/// root 可以注入，测试时指向临时目录。
package final class PetStore {
    package let root: URL
    private let fm = FileManager.default

    package init(root: URL) {
        self.root = root
        try? fm.createDirectory(at: petsDir, withIntermediateDirectories: true)
    }

    /// 文件夹名字：现在叫 Tufty；改名前（1.0 之前）叫 DeskPet
    package static let folderName = "Tufty"
    package static let oldFolderName = "DeskPet"

    /// 默认位置 ~/Library/Application Support/Tufty。开发调试用的两个环境变量：
    /// - DESKPET_DATA_DIR：直接指定数据文件夹（不搬家）
    /// - DESKPET_SUPPORT_DIR：代替「应用支持」文件夹（里面放一份旧的 DeskPet 文件夹，就能试搬家）
    /// 第一次用到时，新文件夹还没有、旧的 DeskPet 文件夹在：先整个复制过去（见 moveFromOldName）
    package static func defaultRoot() -> URL {
        let env = ProcessInfo.processInfo.environment
        if let custom = env["DESKPET_DATA_DIR"], !custom.isEmpty {
            return URL(fileURLWithPath: custom, isDirectory: true)
        }
        let base = env["DESKPET_SUPPORT_DIR"].flatMap { $0.isEmpty ? nil : URL(fileURLWithPath: $0, isDirectory: true) }
            ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        let root = base.appendingPathComponent(folderName, isDirectory: true)
        if !checkedOldName {
            checkedOldName = true
            do {
                movedFromOldName = try moveFromOldName(old: base.appendingPathComponent(oldFolderName, isDirectory: true), new: root)
            } catch {
                moveError = "\(error)"
                NSLog("Tufty: 从 DeskPet 文件夹搬数据没成功（继续用旧文件夹，旧数据一点没动）: \(error)")
            }
        }
        // 搬失败了：继续读写旧文件夹，桌宠一只都不丢；下次打开再试
        if moveError != nil { return base.appendingPathComponent(oldFolderName, isDirectory: true) }
        return root
    }

    /// 用的是测试副本（不碰真的数据、钥匙串、全局快捷键）
    package static var isTestCopy: Bool {
        let env = ProcessInfo.processInfo.environment
        return env["DESKPET_DATA_DIR"] != nil || env["DESKPET_SUPPORT_DIR"] != nil
    }

    nonisolated(unsafe) private static var checkedOldName = false
    /// 这次打开时刚从 DeskPet 文件夹搬过来（桌宠说一句「搬家啦」）
    nonisolated(unsafe) package private(set) static var movedFromOldName = false
    /// 搬家失败的原因（nil = 没失败）
    nonisolated(unsafe) package private(set) static var moveError: String?

    /// 改名搬家：新文件夹还没有、旧文件夹在 → 先复制到旁边的临时文件夹，复制完整了再改成新名字
    /// （中途断电、磁盘满，新文件夹都不会只有一半）。旧文件夹原样留着当备份，不删不改。
    /// 返回 true = 这次搬了
    @discardableResult
    package static func moveFromOldName(old: URL, new: URL) throws -> Bool {
        let fm = FileManager.default
        var isDir: ObjCBool = false
        guard !fm.fileExists(atPath: new.path),
              fm.fileExists(atPath: old.path, isDirectory: &isDir), isDir.boolValue else { return false }
        let temp = new.deletingLastPathComponent()
            .appendingPathComponent(".\(new.lastPathComponent)-moving-\(UUID().uuidString)", isDirectory: true)
        do {
            try fm.copyItem(at: old, to: temp)
            try fm.moveItem(at: temp, to: new)
        } catch {
            try? fm.removeItem(at: temp)
            throw error
        }
        return true
    }

    private var petsDir: URL { root.appendingPathComponent("pets", isDirectory: true) }
    private var settingsURL: URL { root.appendingPathComponent("settings.json") }
    private func dir(_ id: UUID) -> URL { petsDir.appendingPathComponent(id.uuidString, isDirectory: true) }
    private func file(_ id: UUID, _ name: String) -> URL { dir(id).appendingPathComponent(name) }

    // MARK: 设置

    package func loadSettings() -> AppSettings {
        guard let d = try? Data(contentsOf: settingsURL), let s = try? Self.decoder.decode(AppSettings.self, from: d) else {
            return AppSettings()
        }
        return s
    }

    package func saveSettings(_ s: AppSettings) throws {
        try Self.encoder.encode(s).write(to: settingsURL, options: .atomic)
    }

    // MARK: 桌宠

    /// 所有桌宠，按创建时间排序；读不了的档案直接跳过
    package func listPets() -> [PetProfile] {
        let dirs = (try? fm.contentsOfDirectory(at: petsDir, includingPropertiesForKeys: nil)) ?? []
        return dirs.compactMap { d in
            guard let data = try? Data(contentsOf: d.appendingPathComponent("profile.json")) else { return nil }
            return try? Self.decoder.decode(PetProfile.self, from: data)
        }
        .sorted { ($0.createdAt, $0.id.uuidString) < ($1.createdAt, $1.id.uuidString) }
    }

    package func profile(_ id: UUID) -> PetProfile? {
        guard let d = try? Data(contentsOf: file(id, "profile.json")) else { return nil }
        return try? Self.decoder.decode(PetProfile.self, from: d)
    }

    package func saveProfile(_ p: PetProfile) throws {
        try fm.createDirectory(at: dir(p.id), withIntermediateDirectories: true)
        try Self.encoder.encode(p).write(to: file(p.id, "profile.json"), options: .atomic)
    }

    package func loadAssets(_ p: PetProfile) -> PetAssets? {
        guard let h = Bitmap.loadCG(file(p.id, "head.png")), let b = Bitmap.loadCG(file(p.id, "body.png")) else { return nil }
        return PetAssets(head: h, body: b, shirt: p.shirt, skin: p.skin, hasFace: p.hasFace)
    }

    /// 属性；没存过（或读不了）就是 nil
    package func loadStats(_ id: UUID) -> PetStats? {
        guard let d = try? Data(contentsOf: file(id, "stats.json")) else { return nil }
        return try? Self.decoder.decode(PetStats.self, from: d)
    }

    package func saveStats(_ id: UUID, _ s: PetStats) throws {
        guard fm.fileExists(atPath: dir(id).path) else { return }   // 已经删掉了就不再写
        try Self.encoder.encode(s).write(to: file(id, "stats.json"), options: .atomic)
    }

    // MARK: 聊天记录（每只一个文件；默认团子没有档案，存在根目录）

    private func chatURL(_ id: UUID?) -> URL {
        id.map { file($0, "chat.json") } ?? root.appendingPathComponent("default-chat.json")
    }

    package func loadChat(_ id: UUID?) -> ChatLog {
        guard let d = try? Data(contentsOf: chatURL(id)) else { return ChatLog() }
        return (try? Self.decoder.decode(ChatLog.self, from: d)) ?? ChatLog()
    }

    package func saveChat(_ id: UUID?, _ log: ChatLog) throws {
        if let id, !fm.fileExists(atPath: dir(id).path) { return }   // 已经删掉了就不再写
        try Self.encoder.encode(log).write(to: chatURL(id), options: .atomic)
    }

    // MARK: 台词本（每只一个文件；默认团子存在根目录）

    private func bookURL(_ id: UUID?) -> URL {
        id.map { file($0, "lines.json") } ?? root.appendingPathComponent("default-lines.json")
    }

    package func loadBook(_ id: UUID?) -> LineBook? {
        guard let d = try? Data(contentsOf: bookURL(id)) else { return nil }
        return try? Self.decoder.decode(LineBook.self, from: d)
    }

    package func saveBook(_ id: UUID?, _ b: LineBook) throws {
        if let id, !fm.fileExists(atPath: dir(id).path) { return }
        try Self.encoder.encode(b).write(to: bookURL(id), options: .atomic)
    }

    /// 全部聊天记录一共几句
    package func chatCount() -> Int {
        listPets().reduce(loadChat(nil).count) { $0 + loadChat($1.id).count }
    }

    /// 清空全部聊天记录
    package func deleteAllChats() {
        try? fm.removeItem(at: chatURL(nil))
        for p in listPets() { try? fm.removeItem(at: chatURL(p.id)) }
    }

    /// 新建一只：写图片、复制原图、写档案
    @discardableResult
    package func createPet(name: String, style: PetStyle, assets: PetAssets, algo: Int?, sourcePhoto: URL?,
                           personality: PetPersonality? = nil, edits: CutoutEdits? = nil,
                           createdAt: Date = Date()) throws -> PetProfile {
        // 取整到秒：JSON 里的 ISO8601 时间只精确到秒，这样存进去和读出来完全一致
        let created = Date(timeIntervalSince1970: createdAt.timeIntervalSince1970.rounded(.down))
        let p = PetProfile(name: name, style: style, shirt: assets.shirt, skin: assets.skin,
                           hasFace: assets.hasFace, algo: algo, createdAt: created, personality: personality)
        try fm.createDirectory(at: dir(p.id), withIntermediateDirectories: true)
        writeImages(assets, for: p.id)
        if let src = sourcePhoto { try copyReplacing(src, to: file(p.id, "source.img")) }
        if let edits { try saveEdits(p.id, edits) }
        try saveProfile(p)
        return p
    }

    // MARK: 桌宠包

    /// 把一只做成桌宠包（第 5 阶段「分享」）。素材读不到就是 nil
    package func makePack(_ id: UUID, withPersona: Bool, note: String, now: Date = Date()) -> PetPack? {
        guard let p = profile(id), let h = try? Data(contentsOf: file(id, "head.png")),
              let b = try? Data(contentsOf: file(id, "body.png")) else { return nil }
        return PetPack.make(profile: p, head: h, body: b, withPersona: withPersona, note: note, now: now)
    }

    /// 导入桌宠包：新建一只（新的 id，记下最早那只的 id）。图片解出来重新存一遍（只留像素）。
    /// 不放到桌面上，由 App 决定
    @discardableResult
    package func importPet(_ pack: PetPack, now: Date = Date()) throws -> PetProfile {
        guard let a = pack.assets() else { throw CocoaError(.fileReadCorruptFile) }
        let p = pack.profile(now: now)
        try fm.createDirectory(at: dir(p.id), withIntermediateDirectories: true)
        writeImages(a, for: p.id)
        guard loadAssets(p) != nil else {
            try? fm.removeItem(at: dir(p.id))
            throw CocoaError(.fileWriteUnknown)
        }
        try saveProfile(p)
        return p
    }

    /// 已经有的同一只（自己做的那只，或者以前从同一只导入的）
    package func samePets(origin: UUID) -> [PetProfile] {
        listPets().filter { $0.id == origin || $0.origin == origin }
    }

    /// 重新抠图后替换素材
    @discardableResult
    package func updateAssets(_ id: UUID, assets: PetAssets, algo: Int?) throws -> PetProfile {
        guard var p = profile(id) else { throw CocoaError(.fileNoSuchFile) }
        writeImages(assets, for: id)
        p.shirt = assets.shirt; p.skin = assets.skin; p.hasFace = assets.hasFace; p.algo = algo
        try saveProfile(p)
        return p
    }

    /// 手动修图记录（擦掉/补回的笔画、头部框）。没修过 = 空
    package func loadEdits(_ id: UUID) -> CutoutEdits {
        guard let d = try? Data(contentsOf: file(id, "edits.json")),
              let e = try? Self.decoder.decode(CutoutEdits.self, from: d) else { return CutoutEdits() }
        return e
    }

    /// 存修图记录；空的就删掉文件
    package func saveEdits(_ id: UUID, _ e: CutoutEdits) throws {
        guard fm.fileExists(atPath: dir(id).path) else { return }
        let u = file(id, "edits.json")
        if e.isEmpty {
            if fm.fileExists(atPath: u.path) { try fm.removeItem(at: u) }
        } else {
            try Self.encoder.encode(e).write(to: u, options: .atomic)
        }
    }

    /// 本机保存的原图（没有就返回 nil）
    package func sourcePhotoURL(_ id: UUID) -> URL? {
        let u = file(id, "source.img")
        return fm.fileExists(atPath: u.path) ? u : nil
    }

    /// 删除一只（同时从桌面上拿走）。默认移到废纸篓（可以找回）
    /// 新桌宠的默认名字：按第几只起「桌宠 N」；删过桌宠以后这个号可能已经有了，就往后找一个没用过的
    package static func nextDefaultName(taken: [String]) -> String {
        var n = taken.count + 1
        func name(_ n: Int) -> String { Tr.s("pet.defaultName", ["个数": "\(n)"]) }
        while taken.contains(name(n)) { n += 1 }
        return name(n)
    }

    package func deletePet(_ id: UUID, toTrash: Bool = true) throws {
        if toTrash { try fm.trashItem(at: dir(id), resultingItemURL: nil) } else { try fm.removeItem(at: dir(id)) }
        var s = loadSettings()
        if s.activePetIDs.contains(id) { s.activePetIDs.removeAll { $0 == id }; try saveSettings(s) }
    }

    // MARK: 旧版数据迁移

    private struct LegacyConfig: Decodable {
        var style: PetStyle?
        var shirt: RGB?
        var skin: RGB?
        var hasFace: Bool?
        var algo: Int?
        var autoHide: Bool?
    }

    private static let legacyFiles = ["config.json", "head.png", "body.png", "source.img"]

    /// 旧版把唯一一只桌宠直接存在 root 下（config.json / head.png / body.png / source.img）。
    /// 把它变成 pets/ 下的第一只，设置搬进 settings.json，旧文件挪到 legacy-backup/。
    /// 没有旧文件时什么都不做，可以重复调用。返回迁移出来的桌宠（如果有）。
    @discardableResult
    package func migrateLegacyIfNeeded(now: Date = Date()) throws -> PetProfile? {
        let present = Self.legacyFiles.filter { fm.fileExists(atPath: root.appendingPathComponent($0).path) }
        guard !present.isEmpty else { return nil }

        let cfg = (try? Data(contentsOf: root.appendingPathComponent("config.json")))
            .flatMap { try? Self.decoder.decode(LegacyConfig.self, from: $0) }
        var settings = loadSettings()
        let hadSettings = fm.fileExists(atPath: settingsURL.path)
        if !hadSettings, let a = cfg?.autoHide { settings.autoHide = a }

        var migrated: PetProfile?
        if let head = Bitmap.loadCG(root.appendingPathComponent("head.png")),
           let body = Bitmap.loadCG(root.appendingPathComponent("body.png")) {
            let assets = PetAssets(head: head, body: body, shirt: cfg?.shirt ?? PetDefaults.shirt,
                                   skin: cfg?.skin ?? PetDefaults.skin, hasFace: cfg?.hasFace ?? false)
            let src = root.appendingPathComponent("source.img")
            let p = try createPet(name: Tr.s("store.legacyName"), style: cfg?.style ?? .hoodie, assets: assets, algo: cfg?.algo,
                                  sourcePhoto: fm.fileExists(atPath: src.path) ? src : nil, createdAt: now)
            if !settings.activePetIDs.contains(p.id) { settings.activePetIDs.append(p.id) }
            migrated = p
        }
        try saveSettings(settings)

        // 新数据都写好了，才把旧文件挪走（不删除，留作备份）
        let backup = root.appendingPathComponent("legacy-backup", isDirectory: true)
        try fm.createDirectory(at: backup, withIntermediateDirectories: true)
        for name in present {
            let dst = backup.appendingPathComponent(name)
            try? fm.removeItem(at: dst)
            try fm.moveItem(at: root.appendingPathComponent(name), to: dst)
        }
        return migrated
    }

    // MARK: 工具

    private func writeImages(_ a: PetAssets, for id: UUID) {
        Bitmap.writePNG(a.head, to: file(id, "head.png"))
        Bitmap.writePNG(a.body, to: file(id, "body.png"))
    }

    private func copyReplacing(_ src: URL, to dst: URL) throws {
        if src.standardizedFileURL == dst.standardizedFileURL { return }
        try? fm.removeItem(at: dst)
        try fm.copyItem(at: src, to: dst)
    }

    private static let encoder: JSONEncoder = {
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys]
        e.dateEncodingStrategy = .iso8601
        return e
    }()

    private static let decoder: JSONDecoder = {
        let d = JSONDecoder()
        d.dateDecodingStrategy = .iso8601
        return d
    }()
}
