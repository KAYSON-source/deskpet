import AppKit
import PetCore

/// 界面里用的「全身照」：某种造型站着不动的一帧，透明底，裁到刚好包住桌宠
@MainActor package enum Portrait {
    // 每套造型只缓存一张默认角色半身像，不缓存用户照片。
    private static var avatars: [PetStyle: CGImage] = [:]
    package static func avatar(_ assets: PetAssets, style: PetStyle) -> CGImage {
        guard assets.isDango else { return assets.head }
        if let image = avatars[style] { return image }
        guard let full = render(assets, style: style, scale: 2) else { return assets.head }
        let side = min(full.width, full.height)
        let box = CGRect(x: (full.width - side)/2, y: 0, width: side, height: side)
        guard let image = full.cropping(to: box) else { return assets.head }
        avatars[style] = image
        return image
    }

    /// scale = 像素倍数（界面上按 1/scale 显示就是桌面上的实际大小）
    package static func render(_ assets: PetAssets, style: PetStyle, outfit: Outfit = Outfit(), scale: Int = 3) -> CGImage? {
        guard let image = frame(assets, style: style, outfit: outfit, scale: scale) else { return nil }
        return trimmed(image, margin: 2 * scale)
    }

    /// 图层组装留在主线程。向导逐张绘制，扫描透明边界放到后台。
    package static func preview(_ assets: PetAssets, style: PetStyle) async -> CGImage? {
        guard !Task.isCancelled,
              let image = frame(assets, style: style, outfit: Outfit(), scale: 3) else { return nil }
        return await trimPreview(image)
    }

    private nonisolated static func trimPreview(_ image: CGImage) async -> CGImage? {
        guard !Task.isCancelled else { return nil }
        return trimmed(image, margin: 6)
    }

    private static func frame(_ assets: PetAssets, style: PetStyle, outfit: Outfit, scale: Int) -> CGImage? {
        let cw = Int(K.winW), ch = Int(K.winH)
        let rig = RigFactory.make(style, assets)
        rig.setOutfit(outfit)
        let host = CALayer()
        host.bounds = CGRect(x: 0, y: 0, width: cw, height: ch)
        rig.root.position = CGPoint(x: K.winW / 2, y: K.feetY)
        host.addSublayer(rig.root)
        // 和样张一样的时刻：站着、朝右、轻轻呼吸
        rig.update(RigState(mode: .idle, t: 0.45, modeTime: 0.1, facing: 1, walkPhase: 0, squash: 1, swing: 0, reveal: 1))
        let c = Bitmap.context(cw * scale, ch * scale)
        c.scaleBy(x: CGFloat(scale), y: CGFloat(scale))
        host.render(in: c)
        return c.makeImage()
    }

    /// 裁掉四周全透明的部分（留一点边，阴影不会被切掉）
    nonisolated package static func trimmed(_ img: CGImage, margin: Int = 0) -> CGImage? {
        let w = img.width, h = img.height
        let c = Bitmap.context(w, h)
        c.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
        guard let data = c.data else { return img }
        let px = data.bindMemory(to: UInt8.self, capacity: c.bytesPerRow * h)
        var minX = w, minY = h, maxX = -1, maxY = -1
        for y in 0..<h {
            let row = px + y * c.bytesPerRow
            for x in 0..<w where row[x * 4 + 3] > 8 {
                if x < minX { minX = x }
                if x > maxX { maxX = x }
                if y < minY { minY = y }
                if y > maxY { maxY = y }
            }
        }
        guard maxX >= minX, maxY >= minY else { return nil }   // 什么都没画出来
        // 位图内存是从上往下的行，cropping 用的也是从上往下的坐标，两边一致
        let r = CGRect(x: minX - margin, y: minY - margin, width: maxX - minX + 1 + 2 * margin,
                       height: maxY - minY + 1 + 2 * margin).intersection(CGRect(x: 0, y: 0, width: w, height: h))
        return c.makeImage()?.cropping(to: r)
    }
}
