import SwiftUI

/// 视图自己的小状态（鼠标悬停、选中了哪个……），用法和 SwiftUI 的 `@State` 一样。
///
/// 为什么不直接用 `@State`：新版 SDK 里 `@State` 变成了宏，宏的编译插件只随完整 Xcode 提供，
/// 这台电脑只有命令行工具，编译不了。这里用 `@StateObject` 包一层，效果相同。
/// 第 7 阶段（正式发布）迁移到 Xcode 工程后，可以全部换回 `@State`。
@propertyWrapper
package struct ViewState<Value>: DynamicProperty {
    private final class Box: ObservableObject {
        @Published var value: Value
        init(_ value: Value) { self.value = value }
    }

    @StateObject private var box: Box

    package init(wrappedValue: Value) {
        _box = StateObject(wrappedValue: Box(wrappedValue))
    }

    package var wrappedValue: Value {
        get { box.value }
        nonmutating set { box.value = newValue }
    }

    package var projectedValue: Binding<Value> { $box.value }
}
