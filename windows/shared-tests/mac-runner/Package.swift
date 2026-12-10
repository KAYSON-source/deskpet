// swift-tools-version:5.9
import PackageDescription

// 用 Mac 版的代码算共用测试题的答案（见 ../README.md）。
// 不改 Mac 版：GitHub 上的 macOS 电脑跑之前，把仓库里的 Sources/PetCore/*.swift 原样复制到 Sources/MacAnswers/PetCore/，
// 和这里的答题代码编在一起（同一个模块，Mac 版里 package 级别的东西都能直接用）
let package = Package(
    name: "MacAnswers",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "MacAnswers"),
    ]
)
