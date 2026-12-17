import CoreGraphics
import Foundation
import Testing
import PetCore
@testable import PetRender

private func pose(_ mode: PetMode, _ age: Double = 1, talking: Bool = false,
                  hungry: Bool = false, food: Bool = false) -> RigState {
    RigState(mode: mode, t: 0.42, modeTime: age, facing: 1, walkPhase: 1.32, squash: 1,
             swing: 0.6, reveal: 1, talking: talking, hungry: hungry, awaitingFood: food)
}

@Test func dangoExpressionsFollowEvents() {
    let examples: [(RigState, DangoFace)] = [
        (pose(.idle), .smile), (pose(.happy, 0.9), .laugh), (pose(.sitting), .curious),
        (pose(.lying), .drowsy), (pose(.eating, 0.1), .chewing), (pose(.falling), .surprised),
        (pose(.sleeping, talking: true), .asleep), (pose(.happy, 0.2), .wink),
        (pose(.walking, hungry: true, food: true), .eager), (pose(.idle, hungry: true), .sad),
        (pose(.happy, 1.5), .proud), (pose(.idle, talking: true), .speaking)
    ]
    #expect(Set(examples.map { $0.1 }) == Set(DangoFace.allCases))
    for (state, expected) in examples {
        #expect(DangoExpression.pick(state, style: .hoodie) == expected)
    }
    #expect(DangoExpression.pick(pose(.dragging, 0.1), style: .cat) == .surprised)
    #expect(DangoExpression.pick(pose(.dragging, 1.1), style: .cat) == .sad)
}

@MainActor @Test func dangoFramesAreDistinctAndReuseTheirOutline() throws {
    var images = Set<Data>()
    let first = DangoSprites.head(.smile)
    for face in DangoFace.allCases {
        let sprite = DangoSprites.head(face)
        #expect(sprite.white.image === first.white.image)
        #expect(sprite.color.image === DangoSprites.head(face).color.image)
        let data = try #require(sprite.color.image.dataProvider?.data)
        images.insert(data as Data)
    }
    #expect(images.count == 12)
}

@MainActor @Test func dangoIsExplicitAndNeverInferredFromMissingFace() throws {
    let pixel = Bitmap.render(8,8) { _ in }
    var assets = PetAssets(head: pixel, body: pixel, shirt: PetDefaults.shirt,
                           skin: PetDefaults.skin, hasFace: false)
    for style in BodyCatalog.all {
        #expect(!(RigFactory.make(style.id, assets) is DangoRig))
    }
    assets.isDango = true
    var images = Set<Data>()
    for style in BodyCatalog.all {
        let rig = try #require(RigFactory.make(style.id, assets) as? DangoRig)
        let outfit = Outfit(hat: .cap, glasses: .round, neck: .bell)
        rig.setOutfit(outfit)
        rig.update(pose(.happy))
        #expect(rig.outfitShown == outfit)
        let data = try #require(Portrait.render(assets, style: style.id)?.dataProvider?.data)
        images.insert(data as Data)
    }
    #expect(images.count == 6)
}

@Test func dangoSettingsAreBackwardCompatible() throws {
    let decoder = JSONDecoder()
    for json in ["{}", #"{"defaultPetStyle":false}"#, #"{"defaultPetStyle":"future"}"#] {
        let settings = try decoder.decode(AppSettings.self, from: Data(json.utf8))
        #expect(settings.defaultPetStyle.template.id == .hoodie)
    }
    for template in BodyCatalog.all {
        var settings = AppSettings()
        settings.defaultPetStyle = template.id
        let saved = try JSONEncoder().encode(settings)
        let restored = try decoder.decode(AppSettings.self, from: saved)
        #expect(restored.defaultPetStyle == template.id)
    }
}
