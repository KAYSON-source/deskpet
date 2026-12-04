import Foundation
import ServiceManagement

/// 开机自动启动（系统设置 → 通用 → 登录项）。状态以系统为准，不另外存
@MainActor enum LoginItem {
    /// 只有从 DeskPet.app 启动时才能设置（直接跑 .build 里的可执行文件不行）
    static var available: Bool { Bundle.main.bundleURL.pathExtension == "app" }
    static var isOn: Bool { SMAppService.mainApp.status == .enabled }
    static var needsApproval: Bool { SMAppService.mainApp.status == .requiresApproval }

    static func set(_ on: Bool) throws {
        if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
    }

    static func openSystemSettings() { SMAppService.openSystemSettingsLoginItems() }
}
