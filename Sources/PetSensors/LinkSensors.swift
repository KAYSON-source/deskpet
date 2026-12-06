import AppKit
import CoreAudio
import IOKit.ps
import PetCore

// 电脑联动的感官：定时读系统状态（或者听系统通知），喂给 LinkRules 里的规则，有事就发出去。
// 这几项不需要任何系统权限：CPU 占用、发热等级、电量、前台 App、麦克风「在不在用」、剪贴板计数、Spotlight 的截图标记、按键计数

/// 一项电脑联动的感官。和 Sensor 不同：开关在设置页「电脑联动」那九项里（PetLink），不单独列
@MainActor package protocol LinkSensor: AnyObject {
    var link: PetLink { get }
    /// 这台 Mac 上有没有这回事（台式机没有电池）
    var available: Bool { get }
    func start(publish: @escaping (Happening) -> Void)
    func stop()
}

package extension LinkSensor {
    var available: Bool { true }
}

/// 要系统权限的感官（「下载」文件夹、日历）：打开开关时先问，被拒了开关回到关
@MainActor package protocol PermissionedSensor: LinkSensor {
    /// 现在能不能读（第一次会弹系统的权限框；在后台线程问，问完回到主线程）
    func requestAccess(_ done: @escaping @MainActor (Bool) -> Void)
    /// 上次读的时候被系统挡住了（权限被收回）
    var blocked: Bool { get }
}

/// 管理电脑联动的感官：按设置开关，事件包成 PetEvent.computer 发到总线上
@MainActor package final class LinkHub {
    package let bus: EventBus
    package private(set) var sensors: [LinkSensor]
    private var running: Set<PetLink> = []

    package init(bus: EventBus, sensors: [LinkSensor]) {
        self.bus = bus
        self.sensors = sensors
    }

    /// - downloads: 看哪个文件夹（默认是你的「下载」；自测、数据副本用临时文件夹）
    /// - calendar: 日程从哪来（系统日历；自测、数据副本用假日程）
    package static func standard(bus: EventBus, downloads: URL, calendar: CalendarSource) -> LinkHub {
        LinkHub(bus: bus, sensors: [HeatSensor(), BatterySensor(), AppsSensor(), CopySensor(), ScreenshotSensor(),
                                    DownloadsSensor(folder: downloads), CalendarSensor(source: calendar), TypingSensor()])
    }

    /// 打字节奏的感官（自测换成假的计数器用）
    package var typing: TypingSensor? { sensor(.typing) as? TypingSensor }

    /// 会议提醒的感官（设置里改提前几分钟、看哪些日历用）
    package var calendar: CalendarSensor? { sensor(.calendar) as? CalendarSensor }

    package func sensor(_ l: PetLink) -> LinkSensor? { sensors.first { $0.link == l } }

    /// 这项要不要系统权限
    package func needsPermission(_ l: PetLink) -> Bool { sensor(l) is PermissionedSensor }

    /// 打开要权限的一项：先问系统，拿到了才启动。done(拿到没)
    package func requestAndEnable(_ l: PetLink, _ done: @escaping @MainActor (Bool) -> Void) {
        guard let p = sensor(l) as? PermissionedSensor else { setEnabled(l, true); done(true); return }
        p.requestAccess { [weak self] ok in
            self?.setEnabled(l, ok)        // 被拒了：正在跑的也停下
            done(ok)
        }
    }

    /// 被系统挡住的（设置页提示去系统设置打开）
    package var blocked: Set<PetLink> { Set(sensors.compactMap { ($0 as? PermissionedSensor)?.blocked == true ? $0.link : nil }) }

    /// 已经有感官的联动（其余的只能演示）
    package var ready: Set<PetLink> { Set(sensors.filter(\.available).map(\.link)) }
    /// 有这一项、但这台 Mac 用不上（台式机的电量）
    package var unavailable: Set<PetLink> { Set(sensors.filter { !$0.available }.map(\.link)) }

    package func isEnabled(_ l: PetLink) -> Bool { running.contains(l) }

    package func setEnabled(_ l: PetLink, _ on: Bool) {
        guard let s = sensors.first(where: { $0.link == l }), s.available, on != running.contains(l) else { return }
        if on {
            running.insert(l)
            s.start { [weak self] h in self?.bus.publish(.computer(h)) }
        } else {
            running.remove(l)
            s.stop()
        }
    }
}

// MARK: - 电脑热 / CPU 忙

@MainActor final class HeatSensor: LinkSensor {
    let link = PetLink.heat
    private var rule = HeatRule()
    private let poller = Poller()
    private var lastTicks: (busy: UInt64, total: UInt64)?

    func start(publish: @escaping (Happening) -> Void) {
        rule = HeatRule()
        lastTicks = Self.cpuTicks()
        poller.start(every: 2) { [weak self] in
            guard let self, let now = Self.cpuTicks(), let last = self.lastTicks else { return }
            self.lastTicks = now
            let total = now.total &- last.total
            guard total > 0 else { return }
            let load = Double(now.busy &- last.busy) / Double(total)
            for h in self.rule.update(load: load, thermal: Self.thermal(), now: ProcessInfo.processInfo.systemUptime) {
                publish(h)
            }
        }
    }

    func stop() {
        poller.stop()
        // 关掉时别让它一直扇扇子（舞台那边也会收起来，这里只是重置规则）
        rule = HeatRule()
    }

    private static func thermal() -> Thermal {
        switch ProcessInfo.processInfo.thermalState {
        case .nominal: return .nominal
        case .fair: return .fair
        case .serious: return .serious
        case .critical: return .critical
        @unknown default: return .nominal
        }
    }

    /// 整机 CPU 时间（开机以来的累计滴答数）：忙的、总的。两次相减就是这段时间的占用
    static func cpuTicks() -> (busy: UInt64, total: UInt64)? {
        var info = host_cpu_load_info()
        var count = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.size / MemoryLayout<integer_t>.size)
        let r = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                host_statistics(mach_host_self(), HOST_CPU_LOAD_INFO, $0, &count)
            }
        }
        guard r == KERN_SUCCESS else { return nil }
        let t = info.cpu_ticks       // user, system, idle, nice
        let busy = UInt64(t.0) + UInt64(t.1) + UInt64(t.3)
        return (busy, busy + UInt64(t.2))
    }
}

// MARK: - 电量

@MainActor final class BatterySensor: LinkSensor {
    let link = PetLink.battery
    private var rule = BatteryRule()
    private let poller = Poller()

    var available: Bool { Self.read() != nil }

    func start(publish: @escaping (Happening) -> Void) {
        rule = BatteryRule()
        let check = { [weak self] in
            guard let self, let b = Self.read() else { return }
            for h in self.rule.update(percent: b.percent, onAC: b.onAC) { publish(h) }
        }
        check()
        poller.start(every: 20, check)
    }

    func stop() { poller.stop() }

    /// 内置电池的电量和是不是插着电；没有电池（台式机）返回 nil
    static func read() -> (percent: Int, onAC: Bool)? {
        guard let blob = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let list = IOPSCopyPowerSourcesList(blob)?.takeRetainedValue() as? [CFTypeRef] else { return nil }
        for ps in list {
            guard let d = IOPSGetPowerSourceDescription(blob, ps)?.takeUnretainedValue() as? [String: Any],
                  d[kIOPSTypeKey] as? String == kIOPSInternalBatteryType,
                  let cur = d[kIOPSCurrentCapacityKey] as? Int, let max = d[kIOPSMaxCapacityKey] as? Int, max > 0
            else { continue }
            let onAC = d[kIOPSPowerSourceStateKey] as? String == kIOPSACPowerValue
            return (cur * 100 / max, onAC)
        }
        return nil
    }
}

// MARK: - 切换 App：游戏、开会

@MainActor final class AppsSensor: LinkSensor {
    let link = PetLink.apps
    private var rule = MeetingRule()
    private let poller = Poller()
    private var observer: NSObjectProtocol?
    private var publish: ((Happening) -> Void)?

    func start(publish: @escaping (Happening) -> Void) {
        self.publish = publish
        rule = MeetingRule()
        observer = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] n in
            let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            let name = app?.localizedName ?? ""
            let category = app?.bundleURL.flatMap { Bundle(url: $0)?.infoDictionary?["LSApplicationCategoryType"] as? String }
            MainActor.assumeIsolated {
                if GameRule.isGame(category: category) { self?.publish?(.gameOpened(name)) }
            }
        }
        poller.start(every: 3) { [weak self] in
            guard let self else { return }
            let app = NSWorkspace.shared.runningApplications.first {
                $0.bundleIdentifier.map(MeetingRule.meetingApps.contains) ?? false
            }
            if let h = self.rule.update(app: app?.localizedName, micInUse: app != nil && Self.micInUse()) { self.publish?(h) }
        }
    }

    func stop() {
        poller.stop()
        if let o = observer { NSWorkspace.shared.notificationCenter.removeObserver(o) }
        observer = nil
        if rule.inMeeting != nil { publish?(.meetingEnded) }   // 关掉时别让它一直躲着
        rule = MeetingRule()
        publish = nil
    }

    /// 默认麦克风现在有没有 App 在用（只问「在不在用」，不打开麦克风、不听声音，不需要麦克风权限）
    static func micInUse() -> Bool {
        var addr = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultInputDevice,
                                              mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var dev = AudioObjectID(0)
        var size = UInt32(MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &addr, 0, nil, &size, &dev) == noErr,
              dev != 0 else { return false }
        addr.mSelector = kAudioDevicePropertyDeviceIsRunningSomewhere
        var running: UInt32 = 0
        size = UInt32(MemoryLayout<UInt32>.size)
        guard AudioObjectGetPropertyData(dev, &addr, 0, nil, &size, &running) == noErr else { return false }
        return running != 0
    }
}

// MARK: - 复制

@MainActor final class CopySensor: LinkSensor {
    let link = PetLink.copy
    private var rule = CopyRule()
    private let poller = Poller()

    func start(publish: @escaping (Happening) -> Void) {
        rule = CopyRule()
        // 只读「变了几次」的计数，不读剪贴板里的内容（3.0 验证过不会弹隐私提示）
        _ = rule.update(changeCount: NSPasteboard.general.changeCount, now: ProcessInfo.processInfo.systemUptime)
        poller.start(every: 0.5) { [weak self] in
            guard let self else { return }
            if let h = self.rule.update(changeCount: NSPasteboard.general.changeCount, now: ProcessInfo.processInfo.systemUptime) {
                publish(h)
            }
        }
    }

    func stop() { poller.stop() }
}

// MARK: - 打字节奏

/// 每秒读一次系统的按键计数器：只有「一共按了几次」，不知道按了哪个键、在哪个 App 里按的。
/// 3.0 验证过不要「输入监控」权限（读的是系统给所有 App 都开放的计数，不是监听键盘）
@MainActor package final class TypingSensor: LinkSensor {
    package let link = PetLink.typing
    /// 读计数器（自测换成假的，不碰真键盘）
    package var counter: () -> UInt32 = { CGEventSource.counterForEventType(.combinedSessionState, eventType: .keyDown) }
    /// 多久算「打了很久」等（自测缩短）
    package var tuning = TypingRule.Tuning.standard
    private var rule = TypingRule()
    private let poller = Poller()

    package init() {}

    package var isTyping: Bool { rule.typing }

    package func start(publish: @escaping (Happening) -> Void) {
        rule = TypingRule(tuning: tuning)
        _ = rule.update(count: counter(), now: Date().timeIntervalSinceReferenceDate)
        poller.start(every: 1) { [weak self] in
            guard let self else { return }
            for h in self.rule.update(count: self.counter(), now: Date().timeIntervalSinceReferenceDate) { publish(h) }
        }
    }

    package func stop() {
        poller.stop()
        rule.reset()
    }
}

// MARK: - 截图

@MainActor final class ScreenshotSensor: NSObject, LinkSensor {
    let link = PetLink.screenshot
    private var rule = ScreenshotRule()
    private var query: NSMetadataQuery?
    private var publish: ((Happening) -> Void)?

    func start(publish: @escaping (Happening) -> Void) {
        self.publish = publish
        rule = ScreenshotRule()
        // Spotlight 里「这是截图」的标记：系统截图（⇧⌘3 / 4 / 5）都会打上。只看文件名和创建时间，不打开文件
        let q = NSMetadataQuery()
        q.predicate = NSPredicate(format: "kMDItemIsScreenCapture == 1")
        q.searchScopes = [NSMetadataQueryUserHomeScope]
        NotificationCenter.default.addObserver(self, selector: #selector(updated(_:)), name: .NSMetadataQueryDidUpdate, object: q)
        q.start()
        query = q
    }

    func stop() {
        if let q = query {
            q.stop()
            NotificationCenter.default.removeObserver(self, name: .NSMetadataQueryDidUpdate, object: q)
        }
        query = nil
        publish = nil
    }

    @objc private func updated(_ n: Notification) {
        let added = (n.userInfo?[NSMetadataQueryUpdateAddedItemsKey] as? [NSMetadataItem]) ?? []
        var fired = false
        for item in added {
            guard let path = item.value(forAttribute: NSMetadataItemPathKey) as? String else { continue }
            let created = item.value(forAttribute: NSMetadataItemFSCreationDateKey) as? Date
            if rule.added(path: path, created: created, now: Date()) != nil, !fired {
                fired = true            // 一下子截了好几张也只比一次耶
                publish?(.screenshot)
            }
        }
    }
}

// MARK: - 下载完成

/// 看「下载」文件夹：文件夹一有变化就看一眼清单，有新文件在等「大小不变」时每秒看一次。
/// 只读文件名、大小、隔离标记，不打开文件
@MainActor final class DownloadsSensor: PermissionedSensor {
    let link = PetLink.downloads
    let folder: URL
    private var rule = DownloadRule()
    private let poller = Poller()
    private var source: DispatchSourceFileSystemObject?
    private var publish: ((Happening) -> Void)?
    private var busyUntil = 0.0
    private(set) var blocked = false

    init(folder: URL) { self.folder = folder }

    func requestAccess(_ done: @escaping @MainActor (Bool) -> Void) {
        let path = folder.path
        DispatchQueue.global(qos: .userInitiated).async {
            // 第一次读「下载」文件夹时系统会弹框问你；这一句会等你点完
            let ok = (try? FileManager.default.contentsOfDirectory(atPath: path)) != nil
            DispatchQueue.main.async { MainActor.assumeIsolated {
                self.blocked = !ok
                done(ok)
            } }
        }
    }

    func start(publish: @escaping (Happening) -> Void) {
        self.publish = publish
        rule = DownloadRule()
        scan()                               // 第一次：只记下已经有的
        let fd = open(folder.path, O_EVTONLY)
        if fd >= 0 {
            let src = DispatchSource.makeFileSystemObjectSource(fileDescriptor: fd, eventMask: [.write, .rename, .delete],
                                                                queue: .main)
            src.setEventHandler { [weak self] in
                MainActor.assumeIsolated {
                    guard let self else { return }
                    self.busyUntil = ProcessInfo.processInfo.systemUptime + 15
                    self.scan()
                }
            }
            src.setCancelHandler { close(fd) }
            src.resume()
            source = src
        }
        poller.start(every: 1) { [weak self] in
            guard let self, self.rule.hasPending || ProcessInfo.processInfo.systemUptime < self.busyUntil else { return }
            self.scan()
        }
    }

    func stop() {
        poller.stop()
        source?.cancel()
        source = nil
        publish = nil
    }

    private func scan() {
        let keys: [URLResourceKey] = [.fileSizeKey, .isDirectoryKey]
        guard let urls = try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: keys, options: []) else {
            blocked = FileManager.default.fileExists(atPath: folder.path)   // 文件夹在、却读不了 = 权限被收回了
            return
        }
        blocked = false
        let items = urls.map { u -> DownloadItem in
            let name = u.lastPathComponent
            let v = try? u.resourceValues(forKeys: Set(keys))
            // 隔离标记只对新出现的去读（下载文件夹可能有几千个文件）
            let q = rule.isKnown(name) ? false : getxattr(u.path, "com.apple.quarantine", nil, 0, 0, 0) >= 0
            return DownloadItem(name: name, size: Int64(v?.fileSize ?? 0), isDirectory: v?.isDirectory ?? false, quarantined: q)
        }
        let done = rule.update(items, now: ProcessInfo.processInfo.systemUptime)
        if let h = DownloadRule.happening(done, folder: folder) { publish?(h) }
    }
}

/// 现在的读数（自测打印用，看看读得对不对）
@MainActor package enum SystemReadings {
    package static func cpuTicks() -> (busy: UInt64, total: UInt64)? { HeatSensor.cpuTicks() }
    package static func battery() -> (percent: Int, onAC: Bool)? { BatterySensor.read() }
    package static func micInUse() -> Bool { AppsSensor.micInUse() }
}
