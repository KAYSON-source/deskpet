import CoreGraphics
import Testing
@testable import PetRender

/// 气泡外框是一笔画完的：尖角在下面，指向桌宠，而且不会压到圆角上
@Test(arguments: [8.0, 12.0, 15.0, 40.0]) func bubbleOutlineKeepsTailOffTheCorners(_ radius: Double) {
    let (w, h, tail): (CGFloat, CGFloat, CGFloat) = (120, 31, 7)
    for tailX: CGFloat in [-50, 0, 10, 60, 115, 400] {
        let p = PetRender.Bubble.outline(width: w, height: h, tail: tail, radius: radius, tailX: tailX)
        let box = p.boundingBoxOfPath
        #expect(box.minY <= 1, "尖角要伸到最下面")
        #expect(box.minX >= -0.01 && box.maxX <= w + 0.01 && box.maxY <= tail + h + 0.01)
        // 尖角尖儿所在的位置：底边以下只有尖角
        let r = min(CGFloat(radius), h / 2)
        var tipX: CGFloat?
        for x in stride(from: CGFloat(0), through: w, by: 0.5) where p.contains(CGPoint(x: x, y: 2)) { tipX = x; break }
        let tx = try! #require(tipX)
        #expect(tx >= r + 1 && tx <= w - r - 1, "尖角不能压在圆角上（r=\(r), tailX=\(tailX), 尖角在 \(tx)）")
    }
}

@Test func bubbleOutlineNarrowBubblePutsTailInMiddle() {
    let p = PetRender.Bubble.outline(width: 36, height: 31, tail: 7, radius: 15, tailX: 0)
    #expect(p.contains(CGPoint(x: 18, y: 2)))
    #expect(!p.contains(CGPoint(x: 6, y: 2)))
}
