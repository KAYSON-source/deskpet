// 临时检出的 Tests/PetStageTests 下运行 bash test.sh --filter TuftyStageAudit
import CoreGraphics
import Testing
import PetCore
@testable import PetStage
@Suite struct TuftyStageAudit {
    private let area = CGRect(x:0,y:0,width:1440,height:900)
    private let shape = CGRect(x:-45,y:0,width:90,height:145)
    @Test func edgeFoodIsReachable() {
        let b = PetBody()
        b.place(at: CGPoint(x:200,y:0))
        var ate = false
        for i in 0..<600 {
            let e = b.step(dt:1.0/60,now:Double(i)/60,mode:.walking,goal:.food,walkSpeed:95,foodX:5,area:area,shape:shape)
            if e.contains(.reachedFood) { ate = true; break }
        }
        #expect(ate,"Food at x=5, feet at x=\(b.feet.x). If fixed at release time, test the clamped target here.")
    }
    @Test func floorFoodUnderWindow() throws {
        let b = PetBody()
        let top = Platform(window:1,y:350,minX:100,maxX:800,windowX:100)
        b.place(at:CGPoint(x:300,y:360))
        for i in 0..<120 {
            _ = b.step(dt:1.0/60,now:Double(i)/60,mode:.falling,area:area,shape:shape,platforms:[top])
            if b.perch != nil { break }
        }
        try #require(b.perch != nil)
        let events = b.step(dt:1.0/60,now:2,mode:.walking,goal:.food,foodX:300,area:area,shape:shape,platforms:[top])
        #expect(!events.contains(.reachedFood),"Floor y=0, feet y=\(b.feet.y)")
    }
    @Test func bothDisplaysHavePerches() {
        let second = area.offsetBy(dx:area.width,dy:0)
        let window = PlatformFinder.Box(id:1,frame:CGRect(x:1200,y:50,width:480,height:300))
        let tops = PlatformFinder.platforms(from:[window], areas:[area,second], headroom:200)
        #expect(tops.contains { $0.contains(x:1300) } && tops.contains { $0.contains(x:1560) })
    }
}
