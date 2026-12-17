import SwiftUI
import Testing
@testable import PetUI

struct FeedbackTests {
    private func state(enabled: Bool = true, hover: Bool = true, pressed: Bool = false,
                       focused: Bool = false, reduce: Bool = false) -> DPFeedbackState {
        DPFeedbackState(enabled: enabled, hover: hover, pressed: pressed, focused: focused,
                        reduceMotion: reduce, lift: 2)
    }

    @Test func interactionPriority() {
        #expect(state().lift == 2)
        #expect(state(enabled: false, pressed: true, focused: true) == state(hover: false))
        let down = state(pressed: true, focused: true)
        #expect(down.pressed && down.focused && !down.highlighted)
        #expect(down.scale < 1 && down.lift == 0)
        #expect(state(hover: false, focused: true).focused)
    }

    @Test func reducedMotionKeepsVisualCues() {
        let over = state(reduce: true)
        let down = state(pressed: true, reduce: true)
        #expect(over.highlighted && over.lift == 0)
        #expect(down.pressed && down.scale == 1)
    }

    @MainActor @Test func drawsDistinctStatesWithoutResizing() throws {
        for scheme in [ColorScheme.light, .dark] {
            let states = [state(hover: false), state(reduce: true), state(pressed: true, reduce: true),
                          state(hover: false, focused: true)]
            var frames = Set<Data>()
            for value in states {
                let tile = Color.gray.frame(width: 75, height: 75)
                    .modifier(DPFeedbackSurface(state: value, radius: 18, tint: StickerPalette.key.color(scheme)))
                    .environment(\.colorScheme, scheme)
                let image = try #require(ImageRenderer(content: tile).cgImage)
                #expect(image.width == 75 && image.height == 75)
                let pixels = try #require(image.dataProvider?.data)
                frames.insert(pixels as Data)
            }
            #expect(frames.count == states.count)
        }
    }
}
