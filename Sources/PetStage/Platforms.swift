import AppKit

/// 别的 App 窗口的顶边上一段能站的地方（屏幕坐标，左下角原点）
package struct Platform: Equatable, Sendable {
    package var window: Int          // 窗口号：同一个窗口被前面的窗口挡成几段时，几段的 window 相同
    package var y: CGFloat           // 顶边的高度
    package var minX: CGFloat, maxX: CGFloat
    package var windowX: CGFloat     // 整个窗口的左边（窗口被拖动时，站在上面的桌宠跟着挪同样的距离）

    package init(window: Int, y: CGFloat, minX: CGFloat, maxX: CGFloat, windowX: CGFloat) {
        self.window = window; self.y = y; self.minX = minX; self.maxX = maxX; self.windowX = windowX
    }

    package func contains(x: CGFloat, margin: CGFloat = 0) -> Bool { x >= minX - margin && x <= maxX + margin }
}

/// 从窗口列表算出能站的窗口顶边。
///
/// 只读窗口的位置和大小（CGWindowList 不需要「屏幕录制」权限就能给这些，只有窗口标题要权限），不读窗口内容。
package enum PlatformFinder {
    /// 一个窗口：编号 + 屏幕坐标（左下角原点）里的位置
    package struct Box: Equatable {
        package var id: Int
        package var frame: CGRect
        package init(id: Int, frame: CGRect) { self.id = id; self.frame = frame }
    }

    package static let minWindowWidth: CGFloat = 100
    package static let minSegment: CGFloat = 60

    /// - windows: 从前往后排（最前面的在第一个）
    /// - areas: 各块屏幕的可用区域；顶边要在某块屏幕里，而且离菜单栏留够桌宠的高度（headroom）
    package static func platforms(from windows: [Box], areas: [CGRect], headroom: CGFloat) -> [Platform] {
        var out: [Platform] = []
        for (i, w) in windows.enumerated() {
            let f = w.frame
            guard f.width >= minWindowWidth, f.height >= 40 else { continue }
            let y = f.maxY
            // 同一顶边可以跨屏，先合并相邻的可用区，再减掉遮挡。
            var segs: [(CGFloat, CGFloat)] = []
            for area in areas.sorted(by: { $0.minX < $1.minX }) where y >= area.minY + 20 && y <= area.maxY - headroom {
                let lo = max(f.minX, area.minX), hi = min(f.maxX, area.maxX)
                guard lo < hi else { continue }
                if let last = segs.last, last.1 >= lo {
                    segs[segs.count - 1] = (last.0, max(last.1, hi))
                } else { segs.append((lo, hi)) }
            }
            for front in windows[..<i] where front.frame.minY < y + 2 && front.frame.maxY > y - 2 {
                segs = subtract(segs, front.frame.minX, front.frame.maxX)
            }
            for (a, b) in segs where b - a >= minSegment {
                out.append(Platform(window: w.id, y: y, minX: a, maxX: b, windowX: f.minX))
            }
        }
        return out
    }

    private static func subtract(_ segs: [(CGFloat, CGFloat)], _ lo: CGFloat, _ hi: CGFloat) -> [(CGFloat, CGFloat)] {
        segs.flatMap { (a, b) -> [(CGFloat, CGFloat)] in
            if hi <= a || lo >= b { return [(a, b)] }
            var r: [(CGFloat, CGFloat)] = []
            if lo > a { r.append((a, lo)) }
            if hi < b { r.append((hi, b)) }
            return r
        }
    }

    /// 读现在屏幕上所有普通窗口（不含自己这个 App 的），从前往后
    /// - alsoOwn: 自己这个 App 里也要算上的窗口（只有自测的假窗口）
    @MainActor package static func onScreenWindows(alsoOwn: Set<Int> = []) -> [Box] {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
                as? [[String: Any]] else { return [] }
        let me = Int(ProcessInfo.processInfo.processIdentifier)
        // CGWindowList 的坐标：左上角原点，以主屏幕左上角为准
        let primaryH = NSScreen.screens.first?.frame.height ?? 0
        return list.compactMap { d in
            guard (d[kCGWindowLayer as String] as? Int) == 0,
                  let n = d[kCGWindowNumber as String] as? Int,
                  (d[kCGWindowOwnerPID as String] as? Int) != me || alsoOwn.contains(n),
                  let alpha = d[kCGWindowAlpha as String] as? Double, alpha > 0.1,
                  let bd = d[kCGWindowBounds as String] as? NSDictionary,
                  let r = CGRect(dictionaryRepresentation: bd) else { return nil }
            return Box(id: n, frame: CGRect(x: r.minX, y: primaryH - r.maxY, width: r.width, height: r.height))
        }
    }
}
