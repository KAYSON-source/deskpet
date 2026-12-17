// 离线研究工具。复用产品的抠图和骨骼，不读写应用存档。
import AppKit
import CoreImage
import PetCore
import PetStudio
import PetRender

enum StudyError: Error { case missingFace, failedRender, invalidArguments }

/// B：用眼距、脸宽和肤色驱动一套矢量头像，发型固定为测试用短发。
func cartoon(_ assets: PetAssets, anchors a: FaceAnchors) -> CGImage {
    let spacing = min(85, max(54, a.eyeDistance / a.faceWidth * 163))
    let ink = CGColor(red: 0.30, green: 0.15, blue: 0.12, alpha: 1)
    let hair = CGColor(red: 0.53, green: 0.30, blue: 0.20, alpha: 1)
    let skin = assets.skin
    return Bitmap.render(480, 410) { c in
        c.translateBy(x: 240, y: 0)
        func oval(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ color: CGColor, border: CGFloat = 0) {
            let box = CGRect(x: x-w/2, y: y-h/2, width: w, height: h)
            c.setFillColor(color)
            c.fillEllipse(in: box)
            if border > 0 { c.setStrokeColor(ink); c.setLineWidth(border); c.strokeEllipse(in: box) }
        }
        let bob = CGMutablePath()
        bob.move(to: CGPoint(x: 0, y: 390))
        for side: CGFloat in [1,-1] {
            bob.addCurve(to: CGPoint(x: side*210, y: 180), control1: CGPoint(x: side*148, y: 400), control2: CGPoint(x: side*180, y: 296))
            bob.addCurve(to: CGPoint(x: 0, y: 32), control1: CGPoint(x: side*284, y: 5), control2: CGPoint(x: side*88, y: 29))
            if side == 1 { bob.move(to: CGPoint(x: 0, y: 390)) }
        }
        c.setLineJoin(.round)
        c.addPath(bob); c.setStrokeColor(.white); c.setLineWidth(27); c.strokePath()
        c.addPath(bob); c.setFillColor(hair); c.setStrokeColor(ink); c.setLineWidth(7); c.drawPath(using: .fillStroke)
        oval(0, 140, 347, 263, .white)
        oval(0, 144, 338, 252, CGColor(red: 0.48 + 0.52*skin.r, green: 0.44 + 0.52*skin.g, blue: 0.39 + 0.52*skin.b, alpha: 1), border: 6)
        for side: CGFloat in [-1,1] {
            c.saveGState()
            c.scaleBy(x: side, y: 1)
            let fringe = CGMutablePath()
            fringe.move(to: CGPoint(x: -3, y: 312))
            fringe.addQuadCurve(to: CGPoint(x: 27, y: 206), control: CGPoint(x: -7, y: 245))
            fringe.addLine(to: CGPoint(x: 34, y: 228))
            fringe.addQuadCurve(to: CGPoint(x: 183, y: 165), control: CGPoint(x: 78, y: 180))
            fringe.addQuadCurve(to: CGPoint(x: 0, y: 331), control: CGPoint(x: 148, y: 355))
            c.addPath(fringe); c.setFillColor(hair); c.fillPath()
            oval(105, 288, 44, 14, CGColor(gray: 1, alpha: 0.24))
            oval(112, 100, 52, 28, CGColor(red: 1, green: 0.48, blue: 0.45, alpha: 0.46))
            oval(spacing, 144, 44, 57, ink)
            oval(spacing-6, 155, 15, 16, .white)
            oval(spacing+8, 138, 7, 7, .white)
            c.restoreGState()
        }
        // 当前只验证一种刘海和发饰模板，尚无跨发型的自动识别。
        c.setLineCap(.round)
        for side: CGFloat in [-1, 1] {
            c.setLineWidth(5)
            c.setStrokeColor(ink.copy(alpha: 0.6)!)
            c.move(to: CGPoint(x: 15 * side, y: 353))
            c.addQuadCurve(to: CGPoint(x: 144 * side, y: 207), control: CGPoint(x: 44 * side, y: 227))
            c.strokePath()
            c.move(to: CGPoint(x: 48 * side, y: 344))
            c.addQuadCurve(to: CGPoint(x: 173 * side, y: 219), control: CGPoint(x: 113 * side, y: 237))
            c.strokePath()
        }
        let pin = CGMutablePath()
        for i in 0..<10 {
            let r: CGFloat = i.isMultiple(of: 2) ? 26 : 13
            let theta = CGFloat(i) * .pi / 5
            let pt = CGPoint(x: 146 + sin(theta) * r, y: 250 + cos(theta) * r)
            if i == 0 { pin.move(to: pt) } else { pin.addLine(to: pt) }
        }
        pin.closeSubpath()
        c.setLineWidth(4); c.setStrokeColor(ink)
        c.setFillColor(CGColor(red: 1, green: 0.78, blue: 0.27, alpha: 1))
        c.addPath(pin); c.drawPath(using: .fillStroke)
        c.setLineCap(.round); c.setStrokeColor(ink); c.setLineWidth(6)
        c.move(to: CGPoint(x: -22,y: 93)); c.addQuadCurve(to: CGPoint(x: 22,y: 93), control: CGPoint(x: 0,y: 73)); c.strokePath()
    }
}

/// C：本机 Core Image 降噪、保边平滑和分色，保留眼睛与唇形。只在原 Alpha 内着色。
func paint(_ image: CGImage, context: CIContext) throws -> CGImage {
    let source = CIImage(cgImage: image)
    let base = source.composited(over: CIImage(color: .white)).cropped(to: source.extent)
    let smooth = base.clampedToExtent()
        .applyingFilter("CINoiseReduction", parameters: ["inputNoiseLevel": 0.10, "inputSharpness": 0.25])
        .applyingFilter("CIMedianFilter").cropped(to: source.extent)
    let tint = smooth.applyingFilter("CIColorControls", parameters: ["inputSaturation": 1.18, "inputBrightness": 0.036])
        .applyingFilter("CIColorPosterize", parameters: ["inputLevels": 15])
    let mix = tint.applyingFilter("CIDissolveTransition", parameters: [kCIInputTargetImageKey: smooth, kCIInputTimeKey: 0.36])
    let ink = smooth.clampedToExtent().applyingGaussianBlur(sigma: 1.1)
        .applyingFilter("CIColorControls", parameters: ["inputSaturation": 0])
        .applyingFilter("CIEdges", parameters: ["inputIntensity": 2])
        .applyingFilter("CIColorInvert").cropped(to: source.extent)
    let lines = ink.applyingFilter("CIMultiplyCompositing", parameters: [kCIInputBackgroundImageKey: mix])
    let shaded = mix.applyingFilter("CIDissolveTransition", parameters: [kCIInputTargetImageKey: lines, kCIInputTimeKey: 0.28])
    let result = shaded.applyingFilter("CISourceInCompositing", parameters: [kCIInputBackgroundImageKey: source])
    guard let out = context.createCGImage(result, from: source.extent) else { throw StudyError.failedRender }
    return out
}

guard CommandLine.arguments.count == 3, PetStore.isTestCopy else { throw StudyError.invalidArguments }
let destination = URL(fileURLWithPath: CommandLine.arguments[2])
try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
let original = try Matting.process(url: URL(fileURLWithPath: CommandLine.arguments[1]))
guard let anchors = FaceRig.frames(for: original.head)?.anchors else { throw StudyError.missingFace }
let context = CIContext(options: [.useSoftwareRenderer: true])
for key in ["A","B","C"] {
    let start = Date()
    var assets = original
    if key == "B" {
        assets.head = cartoon(assets, anchors: anchors)
        // 纸片人保留下半部的服装。只适用于正面单人、不遮脸的测试照。
        guard let bodyFace = FaceRig.frames(for: original.body)?.anchors else { throw StudyError.missingFace }
        let paper = original.body
        let width = CGFloat(paper.width), height = CGFloat(paper.height)
        let neck = height - bodyFace.chin.y
        let x = bodyFace.eyeCenter.x
        let headWidth = min(bodyFace.faceWidth * 1.75, width * 1.1)
        let top = neck + headWidth * 410 / 480
        let margin = max(0, headWidth / 2 - min(x, width - x))
        assets.body = Bitmap.render(Int(ceil(width + 2 * margin)), Int(ceil(top))) { c in
            c.translateBy(x: margin, y: 0)
            c.saveGState()
            c.clip(to: CGRect(x: 0, y: 0, width: width, height: neck + headWidth * 0.16))
            c.draw(paper, in: CGRect(x: 0, y: 0, width: width, height: height))
            c.restoreGState()
            c.draw(assets.head, in: CGRect(x: x - headWidth / 2, y: neck - 12, width: headWidth, height: top - neck))
        }
    }
    if key == "C" {
        assets.head = try paint(original.head, context: context)
        assets.body = try paint(original.body, context: context)
    }
    let elapsed = Date().timeIntervalSince(start)
    let styles: [PetStyle] = [.hoodie, .suit, .uniform, .cat, .mochi, .paper]
    let images = try styles.map { style in
        guard let image = Portrait.render(assets, style: style) else { throw StudyError.failedRender }
        guard Bitmap.writePNG(image, to: destination.appendingPathComponent("\(key)-\(style.rawValue).png")) else { throw StudyError.failedRender }
        return image
    }
    let sheet = Bitmap.render(1440, 960) { c in
        c.setFillColor(CGColor(red: 0.91, green: 0.94, blue: 0.96, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: 1440, height: 960))
        for (i, im) in images.enumerated() {
            let s = 414.0 / Double(max(im.width, im.height))
            let w = Double(im.width)*s, h = Double(im.height)*s
            c.draw(im, in: CGRect(x: Double(i%3)*480+(480-w)/2, y: Double(1-i/3)*480+(480-h)/2, width: w, height: h))
        }
    }
    guard Bitmap.writePNG(sheet, to: destination.appendingPathComponent("\(key).png")) else { throw StudyError.failedRender }
    print(key, images.count, "style only (ms)", elapsed * 1000)
}
