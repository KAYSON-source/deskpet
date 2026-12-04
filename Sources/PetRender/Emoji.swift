import AppKit
import PetCore

/// 把 emoji 画成图片（爱心、zzz、食物……）
package enum Emoji {
    @MainActor package static func image(_ s: String, px: Int) -> CGImage {
        Bitmap.render(px, px) { c in
            let g = NSGraphicsContext(cgContext: c, flipped: false)
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = g
            let str = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: CGFloat(px) * 0.78)])
            let b = str.size()
            str.draw(at: NSPoint(x: (CGFloat(px) - b.width) / 2, y: (CGFloat(px) - b.height) / 2))
            NSGraphicsContext.restoreGraphicsState()
        }
    }
}
