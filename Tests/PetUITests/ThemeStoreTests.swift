import AppKit
import Testing
@testable import PetUI

/// 换风格：只有用户主动选的才通知 App 保存；认不出的风格 id 不会把界面弄坏
@MainActor @Test func themeStoreSwitchesAndNotifies() {
    let store = DPThemeStore.shared
    var changed: [String] = []
    store.onChange = { changed.append($0.id) }
    defer { store.onChange = nil; store.load(DPTheme.default.id) }

    store.load("sakura")                     // 启动时读设置：不算用户换了
    #expect(DP.theme.id == "sakura" && store.theme.id == "sakura")
    #expect(changed.isEmpty)

    store.select("matcha")
    #expect(DP.theme.id == "matcha")
    #expect(changed == ["matcha"])

    store.select("matcha")                   // 选同一个：什么都不做
    store.select("no-such-theme")            // 认不出：保持原样
    #expect(changed == ["matcha"])
    #expect(DP.theme.id == "matcha")

    store.load("garbage")                    // 设置文件里是坏值：用默认风格
    #expect(DP.theme.id == DPTheme.default.id)
}

/// 菜单圆点和气泡要用颜色的原始值：每套主题的这几个颜色都得有
@Test(arguments: DPTheme.all.map(\.id)) func themeColorsHaveHexForMenuAndBubble(_ id: String) {
    let t = DPTheme.named(id)!
    #expect(t.accent.hex != nil)
    #expect(t.surface.hex != nil)
    #expect(t.ink.hex != nil)
}

@MainActor @Test func swatchDrawsInBothAppearances() throws {
    for name in [NSAppearance.Name.aqua, .darkAqua] {
        let img = DPTheme.candy.swatch()
        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 24, pixelsHigh: 24, bitsPerSample: 8,
                                   samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                   colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        rep.size = img.size
        NSAppearance(named: name)!.performAsCurrentDrawingAppearance {
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
            img.draw(in: NSRect(origin: .zero, size: img.size))
            NSGraphicsContext.restoreGraphicsState()
        }
        let center = try #require(rep.colorAt(x: 12, y: 12))
        #expect(center.alphaComponent > 0.9)     // 中间是实心的强调色
        #expect(center.redComponent > center.blueComponent)   // 奶糖是珊瑚橘
    }
}

private final class MenuTarget: NSObject { @objc func pick(_ sender: NSMenuItem) {} }

/// 「风格」子菜单：5 种都在，默认的那个标着（默认），当前的打勾，每项有小圆点和简介
@MainActor @Test func themeMenuListsAllThemesAndChecksCurrent() throws {
    let store = DPThemeStore.shared
    store.load("sakura")
    defer { store.load(DPTheme.default.id) }
    let target = MenuTarget()
    let top = store.menuItem(target: target, action: #selector(MenuTarget.pick(_:)))
    #expect(top.title == "风格")
    let items = try #require(top.submenu?.items)
    #expect(items.map { $0.representedObject as? String } == DPTheme.all.map(\.id))
    #expect(items[0].title == "雾蓝（默认）")
    #expect(items.filter { $0.state == .on }.map(\.title) == ["樱花"])
    for i in items {
        #expect(i.image != nil)
        #expect(i.target === target && i.action == #selector(MenuTarget.pick(_:)))
        if #available(macOS 14.4, *) { #expect(i.subtitle?.isEmpty == false) }
    }
}

/// 中文跟着风格：陶土的标题接宋体、奶糖接圆体，雾蓝用系统默认（苹方）
@MainActor @Test func chineseFontsFollowTheTheme() throws {
    #expect(DPFonts.cjkName(.serif, .semibold) == "STSongti-SC-Bold")
    #expect(DPFonts.cjkName(.rounded, .regular) == "STYuanti-SC-Regular")
    #expect(DPFonts.cjkName(.default, .semibold) == nil)

    // 宋体是系统自带的：拼出来的标题字体里，中文真的会用宋体
    let f = DPFonts.nsFont(26, .semibold, design: .serif)
    let cascade = f.fontDescriptor.object(forKey: .cascadeList) as? [NSFontDescriptor]
    #expect(cascade?.first?.postscriptName == "STSongti-SC-Bold")
    let line = CTLineCreateWithAttributedString(NSAttributedString(string: "陶土", attributes: [.font: f]))
    let run = try #require((CTLineGetGlyphRuns(line) as? [CTRun])?.first)
    let used = (CTRunGetAttributes(run) as NSDictionary)[kCTFontAttributeName] as! CTFont
    #expect((CTFontCopyPostScriptName(used) as String).hasPrefix("STSongti"))

    // 没有对应中文字体的风格：不接任何东西
    let plain = DPFonts.nsFont(13, .regular, design: .default)
    #expect(plain.fontDescriptor.object(forKey: .cascadeList) == nil)
}
