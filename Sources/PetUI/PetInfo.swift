import Foundation
import CoreGraphics
import PetCore

/// 界面用到的一只桌宠的信息（界面层不直接碰存储，由 App 填好传进来）
package struct DPPetInfo: Identifiable, Sendable {
    package let id: UUID
    package var name: String
    package var panelLocation: String?
    package var head: CGImage?
    package var hunger: Double
    package var affection: Double
    package var status: DPPetStatus
    /// 没上传照片时的默认团子（不能收起、删除、改名）
    package var isDefault: Bool
    /// 现在是哪种造型（身体模板）
    package var style: PetStyle
    /// 小档案：摸头次数、吃了几份零食、吃掉几个文件
    package var timesPetted: Int
    package var foodsEaten: Int
    package var filesEaten: Int
    /// 什么时候来的（默认团子没有）
    package var createdAt: Date?
    /// 性格（默认团子是随和）
    package var personality: PetPersonality
    /// 本机还留着原图，可以重新修图
    package var canEditCutout: Bool
    /// 戴着的帽子、眼镜、脖子上的
    package var outfit: Outfit
    /// 照片上找得到眼睛（才戴得上眼镜）
    package var canWearGlasses: Bool
    /// 人设（口头禅、称呼、说话风格……）
    package var persona: PetPersona

    package init(id: UUID = UUID(), name: String, head: CGImage?, hunger: Double, affection: Double, status: DPPetStatus,
                 isDefault: Bool = false, style: PetStyle = .hoodie, timesPetted: Int = 0, foodsEaten: Int = 0,
                 filesEaten: Int = 0, createdAt: Date? = nil, personality: PetPersonality = .easygoing,
                 canEditCutout: Bool = false, outfit: Outfit = Outfit(), canWearGlasses: Bool = true,
                 persona: PetPersona = PetPersona()) {
        self.id = id; self.name = name; self.head = head
        self.hunger = hunger; self.affection = affection; self.status = status
        self.isDefault = isDefault; self.style = BodyCatalog.known(style)
        self.timesPetted = timesPetted; self.foodsEaten = foodsEaten; self.filesEaten = filesEaten
        self.createdAt = createdAt
        self.personality = personality; self.canEditCutout = canEditCutout
        self.outfit = outfit; self.canWearGlasses = canWearGlasses
        self.persona = persona
    }

    /// 一句话心情（和桌面上桌宠说话的口吻一致）
    package var moodLine: String {
        switch status {
        case .sleeping: return Tr.s("pets.mood.sleeping")
        case .docked: return Tr.s("pets.mood.docked")
        case .hidden: return Tr.s("pets.mood.hidden")
        case .stored: return Tr.s("pets.mood.stored")
        case .following: return Tr.s("pets.mood.following")
        case .onDesk: return hunger < 25 ? Tr.s("pets.mood.hungry") : affection > 60 ? Tr.s("pets.mood.clingy") : Tr.s("pets.mood.happy")
        }
    }

    // MARK: 亲密等级

    /// 亲密度每 20 点升一级：Lv 1（0–19）… Lv 5（80–99），满 100 是 Lv 6
    package var level: Int { DPBond.level(affection) }
    package var bondTitle: String { DPBond.title(level) }

    /// 认识第几天（来的那天算第 1 天）；默认团子没有
    package func dayCount(now: Date = Date(), calendar: Calendar = .current) -> Int? {
        guard let createdAt else { return nil }
        let d = calendar.dateComponents([.day], from: calendar.startOfDay(for: createdAt), to: calendar.startOfDay(for: now)).day ?? 0
        return max(1, d + 1)
    }
}

/// 亲密等级：只是把亲密度换个说法，不另外存
package enum DPBond {
    package static let titles = Tr.list("pets.bond.titles")
    package static let maxLevel = titles.count

    package static func level(_ affection: Double) -> Int {
        min(maxLevel, 1 + Int(max(0, affection) / 20))
    }

    package static func title(_ level: Int) -> String { titles[min(max(level, 1), maxLevel) - 1] }

    /// 还差多少亲密度升下一级；满级 nil
    package static func toNext(_ affection: Double) -> Int? {
        let l = level(affection)
        guard l < maxLevel else { return nil }
        return max(1, Int((Double(l * 20) - affection).rounded(.up)))
    }
}
