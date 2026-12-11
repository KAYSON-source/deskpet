import AppKit
import Foundation
import PetCore

// 7.2 安装包：打开 .dmg 时访达窗口长什么样（背景图、窗口大小、两个图标的位置、不显示工具栏）。
//
// 访达把这些存在磁盘根目录的 .DS_Store 里。常见做法是用 AppleScript 遥控访达去摆，但那会在你屏幕上开窗口、
// 还要你给「控制访达」的权限；这里直接按格式写出 .DS_Store（格式见 Wim Lewis / Mark Mentovai 整理的说明，
// 和开源的 Python ds_store 实现一致）。
//
// 背景图要用「替身」指过去：新的访达认书签（pBBk），老的认 icvp 里的 backgroundImageAlias。
// 两样都要在磁盘镜像挂着的时候、按里面真实的文件生成，所以 make_dmg.sh 先挂上可写的镜像、放好文件，再调这里

enum DSStore {
    enum Value {
        case long(UInt32)
        case blob(Data)
        case type(String)
    }

    struct Record {
        let name: String
        let code: String
        let value: Value
    }

    private static func be32(_ v: UInt32, _ d: inout Data) {
        var b = v.bigEndian
        withUnsafeBytes(of: &b) { d.append(contentsOf: $0) }
    }

    private static func fourCC(_ s: String, _ d: inout Data) {
        precondition(s.utf8.count == 4)
        d.append(contentsOf: Array(s.utf8))
    }

    private static func encode(_ r: Record, _ d: inout Data) {
        let units = Array(r.name.utf16)
        be32(UInt32(units.count), &d)
        for u in units { d.append(UInt8(u >> 8)); d.append(UInt8(u & 0xFF)) }
        fourCC(r.code, &d)
        switch r.value {
        case .long(let v): fourCC("long", &d); be32(v, &d)
        case .blob(let b): fourCC("blob", &d); be32(UInt32(b.count), &d); d.append(b)
        case .type(let t): fourCC("type", &d); fourCC(t, &d)
        }
    }

    /// 排序：文件名（不分大小写）再按代码，访达在树里二分查找，顺序要对
    static func sorted(_ rs: [Record]) -> [Record] {
        rs.sorted {
            let a = $0.name.lowercased(), b = $1.name.lowercased()
            return a != b ? Array(a.utf16).lexicographicallyPrecedes(Array(b.utf16))
                          : Array($0.code.utf8).lexicographicallyPrecedes(Array($1.code.utf8))
        }
    }

    /// 整个 .DS_Store 文件。布局（地址都从文件第 4 字节算起）：
    ///   0x0000  32 字节 文件头（Bud1）
    ///   0x0040  32 字节 DSDB（B 树的根在哪、多少条记录）       ← 1 号块
    ///   0x1000  2048 字节 记账块（块地址表、目录、空闲表）     ← 0 号块
    ///   0x2000  4096 字节 B 树叶子（所有记录）                 ← 2 号块
    static func file(_ records: [Record]) -> Data {
        let rs = sorted(records)
        var leaf = Data()
        be32(0, &leaf)                       // 叶子
        be32(UInt32(rs.count), &leaf)
        for r in rs { encode(r, &leaf) }
        precondition(leaf.count <= 0x1000, "记录太多，一页放不下")
        leaf.append(Data(count: 0x1000 - leaf.count))

        var dsdb = Data()
        be32(2, &dsdb)                       // 根节点 = 2 号块
        be32(0, &dsdb)                       // 层数：根就是叶子
        be32(UInt32(rs.count), &dsdb)
        be32(1, &dsdb)                       // 节点数
        be32(0x1000, &dsdb)                  // 页大小
        dsdb.append(Data(count: 32 - dsdb.count))

        var root = Data()
        let blocks: [UInt32] = [0x1000 | 11, 0x40 | 5, 0x2000 | 12]   // 地址 | log2(大小)
        be32(UInt32(blocks.count), &root)
        be32(0, &root)
        for b in blocks { be32(b, &root) }
        for _ in blocks.count..<256 { be32(0, &root) }
        be32(1, &root)                       // 目录：DSDB → 1 号块
        root.append(4); fourCC("DSDB", &root); be32(1, &root)
        // 空闲表（伙伴分配）：已占 [0,32) [64,96) [4096,6144) [8192,12288)，其余按 2 的幂切开的空闲块
        var free = [[UInt32]](repeating: [], count: 32)
        free[5] = [32, 96]
        free[7] = [128]; free[8] = [256]; free[9] = [512]; free[10] = [1024]
        free[11] = [2048, 6144]
        free[12] = [12288]
        for i in 14...30 { free[i] = [UInt32(1) << UInt32(i)] }
        for list in free {
            be32(UInt32(list.count), &root)
            for o in list { be32(o, &root) }
        }
        precondition(root.count <= 0x800)
        root.append(Data(count: 0x800 - root.count))

        var out = Data()
        be32(1, &out)
        fourCC("Bud1", &out)
        be32(0x1000, &out); be32(0x800, &out); be32(0x1000, &out)
        out.append(contentsOf: [0, 0, 0x10, 0x0C, 0, 0, 0, 0x87, 0, 0, 0x20, 0x0B, 0, 0, 0, 0])
        func put(_ d: Data, at rel: Int) {
            let at = 4 + rel
            if out.count < at + d.count { out.append(Data(count: at + d.count - out.count)) }
            out.replaceSubrange(at..<(at + d.count), with: d)
        }
        put(dsdb, at: 0x40)
        put(root, at: 0x1000)
        put(leaf, at: 0x2000)
        return out
    }
}

/// 安装包窗口的样子
enum DMGLayout {
    /// 窗口内容区大小（点）= 背景图大小
    static let size = CGSize(width: 640, height: 400)
    /// 两个图标的中心（从内容区左上角算）
    static let appAt = CGPoint(x: 170, y: 172)
    static let applicationsAt = CGPoint(x: 470, y: 172)
    /// 标题栏高度：窗口大小要算上它，内容区才正好是背景图那么大
    static let titleBar: CGFloat = 32
    static let iconSize: Double = 112

    /// `Tufty --dmg-layout <挂着的卷> <App 名.app>`：写 .DS_Store（背景图要已经在 .background/background.tiff）
    static func writeCommand(volume: String, appName: String) {
        let vol = URL(fileURLWithPath: volume, isDirectory: true)
        let bg = vol.appendingPathComponent(".background/background.tiff")
        guard FileManager.default.fileExists(atPath: bg.path) else {
            print("没找到背景图 \(bg.path)"); exit(1)
        }
        do {
            let data = try DSStore.file(records(volume: vol, background: bg, appName: appName))
            try data.write(to: vol.appendingPathComponent(".DS_Store"))
            print("✅ 已写 .DS_Store（\(data.count) 字节）")
        } catch {
            print("写 .DS_Store 失败：\(error)"); exit(1)
        }
    }

    static func records(volume: URL, background: URL, appName: String) throws -> [DSStore.Record] {
        // 窗口：位置随便（访达会放到屏幕上能看到的地方），大小 = 背景图 + 标题栏。
        // 路径栏、状态栏是访达的全局设置（这里关不掉），开着的人窗口底下会被盖住一条，所以背景图的字都放在上面 330 点以内
        let bwsp: [String: Any] = [
            "ContainerShowSidebar": false, "ShowPathbar": false, "ShowSidebar": false,
            "ShowStatusBar": false, "ShowTabView": false, "ShowToolbar": false, "SidebarWidth": 0,
            "WindowBounds": "{{200, 160}, {\(Int(size.width)), \(Int(size.height + titleBar))}}",
        ]
        var icvp: [String: Any] = [
            "arrangeBy": "none", "backgroundType": 2,
            "backgroundColorRed": 1.0, "backgroundColorGreen": 1.0, "backgroundColorBlue": 1.0,
            "gridOffsetX": 0.0, "gridOffsetY": 0.0, "gridSpacing": 100.0,
            "iconSize": iconSize, "labelOnBottom": true, "showIconPreview": true, "showItemInfo": false,
            "textSize": 13.0, "viewOptionsVersion": 1,
        ]
        if let alias = MacAlias.make(for: background, volume: volume) { icvp["backgroundImageAlias"] = alias }
        let bookmark = try background.bookmarkData(options: [], includingResourceValuesForKeys: nil, relativeTo: nil)
        func plist(_ d: [String: Any]) throws -> Data {
            try PropertyListSerialization.data(fromPropertyList: d, format: .binary, options: 0)
        }
        func iloc(_ p: CGPoint) -> Data {
            var d = Data()
            for v in [UInt32(p.x), UInt32(p.y), 0xFFFF_FFFF, 0xFFFF_0000] as [UInt32] {
                var b = v.bigEndian
                withUnsafeBytes(of: &b) { d.append(contentsOf: $0) }
            }
            return d
        }
        return [
            .init(name: ".", code: "bwsp", value: .blob(try plist(bwsp))),
            .init(name: ".", code: "icvp", value: .blob(try plist(icvp))),
            .init(name: ".", code: "pBBk", value: .blob(bookmark)),
            .init(name: ".", code: "vSrn", value: .long(1)),
            .init(name: ".", code: "vstl", value: .type("icnv")),
            .init(name: appName, code: "Iloc", value: .blob(iloc(appAt))),
            .init(name: "Applications", code: "Iloc", value: .blob(iloc(applicationsAt))),
        ]
    }
}

/// 老式「替身」记录（Alias Manager 第 2 版）。系统里生成它的接口早就没了，按格式拼：
/// 卷名、卷创建时间、文件和所在文件夹的编号（CNID）、路径。访达老版本靠它找背景图（新版本用书签）
enum MacAlias {
    static func make(for file: URL, volume: URL) -> Data? {
        let fm = FileManager.default
        guard let volName = try? volume.resourceValues(forKeys: [.volumeNameKey]).volumeName,
              let volCreated = try? volume.resourceValues(forKeys: [.volumeCreationDateKey]).volumeCreationDate,
              let fileAttrs = try? fm.attributesOfItem(atPath: file.path),
              let dirAttrs = try? fm.attributesOfItem(atPath: file.deletingLastPathComponent().path),
              let fileID = (fileAttrs[.systemFileNumber] as? NSNumber)?.uint32Value,
              let dirID = (dirAttrs[.systemFileNumber] as? NSNumber)?.uint32Value else { return nil }
        let fileCreated = (fileAttrs[.creationDate] as? Date) ?? Date()
        func hfsTime(_ d: Date) -> UInt32 {      // 从 1904 年 1 月 1 日起的秒数
            UInt32(clamping: Int64(d.timeIntervalSince1970 + 2_082_844_800))
        }
        var d = Data()
        func u16(_ v: UInt16) { var b = v.bigEndian; withUnsafeBytes(of: &b) { d.append(contentsOf: $0) } }
        func u32(_ v: UInt32) { var b = v.bigEndian; withUnsafeBytes(of: &b) { d.append(contentsOf: $0) } }
        func pascal(_ s: String, _ width: Int) {
            let bytes = Array(s.replacingOccurrences(of: ":", with: "/").utf8.prefix(width - 1))
            d.append(UInt8(bytes.count)); d.append(contentsOf: bytes)
            d.append(Data(count: width - 1 - bytes.count))
        }
        let rel = String(file.path.dropFirst(volume.path.count))         // /.background/background.tiff
        let dirName = file.deletingLastPathComponent().lastPathComponent
        let name = file.lastPathComponent

        u32(0)                     // 创建者（App 自定义），不用
        u16(0)                     // 总长度，最后回填
        u16(2)                     // 版本
        u16(0)                     // 种类：文件
        pascal(volName, 28)
        u32(hfsTime(volCreated))
        d.append(contentsOf: Array("H+".utf8))   // 文件系统
        u16(5)                     // 磁盘种类：可弹出（磁盘镜像）
        u32(dirID)
        pascal(name, 64)
        u32(fileID)
        u32(hfsTime(fileCreated))
        u32(0); u32(0)             // 类型、创建者代码
        u16(0xFFFF); u16(0xFFFF)   // 往上 / 往下几层：没有
        u32(0)                     // 卷属性
        u16(0)                     // 卷文件系统编号
        d.append(Data(count: 10))  // 保留
        func tag(_ t: UInt16, _ v: Data) {
            u16(t); u16(UInt16(v.count)); d.append(v)
            if v.count % 2 == 1 { d.append(0) }
        }
        func utf16(_ s: String) -> Data {
            var v = Data()
            let units = Array(s.utf16)
            v.append(UInt8(units.count >> 8)); v.append(UInt8(units.count & 0xFF))
            for u in units { v.append(UInt8(u >> 8)); v.append(UInt8(u & 0xFF)) }
            return v
        }
        tag(0, Data(dirName.utf8))                                   // 所在文件夹名
        var cnids = Data(); var b = dirID.bigEndian
        withUnsafeBytes(of: &b) { cnids.append(contentsOf: $0) }
        tag(1, cnids)                                                // 文件夹编号路径
        tag(2, Data("\(volName):\(dirName):\(name)".utf8))           // 老式路径
        tag(14, utf16(name))
        tag(15, utf16(volName))
        tag(18, Data(rel.utf8))                                      // 卷里的路径
        tag(19, Data(volume.path.utf8))                              // 卷挂在哪
        u16(0xFFFF); u16(0)                                          // 结束
        let total = UInt16(d.count)
        d[4] = UInt8(total >> 8); d[5] = UInt8(total & 0xFF)
        return d
    }
}

/// 安装包窗口的背景图：上面一行「拖进去」的说明，两个图标之间一个箭头，底下一行小字。
/// 和 App 图标一个风格：平面、浅底、深色线条
enum DMGArt {
    static let ink = CGColor(srgbRed: 0x16 / 255, green: 0x18 / 255, blue: 0x1C / 255, alpha: 1)

    static func render(scale: Int) -> CGImage {
        let w = Int(DMGLayout.size.width) * scale, h = Int(DMGLayout.size.height) * scale
        return Bitmap.render(w, h) { c in
            c.scaleBy(x: CGFloat(scale), y: CGFloat(scale))
            draw(c, size: DMGLayout.size)
        }
    }

    /// 坐标：CoreGraphics 从左下角算；图标位置是从左上角算的，换一下
    private static func up(_ y: CGFloat) -> CGFloat { DMGLayout.size.height - y }

    private static func draw(_ c: CGContext, size: CGSize) {
        // 底色：很浅的暖灰，往下稍微深一点点
        let bg = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB),
                            colors: [CGColor(srgbRed: 0.965, green: 0.965, blue: 0.957, alpha: 1),
                                     CGColor(srgbRed: 0.925, green: 0.925, blue: 0.914, alpha: 1)] as CFArray,
                            locations: [0, 1])!
        c.drawLinearGradient(bg, start: CGPoint(x: 0, y: size.height), end: .zero, options: [])

        // 箭头：从 App 指向「应用程序」，略微上拱
        let a = DMGLayout.appAt, b = DMGLayout.applicationsAt
        let half = DMGLayout.iconSize / 2
        let from = CGPoint(x: a.x + half + 22, y: up(a.y + 4))
        let to = CGPoint(x: b.x - half - 22, y: up(b.y + 4))
        let mid = CGPoint(x: (from.x + to.x) / 2, y: from.y + 26)
        c.setStrokeColor(ink.copy(alpha: 0.55)!)
        c.setLineWidth(4)
        c.setLineCap(.round)
        c.setLineJoin(.round)
        // 虚线（一串小圆点）停在箭头尖前面一点，不和箭头叠在一起
        let dir = atan2(to.y - mid.y, to.x - mid.x)
        let dotsEnd = CGPoint(x: to.x - 19 * cos(dir), y: to.y - 19 * sin(dir))
        c.setLineDash(phase: 0, lengths: [0.1, 11])
        c.move(to: from)
        c.addQuadCurve(to: dotsEnd, control: mid)
        c.strokePath()
        c.setLineDash(phase: 0, lengths: [])
        // 箭头尖：沿曲线末端的方向
        let len: CGFloat = 14, spread: CGFloat = .pi / 5
        c.setLineWidth(4)
        c.move(to: CGPoint(x: to.x - len * cos(dir - spread), y: to.y - len * sin(dir - spread)))
        c.addLine(to: to)
        c.addLine(to: CGPoint(x: to.x - len * cos(dir + spread), y: to.y - len * sin(dir + spread)))
        c.strokePath()

        // 一个安装包通用：三种语言叠着写（标题在上，提示在下），顺序固定
        for (i, lang) in languages.enumerated() {
            text(c, Tr.s("dmg.title", language: lang), y: 44 + CGFloat(i) * 25, size: i == 0 ? 18 : 15,
                 weight: .semibold, alpha: i == 0 ? 0.9 : 0.72)
            text(c, Tr.s("dmg.hint", language: lang), y: 306 + CGFloat(i) * 20, size: 12, weight: .regular, alpha: 0.55)
        }
    }

    /// 背景上写哪几种语言（文字表里有的，按这个顺序）
    static let languages = ["zh-Hans", "en", "ko"].filter { Tr.available.contains($0) }

    /// 一行居中的字；y 是从上面算的基线位置
    private static func text(_ c: CGContext, _ s: String, y: CGFloat, size: CGFloat, weight: NSFont.Weight, alpha: CGFloat) {
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
        let str = NSAttributedString(string: s, attributes: [
            .font: NSFont.systemFont(ofSize: size, weight: weight),
            .foregroundColor: NSColor(cgColor: ink)!.withAlphaComponent(alpha),
            .kern: size > 16 ? 0.3 : 0,
        ])
        let w = str.size().width
        str.draw(at: CGPoint(x: (DMGLayout.size.width - w) / 2, y: up(y)))
        NSGraphicsContext.restoreGraphicsState()
    }

    /// `Tufty --render-dmg-background <目录>`：background.png（1 倍）和 background@2x.png
    static func renderCommand(outDir: String) {
        let dir = URL(fileURLWithPath: outDir, isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        Bitmap.writePNG(render(scale: 1), to: dir.appendingPathComponent("background.png"))
        Bitmap.writePNG(render(scale: 2), to: dir.appendingPathComponent("background@2x.png"))
        print("✅ 已画 \(dir.path)/background.png、background@2x.png")
    }
}
