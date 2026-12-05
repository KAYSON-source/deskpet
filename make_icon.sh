#!/bin/bash
# 重新生成 App 图标：Resources/AppIcon.icns（图标是 AppIconArt.swift 里用代码画的，改了画法再跑一次）
set -euo pipefail
cd "$(dirname "$0")"

swift build -c release
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
.build/release/DeskPet --render-iconset "$TMP/AppIcon.iconset"
mkdir -p Resources
iconutil -c icns "$TMP/AppIcon.iconset" -o Resources/AppIcon.icns
echo "✅ 已生成 Resources/AppIcon.icns"
