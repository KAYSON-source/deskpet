import AppKit
import Testing
import PetCore
@testable import PetStage

@MainActor private func tinyAssets() -> PetAssets {
    let px = Bitmap.render(8, 8) { $0.setFillColor(.white); $0.fill(CGRect(x: 0, y: 0, width: 8, height: 8)) }
    return PetAssets(head: px, body: px, shirt: PetDefaults.shirt, skin: PetDefaults.skin, hasFace: true)
}

/// 隐藏：所有窗口都拿走，隐藏期间新上场的也藏着；显示：全部回来
@MainActor @Test func concealHidesAllPetsAndRevealBringsThemBack() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .chibi)
    defer { for x in stage.actors { stage.remove(x) } }
    #expect(a.panel.isVisible)

    stage.setConcealed(true)
    #expect(stage.isConcealed && a.isConcealed && !a.panel.isVisible)

    let b = stage.add(id: nil, name: "二号", assets: tinyAssets(), style: .paper)
    #expect(b.isConcealed && !b.panel.isVisible)

    stage.setConcealed(false)
    #expect(!stage.isConcealed && a.panel.isVisible && b.panel.isVisible)
}

/// 隐藏期间不按在桌面上的速度饿，而是按离线补算（每小时 25）
@MainActor @Test func concealedTimeCountsAsOffline() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .chibi)
    defer { stage.remove(a) }
    a.stats = PetStats(hunger: 80)
    stage.setConcealed(true)
    var s = a.stats
    s.updatedAt = Date().addingTimeInterval(-2 * 3600)     // 假装已经藏了 2 小时
    a.stats = s
    stage.setConcealed(false)
    #expect(abs(a.stats.hunger - 30) < 0.1)
}

/// 隐藏时不掉食物（没人能看见、也没人去吃）
@MainActor @Test func noFoodWhileConcealed() {
    _ = NSApplication.shared
    let stage = Stage(bus: EventBus())
    let a = stage.add(id: nil, name: "一号", assets: tinyAssets(), style: .chibi)
    defer { stage.remove(a) }
    stage.setConcealed(true)
    stage.spawnFood()
    #expect(stage.foods.isEmpty)
}
