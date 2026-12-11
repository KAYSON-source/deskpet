import AppKit
import PetCore

/// 界面语言（多语言 L2）。
/// 文字表的语言由 Tr 管；系统自带的部分（打开文件的面板、权限弹窗、拼写菜单……）跟着 App 的 AppleLanguages 走，
/// 所以正式运行时把它设成同一种语言。数据副本（自测、截图）上不写，免得改到用户真的偏好设置——自测要换语言用 TUFTY_LANG
enum LanguageSetup {
    /// 这次运行能不能写偏好设置
    static var mayWriteDefaults: Bool {
        let env = ProcessInfo.processInfo.environment
        return env["DESKPET_DATA_DIR"] == nil && env["DESKPET_SUPPORT_DIR"] == nil
            && Bundle.main.bundleURL.pathExtension == "app"
    }

    static func start(setting: String?) {
        Tr.use(setting)
        syncSystemLanguage(setting)
    }

    /// 选了语言：系统部分也用它；跟随系统：去掉，交给系统
    static func syncSystemLanguage(_ setting: String?) {
        guard mayWriteDefaults else { return }
        if let s = setting, !s.isEmpty, Tr.available.contains(s) {
            UserDefaults.standard.set([s], forKey: "AppleLanguages")
        } else {
            UserDefaults.standard.removeObject(forKey: "AppleLanguages")
        }
    }

    /// 重开 App（换语言后）：等这个进程退出再打开同一个 App 包
    @MainActor static func relaunch() {
        guard Bundle.main.bundleURL.pathExtension == "app" else { NSApp.terminate(nil); return }
        let path = Bundle.main.bundleURL.path
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "while /bin/kill -0 \(ProcessInfo.processInfo.processIdentifier) 2>/dev/null; do /bin/sleep 0.2; done; /usr/bin/open \"$0\"", path]
        try? p.run()
        NSApp.terminate(nil)
    }
}
