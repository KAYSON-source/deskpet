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
        if v.isEmpty { return "开发版" }
        return b.isEmpty ? v : "\(v)（\(b)）"
    }

    /// 关于窗口下面的说明（自测也拿它来对）
    static let aboutLines = [
        "朋友照片做成的桌宠。",
        "照片只在这台 Mac 上处理，不上传。",
        "没有账号，不统计你怎么用它。",
        "「会说话」默认关着。用 Apple 本机模型，文字也不离开这台 Mac；"
            + "用 Claude 才会把聊天的文字发给 Anthropic（用你自己填的 Key），照片永远不发。",
    ]

    func showAbout() {
        let p = NSMutableParagraphStyle()
        p.alignment = .center
        p.paragraphSpacing = 4
        let credits = NSAttributedString(string: Self.aboutLines.joined(separator: "\n"), attributes: [
            .font: NSFont.systemFont(ofSize: NSFont.smallSystemFontSize),
            .foregroundColor: NSColor.secondaryLabelColor,
            .paragraphStyle: p,
        ])
        let info = Bundle.main.infoDictionary ?? [:]
        var opts: [NSApplication.AboutPanelOptionKey: Any] = [
            .applicationName: "Tufty",
            .credits: credits,
            .applicationVersion: info["CFBundleShortVersionString"] as? String ?? "开发版",
        ]
        if let b = info["CFBundleVersion"] as? String { opts[.version] = b }
        if !isTestCopy { NSApp.activate(ignoringOtherApps: true) }
        NSApp.orderFrontStandardAboutPanel(options: opts)
    }
}
