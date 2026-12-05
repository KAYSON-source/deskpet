import Foundation
import Testing
@testable import PetCore

/// 存进去再读出来一样；没戴的项不写进文件
@Test func outfitRoundTrip() throws {
    let o = Outfit(hat: .crown, glasses: nil, neck: .bell)
    let data = try JSONEncoder().encode(o)
    #expect(try JSONDecoder().decode(Outfit.self, from: data) == o)
    #expect(!String(decoding: data, as: UTF8.self).contains("glasses"))
}

/// 以后的版本加了新款式，旧版本读到不认识的就当没戴，别的照样读出来
@Test func outfitToleratesUnknownKinds() throws {
    let json = #"{"hat":"wizard","glasses":"round","neck":42}"#
    let o = try JSONDecoder().decode(Outfit.self, from: Data(json.utf8))
    #expect(o == Outfit(glasses: .round))
}

/// 旧档案没有装扮这一项：什么都没戴
@Test func oldProfileHasNoOutfit() throws {
    let p = PetProfile(name: "旧的")
    var json = try JSONSerialization.jsonObject(with: JSONEncoder().encode(p)) as! [String: Any]
    json["outfit"] = nil
    let back = try JSONDecoder().decode(PetProfile.self, from: JSONSerialization.data(withJSONObject: json))
    #expect(back.wearing.isEmpty)
    var dressed = p
    dressed.outfit = Outfit(hat: .party)
    #expect(try JSONDecoder().decode(PetProfile.self, from: JSONEncoder().encode(dressed)).wearing.hat == .party)
}

@Test func outfitSummary() {
    #expect(Outfit().summary == "没戴东西")
    #expect(Outfit(hat: .beanie, neck: .scarf).summary == "毛线帽、围巾")
    // 每样都有中文名字，而且不重名
    let names = HatKind.allCases.map(\.name) + GlassesKind.allCases.map(\.name) + NeckKind.allCases.map(\.name)
    #expect(Set(names).count == names.count && names.allSatisfy { !$0.isEmpty })
}

/// 两眼中点、眼距、歪头角度
@Test func faceAnchorGeometry() {
    let a = FaceAnchors(leftEye: CGPoint(x: 10, y: 20), rightEye: CGPoint(x: 40, y: 60), chin: .zero, faceWidth: 80)
    #expect(a.eyeCenter == CGPoint(x: 25, y: 40))
    #expect(abs(a.eyeDistance - 50) < 1e-9)
    #expect(a.roll > 0)       // 右眼更低：往右下歪
}
