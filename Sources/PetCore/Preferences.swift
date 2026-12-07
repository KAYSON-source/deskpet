/// 提醒频率：深夜催睡觉、饿了要吃的，多久说一次
package enum ReminderFrequency: String, Codable, CaseIterable, Sendable {
    case fewer, normal, more

    /// 认不出的值按「正常」
    package init(from decoder: Decoder) throws {
        let raw = try decoder.singleValueContainer().decode(String.self)
        self = ReminderFrequency(rawValue: raw) ?? .normal
    }

    package var title: String {
        switch self {
        case .fewer: return "少一点"
        case .normal: return "正常"
        case .more: return "多一点"
        }
    }

    /// 设置页里那行说明
    package var detail: String {
        switch self {
        case .fewer: return "深夜每 45 分钟催一次，饿了每 4 分钟念叨一次"
        case .normal: return "深夜每 15 分钟催一次，饿了每 90 秒念叨一次"
        case .more: return "深夜每 8 分钟催一次，饿了每 45 秒念叨一次"
        }
    }

    /// 深夜催睡觉的间隔（秒）
    package var lateNightCooldown: Double {
        switch self {
        case .fewer: return 2700
        case .normal: return 900
        case .more: return 480
        }
    }

    /// 饿了念叨的间隔（秒）
    package var hungerInterval: Double {
        switch self {
        case .fewer: return 240
        case .normal: return 90
        case .more: return 45
        }
    }
}

/// 一个全局快捷键：按键 + 修饰键。不依赖 AppKit，存在设置里
package struct HotKeySpec: Codable, Equatable, Sendable {
    /// 键盘上那个键的编号（Carbon 的 kVK_*，和输入法、键盘布局无关）
    package var keyCode: Int
    /// 显示用的键名（P、F5、空格……）
    package var key: String
    package var control: Bool
    package var option: Bool
    package var shift: Bool
    package var command: Bool

    package init(keyCode: Int, key: String, control: Bool = false, option: Bool = false, shift: Bool = false, command: Bool = false) {
        self.keyCode = keyCode; self.key = key
        self.control = control; self.option = option; self.shift = shift; self.command = command
    }

    /// 默认：⌃⌥P 隐藏 / 显示全部桌宠
    package static let hidePetsDefault = HotKeySpec(keyCode: 35, key: "P", control: true, option: true)

    /// 键帽：⌃ ⌥ ⇧ ⌘ 的顺序和系统菜单一样，最后是键
    package var caps: [String] {
        (control ? ["⌃"] : []) + (option ? ["⌥"] : []) + (shift ? ["⇧"] : []) + (command ? ["⌘"] : []) + [key]
    }

    package var display: String { caps.joined() }

    /// 为什么不能用（nil = 能用）。全局快捷键至少要有 ⌃ ⌥ ⌘ 之一，不然平时打字就会触发
    package var problem: String? {
        if !(control || option || command) {
            return shift ? "只加 ⇧ 不够，打大写字母时就会触发。再加上 ⌃、⌥ 或 ⌘" : "要加上 ⌃、⌥ 或 ⌘，不然平时打字就会触发"
        }
        // 只用 ⌘（或 ⌘⇧）+ 常用键：⌘C、⌘⇧Z 这些各个 App 里天天在用，全局占了会出事
        if command && !control && !option {
            let k = key.uppercased()
            if Self.systemCommandKeys.contains(k) {
                return "\(shift ? "⌘⇧" : "⌘")\(key) 是常用的快捷键，换一个吧（可以加上 ⌃ 或 ⌥）"
            }
            if shift && ["3", "4", "5"].contains(k) { return "⌘⇧\(key) 是系统截屏，换一个吧" }
        }
        return nil
    }

    /// ⌘ + 这些键是大家每天都在用的（拷贝、粘贴、退出……），不让占
    private static let systemCommandKeys: Set<String> = ["A", "C", "V", "X", "Z", "Q", "W", "S", "N", "O", "P", "F", "H", "M", "T", "R", "⇥", "空格"]
}

/// 桌宠大小
package enum PetSize {
    package static let range: ClosedRange<Double> = 0.7...1.5
    package static let standard = 1.0

    /// 夹在范围里，并且对齐到 0.05（滑块拖出来的小数不会存一长串）
    package static func clamp(_ s: Double) -> Double {
        guard s.isFinite else { return standard }
        return (min(max(s, range.lowerBound), range.upperBound) * 20).rounded() / 20
    }

    /// 给人看的：小 / 标准 / 大 + 百分比
    package static func label(_ s: Double) -> String {
        let pct = Int((s * 100).rounded())
        let word = s < 0.95 ? "小一点" : s > 1.05 ? "大一点" : "标准"
        return "\(word) · \(pct)%"
    }
}

/// 鼠标跟班多大（相对桌宠大小）
package enum TagalongSize: String, Codable, CaseIterable, Sendable {
    case small, medium, large

    package var title: String {
        switch self {
        case .small: return "小"
        case .medium: return "中"
        case .large: return "大"
        }
    }

    /// 桌宠大小乘以这个（中 = 桌宠的三分之一左右；一开始是一半，用下来嫌大，2026-12-08 整体调小）
    package var factor: Double {
        switch self {
        case .small: return 0.25
        case .medium: return 0.35
        case .large: return 0.5
        }
    }
}
