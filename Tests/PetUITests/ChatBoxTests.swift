import CoreGraphics
import Testing
@testable import PetUI

private let vf = CGRect(x: 0, y: 80, width: 1440, height: 800)
private let size = CGSize(width: 302, height: 70)     // 270 宽的框 + 两边各 16 的阴影边

/// 输入框摆在桌宠右边，竖着对准身子中间
@Test func chatBoxSitsRightOfPet() {
    let body = CGRect(x: 500, y: 80, width: 120, height: 160)
    let f = DPChatWindow.frame(size: size, near: body, in: vf, pad: 16)
    #expect(f.minX + 16 == body.maxX + 4)
    #expect(abs(f.midY - body.midY) <= 1)
}

/// 右边放不下就放左边；贴着屏幕底也不出屏幕
@Test func chatBoxFlipsAndStaysOnScreen() {
    let body = CGRect(x: 1300, y: 60, width: 120, height: 60)
    let f = DPChatWindow.frame(size: size, near: body, in: vf, pad: 16)
    #expect(f.maxX - 16 == body.minX - 4)
    #expect(f.minY + 16 >= vf.minY + 4)
    let edge = CGRect(x: -30, y: 400, width: 100, height: 150)  // 躲在左边边上
    let g = DPChatWindow.frame(size: size, near: edge, in: vf, pad: 16)
    #expect(g.minX + 16 >= vf.minX + 4 && g.maxX - 16 <= vf.maxX - 4)
}

/// 发送：空的不发、发完清空、等回话时不能再发
@MainActor @Test func chatModelSend() {
    let m = DPChatModel()
    var sent: [String] = []
    m.onSend = { sent.append($0) }
    m.text = "   "
    #expect(!m.canSend)
    m.send()
    m.text = " 在吗 "
    m.send()
    #expect(sent == ["在吗"] && m.text.isEmpty)
    m.waiting = true
    m.text = "还在吗"
    #expect(!m.canSend)
    m.send()
    #expect(sent == ["在吗"] && m.text == "还在吗")
}
