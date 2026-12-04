import Foundation

/// 一只桌宠的档案（不含图片）
package struct PetProfile: Codable, Identifiable, Equatable {
    package var id: UUID
    package var name: String
    package var style: PetStyle
    package var shirt: RGB
    package var skin: RGB
    package var hasFace: Bool
    /// 生成素材时的抠图算法版本；算法升级后据此自动重新抠图
    package var algo: Int?
    package var createdAt: Date

    package init(id: UUID = UUID(), name: String, style: PetStyle = .chibi, shirt: RGB = PetDefaults.shirt,
                 skin: RGB = PetDefaults.skin, hasFace: Bool = false, algo: Int? = nil, createdAt: Date = Date()) {
        self.id = id; self.name = name; self.style = style; self.shirt = shirt; self.skin = skin
        self.hasFace = hasFace; self.algo = algo; self.createdAt = createdAt
    }
}

/// 全局设置
package struct AppSettings: Codable, Equatable {
    /// 不用时自动躲到侧边
    package var autoHide: Bool
    /// 当前在桌面上的那只
    package var activePetID: UUID?
    /// 被用户关掉的电脑联动（Sensor.id）
    package var disabledSensors: [String]

    package init(autoHide: Bool = true, activePetID: UUID? = nil, disabledSensors: [String] = []) {
        self.autoHide = autoHide; self.activePetID = activePetID; self.disabledSensors = disabledSensors
    }

    // 读的时候缺字段就用默认值：以后加新设置项，旧的 settings.json 依然能读
    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        autoHide = try c.decodeIfPresent(Bool.self, forKey: .autoHide) ?? true
        activePetID = try c.decodeIfPresent(UUID.self, forKey: .activePetID)
        disabledSensors = try c.decodeIfPresent([String].self, forKey: .disabledSensors) ?? []
    }
}
