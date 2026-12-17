import CoreGraphics
import PetCore

/// 身体以脚底为零点，四肢以关节为零点。负侧镜像复用同一张贴纸。
@MainActor enum DangoSprites {
    typealias Art = DangoArt
    private static let oval = Art.oval, line = Art.line
    private static var heads = [DangoFace: StickerPair]()
    private static let white = StickerArt.white(Art.outline)

    static func head(_ face: DangoFace) -> StickerPair {
        if let cached = heads[face] { return cached }
        let art = StickerArt.sprite(around: Art.outline, pad: 2) { Art($0).draw(face) }
        let result = StickerPair(color: art, white: white)
        heads[face] = result
        return result
    }

    static func torso(_ style: PetStyle) -> StickerPair {
        if style == .mochi {
            let ball = line(-35,67).curve(-74,49,-66,0,0,0).curve(66,0,74,49,35,67).p
            return StickerArt.pair([ball]) { c in
                let a = Art(c)
                a.paint(ball, 0xFFC8CC, 0xF47E91, ink: 0x9D3F43)
                a.paint(oval(-45,40,5,8), 0xFFFAEC)
                a.paint(oval(-42,28,2.4,2.4), 0xFFEDE4)
                a.stroke(line(-35,12).q(0,-3,35,12).p, 0xE3677F, 2)
                a.star(0,25,11)
            }
        }
        if style == .cat {
            let bib = line(-21,64).curve(-38,37,-35,4,0,4).curve(35,4,38,37,21,64).p
            return StickerArt.pair([bib]) { c in
                let a = Art(c)
                a.paint(bib, 0xEE872F, 0xFFCA73, ink: 0x91442A)
                a.paint(oval(0,24,16,18), 0xFFF8D7, 0xFFE5B7)
                a.both {
                    a.stroke(line(26,43).to(19,39).p, 0xCD6422, 3.7)
                    a.stroke(line(28,33).to(21,30).p, 0xCD6422, 3.7)
                }
            }
        }
        let coat = line(-24,62).to(-21,40).to(-25,22).q(-25,14,0,15)
            .q(25,14,25,22).to(21,40).to(24,62).to(-24,62).p
        let hood = line(-25,64).q(-34,49,0,49).q(34,49,25,64).p
        return StickerArt.pair(style == .suit ? [coat] : [coat,hood]) { c in
            let a = Art(c)
            switch style {
            case .suit:
                a.paint(coat, 0x576383, 0x29314C, ink: 0x232236)
                a.paint(line(-14,60).to(0,28).to(14,60).p, 0xFFFDF7)
                a.paint(line(-5,55).to(-2,50).to(-4,39).to(0,30).to(4,39).to(2,50).to(5,55).p,
                        0xA0C3FA, 0x507DD3, ink: 0x354772, width: 1.6)
                a.both {
                    a.paint(line(12,59).to(19,49).to(14,46).to(18,43).to(0,28).p,
                            0x56658A, 0x364361, ink: 0x211F30, width: 1.6)
                }
                a.star(14,45,5.2)
                a.paint(oval(0,25,2.1,2.1), 0xFFEE85, 0xEF961F, ink: 0x43291D, width: 1)
            case .uniform:
                a.paint(coat, 0xFFFFFF, 0xECE1D6, ink: 0x553A32)
                a.paint(hood, 0x6988EE, 0x2753AC, ink: 0x223C76)
                a.stroke(line(0,51).to(0,16).p, 0x345EAE, 3)
                a.paint(oval(0,45,2,4), 0xC6D4F5, ink: 0x214987, width: 1.3)
                a.both { a.stroke(line(8,32).to(16,32).to(20,25).p, 0xCBBDB4, 1.5) }
            default:
                a.paint(coat, 0xA9C7FF, 0x6686CE, ink: 0x283A66)
                a.paint(hood, 0x9DB8F4, 0x5374B9, ink: 0x30436D)
                a.paint(line(-11,36).to(-16,24).q(0,21,16,24).to(11,36).to(-11,36).p,
                        0x89A5E1, 0x6585BF, ink: 0x445888, width: 1.6)
                a.both {
                    a.stroke(line(8,51).to(8,41).p, 0xFFF4D2, 3.3)
                    a.paint(oval(8,41,2,2), 0xFFFDF1, ink: 0xCF9651, width: 0.9)
                }
                a.star(0,30,9.6)
            }
            StickerArt.neckShadow(at: CGPoint(x: 0,y: 59), radius: 24, c)
        }
    }

    static func arm(_ style: PetStyle) -> StickerPair {
        let hand = oval(0,-23,7.6,7.6)
        let sleeve = line(-7,0).q(0,12,7,0).to(8,-18).q(0,-16,-8,-18).to(-7,0).p
        let paw = oval(0,0,10,7.8)
        if style == .mochi {
            return StickerArt.pair([paw]) { c in
                let a = Art(c)
                a.paint(paw, 0xFFF5E5, 0xFFAEAB, ink: 0x993D43)
                a.stroke(line(-2,-4).to(-2,-6).p, 0xE58A82, 1.3)
            }
        }
        return StickerArt.pair([sleeve,hand]) { c in
            let a = Art(c)
            switch style {
            case .cat:
                a.paint(sleeve, 0xFFD181, 0xF19A37, ink: 0x994B23)
                a.stroke(line(-6,-6).q(0,-4,6,-6).p, 0xD97426, 3)
                a.stroke(line(-6,-13).q(0,-11,6,-13).p, 0xD97426, 2.7)
            case .uniform:
                a.paint(sleeve, 0xFFFCF8, 0xEAE1DA, ink: 0x513126)
                a.stroke(line(2,1).to(2,-16).p, 0x275DCF, 2.1)
                a.stroke(line(6,0).to(6,-16).p, 0x275DCF, 1.9)
            case .suit: a.paint(sleeve, 0x515F82, 0x2B3049, ink: 0x222337)
            default: a.paint(sleeve, 0xB2CEFF, 0x6C8FD8, ink: 0x283961)
            }
            a.paint(hand, 0xFFF2D9, 0xFFC687, ink: Art.cocoa)
            if style == .cat {
                a.both { a.stroke(line(2,-26).to(2,-29).p, 0xAD632B, 1.4) }
            }
        }
    }

    static func leg(_ style: PetStyle) -> StickerPair {
        let pants = line(-8,4).to(8,4).to(7,-16).to(-8,-16).to(-8,4).p
        let shoe = oval(2,-17,11.7,6.8)
        if style == .cat {
            let thigh = oval(0,-8,12,14)
            return StickerArt.pair([thigh,shoe]) { c in
                let a = Art(c)
                a.paint(shoe, 0xFFF7D8, ink: 0x944421)
                a.paint(thigh, 0xFFCF6D, 0xEF8F37, ink: 0x944421)
                a.stroke(line(4,-9).to(10,-10).p, 0xCC6126, 3)
            }
        }
        return StickerArt.pair([pants,shoe]) { c in
            let a = Art(c)
            a.paint(pants, style == .uniform ? 0xF9F9F2 : 0x45506D,
                    style == .uniform ? 0xECE0D5 : 0x283245, ink: 0x30293A)
            if style == .uniform {
                a.stroke(line(4,-3).to(4,-13).p, 0x285FC6, 3.5)
                a.paint(shoe, 0x6280CE, 0x2552C0, ink: Art.cocoa)
                a.stroke(line(-8,-18).q(1,-24,12,-18).p, 0xFFF2D6, 2)
            } else {
                a.paint(shoe, 0xAE5F38, 0x62321E, ink: Art.cocoa)
                a.paint(oval(5,-15,3,1.1), 0xE7A86B)
            }
        }
    }

    static func ear() -> StickerPair {
        let ear = line(-18,0).q(-2,17,11,18).q(21,19,12,-23).p
        return StickerArt.pair([ear]) { c in
            let a = Art(c)
            a.paint(ear, 0xFFD373, 0xEE8729, ink: Art.cocoa)
            a.paint(line(-9,0).q(3,12,9,12).q(12,9,8,-14).p, 0xFF9E83, 0xFFE4C0)
        }
    }

    static func tail() -> StickerPair {
        let tail = line(0,-5).curve(35,-6,38,26,32,38).curve(29,48,14,44,18,33).q(25,10,0,8).p
        return StickerArt.pair([tail]) { c in
            let a = Art(c)
            a.paint(tail, 0xFFC25D, 0xEB8225, ink: 0x87411E)
            a.paint(oval(25,36,6.2,6), 0xFFF5D6)
            a.stroke(line(21,25).to(32,23).p, 0xCC6123, 3.4)
            a.stroke(line(19,17).to(29,13).p, 0xCC6123, 3.4)
        }
    }

    static func fold() -> StickerPair {
        let p = line(1,0).q(1,27,36,30).to(1,0).p
        return StickerArt.pair([p]) { c in Art(c).paint(p, 0xFFFDF6, 0xD2B997, ink: 0xB19B81, width: 1) }
    }

    static func cookie() -> StickerPair {
        let p = oval(0,0,10,10)
        return StickerArt.pair([p]) { c in
            let a = Art(c)
            a.paint(p, 0xFFE199, 0xE39139, ink: 0x914622)
            for (x,y) in [(-4,2),(3,5),(2,-4)] { a.paint(oval(CGFloat(x),CGFloat(y),1.8,1.8), 0x874321) }
        }
    }
}
