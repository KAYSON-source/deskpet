import CoreGraphics

/// C 版原画的坐标原点是下巴，向上为正。头像、桌面骨骼和装扮共用这套坐标。
package enum DangoFace: CaseIterable {
    case smile, laugh, curious, drowsy, chewing, surprised, asleep, wink
    case eager, sad, proud, speaking
}

/// 只在生成贴纸时画矢量路径。颜色用 sRGB，线条使用圆角连接。
package struct DangoArt {
    package let c: CGContext
    package static let cocoa = 0x502318
    package init(_ c: CGContext) {
        self.c = c
        c.setLineCap(.round)
        c.setLineJoin(.round)
    }

    static func color(_ n: Int) -> CGColor {
        CGColor(srgbRed: CGFloat(n >> 16) / 255, green: CGFloat(n >> 8 & 255) / 255,
                blue: CGFloat(n & 255) / 255, alpha: 1)
    }

    package static func oval(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat) -> CGPath {
        CGPath(ellipseIn: CGRect(x: x-w, y: y-h, width: 2*w, height: 2*h), transform: nil)
    }

    package static func line(_ x: CGFloat, _ y: CGFloat) -> DangoPath { DangoPath(x, y) }

    package func stroke(_ p: CGPath, _ ink: Int, _ width: CGFloat) {
        c.addPath(p)
        c.setStrokeColor(Self.color(ink))
        c.setLineWidth(width)
        c.strokePath()
    }

    package func paint(_ p: CGPath, _ top: Int, _ bottom: Int? = nil, ink: Int? = nil, width: CGFloat = 2.3) {
        if let bottom {
            let box = p.boundingBoxOfPath
            let gradient = CGGradient(colorsSpace: Bitmap.sRGB, colors: [Self.color(top), Self.color(bottom)] as CFArray,
                                      locations: [0, 1])!
            c.saveGState()
            c.addPath(p)
            c.clip()
            c.drawLinearGradient(gradient, start: CGPoint(x: box.midX, y: box.maxY),
                                 end: CGPoint(x: box.midX, y: box.minY), options: [])
            c.restoreGState()
        } else {
            c.setFillColor(Self.color(top))
            c.addPath(p)
            c.fillPath()
        }
        if let ink { stroke(p, ink, width) }
    }

    package func both(_ draw: () -> Void) {
        draw()
        c.saveGState()
        c.scaleBy(x: -1, y: 1)
        draw()
        c.restoreGState()
    }

    package func star(_ x: CGFloat, _ y: CGFloat, _ size: CGFloat) {
        let p = CGMutablePath()
        for i in 0..<10 {
            let a = CGFloat(i) * .pi / 5, r = size * (i.isMultiple(of: 2) ? 1 : 0.56)
            let pt = CGPoint(x: x + sin(a)*r, y: y + cos(a)*r)
            if i == 0 { p.move(to: pt) } else { p.addLine(to: pt) }
        }
        p.closeSubpath()
        paint(p, 0xFFF391, 0xFFAC19, ink: 0x9C521B, width: size * 0.19)
        stroke(Self.line(x-size*0.43,y+size*0.22).to(x-size*0.22,y+size*0.26).to(x,y+size*0.68).p,
               0xFFF9CE, size*0.13)
    }

    static var jaw: CGPath {
        line(-59,49).curve(-70,10,-35,0,0,0).curve(35,0,70,10,59,49).q(0,107,-59,49).p
    }
    static var hair: CGPath {
        line(-64,39).q(-71,59,-51,73).curve(-34,109,35,106,51,73)
            .q(73,59,63,34).q(53,36,49,45).q(32,43,24,64).q(23,54,10,51)
            .curve(18,39,-7,34,-16,54).q(-27,46,-37,54).q(-43,41,-64,39).p
    }
    static var curl: CGPath {
        line(-1,96).curve(-13,115,17,126,24,106).curve(12,112,7,105,9,96).p
    }
    package static var outline: [CGPath] {
        [jaw, hair, curl, oval(-58,32,10,12), oval(58,32,10,12)]
    }

    package func draw(_ face: DangoFace) {
        let o = Self.oval, l = Self.line, ink = Self.cocoa
        both { paint(o(58,32,10,12), 0xFFDAB5, 0xF3A579, ink: ink) }
        paint(Self.jaw, 0xFFF4D7, 0xFFD2A6, ink: ink)
        paint(o(0,31,48,25), 0xFFE8C6, 0xFFDAAE)
        paint(Self.hair, 0xB45829, 0x87351B, ink: ink, width: 2.6)
        c.saveGState()
        c.addPath(Self.hair)
        c.clip()
        paint(l(-65,41).q(-43,45,-39,61).q(-31,53,-15,63).q(-10,49,3,51)
            .to(-1,55).q(18,52,23,72).q(39,52,51,65).q(52,47,66,40)
            .to(70,26).to(-70,26).p, 0x923C1D, 0x642513)
        stroke(l(-65,48).q(-64,62,-50,70).q(-36,97,-6,96).p, 0xEF893C, 3)
        stroke(l(-50,71).q(-38,94,-9,96).p, 0xFFC561, 1.7)
        stroke(l(11,96).q(36,93,48,74).p, 0xD16A31, 2.2)
        c.restoreGState()
        stroke(Self.hair, ink, 2.5)
        paint(Self.curl, 0xD97831, 0x8F361C, ink: ink)
        stroke(l(0,105).q(5,115,16,112).p, 0xFFBA60, 2.4)
        c.saveGState()
        c.translateBy(x: -32, y: 81)
        c.rotate(by: 0.58)
        paint(o(0,0,12,5.5), 0xFFFDEA, 0xFFBC58)
        paint(o(-2,1,7,2.3), 0xFFFAE5)
        c.restoreGState()
        paint(o(-15,86,3.8,3), 0xFFF9E2, 0xFFD386)
        both {
            paint(o(36,23,face == .chewing ? 14 : 12,8), 0xFF9477, 0xFFB38D)
            stroke(l(32,21).to(34,24).p, 0xEF6042, 1.8)
            stroke(l(37,21).to(39,24).p, 0xEF6042, 1.8)
        }
        for side: CGFloat in [-1,1] {
            c.saveGState()
            c.translateBy(x: side*23 + (face == .curious ? 3 : 0), y: 35)
            defer { c.restoreGState() }
            if face == .wink && side > 0 {
                stroke(l(5,4).q(-3,4,-7,-1).q(1,1,6,-3).p, ink, 3.2)
                continue
            }
            switch face {
            case .asleep: stroke(l(-7,0).q(0,-9,7,0).p, ink, 3.3)
            case .laugh: stroke(l(-7,-1).q(0,10,7,-1).p, ink, 3.3)
            case .drowsy:
                stroke(l(-6,0).to(6,0).p, ink, 2.8)
                paint(o(0,-1,4,3), ink)
            case .proud:
                stroke(l(-6,1).q(0,-5,6,1).p, ink, 3)
                stroke(l(-4*side,7).to(4*side,10).p, ink, 2)
            case .eager:
                paint(o(0,0,8,9), ink)
                star(0,0,6.2)
            default:
                paint(o(0,0,6,face == .surprised ? 9 : 7.7), 0x35140F, 0x893B1B, ink: ink, width: 1.1)
                paint(o(-1,3.5,3,3), 0xFFFAF6)
                paint(o(1,-4.6,1.5,1.1), 0xC87540)
                if face == .sad {
                    stroke(l(-6*side,13).q(0,9,5*side,9).p, ink, 2)
                    paint(o(3*side,-6,4,2.5), 0xF6FCFF, 0x83CEEE)
                } else if face == .surprised || (face == .curious && side > 0) {
                    stroke(l(-4,11).q(1,15,6,12).p, ink, 2)
                }
            }
        }
        switch face {
        case .laugh:
            paint(l(-9,28).q(0,24,9,28).curve(8,9,-8,9,-9,28).p, 0xC5473B, 0xFF9681, ink: ink)
            paint(o(0,19,4.5,2.3), 0xFFAB95)
        case .surprised, .curious, .speaking:
            let small = face == .curious
            paint(o(small ? 2 : 0,25,small ? 3 : 6,small ? 3 : face == .speaking ? 4 : 7),
                  0x70281D, 0xFF9078, ink: ink)
        case .chewing: stroke(l(-4,24).q(0,27,4,24).p, ink, 2.5)
        case .sad: stroke(l(-6,21).q(0,28,6,21).p, ink, 2.8)
        case .proud: stroke(l(-6,25).q(0,19,8,28).p, ink, 2.8)
        default: stroke(l(-8,27).q(-7,21,0,26).q(7,21,8,27).p, ink, 2.9)
        }
    }
}

package struct DangoPath {
    package let p = CGMutablePath()
    init(_ x: CGFloat, _ y: CGFloat) { p.move(to: CGPoint(x: x, y: y)) }
    package func to(_ x: CGFloat, _ y: CGFloat) -> Self {
        p.addLine(to: CGPoint(x: x, y: y))
        return self
    }
    package func q(_ x: CGFloat, _ y: CGFloat, _ u: CGFloat, _ v: CGFloat) -> Self {
        p.addQuadCurve(to: CGPoint(x: u, y: v), control: CGPoint(x: x, y: y))
        return self
    }
    package func curve(_ x: CGFloat, _ y: CGFloat, _ u: CGFloat, _ v: CGFloat, _ a: CGFloat, _ b: CGFloat) -> Self {
        p.addCurve(to: CGPoint(x: a, y: b), control1: CGPoint(x: x, y: y), control2: CGPoint(x: u, y: v))
        return self
    }
}
