import AppKit
import Testing
@testable import PetUI

@MainActor private final class Box {
    var photos: [URL] = []
    var skips = 0
}

@MainActor private func model() -> (DPOnboardingModel, Box) {
    let box = Box()
    let m = DPOnboardingModel(onPhoto: { box.photos.append($0) }, onSkip: { box.skips += 1 })
    return (m, box)
}

@MainActor @Test func onboardingPagesClampAtBothEnds() {
    let (m, _) = model()
    #expect(m.page == 0 && m.isFirst && !m.isLast)
    m.back()
    #expect(m.page == 0)                                   // 第一页再往回：不动
    m.next(); m.next()
    #expect(m.page == DPOnboardingModel.pageCount - 1 && m.isLast && !m.isFirst)
    m.next()
    #expect(m.page == DPOnboardingModel.pageCount - 1)     // 最后一页再往后：不动
    m.go(-5)
    #expect(m.page == 0)
    m.go(99)
    #expect(m.page == 2)
    m.go(1)
    #expect(m.page == 1 && !m.isFirst && !m.isLast)
}

@MainActor @Test func onboardingForwardsPhotoAndSkip() {
    let (m, box) = model()
    let url = URL(fileURLWithPath: "/tmp/friend.jpg")
    m.choose(url)
    m.skip()
    #expect(box.photos == [url])
    #expect(box.skips == 1)
}
