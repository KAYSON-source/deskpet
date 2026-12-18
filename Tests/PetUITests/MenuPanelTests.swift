import Foundation
import Testing
@testable import PetUI

private func pet(_ name: String, _ s: DPPetStatus, id: UUID = UUID()) -> DPPetInfo {
    DPPetInfo(id: id, name: name, head: nil, hunger: 50, affection: 10, status: s)
}

/// 打开面板时默认选桌面上的第一只；刷新后继续选着同一只；选中的被删了就换回桌面上的第一只
@MainActor @Test func panelKeepsSelectionAcrossRefreshes() {
    let a = pet("收起的", .stored), b = pet("桌面上的", .onDesk), c = pet("睡着的", .sleeping)
    let m = DPMenuModel()
    m.update(pets: [a, b, c], concealed: false)
    #expect(m.selectedID == b.id)                     // 不选收起来的那只

    m.select(c.id)
    m.update(pets: [a, b, c], concealed: false)
    #expect(m.selectedID == c.id)

    m.update(pets: [a, b], concealed: false)           // c 被删掉了
    #expect(m.selectedID == b.id)

    m.select(UUID())                                   // 不存在的：不理
    #expect(m.selectedID == b.id)

    m.update(pets: [], concealed: false)
    #expect(m.selectedID == nil && m.selected == nil)
}

/// 选中的这只下面显示什么：藏起来了 → 显示桌宠；收起来了 → 放到桌面上；在桌面上 → 四个按钮（睡着的显示「叫醒」）
@Test func panelBodyDependsOnStatus() {
    #expect(DPMenuModel.body(for: pet("a", .onDesk), concealed: false) == .actions(sleeping: false))
    #expect(DPMenuModel.body(for: pet("a", .docked), concealed: false) == .actions(sleeping: false))
    #expect(DPMenuModel.body(for: pet("a", .sleeping), concealed: false) == .actions(sleeping: true))
    #expect(DPMenuModel.body(for: pet("a", .stored), concealed: false) == .stored)
    #expect(DPMenuModel.body(for: pet("a", .hidden), concealed: true) == .concealed)
    // 藏着的时候选了一只收起来的：还是可以放到桌面上（会顺便把大家叫出来）
    #expect(DPMenuModel.body(for: pet("a", .stored), concealed: true) == .stored)
    #expect(DPMenuModel.body(for: nil, concealed: false) == .concealed)
}

/// 「全部隐藏」还是「隐藏」、能不能收起：看桌面上有几只（藏着的也算在桌面上）
@MainActor @Test func panelCountsPetsOnDesk() {
    let m = DPMenuModel()
    m.update(pets: [pet("a", .onDesk), pet("b", .docked), pet("c", .stored)], concealed: false)
    #expect(m.onDeskCount == 2)
    m.update(pets: [pet("a", .hidden), pet("b", .hidden), pet("c", .stored)], concealed: true)
    #expect(m.onDeskCount == 2)
    #expect(m.selected?.name == "a")
}

@Test func statusLabels() {
    #expect(DPPetStatus.docked.isOnDesk && DPPetStatus.sleeping.isOnDesk)
    #expect(!DPPetStatus.stored.isOnDesk && !DPPetStatus.hidden.isOnDesk)
    #expect(pet("a", .docked).moodLine == "在屏幕边上偷看你")
}

// MARK: - 鼠标跟班

@MainActor @Test func panelKnowsTheFollower() {
    let m = DPMenuModel()
    m.update(pets: [pet("a", .onDesk), pet("b", .stored)], concealed: false)
    #expect(m.followerName == nil)
    m.update(pets: [pet("a", .onDesk), pet("跟班", .following), pet("b", .stored)], concealed: false)
    #expect(m.followerName == "跟班")
    #expect(m.onDeskCount == 2)                       // 当跟班的也算在桌面上（收起最后一只的规则照旧）
    #expect(DPMenuModel.body(for: pet("跟班", .following), concealed: false) == .actions(sleeping: false))
    #expect(DPPetStatus.following.isOnDesk)
    #expect(pet("跟班", .following).moodLine == "跟着你的鼠标跑")
}

@Test func panelGlassRespectsAccessibilitySettings() {
    for mode in [DPGlassMode.automatic, .frosted, .flat] {
        #expect(mode.resolved(reduceTransparency: false, increasedContrast: false) == mode)
        #expect(mode.resolved(reduceTransparency: true, increasedContrast: false) == .flat)
        #expect(mode.resolved(reduceTransparency: false, increasedContrast: true) == .flat)
        #expect(mode.resolved(reduceTransparency: true, increasedContrast: true) == .flat)
    }
}

@MainActor @Test func panelActionsAdaptToMeasuredLabels() {
    let width = DPMenuPanel.width - 2 * DPMenuPanel.inset
    let short = ["Feed", "Nap", "Recall", "Save"]
    #expect(StickerActions.columnCount(labels: short, width: width) == 4)
    #expect(StickerActions.columnCount(labels: short, width: 100) == 2)
    let long = ["Feed", "Nap", "Recall", "Replace with a friend"]
    #expect(StickerActions.columnCount(labels: long, width: width) == 2)
}

@MainActor @Test func overflowKeepsSelectedPetVisible() {
    let m = DPMenuModel()
    let pets = (1...6).map { pet(String($0), .onDesk) }
    m.update(pets: pets, concealed: false)
    #expect(m.visiblePets.map(\.id) == pets.prefix(3).map(\.id))
    #expect(m.morePets.count == 3)
    m.select(pets[5].id)
    #expect(m.visiblePets.last?.id == pets[5].id)
    #expect(Set((m.visiblePets + m.morePets).map(\.id)) == Set(pets.map(\.id)))
    m.update(pets: Array(pets.prefix(4)), concealed: false)
    #expect(m.visiblePets.count == 4 && m.morePets.isEmpty)
}

@Test func menuPositionMatchesScreenAndMotion() {
    #expect(DPMenuModel.position(fraction: 0.85, primary: true, walking: true) == "在主屏右侧散步")
    #expect(DPMenuModel.position(fraction: 0.5, primary: true, walking: false) == "在主屏中间")
    #expect(DPMenuModel.position(fraction: 0.15, primary: false, walking: false) == "在副屏左侧")
}

@MainActor @Test func panelPreservesAvatarPositionsWhileOpen() {
    let a = pet("A", .onDesk), b = pet("B", .onDesk), c = pet("C", .stored)
    let m = DPMenuModel()
    m.update(pets: [a, b, c], concealed: false)
    let away = pet("A", .stored, id: a.id)
    m.update(pets: [b, away, c], concealed: false, keepOrder: true)
    #expect(m.visiblePets.map(\.id) == [a.id, b.id, c.id])
    #expect(m.selected?.status == .stored && m.onDeskCount == 1)
    let d = pet("D", .onDesk)
    m.update(pets: [d, b, c], concealed: false, keepOrder: true)
    #expect(m.visiblePets.map(\.id) == [b.id, c.id, d.id])
    #expect(m.selectedID == d.id)
    m.update(pets: [d, b, c], concealed: false)
    #expect(m.visiblePets.map(\.id) == [d.id, b.id, c.id])
}

@MainActor @Test func draftSurvivesStatusUpdatesButCancelsOnMembershipChange() {
    let a = pet("A", .onDesk), b = pet("B", .stored)
    var actions: [DPPetAction] = []
    let m = DPMenuModel { actions.append($0) }
    m.update(pets: [a, b], concealed: false)
    m.manage()
    #expect(m.draft == [a.id])
    m.mark(b.id, visible: true)
    m.mark(UUID(), visible: true)
    m.update(pets: [pet("A", .sleeping, id: a.id), b], concealed: false)
    #expect(m.draft == [a.id, b.id] && actions.isEmpty)
    m.applyDraft()
    m.applyDraft()
    #expect(actions == [.applyDesk([a.id, b.id])])
    m.manage()
    m.update(pets: [a], concealed: false)
    #expect(m.draft == nil)
    m.update(pets: [pet("A", .hidden, id: a.id)], concealed: true)
    m.manage()
    #expect(m.draft == [])
    m.update(pets: [a], concealed: false)
    #expect(m.draft == nil)
}

@Test func recallUsesSourceThenPointerAndHandlesUnpluggedScreens() {
    let left = CGRect(x: -1400, y: -150, width: 1400, height: 900)
    let right = CGRect(x: 0, y: 0, width: 1440, height: 900)
    let displays = [(id: UInt32(1), frame: right, work: right.insetBy(dx: 12, dy: 35)),
                    (id: UInt32(2), frame: left, work: left.insetBy(dx: 10, dy: 40))]
    let mouse = CGPoint(x: 1438, y: 895)
    func landing(_ target: RecallTarget, _ source: UInt32?) -> CGPoint? {
        target.point(in: displays, source: source, pointer: mouse, scale: 1)
    }
    #expect(landing(.current, 2) == CGPoint(x: -700, y: 490))
    #expect(landing(.display(1), 2) == CGPoint(x: 720, y: 645))
    #expect(landing(.display(999), 2) == landing(.current, 2))
    #expect(landing(.current, 999) == landing(.current, 1))
    #expect(landing(.pointer, 2) == CGPoint(x: 1338, y: 645))
    #expect(RecallTarget.current.point(in: [], source: nil, pointer: mouse, scale: 1) == nil)
}

@Test func deskPreviewDistinguishesTemporaryHideFromChangingTheGroup() {
    #expect(DeskChange.preview(onDesk: true, concealed: false, selected: false, empty: true) == .hide)
    #expect(DeskChange.preview(onDesk: true, concealed: false, selected: false, empty: false) == .store)
    #expect(DeskChange.preview(onDesk: false, concealed: false, selected: true, empty: false) == .show)
    #expect(DeskChange.preview(onDesk: true, concealed: true, selected: true, empty: false) == .show)
    #expect(DeskChange.preview(onDesk: true, concealed: true, selected: false, empty: false) == .store)
    #expect(DeskChange.preview(onDesk: true, concealed: true, selected: false, empty: true) == nil)
    #expect(DeskChange.preview(onDesk: false, concealed: false, selected: false, empty: true) == nil)
}

@Test func invalidPointerUsesSafeSourceRatherThanClampingToItsCorner() {
    let work = CGRect(x: 0, y: 0, width: 1920, height: 1080)
    let left = work.offsetBy(dx: -1920, dy: 0)
    let screens = [(id: UInt32(1), frame: work, work: work), (id: UInt32(2), frame: left, work: left)]
    for p in [CGPoint(x: 3000, y: 2000), CGPoint(x: -4000, y: -100),
              CGPoint(x: CGFloat.nan, y: 0), CGPoint(x: 0, y: CGFloat.infinity)] {
        for source: UInt32 in [1, 2, 99] {
            let point = RecallTarget.pointer.point(in: screens, source: source, pointer: p, scale: 0.7)
            #expect(point == CGPoint(x: source == 2 ? -960 : 960, y: 860))
        }
    }
    let origin = RecallTarget.pointer.point(in: screens, source: 2, pointer: .zero, scale: 1)
    #expect(origin == CGPoint(x: 90, y: 12))
}
