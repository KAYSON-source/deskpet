#!/bin/bash
# 第一参数为 030255d 的独立干净副本，第二参数为新建的结果目录。
set -euo pipefail
cd "$(dirname "$0")/../.."
old=$(cd "${1:?需要旧版仓库路径}" && pwd)
test "$(git -C "$old" rev-parse HEAD)" = 030255d0befde92d09c60dd48ef14c5020dc112c
test -z "$(git -C "$old" status --porcelain)"
mkdir "${2:?需要新的输出目录}"
dest=$(cd "$2" && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/data" "$tmp/old"
export DESKPET_DATA_DIR="$tmp/data" DESKPET_CRASH_DIR="$tmp/crash" DESKPET_NO_INSTALL=1
export TUFTY_OFFSCREEN_TEST=1 TUFTY_TEXT_DIR="$PWD/text" TUFTY_LANG=zh-Hans
compile_probe() {
    local checkout=$1 out=$2 b identity
    shift 2
    swift build --package-path "$checkout" -c release --arch arm64 --arch x86_64
    b="$checkout/.build/out/Products/Release"
    identity=$(basename "$checkout" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C sed -E 's/[^a-z0-9_]/_/g; s/^([0-9])/_\1/')
    swiftc -swift-version 6 -O "$@" -package-name "$identity" -I "$b" tools/motion-check/main.swift "$b"/Pet*.o -o "$tmp/$out"
    swiftc -swift-version 6 -O -parse-as-library -package-name "$identity" -I "$b" tools/motion-check/metrics.swift "$b"/Pet*.o -o "$tmp/measure"
    "$tmp/measure" > "$dest/$out.csv"
}
compile_probe "$old" baseline
"$tmp/baseline" "$tmp/old"
compile_probe "$PWD" current -D MOTION_V2
"$tmp/current" "$dest" "$tmp/old"
