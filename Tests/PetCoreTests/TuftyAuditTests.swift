// bash test.sh --filter TuftyAudit
// 断言描述预期行为。存在问题的版本会显示失败。所有文件写入独立的临时目录。
import Foundation
import Testing
import CoreGraphics
@testable import PetCore

@Suite struct TuftyAudit {
    private func withStore(_ body: (PetStore) throws -> Void) throws {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: dir) }
        try body(PetStore(root: dir))
    }
    private func art() -> PetAssets {
        let a = Bitmap.render(16,16) { $0.fill(CGRect(x:0,y:0,width:16,height:16)) }
        let c = RGB(r:0.5,g:0.5,b:0.5)
        return PetAssets(head:a,body:a,shirt:c,skin:c,hasFace:false)
    }
    @Test func settingsRecoverPerField() throws {
        try withStore { s in
            try Data(#"{"autoHide":"oops","petsHidden":true,"themeID":"clay"}"#.utf8).write(to:s.root.appendingPathComponent("settings.json"))
            #expect(s.loadSettings().petsHidden && s.loadSettings().themeID == "clay")
        }
    }
    @Test func sourceIsIndependent() throws {
        try withStore { s in
            let source = s.root.appendingPathComponent("test.png")
            Bitmap.writePNG(art().body,to:source)
            let link = s.root.appendingPathComponent("link.png")
            try FileManager.default.createSymbolicLink(atPath:link.path,withDestinationPath:"test.png")
            let p = try s.createPet(name:"A",style:.paper,assets:art(),algo:3,sourcePhoto:link)
            #expect(s.sourcePhotoURL(p.id).flatMap {Bitmap.loadCG($0)} != nil)
        }
    }
    @Test func updateDetectsWriteFailure() throws {
        try withStore { s in
            let p = try s.createPet(name:"A",style:.paper,assets:art(),algo:2,sourcePhoto:nil)
            let f = s.root.appendingPathComponent("pets/\(p.id)/body.png")
            try FileManager.default.removeItem(at:f)
            try FileManager.default.createDirectory(at:f,withIntermediateDirectories:false)
            #expect(throws:(any Error).self) { try s.updateAssets(p.id,assets:art(),algo:3) }
            #expect(s.profile(p.id)?.algo == 2)
        }
    }
    @Test func failedCreationRollsBack() throws {
        try withStore { s in
            let gone = s.root.appendingPathComponent("gone.png")
            #expect(throws:(any Error).self) { try s.createPet(name:"A",style:.paper,assets:art(),algo:3,sourcePhoto:gone) }
            let dirs = try FileManager.default.contentsOfDirectory(atPath:s.root.appendingPathComponent("pets").path)
            #expect(dirs.isEmpty)
        }
    }
    @Test func repeatedActiveIDs() throws {
        try withStore { s in
            let id = UUID()
            try s.saveSettings(AppSettings(autoHide:true,activePetIDs:[id,id]))
            #expect(s.loadSettings().activePetIDs == [id])
        }
    }
    @Test func crashCursorSurvivesRestart() throws {
        try withStore { s in
            let date = Date(timeIntervalSince1970: 1800000000.56)
            var prefs = AppSettings()
            prefs.seenCrashAt = date
            try s.saveSettings(prefs)
            let cursor = try #require(s.loadSettings().seenCrashAt)
            #expect(date <= cursor)
        }
    }
    @Test func migrationRetryIsIdempotent() throws {
        try withStore { s in
            Bitmap.writePNG(art().head,to:s.root.appendingPathComponent("head.png"))
            Bitmap.writePNG(art().body,to:s.root.appendingPathComponent("body.png"))
            let blocked = s.root.appendingPathComponent("legacy-backup")
            try Data("busy".utf8).write(to:blocked)
            #expect(throws:(any Error).self) { try s.migrateLegacyIfNeeded() }
            try FileManager.default.removeItem(at:blocked)
            _ = try s.migrateLegacyIfNeeded()
            #expect(s.listPets().count == 1)
        }
    }

    @Test func rejectUnsafeTestLocations() throws {
        try withStore { s in
            let support = s.root.appendingPathComponent("Application Support")
            let real = support.appendingPathComponent("Tufty")
            try FileManager.default.createDirectory(at: real, withIntermediateDirectories: true)
            let alias = s.root.appendingPathComponent("alias")
            try FileManager.default.createSymbolicLink(at: alias, withDestinationURL: real)
            for invalid in ["", "  ", real.path, support.path, alias.path, alias.appendingPathComponent("new").path] {
                #expect(throws: (any Error).self) { try PetStore.resolve(["DESKPET_DATA_DIR": invalid], support: support) }
            }
            #expect(throws: (any Error).self) { try PetStore.resolve(["DESKPET_SUPPORT_DIR": support.path], support: support) }
            let copy = s.root.appendingPathComponent("isolated")
            let location = try PetStore.resolve(["DESKPET_SUPPORT_DIR": copy.path], support: support)
            #expect(location.testing && location.root.path == copy.appendingPathComponent("Tufty").path)
            #expect(try !PetStore.resolve([:], support: support).testing)
        }
    }

    @Test func invalidSettingsRetainedAndRecovered() throws {
        try withStore { s in
            let prefs = AppSettings(petsHidden: true, themeID: "clay")
            try s.saveSettings(prefs)
            try s.saveSettings(AppSettings())
            let broken = Data("{".utf8)
            try broken.write(to: s.root.appendingPathComponent("settings.json"))
            #expect(s.loadSettings() == prefs)
            try s.saveSettings(prefs)
            let files = try FileManager.default.contentsOfDirectory(at: s.root, includingPropertiesForKeys: nil)
            let invalid = try #require(files.first { $0.lastPathComponent.hasPrefix("settings.invalid-") })
            #expect(try Data(contentsOf: invalid) == broken)
        }
    }

    @Test func rollbackIfEditsCannotBeWritten() throws {
        try withStore { s in
            let p = try s.createPet(name: "Test", style: .paper, assets: art(), algo: 1, sourcePhoto: nil)
            let dir = s.root.appendingPathComponent("pets/\(p.id)")
            let head = dir.appendingPathComponent("head.png")
            let before = try Data(contentsOf: head)
            try FileManager.default.createDirectory(at: dir.appendingPathComponent("edits.json"), withIntermediateDirectories: false)
            var edits = CutoutEdits()
            edits.headBox = CGRect(x: 0, y: 0, width: 0.5, height: 0.5)
            #expect(throws: (any Error).self) { try s.updateAssets(p.id, assets: art(), algo: 2, edits: edits) }
            #expect(try Data(contentsOf: head) == before)
            #expect(s.profile(p.id)?.algo == 1)
        }
    }
}
