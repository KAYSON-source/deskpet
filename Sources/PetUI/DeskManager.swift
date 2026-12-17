import SwiftUI
import PetCore

package enum RecallTarget: Equatable {
    case current, display(CGDirectDisplayID), pointer

    // AppKit 全局坐标，显示器可能在原点左边或下方。拔屏时优先回到发起操作的屏幕。
    package func point(in displays: [(id: CGDirectDisplayID, frame: CGRect, work: CGRect)],
                       source: CGDirectDisplayID?, pointer: CGPoint, scale: CGFloat) -> CGPoint? {
        let displays = displays.filter { !$0.work.isEmpty }
        let current = displays.first { $0.id == source }
        let mouse = displays.first { $0.frame.contains(pointer) }
        let requested: (id: CGDirectDisplayID, frame: CGRect, work: CGRect)?
        switch self {
        case .current: requested = current
        case .pointer: requested = mouse
        case .display(let id): requested = displays.first { $0.id == id }
        }
        guard let area = (requested ?? current ?? mouse ?? displays.first)?.work, !area.isEmpty else { return nil }
        let side = min(area.width / 2, 90 * scale)
        let top = min(area.height / 2, 220 * scale)
        let desired = self == .pointer && mouse != nil ? CGPoint(x: pointer.x + side, y: pointer.y - 20)
                                      : CGPoint(x: area.midX, y: area.maxY - max(220, top))
        return CGPoint(x: min(area.maxX - side, max(area.minX + side, desired.x)),
                       y: min(area.maxY - top, max(area.minY + 12, desired.y)))
    }
}

extension NSScreen {
    package var tuftyDisplayID: CGDirectDisplayID? {
        (deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value
    }
}

struct RecallOptions: View {
    let recall: (RecallTarget) -> Void
    var body: some View {
        Button(Tr.s("panel.recall.here")) { recall(.current) }
        Button(Tr.s("panel.recall.pointer")) { recall(.pointer) }
        Divider()
        ForEach(Array(NSScreen.screens.enumerated()), id: \.offset) { index, screen in
            if let id = screen.tuftyDisplayID {
                Button("\(index + 1) · \(screen.localizedName)") { recall(.display(id)) }
            }
        }
    }
}

enum DeskChange {
    case show, store, hide

    static func preview(onDesk: Bool, concealed: Bool, selected: Bool, empty: Bool) -> Self? {
        if selected { return concealed || !onDesk ? .show : nil }
        guard onDesk else { return nil }
        if empty { return concealed ? nil : .hide }
        return .store
    }

    var title: String {
        switch self {
        case .show: Tr.s("panel.manage.willShow")
        case .store: Tr.s("panel.manage.willStore")
        case .hide: Tr.s("panel.manage.willHide")
        }
    }
}

struct DeskManager: View {
    @ObservedObject var model: DPMenuModel
    let checked: Set<UUID>

    private func row(_ pet: DPPetInfo) -> some View {
        let on = checked.contains(pet.id)
        let pending = DeskChange.preview(onDesk: pet.status != .stored, concealed: model.concealed,
                                         selected: on, empty: checked.isEmpty)
        let open = Tr.s("panel.manage.open", ["名字": pet.name])
        return HStack(spacing: 4) {
            Button { model.mark(pet.id, visible: !on) } label: {
                HStack(spacing: 10) {
                    StickerAvatar(pet: pet, size: 36)
                        .overlay { Circle().strokeBorder(.white.opacity(0.8), lineWidth: 1.5) }
                        .shadow(color: .black.opacity(0.06), radius: 2, y: 1)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(pet.name).font(DP.text(14, .semibold)).lineLimit(1)
                        Text(pending?.title ?? pet.panelLocation ?? pet.moodLine).font(DP.caption)
                            .foregroundStyle(pending != nil ? StickerPalette.key : StickerPalette.muted).lineLimit(1)
                    }
                    Spacer(minLength: 4)
                    Image(systemName: on ? "checkmark.circle.fill" : "circle")
                        .font(.system(size: 18)).foregroundStyle(on ? StickerPalette.key : StickerPalette.muted)
                        .accessibilityHidden(true)
                }.padding(.horizontal, 10).frame(height: 51).contentShape(Rectangle())
            }
            .buttonStyle(DPPressStyle(radius: 13, lift: 0))
            .accessibilityAddTraits(on ? .isSelected : [])
            .accessibilityValue(on ? Tr.s("ui.showHide.show") : Tr.s("ui.showHide.hide"))
            Button {
                model.select(pet.id)
                model.draft = nil
            } label: {
                Image(systemName: "chevron.right").font(.system(size: 11, weight: .bold))
                    .frame(width: 28, height: 38).foregroundStyle(StickerPalette.muted)
                    .contentShape(Rectangle())
            }.buttonStyle(DPPressStyle(radius: 10))
             .disabled(checked != model.visibleIDs)
             .opacity(checked == model.visibleIDs ? 1 : 0.28)
             .help(open).accessibilityLabel(open)
        }
        .background((on ? StickerPalette.soft : DP.surface).opacity(on ? 1 : 0.64), in: RoundedRectangle(cornerRadius: 15))
        .overlay {
            RoundedRectangle(cornerRadius: 15)
                .strokeBorder(StickerPalette.key.opacity(on ? 0.48 : 0.08), lineWidth: on ? 1.2 : 0.7)
                .allowsHitTesting(false)
        }
    }

    var body: some View {
        VStack(spacing: 12) {
            HStack(spacing: 9) {
                Image(systemName: "pawprint.fill").font(.system(size: 17)).rotationEffect(.degrees(-12))
                    .foregroundStyle(DPColor(0x97541F, 0xFFD49F))
                    .frame(width: 34, height: 34)
                    .background(DPColor(0xFFEDCF, 0x503C29), in: Circle())
                    .overlay { Circle().strokeBorder(.white.opacity(0.55), lineWidth: 1) }
                    .accessibilityHidden(true)
                Text(Tr.s("panel.manage.title")).font(DP.titleFont(18, .bold))
                Spacer()
                Text("\(checked.count) / \(model.pets.count)").monospacedDigit()
                    .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                    .padding(.horizontal, 11).frame(height: 27)
                    .background(StickerPalette.soft, in: Capsule())
            }
            HStack {
                Button { model.draft = Set(model.pets.map(\.id)) } label: {
                    Label(Tr.s("panel.manage.all"), systemImage: "checkmark.circle")
                        .padding(.horizontal, 4).frame(minHeight: 28)
                }
                Spacer()
                Button { model.draft = [] } label: {
                    Label(Tr.s("panel.visibility.pause"), systemImage: "eye.slash")
                        .foregroundStyle(StickerPalette.muted).padding(.horizontal, 4).frame(minHeight: 28)
                }
            }.buttonStyle(DPPressStyle(radius: 8)).foregroundStyle(StickerPalette.key)
            ScrollView {
                VStack(spacing: 7) {
                    ForEach(model.pets) { pet in
                        row(pet)
                    }
                }
            }.frame(height: CGFloat(min(5, model.pets.count)) * 58)
            Text(checked.isEmpty ? Tr.s("panel.manage.empty") : Tr.s("panel.manage.hint"))
                .font(DP.caption).foregroundStyle(StickerPalette.muted)
                .fixedSize(horizontal: false, vertical: true)
            HStack {
                Button { model.draft = nil } label: {
                    Text(Tr.s("panel.manage.cancel")).frame(maxWidth: .infinity, minHeight: 38)
                        .background(DP.surface.opacity(0.82), in: Capsule())
                }.buttonStyle(DPPressStyle(radius: 20))
                Button { model.applyDraft() } label: {
                    Label(Tr.s("panel.manage.done"), systemImage: "checkmark")
                        .font(DP.text(14, .semibold)).foregroundStyle(DPColor(0xFFFFFF, 0x162F50))
                        .frame(maxWidth: .infinity, minHeight: 38)
                        .background(StickerPalette.key, in: Capsule())
                }.buttonStyle(DPPressStyle(radius: 20))
            }
        }.font(DP.text(13, .medium))
    }
}

struct DeskUndoBar: View {
    let undo: () -> Void

    var body: some View {
        HStack {
            Image(systemName: "checkmark.circle.fill")
                .foregroundStyle(DPColor(0x327255, 0xA1E4BF)).accessibilityHidden(true)
            Text(Tr.s("panel.manage.changed")).font(DP.text(13, .medium))
            Spacer()
            Button(action: undo) {
                Label(Tr.s("panel.manage.undo"), systemImage: "arrow.uturn.backward")
                    .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                    .padding(.horizontal, 12).frame(minHeight: 30)
                    .background(DP.surface, in: Capsule())
            }.buttonStyle(DPPressStyle(radius: 15))
        }.padding(.leading, 13).padding(.trailing, 5).padding(.vertical, 5)
         .background(DPColor(0xDFF3EA, 0x21463F), in: RoundedRectangle(cornerRadius: 17))
    }
}

/// 两角的淡色留在玻璃内侧，降低透明度或增强对比度时保留纯色底。
struct PanelWash: View {
    @Environment(\.colorScheme) private var scheme
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.accessibilityReduceTransparency) private var reduce

    var body: some View {
        if StickerPalette.mist && !reduce && contrast != .increased {
            ZStack {
                RadialGradient(colors: [Color(red: 0.57, green: 0.80, blue: 1).opacity(scheme == .dark ? 0.14 : 0.35), .clear],
                               center: .bottomLeading, startRadius: 0, endRadius: 250)
                RadialGradient(colors: [Color(red: 1, green: 0.81, blue: 0.41).opacity(scheme == .dark ? 0.10 : 0.24), .clear],
                               center: UnitPoint(x: 1.1, y: 0.23), startRadius: 0, endRadius: 175)
            }.clipShape(RoundedRectangle(cornerRadius: 25, style: .continuous)).allowsHitTesting(false)
        }
    }
}
