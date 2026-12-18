#!/bin/bash
# 用仓库的合成人像在屏外渲染，命令行参数为新建的输出目录。
set -euo pipefail
cd "$(dirname "$0")/../.."
dest=${1:?请指定新的输出目录}
mkdir "$dest"
export DESKPET_NO_INSTALL=1 TUFTY_OFFSCREEN_TEST=1 TUFTY_TEXT_DIR="$PWD/text"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/data"
export DESKPET_DATA_DIR="$tmp/data" DESKPET_CRASH_DIR="$tmp/crash"
swift build -c release --arch arm64 --arch x86_64
b=.build/out/Products/Release
# SwiftPM derives package visibility from the checkout directory.
identity=$(basename "$PWD" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C sed -E 's/[^a-z0-9_]/_/g; s/^([0-9])/_\1/')
swiftc -swift-version 6 -package-name "$identity" -I "$b" tools/photo-d/main.swift "$b"/Pet*.o -o "$tmp/probe"
"$tmp/probe" "$dest"
