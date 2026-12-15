import AppKit
import PetCore
import PetRender
import PetStudio
import PetUI
import UniformTypeIdentifiers

// 第 5 阶段「分享」：把一只存成桌宠包（存成文件 / 系统分享菜单），导入朋友发来的。
// 界面在 PetUI/SharePage.swift；这里做文件读写、面板、导入后放上桌面

extension AppDelegate {
    /// 桌宠包的文件类型（装好的 App 里是声明过的类型；开发时没有 Info.plist 就按扩展名）
    static var packType: UTType {
        UTType(PetPack.typeIdentifier) ?? UTType(filenameExtension: PetPack.fileExtension) ?? .data
    }
    /// 改名前的 .deskpet（还能导入）
    static var oldPackType: UTType? {
        UTType(PetPack.oldTypeIdentifier) ?? UTType(filenameExtension: PetPack.oldFileExtension)
    }

    func performShare(_ action: DPPetAction) {
        switch action {
        case .share(let id):
            guard store.profile(id) != nil else { return }
            showPets(open: id)
            petsModel.startShare(id)
        case .savePack(let id, let note, let persona):
            savePack(id, note: note, persona: persona)
        case .importPack:
            chooseImport()
        case .importFile(let url):
            openPack(url)
        case .confirmImport(let draft, let consented):
            confirmImport(draft, consented: consented)
        case .revealFile(let url):
            NSWorkspace.shared.activateFileViewerSelecting([url])
        default:
            break
        }
    }

    // MARK: 发出去

    /// 写一个桌宠包到 url
    func writePack(_ id: UUID, note: String, persona: Bool, to url: URL) throws {
        guard let pack = store.makePack(id, withPersona: persona, note: note) else { throw CocoaError(.fileReadNoSuchFile) }
        try pack.encoded().write(to: url, options: .atomic)
    }

    /// 「发送…」用的文件：写到临时文件夹（每次一个新的子文件夹，文件名就是桌宠的名字），旧的清掉
    func packFile(_ id: UUID, note: String, persona: Bool) -> URL? {
        guard let p = store.profile(id) else { return nil }
        let fm = FileManager.default
        let base = fm.temporaryDirectory.appendingPathComponent(isTestCopy ? "Tufty-share-tests" : "DeskPet-share", isDirectory: true)
        // 分享服务异步读取文件，新请求不能删除上一份尚在传输的包。
        if let dirs = try? fm.contentsOfDirectory(at: base, includingPropertiesForKeys: [.creationDateKey]) {
            for item in dirs where UUID(uuidString: item.lastPathComponent) != nil {
                if let created = try? item.resourceValues(forKeys: [.creationDateKey]).creationDate,
                   created.timeIntervalSinceNow < -86400 { try? fm.removeItem(at: item) }
            }
        }
        let dir = base.appendingPathComponent(UUID().uuidString, isDirectory: true)
        do {
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
            let url = dir.appendingPathComponent(DPShare.fileName(p.name))
            try writePack(id, note: note, persona: persona, to: url)
            return url
        } catch {
            petsModel.notice = DPNotice(Tr.s("app.share.make_failed", ["原因": error.localizedDescription]), isError: true)
            return nil
        }
    }

    /// 存成文件：弹存盘面板（挂在「我的桌宠」窗口上）
    private func savePack(_ id: UUID, note: String, persona: Bool) {
        guard let p = store.profile(id) else { return }
        let panel = NSSavePanel()
        panel.title = Tr.s("app.share.save.title")
        panel.message = Tr.s("app.share.save.message")
        panel.nameFieldStringValue = DPShare.fileName(p.name)
        panel.allowedContentTypes = [Self.packType]
        panel.canCreateDirectories = true
        panel.isExtensionHidden = false
        panel.beginSheetModal(for: petsWindow.nsWindow) { [weak self] r in
            MainActor.assumeIsolated {
                guard let self, r == .OK, let url = panel.url else { return }
                do {
                    try self.writePack(id, note: note, persona: persona, to: url)
                    self.petsModel.share = nil
                    self.petsModel.notice = DPNotice(Tr.s("app.share.save.done", ["文件名": url.lastPathComponent]), reveal: url)
                } catch {
                    self.petsModel.notice = DPNotice(Tr.s("app.share.save.failed", ["原因": error.localizedDescription]), isError: true)
                }
            }
        }
    }

    // MARK: 收进来

    /// 「导入…」：选一个桌宠包
    private func chooseImport() {
        if !petsWindow.isShown { showPets(open: nil) }
        let panel = NSOpenPanel()
        panel.title = Tr.s("app.share.import.title")
        panel.message = Tr.s("app.share.import.message")
        panel.allowedContentTypes = [Self.packType] + (Self.oldPackType.map { [$0] } ?? [])
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        panel.beginSheetModal(for: petsWindow.nsWindow) { [weak self] r in
            MainActor.assumeIsolated {
                guard let self, r == .OK, let url = panel.url else { return }
                self.openPack(url)
            }
        }
    }

    /// 打开一个桌宠包（双击、拖进来、选的）：读出来、检查，弹确认卡片。坏的说明原因，什么都不导入
    func openPack(_ url: URL) {
        if !petsWindow.isShown { showPets(open: nil) }
        let pack: PetPack
        do {
            pack = try PetPack.read(contentsOf: url)
        } catch {
            petsModel.importing = nil
            petsModel.notice = DPNotice(Tr.s("app.share.import.bad_file", ["文件名": url.lastPathComponent, "原因": error.message]), isError: true)
            return
        }
        let draftID = UUID()
        pendingPacks = [draftID: pack]          // 只留最新的一个
        let same = store.samePets(origin: pack.origin).map(\.name)
        petsModel.share = nil
        petsModel.importing = DPImportDraft(id: draftID, name: pack.name, summary: pack.summary, note: pack.note,
                                            contents: pack.contents, portrait: packPortrait(pack), sameNames: same,
                                            fileName: url.lastPathComponent)
    }

    /// 确认卡片上的全身照（还没导入，直接用包里的图画）
    private func packPortrait(_ pack: PetPack) -> CGImage? {
        guard var a = pack.assets() else { return nil }
        let outfit = pack.outfit ?? Outfit()
        if a.hasFace, !outfit.isEmpty {
            a.face = FaceRig.frames(for: a.head)
            a.bodyFace = FaceRig.frames(for: a.body)
        }
        return Portrait.render(a, style: pack.style, outfit: outfit)
    }

    /// 确认导入：要勾了「照片里的人同意」。导入后放上桌面、打开它的详情
    @discardableResult
    func confirmImport(_ draft: UUID, consented: Bool) -> PetProfile? {
        guard consented, let pack = pendingPacks[draft] else { return nil }
        let p: PetProfile
        do {
            p = try store.importPet(pack)
        } catch {
            petsModel.notice = DPNotice(Tr.s("app.share.import.failed", ["原因": error.localizedDescription]), isError: true)
            return nil
        }
        pendingPacks = [:]
        petsModel.importing = nil
        welcomeImported(p)
        refreshUI()
        petsModel.open(p.id)
        petsModel.notice = DPNotice(Tr.s("app.share.import.done", ["名字": p.name]))
        return p
    }

    func showPackWarning() {
        if !isTestCopy { alert(Tr.s("app.share.import.title"), Tr.s("app.share.one_at_a_time")) }
    }

    /// 双击 .tufty（或以前的 .deskpet）文件、拖到 Dock 图标上：启动还没完成就先记下来
    func application(_ sender: NSApplication, open urls: [URL]) {
        let packs = urls.filter(DPShare.isPackFile)
        guard let url = packs.first else { return }
        guard packs.count == 1, pendingOpen == nil, !pendingPackWarning else {
            if launched { showPackWarning() } else { pendingOpen = nil; pendingPackWarning = true }
            return
        }
        if launched {
            guard petsModel.importing == nil else { showPackWarning(); return }
            NSApp.activate()
            showPets(open: nil)
            openPack(url)
        } else {
            pendingOpen = url
        }
    }
}
