#!/bin/bash
# 运行单元测试。
# 这台机器只装了 Command Line Tools（没有完整 Xcode）：XCTest 不可用，
# Swift Testing 的宏插件也不在默认搜索路径里，所以要手动指定。装了 Xcode 后直接 `swift test` 即可。
set -euo pipefail
cd "$(dirname "$0")"
PLUGINS=/Library/Developer/CommandLineTools/usr/lib/swift/host/plugins/testing
if [ -d "$PLUGINS" ]; then
    swift test -Xswiftc -plugin-path -Xswiftc "$PLUGINS" "$@"
else
    swift test "$@"
fi
