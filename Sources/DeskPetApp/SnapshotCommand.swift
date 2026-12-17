import CoreGraphics
import Foundation
import PetCore
import PetStudio
import PetRender
import PetUI

/// 调试命令：Tufty --snapshot <输出目录> [--photo <照片路径> | --pet <桌宠名字或 id>]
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
        if assets.isDango {
            Bitmap.writePNG(SheetRenderer.dangoFaces(), to: dir.appendingPathComponent("faces.png"))
        } else {
            // 表情：3×3（行：睁 / 半闭 / 闭眼，列：闭 / 微张 / 张大嘴）
            if assets.face == nil { assets.face = FaceRig.frames(for: assets.head) }
            if assets.bodyFace == nil { assets.bodyFace = FaceRig.frames(for: assets.body) }
            print("表情：头 \(assets.face == nil ? "没有" : "有")，全身照 \(assets.bodyFace == nil ? "没有" : "有")")
            if let ff = assets.face {
                let w = assets.head.width, h = assets.head.height
                Bitmap.writePNG(Bitmap.render(w * 3, h * 3) { c in
                    c.setFillColor(CGColor(gray: 0.55, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: w * 3, height: h * 3))
                    for e in FaceFrames.Eyes.allCases {
                        for m in FaceFrames.Mouth.allCases {
                            c.draw(ff.image(e, m), in: CGRect(x: m.rawValue * w, y: (2 - e.rawValue) * h, width: w, height: h))
                        }
                    }
                }, to: dir.appendingPathComponent("faces.png"))
                print("表情：已写入 faces.png")
            } else {
                print("表情：头图上没找到眼睛和嘴")
            }
        }
        Bitmap.writePNG(SheetRenderer.outfitSheet(assets), to: dir.appendingPathComponent("outfits.png"))
        Bitmap.writePNG(SheetRenderer.propSheet(assets), to: dir.appendingPathComponent("props.png"))
        let out = dir.appendingPathComponent("sheet.png")
        Bitmap.writePNG(SheetRenderer.render(assets), to: out)
        Bitmap.writePNG(SheetRenderer.paletteSheet(assets), to: dir.appendingPathComponent("palettes.png"))
        Bitmap.writePNG(SheetRenderer.actionSheet(assets), to: dir.appendingPathComponent("actions.png"))
        print("已写入 \(out.path)")
    }

    /// 离屏渲染界面样板页。用数据目录里真实的桌宠（没有就用默认团子）
    static func uiSample(outDir: String) {
        let dir = URL(fileURLWithPath: outDir)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let store = PetStore(root: PetStore.defaultRoot())
        let active = store.loadSettings().activePetIDs
        var pets = store.listPets().map { p -> DPPetInfo in
            let s = (store.loadStats(p.id) ?? PetStats()).caughtUp(to: Date())
            return DPPetInfo(id: p.id, name: p.name, head: store.loadAssets(p)?.head, hunger: s.hunger,
                             affection: s.affection, status: active.contains(p.id) ? .onDesk : .stored)
        }
        pets.sort { ($0.status == .onDesk ? 0 : 1) < ($1.status == .onDesk ? 0 : 1) }
        if pets.isEmpty {
            pets = [DPPetInfo(name: "团子", head: Portrait.avatar(DefaultPet.make(), style: store.loadSettings().defaultPetStyle), hunger: 72, affection: 38, status: .onDesk)]
        }
        for dark in [false, true] {
            guard let img = DesignSampleWindow.render(pets: pets, dark: dark) else { print("渲染失败"); continue }
            let url = dir.appendingPathComponent(dark ? "ui-dark.png" : "ui-light.png")
            Bitmap.writePNG(img, to: url)
            print("已写入 \(url.path)")
        }
    }
}
