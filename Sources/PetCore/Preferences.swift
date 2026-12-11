/// 提醒频率：深夜催睡觉、饿了要吃的，多久说一次
package enum ReminderFrequency: String, Codable, CaseIterable, Sendable {
    case fewer, normal, more

    /// 认不出的值按「正常」
    package init(from decoder: Decoder) throws {
        let raw = try decoder.singleValueContainer().decode(String.self)
        self = ReminderFrequency(rawValue: raw) ?? .normal
    }

    package var title: String { Tr.s("frequency.\(rawValue).title") }

    /// 设置页里那行说明
    package var detail: String { Tr.s("frequency.\(rawValue).detail") }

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
            return shift ? Tr.s("pet.shortcut.shiftOnly") : Tr.s("pet.shortcut.needModifier")
        }
        // 只用 ⌘（或 ⌘⇧）+ 常用键：⌘C、⌘⇧Z 这些各个 App 里天天在用，全局占了会出事
        if command && !control && !option {
            let k = key.uppercased()
            if Self.systemCommandKeys.contains(k) {
                return Tr.s("pet.shortcut.common", ["快捷键": "\(shift ? "⌘⇧" : "⌘")\(key)"])
            }
            if shift && ["3", "4", "5"].contains(k) { return Tr.s("pet.shortcut.screenshot", ["快捷键": "⌘⇧\(key)"]) }
        }
        return nil
    }

    /// ⌘ + 这些键是大家每天都在用的（拷贝、粘贴、退出……），不让占
    private static let systemCommandKeys: Set<String> = ["A", "C", "V", "X", "Z", "Q", "W", "S", "N", "O", "P", "F", "H", "M", "T", "R", "⇥", "空格"]  // tr:keep 存在设置里的键名（录快捷键时起的名字），拿来比较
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
        let word = s < 0.95 ? Tr.s("pet.size.smaller") : s > 1.05 ? Tr.s("pet.size.larger") : Tr.s("pet.size.standard")
        return Tr.s("pet.size.label", ["大小": word, "百分比": "\(pct)"])
    }
}

/// 鼠标跟班多大（相对桌宠大小）
package enum TagalongSize: String, Codable, CaseIterable, Sendable {
    case small, medium, large

    package var title: String { Tr.s("tagalongSize.\(rawValue)") }

    /// 桌宠大小乘以这个（中 = 桌宠的三分之一左右；一开始是一半，用下来嫌大，2026-12-08 整体调小）
    package var factor: Double {
        switch self {
        case .small: return 0.25
        case .medium: return 0.35
        case .large: return 0.5
        }
    }
}
