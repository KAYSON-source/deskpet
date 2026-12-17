import AppKit
import SwiftUI
import PetCore

// MARK: - 数据

/// 一种电脑联动在设置页里的样子
package struct DPSensorInfo: Identifiable, Equatable, Sendable {
    package let id: String
    /// 短名字（「离开时睡觉」）
    package let name: String
    /// 一句话说明
    package let detail: String
    package let symbol: String
    /// 需要什么系统权限；nil = 不需要
    package let permission: String?
    package var isOn: Bool

    package init(id: String, name: String, detail: String, symbol: String, permission: String? = nil, isOn: Bool) {
        self.id = id; self.name = name; self.detail = detail; self.symbol = symbol
        self.permission = permission; self.isOn = isOn
    }
}

/// 开机自动启动现在是什么情况（以系统为准）
package enum DPLoginItemState: Equatable, Sendable {
    /// 不是从 DeskPet.app 打开的（直接跑的可执行文件），设不了
    case unavailable
    case off
    case on
    /// 打开了，但还要用户在系统设置里点「允许」
    case needsApproval
}

/// 快捷键现在能不能用
package enum DPHotKeyState: Equatable, Sendable {
    /// 注册好了，在任何 App 里按都有效
    case active
    /// 用户关掉了
    case off
    /// 想用但用不了（被别的 App 占用、测试副本……），附上原因
    case unavailable(String)
}

/// 设置页显示的全部内容。App 每次改完设置都重新拼一份填回来（以真实结果为准，比如快捷键注册失败）
/// 电脑联动的一项（设置页一行：开关 + 演示）
package struct DPLinkInfo: Identifiable, Equatable, Sendable {
    package let id: String
    package let name: String
    package let detail: String
    package let symbol: String
    package let permission: String?
    package var isOn: Bool
    /// 已经能感知到真的事了；false = 还在做，现在只能点「演示」看看
    package let ready: Bool
    /// 要的权限被拒了 / 被收回了：显示「去系统设置打开」
    package var blocked: Bool
    /// 正在等你在系统弹框里点
    package var asking: Bool

    package init(id: String, name: String, detail: String, symbol: String, permission: String? = nil, isOn: Bool, ready: Bool,
                 blocked: Bool = false, asking: Bool = false) {
        self.id = id; self.name = name; self.detail = detail; self.symbol = symbol
        self.permission = permission; self.isOn = isOn; self.ready = ready
        self.blocked = blocked; self.asking = asking
    }

    package init(_ l: PetLink, isOn: Bool, ready: Bool, blocked: Bool = false, asking: Bool = false) {
        self.init(id: l.rawValue, name: l.name, detail: l.detail, symbol: l.symbol, permission: l.permission, isOn: isOn, ready: ready,
                  blocked: blocked, asking: asking)
    }
}

/// 会议提醒里的一个日历（设置里勾选看不看）
package struct DPCalendarInfo: Identifiable, Equatable, Sendable {
    package let id: String
    package let name: String
    package let color: Int
    package var isOn: Bool
    package init(id: String, name: String, color: Int, isOn: Bool) { self.id = id; self.name = name; self.color = color; self.isOn = isOn }
}

/// 「会说话」一块显示的内容
package struct DPVoiceInfo: Equatable, Sendable {
    package var settings = VoiceSettings()
    /// 本机模型现在能不能用、为什么
    package var appleOK = false
    package var appleWhy = ""
    /// 存好的 Key（只露头尾）；nil = 还没填
    package var keyMasked: String?
    /// 刚才存 Key 的结果（「看起来不像 API Key」）
    package var keyNote: String?
    /// 今天、这个月花了多少（「$0.13」）、今天问了几次
    package var spentToday = "$0"
    package var spentMonth = "$0"
    package var requestsToday = 0
    /// 今天花到上限了
    package var overCap = false
    /// 「试一试」正在等回答
    package var trying = false
    /// 「试一试」的结果
    package var tryResult: DPVoiceTry?
    /// 「看看会发什么」：完整的文字；nil = 收着
    package var preview: String?
    /// 测试副本：用假模型（不联网、不花钱）
    package var fake = false
    /// 聊天记录一共几句（全部桌宠）
    package var chatCount = 0
    /// 桌面上每只的事件台词本
    package var books: [DPBookInfo] = []

    package init() {}
}

/// 一只桌宠的事件台词本（设置页显示）
package struct DPBookInfo: Identifiable, Equatable, Sendable {
    package enum State: Equatable, Sendable { case idle, writing, failed(String) }
    package let id: String
    package var name: String
    package var state = State.idle
    /// 有几句；0 = 还没有
    package var count = 0
    /// 「今天 10:32 写好（Claude Opus 5.5）」
    package var written: String?
    /// 还能用（没过期）
    package var usable = false
    /// 给你看的几句
    package var sample: [String] = []
    package init(id: String, name: String) { self.id = id; self.name = name }
}

/// 「试一试」的结果
package struct DPVoiceTry: Equatable, Sendable {
    package var ok: Bool
    /// 它说了什么 / 为什么不行
    package var text: String
    /// 用了多久、多少 token、多少钱
    package var detail: String
    package init(ok: Bool, text: String, detail: String = "") { self.ok = ok; self.text = text; self.detail = detail }
}

/// 设置页「鼠标跟班」里能选的一只（桌面上的）
package struct DPTagalongOption: Identifiable, Equatable, Sendable {
    package let id: UUID
    package let name: String
    package init(id: UUID, name: String) { self.id = id; self.name = name }
}

package struct DPSettingsState: Equatable, Sendable {
    package var themeID: String
    package var petScale: Double
    package var autoHide: Bool
    package var windowPlay: Bool
    package var reminders: ReminderFrequency
    /// 鼠标跟班：谁在当（nil = 不要跟班）、能选谁、多大
    package var tagalongID: UUID?
    package var tagalongOptions: [DPTagalongOption] = []
    package var tagalongSize = TagalongSize.medium
    package var sensors: [DPSensorInfo]
    /// 电脑联动（电脑热、下载、会议……）
    package var links: [DPLinkInfo] = []
    /// 全屏时自动安静
    package var quietInFullscreen = true
    /// 现在正安静着的原因（「全屏中」「开会中」）；nil = 没有
    package var quietNow: String?
    /// 会议提醒：提前几分钟、看哪些日历
    package var calendarLead = 5
    package var calendars: [DPCalendarInfo] = []
    /// 会说话（AI）
    package var voice = DPVoiceInfo()
    package var hotKey: HotKeySpec
    package var hotKeyOn: Bool
    package var hotKeyState: DPHotKeyState
    /// 刚才改快捷键的结果（「⌘K 被占用了，还在用 ⌃⌥P」）；nil = 没什么要说的
    package var hotKeyNote: String?
    package var loginItem: DPLoginItemState
    /// 数据文件夹（显示用，家目录写成 ~）
    package var dataPath: String
    package var version: String
    /// 界面语言（设置里存的；nil = 跟随系统）。换了要重开才生效
    package var language: String?

    /// 能选的语言：nil（跟随系统）+ 文字表里有的
    package var languageChoices: [String?] { [nil] + Tr.available.map { Optional($0) } }
    /// 选的语言和这次运行用的不一样：要重开
    package var languageNeedsRelaunch: Bool { Tr.resolve(language) != Tr.language }

    package init(themeID: String = DPTheme.default.id, petScale: Double = PetSize.standard, autoHide: Bool = true,
                 windowPlay: Bool = true, reminders: ReminderFrequency = .normal, sensors: [DPSensorInfo] = [],
                 links: [DPLinkInfo] = [], quietInFullscreen: Bool = true, quietNow: String? = nil,
                 calendarLead: Int = 5, calendars: [DPCalendarInfo] = [],
                 hotKey: HotKeySpec = .hidePetsDefault, hotKeyOn: Bool = true, hotKeyState: DPHotKeyState = .active,
                 hotKeyNote: String? = nil, loginItem: DPLoginItemState = .off,
                 dataPath: String = "~/Library/Application Support/Tufty", version: String = "") {
        self.themeID = themeID; self.petScale = petScale; self.autoHide = autoHide; self.windowPlay = windowPlay; self.reminders = reminders
        self.sensors = sensors; self.links = links; self.quietInFullscreen = quietInFullscreen; self.quietNow = quietNow
        self.calendarLead = calendarLead; self.calendars = calendars
        self.hotKey = hotKey; self.hotKeyOn = hotKeyOn; self.hotKeyState = hotKeyState
        self.hotKeyNote = hotKeyNote; self.loginItem = loginItem; self.dataPath = dataPath; self.version = version
    }

    /// 快捷键那一行下面的说明
    package var hotKeyDetail: String {
        switch hotKeyState {
        case .active: return Tr.s("settings.hotKey.detail.active", ["快捷键": hotKey.display])
        case .off: return Tr.s("settings.hotKey.detail.off")
        case .unavailable(let why): return why
        }
    }
}

/// 设置页的几个区块（打开时可以直接滚到某一块）
package enum DPSettingsSection: String, CaseIterable, Sendable {
    case appearance, behavior, links, voice, hotKey, general
}

/// 设置页上的操作。界面只发这些，App 去改真正的设置、存盘，再把新的 `DPSettingsState` 填回来
package enum DPSettingsAction: Equatable, Sendable {
    case setTheme(String)
    /// 拖滑块时一直发（done = false，只改桌面上的桌宠），松手时再发一次 done = true（存盘）
    case setPetScale(Double, done: Bool)
    case setAutoHide(Bool)
    case setWindowPlay(Bool)
    case setReminders(ReminderFrequency)
    /// 让哪只当鼠标跟班（nil = 不要跟班）
    case setTagalong(UUID?)
    case setTagalongSize(TagalongSize)
    case setSensor(String, Bool)
    case setLink(String, Bool)
    /// 让桌宠演示一下这项联动的反应（不用真的等电脑发热）
    case demoLink(String)
    /// 权限被拒了：打开系统设置的「隐私与安全性」那一页
    case openLinkPermission(String)
    /// 会议提醒提前几分钟
    case setCalendarLead(Int)
    /// 会议提醒看不看这个日历
    case setCalendarOn(String, Bool)
    case setQuietInFullscreen(Bool)
    // 会说话
    case setVoiceOn(Bool)
    case setVoiceEngine(VoiceEngineKind)
    case setVoiceModel(ClaudeModel)
    /// 每天最多花多少美元；nil = 不设上限
    case setVoiceCap(Double?)
    /// 事件台词能不能带具体内容（文件名、会议标题）
    case setVoiceShare(Bool)
    /// 存 Key（存进钥匙串，不进设置文件）
    case saveVoiceKey(String)
    case deleteVoiceKey
    /// 发一句测试：通了没有、花了多少
    case tryVoice
    /// 打开 / 收起「看看会发什么」
    case toggleVoicePreview
    /// 系统设置 → Apple 智能与 Siri
    case openAppleIntelligenceSettings
    /// 浏览器打开 Claude 控制台建 Key 的页面
    case openClaudeConsole
    /// 清空全部聊天记录
    case clearChats
    /// 马上给桌面上的每只重写台词本
    case rewriteBooks
    case setLoginItem(Bool)
    case openLoginItemSettings
    case setHotKey(HotKeySpec)
    case setHotKeyOn(Bool)
    case resetHotKey
    /// 开始 / 结束录新快捷键：录的时候 App 要先放开旧的（不然按到旧组合键会直接把桌宠藏起来）
    case recordingHotKey(Bool)
    case revealData
    /// 7.5：导出诊断报告（存成文本文件）
    case exportDiagnostics
    /// 再看一遍新手介绍
    case showOnboarding
    case quit
    /// 换界面语言（nil = 跟随系统）
    case setLanguage(String?)
    /// 换了语言后：现在重开
    case relaunch
}

/// 设置页的状态
@MainActor package final class DPSettingsModel: ObservableObject {
    @Published package var state: DPSettingsState
    /// 正在录新的快捷键
    @Published package private(set) var recording = false
    /// 录到的组合键不能用：为什么
    @Published package private(set) var recordProblem: String?
    /// 录的时候已经按住的修饰键（显示「⌃⌥…」）
    @Published package var heldModifiers: [String] = []
    /// 窄窗、侧栏、外部跳转共用选择状态。离开快捷键页前解除按键监听。
    @Published package private(set) var section: DPSettingsSection = .appearance
    package var preview: CGImage?

    package func select(_ target: DPSettingsSection) {
        guard target != section else { return }
        if recording && target != .hotKey { cancelRecording() }
        section = target
    }
    package var perform: (DPSettingsAction) -> Void
    /// 录快捷键时监听本 App 的按键（只在我们自己的窗口里，不是全局监听，不需要权限）
    private var monitor: Any?

    package init(state: DPSettingsState = DPSettingsState(), perform: @escaping (DPSettingsAction) -> Void = { _ in }) {
        self.state = state
        self.perform = perform
    }

    /// 先在界面上改（不用等 App），再交给 App
    package func send(_ a: DPSettingsAction) {
        switch a {
        case .setTheme(let id): state.themeID = id
        case .setPetScale(let v, _): state.petScale = PetSize.clamp(v)
        case .setAutoHide(let on): state.autoHide = on
        case .setWindowPlay(let on): state.windowPlay = on
        case .setReminders(let f): state.reminders = f
        case .setTagalong(let id): state.tagalongID = id
        case .setTagalongSize(let s): state.tagalongSize = s
        case .setSensor(let id, let on):
            if let i = state.sensors.firstIndex(where: { $0.id == id }) { state.sensors[i].isOn = on }
        case .setLink(let id, let on):
            if let i = state.links.firstIndex(where: { $0.id == id }) { state.links[i].isOn = on }
        case .setQuietInFullscreen(let on): state.quietInFullscreen = on
        case .setCalendarLead(let m): state.calendarLead = m
        case .setCalendarOn(let id, let on):
            if let i = state.calendars.firstIndex(where: { $0.id == id }) { state.calendars[i].isOn = on }
        case .demoLink, .openLinkPermission: break
        case .setVoiceOn(let on): state.voice.settings.on = on
        case .setVoiceEngine(let e): state.voice.settings.engine = e; state.voice.tryResult = nil
        case .setVoiceModel(let m): state.voice.settings.model = m; state.voice.tryResult = nil
        case .setVoiceCap(let c): state.voice.settings.dailyCap = c
        case .setVoiceShare(let on): state.voice.settings.shareDetails = on
        case .tryVoice: state.voice.trying = true; state.voice.tryResult = nil
        case .clearChats: state.voice.chatCount = 0
        case .rewriteBooks: break
        case .saveVoiceKey, .deleteVoiceKey, .toggleVoicePreview, .openAppleIntelligenceSettings, .openClaudeConsole: break
        case .setHotKey(let k):
            state.hotKey = k
            state.hotKeyNote = nil
        case .setHotKeyOn(let on):
            state.hotKeyOn = on
            state.hotKeyNote = nil
            if recording { cancelRecording() }
        case .resetHotKey:
            state.hotKey = .hidePetsDefault
            state.hotKeyNote = nil
        case .setLanguage(let l): state.language = l
        case .relaunch: break
        case .setLoginItem, .openLoginItemSettings, .recordingHotKey, .revealData, .exportDiagnostics, .showOnboarding, .quit:
            break
        }
        perform(a)
    }

    // MARK: 录快捷键

    package func startRecording() {
        select(.hotKey)
        guard !recording else { return }
        recording = true
        recordProblem = nil
        heldModifiers = []
        state.hotKeyNote = nil
        perform(.recordingHotKey(true))
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged]) { [weak self] e in
            let info = Key(e)
            let swallow = MainActor.assumeIsolated { self?.handle(info) ?? false }
            return swallow ? nil : e
        }
    }

    /// 录的时候按下的键都归我们（⌘W、⌘Q 也不会关窗口 / 退出）；松开、按住修饰键只用来显示
    /// 返回 true = 这个键吃掉了
    private func handle(_ e: Key) -> Bool {
        guard recording else { return false }
        if !e.isKeyDown {
            heldModifiers = DPHotKeyRecorder.held(e.flags)
            return false
        }
        if e.keyCode == DPHotKeyRecorder.escapeKeyCode && e.flags.intersection([.control, .option, .shift, .command]).isEmpty {
            cancelRecording()
        } else if let k = e.spec {
            record(k)
        }
        return true
    }

    /// 按键事件里用得到的部分（NSEvent 本身不能跨线程传）
    private struct Key: Sendable {
        let isKeyDown: Bool
        let keyCode: Int
        let flags: NSEvent.ModifierFlags
        let spec: HotKeySpec?
        init(_ e: NSEvent) {
            isKeyDown = e.type == .keyDown
            keyCode = Int(e.keyCode)
            flags = e.modifierFlags
            spec = isKeyDown ? DPHotKeyRecorder.spec(e) : nil
        }
    }

    private func stopMonitor() {
        if let m = monitor { NSEvent.removeMonitor(m) }
        monitor = nil
    }

    package func cancelRecording() {
        guard recording else { return }
        stopMonitor()
        recording = false
        recordProblem = nil
        heldModifiers = []
        perform(.recordingHotKey(false))
    }

    /// 按下了一个组合键。能用就换上（返回 true）；不能用就说明原因、继续等下一个
    @discardableResult
    package func record(_ k: HotKeySpec) -> Bool {
        guard recording else { return false }
        if let p = k.problem {
            recordProblem = p
            return false
        }
        stopMonitor()
        recording = false
        recordProblem = nil
        heldModifiers = []
        perform(.recordingHotKey(false))
        if k != state.hotKey || state.hotKeyState != .active { send(.setHotKey(k)) }
        return true
    }

    /// 样板、截图检查用
    package static func preview(_ s: DPSettingsState = .sample) -> DPSettingsModel { DPSettingsModel(state: s) }
}

extension DPSettingsState {
    /// 预览用的一份
    package static var sample: DPSettingsState {
        DPSettingsState(themeID: DP.theme.id, sensors: [
            DPSensorInfo(id: "idle", name: "离开时睡觉", detail: "你离开电脑一会儿它就睡着，回来时醒来打招呼", symbol: "zzz", isOn: true),  // tr:keep 预览、单元测试用的样例数据（真的名字和说明来自 PetSensors）
            DPSensorInfo(id: "lateNight", name: "深夜催你睡觉", detail: "凌晨还在用电脑时，它会催你早点睡", symbol: "moon.stars.fill", isOn: true),  // tr:keep 预览、单元测试用的样例数据（真的名字和说明来自 PetSensors）
        ], version: "0.1.0").withLinks
    }
}

extension DPSettingsState {
    /// 加上全部电脑联动（按默认开关；没做好的标成只能演示）
    var withLinks: DPSettingsState {
        var s = self
        s.links = PetLink.allCases.map { DPLinkInfo($0, isOn: $0.defaultOn, ready: false) }
        return s
    }
}

// MARK: - 按键 → 快捷键

/// 把按下的键翻译成 `HotKeySpec`。键名用键盘上印的样子（P、F5、←、空格）
package enum DPHotKeyRecorder {
    /// Esc：录的时候按它是「算了」
    package static let escapeKeyCode = 53

    /// 只按了修饰键、或者是 Esc 时返回 nil
    package static func spec(keyCode: Int, characters: String?, control: Bool, option: Bool, shift: Bool, command: Bool) -> HotKeySpec? {
        guard keyCode != escapeKeyCode, !modifierKeyCodes.contains(keyCode) else { return nil }
        let name: String
        if let n = specialNames[keyCode] {
            name = n
        } else if let c = characters?.trimmingCharacters(in: .whitespacesAndNewlines), !c.isEmpty,
                  c.unicodeScalars.allSatisfy({ $0.value >= 0x21 && $0.value < 0xF700 }) {
            name = c.uppercased()
        } else {
            return nil
        }
        return HotKeySpec(keyCode: keyCode, key: name, control: control, option: option, shift: shift, command: command)
    }

    /// 从键盘事件翻译。键名用「不按任何修饰键时」打出来的字（⇧1 记成 1，⌥P 记成 P）
    package static func spec(_ e: NSEvent) -> HotKeySpec? {
        let f = e.modifierFlags
        return spec(keyCode: Int(e.keyCode), characters: e.characters(byApplyingModifiers: []),
                    control: f.contains(.control), option: f.contains(.option), shift: f.contains(.shift), command: f.contains(.command))
    }

    /// 按住的修饰键（录的时候实时显示）
    package static func held(_ f: NSEvent.ModifierFlags) -> [String] {
        (f.contains(.control) ? ["⌃"] : []) + (f.contains(.option) ? ["⌥"] : [])
            + (f.contains(.shift) ? ["⇧"] : []) + (f.contains(.command) ? ["⌘"] : [])
    }

    /// ⌘ ⇧ ⌥ ⌃ Fn Caps 本身
    private static let modifierKeyCodes: Set<Int> = [54, 55, 56, 57, 58, 59, 60, 61, 62, 63]

    private static let specialNames: [Int: String] = [
        49: "空格", 36: "↩", 76: "⌤", 48: "⇥", 51: "⌫", 117: "⌦",  // tr:keep 键名存进设置文件、PetCore 拿它比较（systemCommandKeys），是数据
        123: "←", 124: "→", 125: "↓", 126: "↑",
        115: "↖", 119: "↘", 116: "⇞", 121: "⇟",
        122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8",
        101: "F9", 109: "F10", 103: "F11", 111: "F12", 105: "F13", 107: "F14", 113: "F15",
        106: "F16", 64: "F17", 79: "F18", 80: "F19", 90: "F20",
    ]
}
