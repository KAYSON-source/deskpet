#!/bin/bash
# 第一参数为 47a019c 的独立干净副本，第二参数为新建的结果目录。
set -euo pipefail
cd "$(dirname "$0")/../.."
old=$(cd "${1:?需要旧版仓库路径}" && pwd)
test "$(git -C "$old" rev-parse HEAD)" = 47a019c07dbb94e90f2247a43c3f79b6d70defec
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
    swiftc -swift-version 6 -O "$@" -package-name "$identity" -I "$b" tools/quiet-check/{main,decisions,joins}.swift "$b"/Pet*.o -o "$tmp/$out"
}
compile_probe "$old" baseline
"$tmp/baseline" "$tmp/old" --joins > "$dest/joins-old.csv"
"$tmp/baseline" "$tmp/old" > "$dest/baseline.csv"
compile_probe "$PWD" current -D QUIET_NEW
"$tmp/current" "$dest" --joins > "$dest/joins-new.csv"
"$tmp/current" "$dest" "$tmp/old" > "$dest/current.csv"
