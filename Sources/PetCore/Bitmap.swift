import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

/// 最基础的位图工具：建画布、读写 PNG。各模块共用
package enum Bitmap {
    package static let sRGB = CGColorSpace(name: CGColorSpace.sRGB)!

    package static func context(_ w: Int, _ h: Int) -> CGContext {
        CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                  space: sRGB, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    }

    package static func render(_ w: Int, _ h: Int, _ draw: (CGContext) -> Void) -> CGImage {
        let c = context(w, h)
        draw(c)
        return c.makeImage()!
    }

    @discardableResult
    package static func writePNG(_ img: CGImage, to url: URL) -> Bool {
        guard let d = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil) else { return false }
        CGImageDestinationAddImage(d, img, nil)
        return CGImageDestinationFinalize(d)
    }

    package static func loadCG(_ url: URL) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateImageAtIndex(s, 0, nil)
    }
}
