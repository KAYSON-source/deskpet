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
    /// 性格；旧档案没有这一项 = 随和
    package var personality: PetPersonality?
    /// 装扮；旧档案没有这一项 = 什么都没戴
    package var outfit: Outfit?
    /// 人设（口头禅、称呼……）；旧档案没有这一项 = 空的
    package var persona: PetPersona?
    /// 从桌宠包导入的：最早那只的 id（查重用；自己做的是 nil）
    package var origin: UUID?

    package init(id: UUID = UUID(), name: String, style: PetStyle = .hoodie, shirt: RGB = PetDefaults.shirt,
                 skin: RGB = PetDefaults.skin, hasFace: Bool = false, algo: Int? = nil, createdAt: Date = Date(),
                 personality: PetPersonality? = nil, outfit: Outfit? = nil, persona: PetPersona? = nil) {
        self.id = id; self.name = name; self.style = style; self.shirt = shirt; self.skin = skin
        self.hasFace = hasFace; self.algo = algo; self.createdAt = createdAt; self.personality = personality
        self.outfit = outfit; self.persona = persona
    }

    /// 实际戴着的（没设过 = 什么都没戴）
    package var wearing: Outfit { outfit ?? Outfit() }

    /// 实际用的性格（没设过 = 随和）
    package var temper: PetPersonality { personality ?? .easygoing }
    /// 实际的人设（没设过 = 空的）
    package var voice: PetPersona { persona ?? PetPersona() }
}

/// 全局设置
package struct AppSettings: Codable, Equatable {
    /// 不用时自动躲到侧边
    package var autoHide: Bool
    /// 在别的 App 的窗口顶上走、坐、跳上去
    package var windowPlay: Bool
    /// 现在在桌面上的桌宠（按上场顺序）
    package var activePetIDs: [UUID]
    /// 被用户关掉的电脑联动（Sensor.id）
    package var disabledSensors: [String]
    /// 桌宠全部隐藏了（只剩菜单栏图标）。重启后依然隐藏
    package var petsHidden: Bool
    /// 界面风格（DPTheme.id）。认不出的值按默认风格处理
    package var themeID: String
    /// 桌宠大小（1 = 标准，见 `PetSize`）
    package var petScale: Double
    /// 提醒频率
    package var reminders: ReminderFrequency
    /// 隐藏 / 显示全部桌宠的全局快捷键
    package var hideHotKey: HotKeySpec
    /// 快捷键开着（关掉就不注册，不占用这个组合键）
    package var hideHotKeyOn: Bool
    /// 看过（或者跳过了）首次启动的介绍
    package var onboarded: Bool
    /// 电脑联动各项的开关（PetLink.rawValue → 开 / 关）。没设过的按 PetLink.defaultOn
    package var linkSwitches: [String: Bool] = [:]
    /// 全屏（看视频、演示、全屏游戏）时桌宠自动安静
    package var quietInFullscreen = true
    /// 番茄钟（正在走的那一段、今天完成几个）：App 重开后接着算
    package var pomodoro = Pomodoro()
    /// 会议提醒：提前几分钟
    package var calendarLead = 5
    /// 会议提醒：不看的日历（默认都看）
    package var calendarsOff: [String] = []
    /// 会说话（第 4 阶段）：开没开、用哪个模型、每天上限……（API Key 不在这里，在钥匙串）
    package var voice = VoiceSettings()
    /// 会说话花了多少钱（今天、这个月）
    package var voiceSpend = VoiceLedger()
    /// 今天的几件小事各几次（聊天时告诉模型；只有次数）
    package var today = DayTally()
    /// 鼠标跟班开着（第 6 阶段）。重启后还是它当跟班
    package var tagalongOn = false
    /// 哪一只当跟班；nil = 默认的团子（还没做桌宠时）
    package var tagalongID: UUID?
    package var defaultPetStyle: PetStyle = .hoodie
    /// 跟班多大
    package var tagalongSize = TagalongSize.medium
    /// 7.5：看过的最新一次崩溃（之后又崩了，下次打开时桌宠提一句「可以导出诊断报告」）
    package var seenCrashAt: Date?
    /// 界面语言（多语言 L2）：nil = 跟随系统；"zh-Hans" / "ko" / "en"。换了要重开 App 才生效
    package var language: String?

    /// 这项联动开着吗
    package func isOn(_ l: PetLink) -> Bool { linkSwitches[l.rawValue] ?? l.defaultOn }

    package init(autoHide: Bool = true, activePetIDs: [UUID] = [], disabledSensors: [String] = [], petsHidden: Bool = false,
                 themeID: String = "mist", petScale: Double = PetSize.standard, reminders: ReminderFrequency = .normal,
                 hideHotKey: HotKeySpec = .hidePetsDefault, hideHotKeyOn: Bool = true, onboarded: Bool = false,
                 windowPlay: Bool = true) {
        self.autoHide = autoHide; self.windowPlay = windowPlay; self.activePetIDs = activePetIDs; self.disabledSensors = disabledSensors
        self.petsHidden = petsHidden; self.themeID = themeID
        self.petScale = PetSize.clamp(petScale); self.reminders = reminders
        self.hideHotKey = hideHotKey; self.hideHotKeyOn = hideHotKeyOn
        self.onboarded = onboarded
    }

    /// 启动时要不要打开新手介绍：没看过，而且一只桌宠都还没做（老用户升级上来不打扰）
    package static func needsOnboarding(_ s: AppSettings, petCount: Int) -> Bool { !s.onboarded && petCount == 0 }

    private enum CodingKeys: String, CodingKey {
        case autoHide, activePetIDs, disabledSensors, petsHidden, themeID
        case petScale, reminders, hideHotKey, hideHotKeyOn, onboarded, windowPlay, linkSwitches, quietInFullscreen, pomodoro, calendarLead, calendarsOff
        case voice, voiceSpend, today
        case tagalongOn, tagalongID, tagalongSize, defaultPetStyle
        case seenCrashAt, seenCrashSeconds
        case language
        case activePetID    // 旧版（只能放一只）的字段，只读不写
    }

    // 读的时候缺字段就用默认值：以后加新设置项，旧的 settings.json 依然能读
    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        autoHide = (try? c.decode(Bool.self, forKey: .autoHide)) ?? true
        var seen = Set<UUID>()
        if let ids = try? c.decode([String].self, forKey: .activePetIDs) {
            activePetIDs = ids.compactMap(UUID.init(uuidString:)).filter { seen.insert($0).inserted }
        } else {
            activePetIDs = (try? c.decode(UUID.self, forKey: .activePetID)).map { [$0] } ?? []
        }
        disabledSensors = (try? c.decode([String].self, forKey: .disabledSensors)) ?? []
        petsHidden = (try? c.decode(Bool.self, forKey: .petsHidden)) ?? c.contains(.petsHidden)
        themeID = (try? c.decode(String.self, forKey: .themeID)) ?? "mist"
        petScale = PetSize.clamp((try? c.decodeIfPresent(Double.self, forKey: .petScale)) ?? PetSize.standard)
        reminders = (try? c.decodeIfPresent(ReminderFrequency.self, forKey: .reminders)) ?? .normal
        // 存坏了的快捷键（缺字段、改了以后不合规）就用默认的，不让整个设置读不出来
        let hk = (try? c.decodeIfPresent(HotKeySpec.self, forKey: .hideHotKey)) ?? nil
        hideHotKey = hk.flatMap { $0.problem == nil ? $0 : nil } ?? .hidePetsDefault
        hideHotKeyOn = (try? c.decodeIfPresent(Bool.self, forKey: .hideHotKeyOn)) ?? true
        onboarded = (try? c.decodeIfPresent(Bool.self, forKey: .onboarded)) ?? false
        windowPlay = (try? c.decodeIfPresent(Bool.self, forKey: .windowPlay)) ?? true
        linkSwitches = (try? c.decodeIfPresent([String: Bool].self, forKey: .linkSwitches)) ?? [:]
        quietInFullscreen = (try? c.decodeIfPresent(Bool.self, forKey: .quietInFullscreen)) ?? true
        pomodoro = (try? c.decodeIfPresent(Pomodoro.self, forKey: .pomodoro)) ?? Pomodoro()
        calendarLead = (try? c.decodeIfPresent(Int.self, forKey: .calendarLead)) ?? 5
        calendarsOff = (try? c.decodeIfPresent([String].self, forKey: .calendarsOff)) ?? []
        voice = (try? c.decodeIfPresent(VoiceSettings.self, forKey: .voice)) ?? VoiceSettings()
        voiceSpend = (try? c.decodeIfPresent(VoiceLedger.self, forKey: .voiceSpend)) ?? VoiceLedger()
        today = (try? c.decodeIfPresent(DayTally.self, forKey: .today)) ?? DayTally()
        tagalongOn = (try? c.decodeIfPresent(Bool.self, forKey: .tagalongOn)) ?? false
        tagalongID = (try? c.decodeIfPresent(UUID.self, forKey: .tagalongID)) ?? nil
        defaultPetStyle = (try? c.decode(PetStyle.self, forKey: .defaultPetStyle)) ?? .hoodie
        tagalongSize = (try? c.decodeIfPresent(TagalongSize.self, forKey: .tagalongSize)) ?? .medium
        seenCrashAt = (try? c.decode(Double.self, forKey: .seenCrashSeconds)).map(Date.init(timeIntervalSince1970:))
            ?? (try? c.decode(Date.self, forKey: .seenCrashAt))
        language = (try? c.decodeIfPresent(String.self, forKey: .language)) ?? nil
    }

    package func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(autoHide, forKey: .autoHide)
        try c.encode(activePetIDs, forKey: .activePetIDs)
        try c.encode(disabledSensors, forKey: .disabledSensors)
        try c.encode(petsHidden, forKey: .petsHidden)
        try c.encode(themeID, forKey: .themeID)
        try c.encode(petScale, forKey: .petScale)
        try c.encode(reminders, forKey: .reminders)
        try c.encode(hideHotKey, forKey: .hideHotKey)
        try c.encode(hideHotKeyOn, forKey: .hideHotKeyOn)
        try c.encode(onboarded, forKey: .onboarded)
        try c.encode(windowPlay, forKey: .windowPlay)
        try c.encode(linkSwitches, forKey: .linkSwitches)
        try c.encode(quietInFullscreen, forKey: .quietInFullscreen)
        try c.encode(pomodoro, forKey: .pomodoro)
        try c.encode(calendarLead, forKey: .calendarLead)
        try c.encode(calendarsOff, forKey: .calendarsOff)
        try c.encode(voice, forKey: .voice)
        try c.encode(voiceSpend, forKey: .voiceSpend)
        try c.encode(today, forKey: .today)
        try c.encode(tagalongOn, forKey: .tagalongOn)
        try c.encodeIfPresent(tagalongID, forKey: .tagalongID)
        try c.encode(defaultPetStyle, forKey: .defaultPetStyle)
        try c.encode(tagalongSize, forKey: .tagalongSize)
        try c.encodeIfPresent(seenCrashAt, forKey: .seenCrashAt)
        try c.encodeIfPresent(seenCrashAt?.timeIntervalSince1970, forKey: .seenCrashSeconds)
        try c.encodeIfPresent(language, forKey: .language)
    }
}
