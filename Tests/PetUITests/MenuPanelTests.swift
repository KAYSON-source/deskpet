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
