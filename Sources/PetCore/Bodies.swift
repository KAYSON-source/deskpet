import Foundation

/// 身体模板库：每一种造型 = 一条数据（用哪副骨架、穿什么、颜色从哪来）。
///
/// 加一种新造型：骨架和衣服都是现成的，只在 `BodyCatalog.all` 里加一条，界面、右键菜单、存档自动跟上。
/// 只有要一种全新的骨架（比如鸟）或一套全新的衣服画法时才需要写画图代码（PetRender）。
package struct BodyTemplate: Codable, Equatable, Sendable, Identifiable {
    package var id: PetStyle
    /// 界面上的名字（短，放得进小格子）
    package var name: String
    /// 一句话介绍（新建向导里显示）
    package var blurb: String
    package var skeleton: BodySkeleton
    /// 衣服 / 皮毛的画法（同一副骨架可以有好几套）
    package var outfit: BodyOutfit
    /// 主色：衣服 / 皮毛的颜色从哪来
    package var main: BodyColor
    /// 点缀色：领带、校服的色块、花纹……
    package var accent: BodyColor

    package init(id: PetStyle, name: String, blurb: String, skeleton: BodySkeleton, outfit: BodyOutfit,
                 main: BodyColor, accent: BodyColor) {
        self.id = id; self.name = name; self.blurb = blurb; self.skeleton = skeleton; self.outfit = outfit
        self.main = main; self.accent = accent
    }

    /// 要用到照片里的头（纸片人用的是整个人）
    package var usesHead: Bool { skeleton != .paper }
}

/// 骨架：决定有几条腿、怎么走路、怎么睡觉（动作写在 PetRender 里，一副骨架一套）
package enum BodySkeleton: String, Codable, Sendable {
    /// 两条腿站着的小人
    case biped
    /// 四只爪子的小猫（正面坐着，大头在上面）
    case cat
    /// 没有手脚的圆团子，一蹦一蹦地走
    case blob
    /// 整个人一张纸片
    case paper
}

/// 衣服 / 皮毛的画法
package enum BodyOutfit: String, Codable, Sendable {
    case hoodie, suit, tracksuit
    case tabby
    case mochi
    case none
}

/// 颜色从哪来
package enum BodyColor: Codable, Equatable, Sendable {
    /// 照片里取的衣服颜色
    case photoShirt
    /// 照片里取的衣服颜色，但太灰（黑白灰）时换成这个
    case photoShirtOr(RGB)
    /// 固定颜色
    case fixed(RGB)

    /// 实际颜色
    package func resolve(shirt: RGB) -> RGB {
        switch self {
        case .photoShirt: return shirt
        case .photoShirtOr(let fallback): return shirt.isNeutral ? fallback : shirt
        case .fixed(let c): return c
        }
    }
}

package extension RGB {
    /// HSV 饱和度 0...1（黑白灰接近 0）
    var saturation: Double {
        let mx = max(r, g, b), mn = min(r, g, b)
        return mx <= 0 ? 0 : (mx - mn) / mx
    }

    /// 黑白灰（看不出是什么颜色）：很灰，或者很暗
    var isNeutral: Bool { saturation < 0.18 || max(r, g, b) < 0.22 }

    /// HSV 色相 0..<1
    var hue: Double {
        let mx = max(r, g, b), mn = min(r, g, b), d = mx - mn
        guard d > 0 else { return 0 }
        var h: Double
        if mx == r { h = (g - b) / d } else if mx == g { h = (b - r) / d + 2 } else { h = (r - g) / d + 4 }
        h /= 6
        return h < 0 ? h + 1 : h
    }

    init(hue h: Double, saturation s: Double, value v: Double) {
        let i = Int(floor(h * 6)) % 6, f = h * 6 - floor(h * 6)
        let p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s)
        switch i {
        case 0: self.init(r: v, g: t, b: p)
        case 1: self.init(r: q, g: v, b: p)
        case 2: self.init(r: p, g: v, b: t)
        case 3: self.init(r: p, g: q, b: v)
        case 4: self.init(r: t, g: p, b: v)
        default: self.init(r: v, g: p, b: q)
        }
    }
}

package enum BodyCatalog {
    /// 全部造型，按界面上的顺序
    package static var all: [BodyTemplate] { [
        BodyTemplate(id: .hoodie, name: Tr.s("body.hoodie"), blurb: Tr.s("body.hoodie.blurb"),
                     skeleton: .biped, outfit: .hoodie, main: .photoShirt, accent: .photoShirt),
        BodyTemplate(id: .suit, name: Tr.s("body.suit"), blurb: Tr.s("body.suit.blurb"),
                     skeleton: .biped, outfit: .suit,
                     main: .fixed(RGB(r: 0.20, g: 0.23, b: 0.31)), accent: .photoShirtOr(RGB(r: 0.80, g: 0.25, b: 0.27))),
        BodyTemplate(id: .uniform, name: Tr.s("body.uniform"), blurb: Tr.s("body.uniform.blurb"),
                     skeleton: .biped, outfit: .tracksuit,
                     main: .fixed(RGB(r: 0.97, g: 0.97, b: 0.96)), accent: .fixed(RGB(r: 0.20, g: 0.36, b: 0.72))),
        BodyTemplate(id: .cat, name: Tr.s("body.cat"), blurb: Tr.s("body.cat.blurb"),
                     skeleton: .cat, outfit: .tabby,
                     main: .fixed(RGB(r: 0.96, g: 0.68, b: 0.36)), accent: .fixed(RGB(r: 0.86, g: 0.50, b: 0.22))),
        BodyTemplate(id: .mochi, name: Tr.s("body.mochi"), blurb: Tr.s("body.mochi.blurb"),
                     skeleton: .blob, outfit: .mochi, main: .photoShirt, accent: .photoShirt),
        BodyTemplate(id: .paper, name: Tr.s("body.paper"), blurb: Tr.s("body.paper.blurb"),
                     skeleton: .paper, outfit: .none, main: .photoShirt, accent: .photoShirt),
    ] }

    package static func template(_ id: PetStyle) -> BodyTemplate {
        all.first { $0.id == id } ?? all[0]
    }

    /// 存档里的造型界面上认得（认不出的当卫衣显示）
    package static func known(_ id: PetStyle) -> PetStyle { template(id).id }
}
