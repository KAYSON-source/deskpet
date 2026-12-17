import AppKit
import Vision
import PetCore
import PetStudio
import PetRender

enum Failure: Error { case arguments, image, output }
guard PetStore.isTestCopy, CommandLine.arguments.count == 4 else { throw Failure.arguments }
let root = URL(fileURLWithPath: CommandLine.arguments[3])
guard let grid = Bitmap.loadCG(URL(fileURLWithPath: CommandLine.arguments[1])),
      grid.width == grid.height, grid.width >= 300 else { throw Failure.image }
func save(_ image: CGImage, _ file: String) throws {
    guard Bitmap.writePNG(image, to: root.appendingPathComponent(file + ".png")) else { throw Failure.output }
}
let styles: [PetStyle] = [.hoodie, .suit, .uniform, .cat, .mochi, .paper]
var rows: [[CGImage]] = []
for i in 0...9 {
    let input: URL
    if i == 9 {
        input = URL(fileURLWithPath: CommandLine.arguments[2])
    } else {
        let n = grid.width / 3
        let rect = CGRect(x: i%3*n+3, y: i/3*n+3, width: n-6, height: n-6)
        guard let tile = grid.cropping(to: rect) else { throw Failure.image }
        try save(tile, "input-\(i)")
        input = root.appendingPathComponent("input-\(i).png")
    }
    let draft = try Matting.analyze(url: input)
    let a = try Matting.render(draft, edits: CutoutEdits())
    let editor = CutoutEditor(draft: draft, edits: CutoutEdits())
    guard let preview = editor.headPreview(), a.hasFace,
          preview.width == a.head.width, preview.height == a.head.height,
          let lhs = preview.dataProvider?.data, let rhs = a.head.dataProvider?.data, CFEqual(lhs, rhs) else { throw Failure.image }
    // 在头部涂一笔，重新从原始草稿回放，逐像素验证编辑预览与保存素材。
    editor.beginStroke(erase: true, radius: 0.025, at: CGPoint(x: 0.43, y: 0.26))
    editor.endStroke()
    let replay = try Matting.render(draft, edits: editor.edits)
    guard let edited = editor.headPreview(),
          edited.width == replay.head.width, edited.height == replay.head.height,
          let p = edited.dataProvider?.data, let q = replay.head.dataProvider?.data,
          CFEqual(p, q) else { throw Failure.image }
    let faces = VNDetectFaceRectanglesRequest()
    try VNImageRequestHandler(cgImage: a.body).perform([faces])
    print(i, a.hasFace, a.head.width, a.head.height, "paper faces", faces.results?.count ?? 0)
    var row = [draft.source]
    for style in styles {
        guard let pic = Portrait.render(a, style: style, scale: 3) else { throw Failure.image }
        try save(pic, "\(i)-\(style.rawValue)")
        row.append(pic)
    }
    rows.append(row)
}
let size = 310
let sheet = Bitmap.render(7 * size, rows.count * size) { c in
    c.setFillColor(CGColor(red: 0.88, green: 0.92, blue: 0.96, alpha: 1))
    c.fill(CGRect(x: 0, y: 0, width: 7*size, height: rows.count*size))
    for (r,row) in rows.enumerated() {
        for (j,img) in row.enumerated() {
            let ratio = CGFloat(size-16) / CGFloat(max(img.width,img.height))
            let w = CGFloat(img.width)*ratio, h = CGFloat(img.height)*ratio
            c.draw(img, in: CGRect(x: CGFloat(j*size+size/2)-w/2,
                  y: CGFloat((rows.count-r-1)*size+size/2)-h/2, width: w, height: h))
        }
    }
}
try save(sheet, "sheet")
