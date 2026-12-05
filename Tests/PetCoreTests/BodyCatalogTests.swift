import Foundation
import Testing
@testable import PetCore

/// 每种造型的 id 不重复，第一个是卫衣（认不出的造型按它处理），有名字、有介绍
@Test func catalogIsWellFormed() {
    let ids = BodyCatalog.all.map(\.id)
    #expect(Set(ids).count == ids.count)
    #expect(BodyCatalog.all.first?.id == .hoodie)
    #expect(BodyCatalog.all.allSatisfy { !$0.name.isEmpty && $0.name.count <= 4 && !$0.blurb.isEmpty })
    #expect(ids.contains(.paper) && !PetStyle.paper.template.usesHead && PetStyle.cat.template.usesHead)
}

/// 旧存档里的 "chibi" / "paper" 原样读回来；新版本存的、这一版不认识的造型当卫衣显示，但存档不被改掉
@Test func legacyAndUnknownStylesDecode() throws {
    func decode(_ raw: String) throws -> PetStyle { try JSONDecoder().decode(PetStyle.self, from: Data("\"\(raw)\"".utf8)) }
    #expect(try decode("chibi") == .hoodie)
    #expect(try decode("paper") == .paper)
    let future = try decode("dragon")
    #expect(future.rawValue == "dragon")
    #expect(future.template.id == .hoodie && BodyCatalog.known(future) == .hoodie)
    #expect(String(data: try JSONEncoder().encode(PetStyle.cat), encoding: .utf8) == "\"cat\"")
}

/// 档案里存的造型能来回读写
@Test func profileKeepsStyle() throws {
    let p = PetProfile(name: "咪", style: .cat)
    let back = try JSONDecoder().decode(PetProfile.self, from: try JSONEncoder().encode(p))
    #expect(back.style == .cat)
}

/// 颜色来源：照片颜色太灰 / 太暗时用备用色
@Test func bodyColorFallsBackOnNeutralShirts() {
    let red = RGB(r: 0.86, g: 0.22, b: 0.24), fallback = RGB(r: 0.1, g: 0.2, b: 0.9)
    #expect(BodyColor.photoShirtOr(fallback).resolve(shirt: red) == red)
    for gray in [RGB(r: 0.5, g: 0.5, b: 0.5), RGB(r: 0.12, g: 0.12, b: 0.14), RGB(r: 0.95, g: 0.95, b: 0.94)] {
        #expect(BodyColor.photoShirtOr(fallback).resolve(shirt: gray) == fallback)
    }
    #expect(BodyColor.fixed(fallback).resolve(shirt: red) == fallback)
}

/// HSV 换算来回一致
@Test func hsvRoundTrips() {
    for c in [RGB(r: 0.86, g: 0.22, b: 0.24), RGB(r: 0.25, g: 0.33, b: 0.55), RGB(r: 0.45, g: 0.7, b: 0.45), RGB(r: 0.96, g: 0.78, b: 0.3)] {
        let back = RGB(hue: c.hue, saturation: c.saturation, value: max(c.r, c.g, c.b))
        #expect(abs(back.r - c.r) < 1e-9 && abs(back.g - c.g) < 1e-9 && abs(back.b - c.b) < 1e-9)
    }
}
