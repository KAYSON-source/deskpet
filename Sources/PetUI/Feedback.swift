import SwiftUI

/// 只改变绘制，命中区域和周围控件的位置保持不变。
struct DPFeedbackState: Equatable {
    let highlighted: Bool
    let pressed: Bool
    let focused: Bool
    let scale: CGFloat
    let lift: CGFloat

    init(enabled: Bool, hover: Bool, pressed: Bool, focused: Bool, reduceMotion: Bool, lift: CGFloat) {
        highlighted = enabled && hover && !pressed
        self.pressed = enabled && pressed
        self.focused = enabled && focused
        self.lift = highlighted && !reduceMotion ? lift : 0
        scale = self.pressed && !reduceMotion ? 0.97 : 1
    }
}

struct DPFeedbackSurface: ViewModifier {
    let state: DPFeedbackState
    let radius: CGFloat
    let tint: Color
    @Environment(\.colorSchemeContrast) private var contrast

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        let active = state.highlighted || state.pressed
        content
            .overlay {
                shape.fill(tint.opacity(state.pressed ? 0.21 : state.highlighted ? 0.105 : 0))
                    .overlay {
                        shape.strokeBorder(tint.opacity(state.focused ? 1 : active ? (contrast == .increased ? 0.95 : 0.65) : 0),
                                           lineWidth: state.focused || contrast == .increased ? 2 : 1.2)
                    }
                    .allowsHitTesting(false)
            }
            .scaleEffect(state.scale)
            .offset(y: -state.lift)
    }
}

private struct DPFeedback: ViewModifier {
    let radius: CGFloat
    let lift: CGFloat
    let pressed: Bool
    let tint: Color?
    @ViewState private var inside = false
    @Environment(\.isEnabled) private var enabled
    @Environment(\.isFocused) private var focused
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.colorScheme) private var scheme

    func body(content: Content) -> some View {
        let state = DPFeedbackState(enabled: enabled, hover: inside, pressed: pressed,
                                    focused: focused, reduceMotion: reduceMotion, lift: lift)
        content
            .modifier(DPFeedbackSurface(state: state, radius: radius, tint: tint ?? StickerPalette.key.color(scheme)))
            .animation(reduceMotion || !enabled ? nil : .easeOut(duration: pressed ? 0.055 : 0.10), value: state)
            .contentShape(RoundedRectangle(cornerRadius: radius, style: .continuous))
            .onHover { inside = $0 }
            .onDisappear { inside = false }
    }
}

extension View {
    func dpFeedback(radius: CGFloat = 9, lift: CGFloat = 0, pressed: Bool = false, tint: Color? = nil) -> some View {
        modifier(DPFeedback(radius: radius, lift: lift, pressed: pressed, tint: tint))
    }
}

package struct DPPressStyle: ButtonStyle {
    let radius: CGFloat
    let lift: CGFloat
    let tint: Color?

    package init(radius: CGFloat = 10, lift: CGFloat = 1, tint: Color? = nil) {
        self.tint = tint
        self.radius = radius
        self.lift = lift
    }
    package func makeBody(configuration: Configuration) -> some View {
        configuration.label.dpFeedback(radius: radius, lift: lift, pressed: configuration.isPressed, tint: tint)
    }
}
