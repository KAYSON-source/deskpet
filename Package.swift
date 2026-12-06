// swift-tools-version:5.9
import PackageDescription

// 模块划分见 ARCHITECTURE.md
//   PetCore    —— 数据模型、存储、基础位图工具（最底层，不依赖其它模块）
//   PetStudio  —— 抠图：照片 → 素材
//   PetRender  —— 外表：骨骼动画、气泡、特效
//   PetStage   —— 身体与舞台：窗口、物理、互动
//   PetSensors —— 感官：感知电脑上发生的事，变成事件
//   PetUI      —— 界面：视觉风格、组件库（SwiftUI）、各个页面
//   PetVoice   —— 会说话：调模型（Claude / Apple 本机 / 假模型）、API Key 存钥匙串
//   DeskPet    —— App：菜单栏、组装（源码在 Sources/DeskPetApp）
let package = Package(
    name: "DeskPet",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "PetCore"),
        .target(name: "PetStudio", dependencies: ["PetCore"]),
        .target(name: "PetRender", dependencies: ["PetCore"]),
        .target(name: "PetStage", dependencies: ["PetCore", "PetRender"]),
        .target(name: "PetSensors", dependencies: ["PetCore"]),
        .target(name: "PetUI", dependencies: ["PetCore"]),
        .target(name: "PetVoice", dependencies: ["PetCore"]),
        .executableTarget(name: "DeskPet",
                          dependencies: ["PetCore", "PetStudio", "PetRender", "PetStage", "PetSensors", "PetUI", "PetVoice"],
                          path: "Sources/DeskPetApp"),
        .testTarget(name: "PetCoreTests", dependencies: ["PetCore"]),
        .testTarget(name: "PetStageTests", dependencies: ["PetStage", "PetCore"]),
        .testTarget(name: "PetSensorsTests", dependencies: ["PetSensors", "PetCore"]),
        .testTarget(name: "PetRenderTests", dependencies: ["PetRender", "PetCore"]),
        .testTarget(name: "PetUITests", dependencies: ["PetUI", "PetCore"]),
        .testTarget(name: "PetStudioTests", dependencies: ["PetStudio", "PetCore"]),
        .testTarget(name: "PetVoiceTests", dependencies: ["PetVoice", "PetCore"]),
    ]
)
