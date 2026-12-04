import AppKit

/// 全局尺寸常量（单位：点）
enum K {
    /// 桌宠窗口大小。窗口跟着桌宠移动，只比桌宠本身大一圈（留给气泡和特效）
    static let winW: CGFloat = 320
    static let winH: CGFloat = 300
    /// 脚底距离窗口底边的距离
    static let feetY: CGFloat = 14
}

/// A = 大头Q版（照片头 + 卡通身体），B = 纸片人（整张抠图做弹性形变）
enum PetStyle: String, Codable {
    case chibi, paper
}

struct RGB: Codable {
    var r: Double, g: Double, b: Double
    var cg: CGColor { CGColor(srgbRed: r, green: g, blue: b, alpha: 1) }
    func scaled(_ f: Double) -> RGB { RGB(r: min(1, r * f), g: min(1, g * f), b: min(1, b * f)) }
}

/// 一只桌宠需要的全部素材
struct PetAssets {
    var head: CGImage   // 抠好的头（带白色贴纸描边）
    var body: CGImage   // 抠好的全身（带白色贴纸描边）
    var shirt: RGB      // 从照片里取的衣服颜色 → Q版身体颜色
    var skin: RGB       // 从照片里取的肤色 → Q版手的颜色
    var hasFace: Bool
}

enum PetMode {
    case idle, walking, sleeping, dragging, falling, eating, happy, excited
    case docked     // 躲在屏幕侧边，只露出一点
}

/// 每帧传给骨骼（rig）的状态
struct RigState {
    var mode: PetMode
    var t: Double           // 全局时间
    var modeTime: Double    // 进入当前状态后的时间
    var facing: CGFloat     // 1 向右，-1 向左
    var walkPhase: Double
    var squash: CGFloat     // 1 = 正常，<1 = 被压扁
    var swing: CGFloat      // 被拖拽时的左右甩动 -1...1
    var reveal: CGFloat = 0 // 躲边时探出来的程度 0...1
}

/// 桌宠的"骨骼"：A、B 两种风格各一个实现。坐标原点 = 脚底中心，y 向上
@MainActor protocol PetRig: AnyObject {
    var root: CALayer { get }
    /// 身体可点击区域（相对脚底）
    var hitRect: CGRect { get }
    /// 头部区域（相对脚底），用来判断"摸头"
    var headRect: CGRect { get }
    func setAssets(_ a: PetAssets)
    func update(_ s: RigState)
}
