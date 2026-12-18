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

@Test func dangoWakesAndStandsWithoutSnapping() {
    var motion = DangoMotion()
    #expect(motion.sample(pose(.sleeping)).sleep == 1)
    #expect(motion.sample(pose(.idle, 0)).sleep == 1)
    let half = motion.sample(pose(.idle, 0.11))
    #expect(abs(half.sleep - 0.5) < 0.001)
    #expect(motion.sample(pose(.walking, 0)).sleep == half.sleep)
    #expect(motion.sample(pose(.walking, 0.22)).sleep == 0)
    #expect(motion.sample(pose(.lying)).rest == 1)
    #expect(motion.sample(pose(.idle, 0.11)).rest == 0.5)
    #expect(motion.sample(pose(.dragging, 0)).rest == 0)
}

@Test func dangoAttentionYieldsToInteraction() {
    #expect(DangoMotion.attention(pose(.idle, 2.4)) > 0.99)
    #expect(DangoMotion.attention(pose(.idle, 1)) == 0)
    #expect(DangoMotion.attention(pose(.idle, 2.4, talking: true)) == 0)
    #expect(DangoMotion.attention(pose(.idle, 2.4, hungry: true)) == 0)
    #expect(DangoMotion.attention(pose(.walking, 2.4)) == 0)
}

@MainActor @Test func dangoAvatarsRespectStyleAndLeavePhotosAlone() throws {
    let photo = Bitmap.render(8,8) { _ in }
    var a = PetAssets(head: photo, body: photo, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: false)
    #expect(Portrait.avatar(a, style: .cat) === photo)
    a.isDango = true
    var pixels = Set<Data>()
    for item in BodyCatalog.all {
        let image = Portrait.avatar(a, style: item.id)
        #expect(image === Portrait.avatar(a, style: item.id))
        #expect(image.width == image.height)
        pixels.insert(try #require(image.dataProvider?.data) as Data)
    }
    #expect(pixels.count == 6)
}

@Test func gesturesHaveIndependentClocksAndYield() {
    var state = pose(.idle, 2.4)
    state.t = 2.4
    #expect(state.quietGesture.turn == 1)
    state.blinkSeed = 6.8
    #expect(state.quietGesture.lift > 0.99)
    state.blinkSeed = 15.1
    #expect(state.quietGesture.turn == -1)
    state.look.x = 1
    #expect(state.quietGesture.turn == 0)
    state.look.x = 0
    state.holding = .book
    #expect(state.quietGesture.turn == 0)
}

@Test func interruptedPoseContinuesFromVisibleFrame() {
    for hz in [30, 60, 120] {
        var blend = PoseBlend<CGFloat>()
        func sample(_ mode: PetMode, _ time: Double, _ value: CGFloat) -> CGFloat {
            blend.sample(pose(mode, time), value) { old, k in old + (value - old) * k }
        }
        #expect(sample(.sitting, 1, -16) == -16)
        #expect(sample(.idle, 0, 0) == -16)
        var mid: CGFloat = 0
        for i in 1...(hz / 10) { mid = sample(.idle, Double(i) / Double(hz), 0) }
        #expect(mid > -16 && mid < 0)
        #expect(sample(.walking, 0, 1) == mid)
        #expect(sample(.walking, 0.16, 1) == 1)
        #expect(sample(.sleeping, 0, -4) == 1)
        #expect(sample(.dragging, 0, 12) == 12)
        #expect(sample(.idle, 0, 0) == 0)
    }
}
