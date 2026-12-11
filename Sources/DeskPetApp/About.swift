import AppKit
import PetCore

// 「关于 Tufty」：系统自带的关于窗口（图标、名字、版本），下面加几行隐私说明。
// 第 7 阶段接上自动更新后，这里再放「检查更新…」

extension AppDelegate {
    @objc func showAboutItem() { showAbout() }

    /// 版本号：「1.0（内部版本 108）」；不是从 .app 打开的（开发时直接跑可执行文件）没有版本号
    static var versionText: String {
        let info = Bundle.main.infoDictionary ?? [:]
        let v = info["CFBundleShortVersionString"] as? String ?? ""
        let b = info["CFBundleVersion"] as? String ?? ""
        if v.isEmpty { return Tr.s("about.version.dev") }
        return b.isEmpty ? v : Tr.s("about.version.build", ["版本": v, "内部版本": b])
    }

    /// 关于窗口下面的说明（自测也拿它来对）
    static let aboutLines = Tr.list("about.lines")

    func showAbout() {
        let p = NSMutableParagraphStyle()
        p.alignment = .center
        p.paragraphSpacing = 4
        p.lineBreakStrategy = [.standard, .hangulWordPriority]   // 韩语按词换行，不在词中间断开
        let credits = NSAttributedString(string: Self.aboutLines.joined(separator: "\n"), attributes: [
            .font: NSFont.systemFont(ofSize: NSFont.smallSystemFontSize),
            .foregroundColor: NSColor.secondaryLabelColor,
            .paragraphStyle: p,
        ])
        let info = Bundle.main.infoDictionary ?? [:]
        var opts: [NSApplication.AboutPanelOptionKey: Any] = [
            .applicationName: "Tufty",
            .credits: credits,
            .applicationVersion: info["CFBundleShortVersionString"] as? String ?? Tr.s("about.version.dev"),
        ]
        if let b = info["CFBundleVersion"] as? String { opts[.version] = b }
        if !isTestCopy { NSApp.activate(ignoringOtherApps: true) }
        NSApp.orderFrontStandardAboutPanel(options: opts)
    }
}
