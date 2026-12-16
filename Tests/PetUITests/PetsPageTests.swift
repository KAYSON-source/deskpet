import Foundation
import Testing
@testable import PetUI

private func pet(_ name: String, _ s: DPPetStatus, affection: Double = 10, isDefault: Bool = false,
                 createdAt: Date? = nil) -> DPPetInfo {
    DPPetInfo(name: name, head: nil, hunger: 50, affection: affection, status: s, isDefault: isDefault, createdAt: createdAt)
}

/// 亲密度每 20 点一级，满 100 是最高的 Lv 6；还差多少升级
@Test func bondLevelsFollowAffection() {
    #expect(DPBond.level(0) == 1 && DPBond.level(19.9) == 1)
    #expect(DPBond.level(20) == 2 && DPBond.level(99) == 5)
    #expect(DPBond.level(100) == DPBond.maxLevel && DPBond.level(150) == DPBond.maxLevel)
    #expect(DPBond.level(-5) == 1)
    #expect(DPBond.toNext(13) == 7)
    #expect(DPBond.toNext(19.5) == 1)                 // 差半点也说「再亲近 1 点」，不说 0
    #expect(DPBond.toNext(100) == nil)
    #expect(DPBond.title(1) == "刚认识" && DPBond.title(99) == DPBond.titles.last)
}

/// 改名：去掉首尾空白、换行变空格、太长截断；空的不改
@Test func namesAreCleanedUp() {
    #expect(DPPetsModel.cleanName("  小胖墩 \n") == "小胖墩")
    #expect(DPPetsModel.cleanName("大\n胖") == "大 胖")
    #expect(DPPetsModel.cleanName(" \n\t ") == nil)
    #expect(DPPetsModel.cleanName(String(repeating: "a", count: 40))?.count == DPPetsModel.maxNameLength)
}

/// 卡片墙标题下面那行
@Test func summaryLine() {
    #expect(DPPetsModel.summary([], concealed: false) == "还没有桌宠")
    #expect(DPPetsModel.summary([pet("a", .onDesk)], concealed: false) == "1 只，在桌面上")
    #expect(DPPetsModel.summary([pet("a", .onDesk), pet("b", .sleeping)], concealed: false) == "2 只，都在桌面上")
    #expect(DPPetsModel.summary([pet("a", .onDesk), pet("b", .stored), pet("c", .stored)], concealed: false) == "3 只 · 1 只在桌面上")
    #expect(DPPetsModel.summary([pet("a", .hidden), pet("b", .stored)], concealed: true) == "2 只 · 全部隐藏中")
}

/// 收起：默认团子不行、收起来的不用、桌面上（含藏起来的）最后一只不行
@Test func putAwayRules() {
    let a = pet("a", .onDesk), b = pet("b", .docked), s = pet("s", .stored), d = pet("团子", .onDesk, isDefault: true)
    #expect(DPPetsModel.canPutAway(a, in: [a, b, s]))
    #expect(!DPPetsModel.canPutAway(a, in: [a, s]))
    #expect(!DPPetsModel.canPutAway(s, in: [a, b, s]))
    #expect(!DPPetsModel.canPutAway(d, in: [d, a]))
    let h1 = pet("h1", .hidden), h2 = pet("h2", .hidden)
    #expect(DPPetsModel.canPutAway(h1, in: [h1, h2]))
}

/// 正在看的那只被删了：回卡片墙；打开不存在的：留在卡片墙
@MainActor @Test func detailClosesWhenPetDisappears() {
    let a = pet("a", .onDesk), b = pet("b", .stored)
    let m = DPPetsModel()
    m.update(pets: [a, b], concealed: false)
    m.open(b.id)
    #expect(m.opened?.name == "b")
    m.update(pets: [a, b], concealed: true)
    #expect(m.openID == b.id)                          // 刷新不会把详情关掉
    m.update(pets: [a], concealed: false)
    #expect(m.openID == nil)
    m.open(UUID())
    #expect(m.openID == nil)
}

/// 认识第几天：来的那天算第 1 天，按日历日算（不是满 24 小时）
@Test func dayCountUsesCalendarDays() {
    var cal = Calendar(identifier: .gregorian)
    cal.timeZone = TimeZone(identifier: "Asia/Shanghai")!
    let came = cal.date(from: DateComponents(year: 2026, month: 12, day: 3, hour: 23, minute: 50))!
    let p = pet("a", .onDesk, createdAt: came)
    #expect(p.dayCount(now: came, calendar: cal) == 1)
    #expect(p.dayCount(now: cal.date(byAdding: .minute, value: 20, to: came)!, calendar: cal) == 2)   // 过了午夜
    #expect(p.dayCount(now: cal.date(byAdding: .day, value: -3, to: came)!, calendar: cal) == 1)     // 时钟被往回调了
    #expect(pet("团子", .onDesk, isDefault: true).dayCount() == nil)
}

@Test func cardPreviewTracksAppearanceOnly() {
    var info = pet("A", .onDesk)
    let original = DPCardPreviewKey(info)
    info.hunger = 25
    info.affection = 90
    #expect(original == DPCardPreviewKey(info))
    info.style = .cat
    #expect(original != DPCardPreviewKey(info))
}
