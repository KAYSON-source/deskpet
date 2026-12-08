import Foundation
import Testing
@testable import PetCore
@testable import PetUI

/// 存文件的默认名字：不能放进文件名的字符换掉；存成 .tufty，改名前的 .deskpet 也认
@Test func shareFileName() {
    #expect(DPShare.fileName("阿呆") == "阿呆.tufty")
    #expect(DPShare.fileName("a/b:c") == "a-b-c.tufty")
    #expect(DPShare.fileName("..隐藏") == "隐藏.tufty")
    #expect(DPShare.fileName("  ") == "桌宠.tufty")
    #expect(DPShare.isPackFile(URL(fileURLWithPath: "/x/阿呆.tufty")))
    #expect(DPShare.isPackFile(URL(fileURLWithPath: "/x/阿呆.Tufty")))
    #expect(DPShare.isPackFile(URL(fileURLWithPath: "/x/阿呆.DeskPet")))
    #expect(!DPShare.isPackFile(URL(fileURLWithPath: "/x/阿呆.json")))
}

/// 分享卡片：默认团子不能分享；有人设才默认带上
@MainActor @Test func shareDraft() {
    let a = DPPetInfo(name: "阿呆", head: nil, hunger: 50, affection: 10, status: .onDesk,
                      persona: PetPersona(nickname: "老板"))
    let b = DPPetInfo(name: "小美", head: nil, hunger: 50, affection: 10, status: .stored,
                      persona: PetPersona(catchphrases: ["绝了"]))
    let t = DPPetInfo(name: "团子", head: nil, hunger: 50, affection: 10, status: .onDesk, isDefault: true)
    let m = DPPetsModel.preview([a, b, t])
    m.startShare(t.id)
    #expect(m.share == nil)
    m.startShare(a.id)
    #expect(m.share?.canShareVoice == false && m.share?.withPersona == false)   // 只有称呼：没什么能带的
    m.importing = DPImportDraft(name: "x", summary: "", note: "", contents: [], portrait: nil)
    m.startShare(b.id)
    #expect(m.share?.canShareVoice == true && m.share?.withPersona == true && m.importing == nil)
}
