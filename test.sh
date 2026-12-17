#!/bin/bash
# 运行单元测试。
# 这台机器只装了 Command Line Tools（没有完整 Xcode）：XCTest 不可用，
# Swift Testing 的宏插件也不在默认搜索路径里，所以要手动指定。装了 Xcode 后直接 `swift test` 即可。
set -euo pipefail
cd "$(dirname "$0")"
# 文案断言使用中文样本，避免测试随宿主系统语言改变。显式指定的语言仍优先。
export TUFTY_LANG="${TUFTY_LANG:-zh-Hans}"
PLUGINS=/Library/Developer/CommandLineTools/usr/lib/swift/host/plugins/testing
if [ -d "$PLUGINS" ]; then
    swift test -Xswiftc -plugin-path -Xswiftc "$PLUGINS" "$@"
else
    swift test "$@"
fi
