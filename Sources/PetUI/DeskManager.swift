import SwiftUI
import PetCore

package enum RecallTarget: Equatable {
    case current, display(CGDirectDisplayID), pointer

    // AppKit 全局坐标，显示器可能在原点左边或下方。拔屏时优先回到发起操作的屏幕。
    package func point(in displays: [(id: CGDirectDisplayID, frame: CGRect, work: CGRect)],
                       source: CGDirectDisplayID?, pointer: CGPoint, scale: CGFloat) -> CGPoint? {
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
        let desired = self == .pointer ? CGPoint(x: pointer.x + side, y: pointer.y - 20)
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

struct DeskManager: View {
    @ObservedObject var model: DPMenuModel
    let checked: Set<UUID>

    private func row(_ pet: DPPetInfo) -> some View {
        let on = checked.contains(pet.id)
        let open = Tr.s("panel.manage.open", ["名字": pet.name])
        return HStack(spacing: 4) {
            Button { model.mark(pet.id, visible: !on) } label: {
                HStack(spacing: 10) {
                    StickerAvatar(pet: pet, size: 34)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(pet.name).font(DP.text(14, .semibold)).lineLimit(1)
                        Text(pet.panelLocation ?? pet.moodLine).font(DP.caption)
                            .foregroundStyle(StickerPalette.muted).lineLimit(1)
                    }
                    Spacer(minLength: 4)
                    Image(systemName: on ? "checkmark.square.fill" : "square")
                        .font(.system(size: 18)).foregroundStyle(on ? StickerPalette.key : StickerPalette.muted)
                        .accessibilityHidden(true)
                }.padding(.horizontal, 10).frame(height: 51).contentShape(Rectangle())
            }
            .buttonStyle(DPPressStyle(radius: 13, lift: 0))
            .accessibilityAddTraits(on ? .isSelected : [])
            .accessibilityValue(on ? Tr.s("ui.showHide.show") : Tr.s("ui.showHide.hide"))
            if checked == model.visibleIDs {
                Button {
                    model.select(pet.id)
                    model.draft = nil
                } label: {
                    Image(systemName: "chevron.right").frame(width: 30, height: 38)
                        .foregroundStyle(StickerPalette.muted).contentShape(Rectangle())
                }.buttonStyle(DPPressStyle(radius: 10)).help(open).accessibilityLabel(open)
            } else {
                Color.clear.frame(width: 30, height: 38).accessibilityHidden(true)
            }
        }
        .background(StickerPalette.soft.opacity(on ? 1 : 0.5), in: RoundedRectangle(cornerRadius: 13))
    }

    var body: some View {
        VStack(spacing: 14) {
            HStack {
                Text(Tr.s("panel.manage.title")).font(DP.titleFont(18, .bold))
                Spacer()
                Text("\(checked.count) / \(model.pets.count)").monospacedDigit()
                    .foregroundStyle(StickerPalette.muted)
            }
            HStack {
                Button(Tr.s("panel.manage.all")) { model.draft = Set(model.pets.map(\.id)) }
                Spacer()
                Button(Tr.s("panel.visibility.pause")) { model.draft = [] }
            }.buttonStyle(DPPressStyle(radius: 8)).foregroundStyle(StickerPalette.key)
            ScrollView {
                VStack(spacing: 4) {
                    ForEach(model.pets) { pet in
                        row(pet)
                    }
                }
            }.frame(height: CGFloat(min(5, model.pets.count)) * 55)
            Text(checked.isEmpty ? Tr.s("panel.manage.empty") : Tr.s("panel.manage.hint"))
                .font(DP.caption).foregroundStyle(StickerPalette.muted)
                .fixedSize(horizontal: false, vertical: true)
            HStack {
                Button(Tr.s("panel.manage.cancel")) { model.draft = nil }.dpButton(.secondary)
                Button(Tr.s("panel.manage.done")) { model.applyDraft() }.dpButton(.primary)
            }
        }.font(DP.text(13, .medium))
    }
}

struct DeskUndoBar: View {
    let undo: () -> Void

    var body: some View {
        HStack {
            Text(Tr.s("panel.manage.changed")).font(DP.caption)
            Spacer()
            Button(action: undo) {
                Label(Tr.s("panel.manage.undo"), systemImage: "arrow.uturn.backward")
                    .font(DP.text(13, .semibold)).foregroundStyle(StickerPalette.key)
                    .padding(.horizontal, 8).frame(minHeight: 32)
            }.buttonStyle(DPPressStyle(radius: 9))
        }.padding(.leading, 12).padding(.trailing, 4)
         .background(StickerPalette.soft, in: RoundedRectangle(cornerRadius: 12))
    }
}
