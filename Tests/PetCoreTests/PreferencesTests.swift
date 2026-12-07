import Foundation
import Testing
@testable import PetCore

private func makeStore() -> PetStore {
    PetStore(root: FileManager.default.temporaryDirectory.appendingPathComponent("DeskPetTests-\(UUID().uuidString)"))
}

private func write(_ json: String, _ store: PetStore) throws {
    try FileManager.default.createDirectory(at: store.root, withIntermediateDirectories: true)
    try json.data(using: .utf8)!.write(to: store.root.appendingPathComponent("settings.json"))
}

// MARK: - 设置页的新设置项

@Test func newSettingsHaveSensibleDefaults() {
    let s = AppSettings()
    #expect(s.petScale == 1)
    #expect(s.reminders == .normal)
    #expect(s.hideHotKey == .hidePetsDefault)
    #expect(s.hideHotKey.display == "⌃⌥P")
    #expect(s.hideHotKeyOn)
}

@Test func newSettingsRoundTrip() throws {
    let store = makeStore()
    let key = HotKeySpec(keyCode: 2, key: "D", control: true, shift: true)
    let s = AppSettings(themeID: "mint", petScale: 1.25, reminders: .fewer, hideHotKey: key, hideHotKeyOn: false)
    try store.saveSettings(s)
    let back = store.loadSettings()
    #expect(back == s)
    #expect(back.hideHotKey.caps == ["⌃", "⇧", "D"])
}

@Test func oldSettingsFileGetsNewDefaults() throws {
    // 1.3 及以前的 settings.json：没有这四项
    let store = makeStore()
    try write(#"{"autoHide": false, "activePetIDs": [], "disabledSensors": ["idle"], "petsHidden": false, "themeID": "sakura"}"#, store)
    let s = store.loadSettings()
    #expect(s.autoHide == false && s.disabledSensors == ["idle"] && s.themeID == "sakura")
    #expect(s.petScale == 1 && s.reminders == .normal && s.hideHotKey == .hidePetsDefault && s.hideHotKeyOn)
}

@Test func brokenNewSettingsFallBackOneByOne() throws {
    // 每一项坏了只影响它自己，别的设置照常读出来
    let store = makeStore()
    try write(#"""
    {"autoHide": false, "themeID": "mint",
     "petScale": 9, "reminders": "constantly",
     "hideHotKey": {"keyCode": 35, "key": "P", "control": false, "option": false, "shift": false, "command": false},
     "hideHotKeyOn": "yes"}
    """#, store)
    let s = store.loadSettings()
    #expect(s.autoHide == false && s.themeID == "mint")
    #expect(s.petScale == 1.5)               // 夹到最大
    #expect(s.reminders == .normal)          // 认不出的频率
    #expect(s.hideHotKey == .hidePetsDefault) // 没修饰键的快捷键不合规
    #expect(s.hideHotKeyOn)                  // 类型不对

    try write(#"{"petScale": "big", "hideHotKey": {"key": "P"}}"#, store)
    #expect(store.loadSettings().petScale == 1)
    #expect(store.loadSettings().hideHotKey == .hidePetsDefault)
}

// MARK: - 桌宠大小

@Test func petSizeClampsAndSnaps() {
    #expect(PetSize.clamp(0.1) == 0.7)
    #expect(PetSize.clamp(3) == 1.5)
    #expect(PetSize.clamp(1.0) == 1.0)
    #expect(PetSize.clamp(1.12) == 1.1)
    #expect(PetSize.clamp(1.13) == 1.15)
    #expect(PetSize.clamp(.nan) == 1)
    #expect(PetSize.clamp(.infinity) == 1)
    #expect(AppSettings(petScale: 0.2).petScale == 0.7)
}

@Test func petSizeLabel() {
    #expect(PetSize.label(1) == "标准 · 100%")
    #expect(PetSize.label(0.7) == "小一点 · 70%")
    #expect(PetSize.label(1.5) == "大一点 · 150%")
    #expect(PetSize.label(1.05) == "标准 · 105%")
}

// MARK: - 提醒频率

@Test func reminderFrequencyIsOrdered() {
    let all = ReminderFrequency.allCases
    #expect(all == [.fewer, .normal, .more])
    for (a, b) in zip(all, all.dropFirst()) {
        #expect(a.lateNightCooldown > b.lateNightCooldown)
        #expect(a.hungerInterval > b.hungerInterval)
    }
    #expect(ReminderFrequency.normal.lateNightCooldown == 900)   // 和 1.2 以前一样
    #expect(ReminderFrequency.normal.hungerInterval == 90)
    #expect(Set(all.map(\.title)).count == 3)
}

@Test func reminderFrequencyDecodesUnknownAsNormal() throws {
    let d = JSONDecoder()
    #expect(try d.decode([ReminderFrequency].self, from: Data(#"["more","fewer","sometimes"]"#.utf8)) == [.more, .fewer, .normal])
}

// MARK: - 快捷键

@Test func hotKeyNeedsARealModifier() {
    #expect(HotKeySpec.hidePetsDefault.problem == nil)
    #expect(HotKeySpec(keyCode: 35, key: "P").problem != nil)
    #expect(HotKeySpec(keyCode: 35, key: "P", shift: true).problem?.contains("⇧") == true)
    #expect(HotKeySpec(keyCode: 96, key: "F5", control: true).problem == nil)
    #expect(HotKeySpec(keyCode: 35, key: "P", option: true).problem == nil)
}

@Test func hotKeyRejectsEverydayCommandShortcuts() {
    #expect(HotKeySpec(keyCode: 8, key: "C", command: true).problem?.contains("⌘C") == true)
    #expect(HotKeySpec(keyCode: 9, key: "V", command: true).problem != nil)
    #expect(HotKeySpec(keyCode: 12, key: "Q", command: true).problem != nil)
    #expect(HotKeySpec(keyCode: 49, key: "空格", command: true).problem != nil)   // 聚焦搜索
    #expect(HotKeySpec(keyCode: 8, key: "C", control: true, command: true).problem == nil)
    #expect(HotKeySpec(keyCode: 6, key: "Z", shift: true, command: true).problem?.contains("⌘⇧Z") == true)   // 重做
    #expect(HotKeySpec(keyCode: 21, key: "4", shift: true, command: true).problem?.contains("截屏") == true)
    #expect(HotKeySpec(keyCode: 21, key: "4", command: true).problem == nil)
    #expect(HotKeySpec(keyCode: 40, key: "K", command: true).problem == nil)
}

@Test func hotKeyCapsOrderMatchesSystemMenus() {
    let k = HotKeySpec(keyCode: 35, key: "P", control: true, option: true, shift: true, command: true)
    #expect(k.caps == ["⌃", "⌥", "⇧", "⌘", "P"])
    #expect(k.display == "⌃⌥⇧⌘P")
}

// MARK: - 新手介绍

@Test func onboardingOnlyForBrandNewUsers() throws {
    #expect(AppSettings.needsOnboarding(AppSettings(), petCount: 0))
    #expect(!AppSettings.needsOnboarding(AppSettings(), petCount: 2))           // 老用户升级上来：已经有桌宠
    #expect(!AppSettings.needsOnboarding(AppSettings(onboarded: true), petCount: 0))   // 跳过了、把桌宠都删了：不再打扰
    let store = makeStore()
    try write(#"{"autoHide": true}"#, store)
    #expect(store.loadSettings().onboarded == false)                             // 旧设置文件没有这一项
    var s = store.loadSettings()
    s.onboarded = true
    try store.saveSettings(s)
    #expect(store.loadSettings().onboarded)
}

// MARK: - 鼠标跟班（第 6 阶段）

@Test func tagalongSettingsDefaultsAndRoundTrip() throws {
    let s = AppSettings()
    #expect(!s.tagalongOn && s.tagalongID == nil && s.tagalongSize == .medium)
    // 旧的设置文件没有这几项：不要跟班、中等大小
    let store = makeStore()
    try write(#"{"autoHide": true, "activePetIDs": []}"#, store)
    let old = store.loadSettings()
    #expect(!old.tagalongOn && old.tagalongID == nil && old.tagalongSize == .medium)
    // 存了再读回来一样
    var n = AppSettings()
    n.tagalongOn = true
    n.tagalongID = UUID()
    n.tagalongSize = .large
    try store.saveSettings(n)
    #expect(store.loadSettings() == n)
    // 默认团子当跟班：开着，但没有 id
    n.tagalongID = nil
    try store.saveSettings(n)
    let back = store.loadSettings()
    #expect(back.tagalongOn && back.tagalongID == nil)
    // 认不出的大小：按中等
    try write(#"{"tagalongOn": true, "tagalongSize": "huge"}"#, store)
    #expect(store.loadSettings().tagalongSize == .medium && store.loadSettings().tagalongOn)
}

@Test func tagalongSizes() {
    #expect(TagalongSize.allCases.map(\.title) == ["小", "中", "大"])
    #expect(TagalongSize.medium.factor == 0.35)
    #expect(TagalongSize.large.factor == 0.5)
    #expect(TagalongSize.small.factor < TagalongSize.medium.factor && TagalongSize.medium.factor < TagalongSize.large.factor)
}
