import Foundation

// 7.5「出问题时」：不接任何第三方统计、崩溃服务。
// - 崩溃：macOS 自己会在 ~/Library/Logs/DiagnosticReports 里记一份（Tufty-日期.ips），这里只负责找、读、摘要
// - 运行记录：App 自己在数据文件夹的 logs/tufty.log 记几行（启动、版本、出错），不记名字、聊天、文件名
// - 诊断报告：用户在菜单里点「导出诊断报告…」才生成，一个纯文本文件，打开就能看到里面有什么，发不发由用户决定
// 这些都是纯逻辑（读写的文件夹都能注入），可以直接测试

// MARK: - 运行记录

/// 写在 <数据文件夹>/logs/tufty.log，超过 200 KB 换一个新文件（旧的改名成 tufty.log.1，只留一份）
package final class DiagLog: @unchecked Sendable {
    package let url: URL
    private let maxBytes: Int
    private let lock = NSLock()

    package init(dir: URL, maxBytes: Int = 200_000) {
        url = dir.appendingPathComponent("tufty.log")
        self.maxBytes = maxBytes
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    }

    private static let stamp: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        return f
    }()

    /// 记一行。不要把桌宠名字、聊天内容、文件名写进来（导出时虽然还会再过滤一遍）
    package func write(_ line: String, now: Date = Date()) {
        lock.lock(); defer { lock.unlock() }
        let text = "\(Self.stamp.string(from: now))  \(line.replacingOccurrences(of: "\n", with: " "))\n"
        let fm = FileManager.default
        if let size = (try? fm.attributesOfItem(atPath: url.path))?[.size] as? Int, size + text.utf8.count > maxBytes {
            let old = url.appendingPathExtension("1")
            try? fm.removeItem(at: old)
            try? fm.moveItem(at: url, to: old)
        }
        if let h = try? FileHandle(forWritingTo: url) {
            h.seekToEndOfFile()
            h.write(Data(text.utf8))
            try? h.close()
        } else {
            try? Data(text.utf8).write(to: url)
        }
    }

    /// 最后几行（旧文件接在前面）
    package func tail(_ n: Int) -> [String] {
        lock.lock(); defer { lock.unlock() }
        let old = (try? String(contentsOf: url.appendingPathExtension("1"), encoding: .utf8)) ?? ""
        let cur = (try? String(contentsOf: url, encoding: .utf8)) ?? ""
        let lines = (old + cur).split(separator: "\n", omittingEmptySubsequences: true).map(String.init)
        return Array(lines.suffix(n))
    }
}

// MARK: - 崩溃记录

/// 系统写的一份崩溃记录（.ips）里我们要的那几样。原文件里还有机器编号、指令字节这些，都不要
package struct CrashReport: Equatable, Sendable {
    package var file: String
    package var time: Date
    package var appVersion: String
    package var os: String
    package var exception: String
    package var reason: String
    /// 崩的是哪个可执行文件（系统已经把用户名换成 USER、把中间一些文件夹换成 *）
    package var procPath: String
    /// 出事那条线程最上面几层：「函数  （模块  文件:行）」
    package var frames: [String]

    /// .ips：第一行是一段小 JSON（App 名、时间、系统版本），后面是一整段大 JSON
    package static func parse(_ data: Data, file: String) -> CrashReport? {
        guard let text = String(data: data, encoding: .utf8),
              let nl = text.firstIndex(of: "\n"),
              let head = try? JSONSerialization.jsonObject(with: Data(text[..<nl].utf8)) as? [String: Any],
              let body = try? JSONSerialization.jsonObject(with: Data(text[text.index(after: nl)...].utf8)) as? [String: Any]
        else { return nil }
        let ts = head["timestamp"] as? String ?? ""
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss.SS Z"
        let time = f.date(from: ts) ?? Date(timeIntervalSince1970: 0)

        let bundle = body["bundleInfo"] as? [String: Any]
        let v = bundle?["CFBundleShortVersionString"] as? String ?? head["app_version"] as? String ?? ""
        let b = bundle?["CFBundleVersion"] as? String ?? head["build_version"] as? String ?? ""
        let version = v.isEmpty ? "开发版" : (b.isEmpty ? v : "\(v)（\(b)）")

        let exc = body["exception"] as? [String: Any]
        let exception = [exc?["type"] as? String, exc?["signal"] as? String].compactMap { $0 }.joined(separator: " / ")
        var reasons: [String] = []
        if let t = body["termination"] as? [String: Any], let ind = t["indicator"] as? String { reasons.append(ind) }
        // 「应用自己说的原因」：Swift 的 fatalError、越界这些会写在这里
        if let asi = body["asi"] as? [String: [String]] { reasons += asi.values.flatMap { $0 } }

        var frames: [String] = []
        let images = body["usedImages"] as? [[String: Any]] ?? []
        if let threads = body["threads"] as? [[String: Any]],
           let crashed = threads.first(where: { $0["triggered"] as? Bool == true }) ?? threads.first,
           let fs = crashed["frames"] as? [[String: Any]] {
            for fr in fs.prefix(24) {
                let sym = fr["symbol"] as? String ?? "?"
                let img = (fr["imageIndex"] as? Int).flatMap { $0 < images.count ? images[$0]["name"] as? String : nil } ?? "?"
                var at = img
                if let src = fr["sourceFile"] as? String, !src.hasPrefix("<") {
                    at += "  \((src as NSString).lastPathComponent)"
                    if let line = fr["sourceLine"] as? Int { at += ":\(line)" }
                }
                frames.append("\(sym)  （\(at)）")
            }
        }
        let os = head["os_version"] as? String ?? ""
        return CrashReport(file: file, time: time, appVersion: version, os: os, exception: exception,
                           reason: reasons.joined(separator: "；"), procPath: body["procPath"] as? String ?? "", frames: frames)
    }

    /// 是不是同一个地方的 Tufty 崩的（装在「应用程序」里的那份不管开发时、自测时别处的那些）。
    /// 系统记的路径里用户名换成了 USER、有的文件夹换成了 *，按通配符比
    package func isFrom(executable: String, home: String) -> Bool {
        guard !procPath.isEmpty else { return true }
        var exe = executable
        if !home.isEmpty, exe.hasPrefix(home) { exe = "/Users/USER" + exe.dropFirst(home.count) }
        return procPath == exe || fnmatch(procPath, exe, 0) == 0
    }

    /// 文件夹里这个 App 的崩溃记录，新的在前；since 之后的才要（nil = 都要）；
    /// executable 给了就只要这个位置的 Tufty 崩的
    package static func find(in dir: URL, app: String, since: Date? = nil, limit: Int = 5,
                             executable: String? = nil, home: String = "") -> [CrashReport] {
        let fm = FileManager.default
        let names = ((try? fm.contentsOfDirectory(atPath: dir.path)) ?? [])
            .filter { $0.hasPrefix(app + "-") && $0.hasSuffix(".ips") }
        let reports = names.compactMap { n -> CrashReport? in
            guard let d = try? Data(contentsOf: dir.appendingPathComponent(n)) else { return nil }
            return parse(d, file: n)
        }
        return Array(reports.filter { since == nil || $0.time > since! }
            .filter { r in executable.map { r.isFrom(executable: $0, home: home) } ?? true }
            .sorted { $0.time > $1.time }.prefix(limit))
    }

    /// 系统放崩溃记录的地方
    package static var systemDir: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/DiagnosticReports", isDirectory: true)
    }
}

// MARK: - 诊断报告

package enum DiagReport {
    /// 这台电脑和 App 的基本情况
    package struct Machine: Sendable {
        package var appVersion: String
        package var os: String
        package var model: String
        package var screens: [String]
        package var language: String
        package init(appVersion: String, os: String, model: String, screens: [String], language: String) {
            self.appVersion = appVersion; self.os = os; self.model = model; self.screens = screens; self.language = language
        }
    }

    /// 设置：只写开关、数字、选项，不写名字、日历名字、聊天、花了多少钱
    package static func settingsLines(_ s: AppSettings, petCount: Int) -> [String] {
        let links = PetLink.allCases.map { "\($0.name) \(s.isOn($0) ? "开" : "关")" }.joined(separator: "、")
        return [
            "桌宠 \(petCount) 只，桌面上 \(s.activePetIDs.count) 只\(s.petsHidden ? "（全部隐藏中）" : "")",
            "风格 \(s.themeID)，大小 \(String(format: "%.2f", s.petScale))，提醒 \(s.reminders.rawValue)",
            "自动躲边 \(s.autoHide ? "开" : "关")，在窗口上玩 \(s.windowPlay ? "开" : "关")，全屏时安静 \(s.quietInFullscreen ? "开" : "关")",
            "隐藏快捷键 \(s.hideHotKeyOn ? s.hideHotKey.display : "关")",
            "鼠标跟班 \(s.tagalongOn ? "开（\(s.tagalongSize.title)）" : "关")",
            "会说话 \(s.voice.on ? "开（\(s.voice.engine.title)\(s.voice.engine == .claude ? " \(s.voice.model.title)" : "")）" : "关")",
            "电脑联动：\(links)",
            "看过新手介绍 \(s.onboarded ? "是" : "否")",
        ]
    }

    /// 把不该出去的东西换掉：家目录、用户名、桌宠名字（两个字以上的，一个字的换了会把别的字也弄坏）
    package static func redact(_ text: String, home: String, user: String, names: [String]) -> String {
        var t = text
        if !home.isEmpty { t = t.replacingOccurrences(of: home, with: "~") }
        if user.count >= 2 {
            t = t.replacingOccurrences(of: "/Users/\(user)", with: "/Users/USER")
        }
        for n in Set(names).sorted(by: { $0.count > $1.count }) where n.count >= 2 {
            t = t.replacingOccurrences(of: n, with: "（桌宠名）")
        }
        return t
    }

    /// 整份报告（纯文本）
    package static func build(machine m: Machine, settings: [String], log: [String], crashes: [CrashReport],
                              now: Date, home: String, user: String, petNames: [String]) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        var out: [String] = []
        out.append("Tufty 诊断报告")
        out.append("生成时间 \(f.string(from: now))")
        out.append("")
        out.append("这份报告里有：App 和系统版本、设置里的开关、最近的运行记录、最近的崩溃摘要。")
        out.append("没有：照片、桌宠名字、聊天内容、API Key、文件名、日历内容。名字和你的用户名都已经换掉了。")
        out.append("要不要发给开发者，由你决定。")
        out.append("")
        out.append("【基本情况】")
        out.append("Tufty \(m.appVersion)")
        out.append("系统 \(m.os)")
        out.append("机型 \(m.model)")
        out.append("屏幕 \(m.screens.joined(separator: "；"))")
        out.append("语言 \(m.language)")
        out.append("")
        out.append("【设置】")
        out += settings
        out.append("")
        out.append("【最近的崩溃】")
        if crashes.isEmpty { out.append("没有") }
        for c in crashes {
            out.append("— \(f.string(from: c.time))  Tufty \(c.appVersion)  \(c.os)")
            if !c.exception.isEmpty { out.append("  异常：\(c.exception)") }
            if !c.reason.isEmpty { out.append("  原因：\(c.reason)") }
            for (i, fr) in c.frames.enumerated() { out.append("  \(i)  \(fr)") }
        }
        out.append("")
        out.append("【最近的运行记录】")
        if log.isEmpty { out.append("没有") }
        out += log
        out.append("")
        return redact(out.joined(separator: "\n"), home: home, user: user, names: petNames)
    }

    /// 默认文件名
    package static func fileName(now: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HHmm"
        return "Tufty 诊断报告 \(f.string(from: now)).txt"
    }
}
