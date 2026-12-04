import Foundation
import PetCore
import PetStudio
import PetRender

/// 调试命令：DeskPet --snapshot <输出目录> [--photo <照片路径> | --pet <桌宠名字或 id>]
@MainActor enum SnapshotCommand {
    static func run(outDir: String, photo: String?, pet: String? = nil) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        var assets = DefaultPet.make()
        if let pet {
            let store = PetStore(root: PetStore.defaultRoot())
            guard let p = store.listPets().first(where: { $0.name == pet || $0.id.uuidString == pet }),
                  let a = store.loadAssets(p) else {
                print("找不到桌宠「\(pet)」"); return
            }
            assets = a
        } else if let photo {
            do {
                assets = try Matting.process(url: URL(fileURLWithPath: photo))
                print("抠图成功，检测到人脸: \(assets.hasFace)")
            } catch {
                print("抠图失败: \(error.localizedDescription)")
            }
            Bitmap.writePNG(assets.head, to: dir.appendingPathComponent("head.png"))
            Bitmap.writePNG(assets.body, to: dir.appendingPathComponent("body.png"))
        }
        let out = dir.appendingPathComponent("sheet.png")
        Bitmap.writePNG(SheetRenderer.render(assets), to: out)
        Bitmap.writePNG(SheetRenderer.paletteSheet(assets), to: dir.appendingPathComponent("palettes.png"))
        print("已写入 \(out.path)")
    }
}
