import CoreGraphics
import QuartzCore
import Testing
import PetCore
@testable import PetRender

/// 合成的头：200×240 的图上一个半径 80 的实心圆（圆心 100,110；最上面 y = 30），眼睛在 y = 110
private let headR: CGFloat = 80
private func head() -> CGImage {
    Bitmap.render(200, 240) { c in
        c.setFillColor(CGColor(srgbRed: 0.9, green: 0.75, blue: 0.6, alpha: 1))
        // Bitmap 的坐标原点在左下：图像坐标 y=110 → 240-110
        c.fillEllipse(in: CGRect(x: 100 - headR, y: 240 - 110 - headR, width: headR * 2, height: headR * 2))
    }
}
private let level = FaceAnchors(leftEye: CGPoint(x: 70, y: 110), rightEye: CGPoint(x: 130, y: 110),
                                chin: CGPoint(x: 100, y: 188), faceWidth: 150)

/// 眼镜正好在两眼中间，宽度跟着眼距；脖子上的在下巴下面
@Test func accessoryFitFollowsFace() {
    let f = AccessoryFit.fit(head(), anchors: level, hat: .beanie, neckScale: 0.8)
    #expect(f.glasses?.at == level.eyeCenter)
    #expect(f.glasses?.width == 60)
    #expect(f.neck.at.y >= 188 && f.neck.at.y < 195)
    #expect(abs(f.neck.width - 120) < 1e-9)
    #expect(f.hat.angle == 0)
}

/// 帽檐：在头顶和眼睛之间，宽度等于那一行头的宽度；毛线帽比派对帽戴得低
@Test func hatSitsOnHead() {
    let img = head()
    let beanie = AccessoryFit.fit(img, anchors: level, hat: .beanie, neckScale: 1).hat
    let party = AccessoryFit.fit(img, anchors: level, hat: .party, neckScale: 1).hat
    #expect(beanie.at.y > 30 && beanie.at.y < 110)
    #expect(party.at.y > 29 && party.at.y < beanie.at.y)
    #expect(abs(beanie.at.x - 100) < 2)
    let dy = 110 - beanie.at.y
    let chord = 2 * (headR * headR - dy * dy).squareRoot()
    #expect(abs(beanie.width - chord) < 4, "帽檐 \(beanie.width)，那一行头宽 \(chord)")
}

/// 没找到眼睛：不戴眼镜，帽子和脖子上的照样找得到地方
@Test func accessoryFitWithoutFace() {
    let f = AccessoryFit.fit(head(), anchors: nil, hat: .cap, neckScale: 1)
    #expect(f.glasses == nil)
    #expect(abs(f.hat.at.x - 100) < 3)
    #expect(f.hat.at.y > 30 && f.hat.at.y < 110)
    #expect(f.neck.at.y > 180)
}

/// 头歪了：眼镜、帽子、围巾跟着一起歪
@Test func accessoriesTiltWithHead() {
    let tilted = FaceAnchors(leftEye: CGPoint(x: 70, y: 100), rightEye: CGPoint(x: 130, y: 120),
                             chin: CGPoint(x: 95, y: 188), faceWidth: 150)
    let f = AccessoryFit.fit(head(), anchors: tilted, hat: .crown, neckScale: 1)
    #expect(f.glasses!.angle > 0.3)
    #expect(f.hat.angle == f.glasses!.angle && f.neck.angle == f.glasses!.angle)
}

/// 每一款都画得出来，大小跟着要求的宽度走
@Test func accessoryArtScales() {
    for k in HatKind.allCases {
        let s = AccessoryArt.hat(k, width: 100), b = AccessoryArt.hat(k, width: 200)
        #expect(s.rect.width > 60 && s.rect.width < 160, "\(k) 宽 \(s.rect.width)")
        #expect(abs(b.rect.width / s.rect.width - 2) < 0.15, "\(k)")
    }
    for k in GlassesKind.allCases {
        let s = AccessoryArt.glasses(k, eyeDistance: 60)
        #expect(s.rect.width > 90 && s.rect.width < 150, "\(k) 宽 \(s.rect.width)")
    }
    for k in NeckKind.allCases {
        let s = AccessoryArt.neck(k, width: 100)
        #expect(s.rect.width > 30 && s.rect.width < 140, "\(k) 宽 \(s.rect.width)")
    }
}

private func assets(anchors: FaceAnchors?) -> PetAssets {
    let img = head()
    let face = FaceFrames(images: Array(repeating: img, count: 9), anchors: anchors)
    return PetAssets(head: img, body: img, shirt: RGB(r: 0.3, g: 0.4, b: 0.8), skin: RGB(r: 1, g: 0.85, b: 0.75),
                     hasFace: anchors != nil, face: face, bodyFace: face)
}

/// 每种造型都戴得上；找不到眼睛的只是不戴眼镜；摘掉就都不画
@MainActor @Test func everyStyleWearsOutfit() {
    let o = Outfit(hat: .beanie, glasses: .heart, neck: .bowtie)
    for st in BodyCatalog.all.map(\.id) {
        let rig = RigFactory.make(st, assets(anchors: level))
        rig.setOutfit(o)
        #expect(rig.outfitShown == o, "\(st)")
        rig.setOutfit(Outfit())
        #expect(rig.outfitShown.isEmpty, "\(st)")
        let blind = RigFactory.make(st, assets(anchors: nil))
        blind.setOutfit(o)
        #expect(blind.outfitShown == Outfit(hat: .beanie, neck: .bowtie), "\(st)")
    }
}

/// 详情页的全身照也戴着
@MainActor @Test func portraitWearsOutfit() {
    let a = assets(anchors: level)
    let bare = Portrait.render(a, style: .paper, scale: 1)!
    let dressed = Portrait.render(a, style: .paper, outfit: Outfit(hat: .party), scale: 1)!
    #expect(dressed.height > bare.height)     // 派对帽从头顶冒出来
}

@MainActor @Test func photoEarsFollowHeadAndYieldToHats() throws {
    let img = head()
    let assets = PetAssets(head: img, body: img, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)
    let rig = RigFactory.make(.cat, assets)
    let ears = try #require(rig.root.sublayers?.first { $0.name == "photo.cat.ears" })
    let face = try #require(rig.root.sublayers?.last)
    rig.update(RigState(mode: .walking, t: 1, modeTime: 1, facing: 1, walkPhase: 2, squash: 1, swing: 0.4))
    #expect(ears !== face && ears.position == face.position && ears.bounds == face.bounds)
    #expect(CATransform3DEqualToTransform(ears.transform, face.transform))
    rig.setOutfit(Outfit(hat: .cap))
    #expect(ears.isHidden)
    rig.setOutfit(Outfit())
    #expect(!ears.isHidden)
}
