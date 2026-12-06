#!/bin/bash
# 编译并打包成 DeskPet.app（放在 build/ 目录）
set -euo pipefail
cd "$(dirname "$0")"

swift build -c release

APP="build/DeskPet.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp .build/release/DeskPet "$APP/Contents/MacOS/DeskPet"
cp Resources/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"

cat > "$APP/Contents/Info.plist" <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>DeskPet</string>
    <key>CFBundleDisplayName</key><string>桌宠</string>
    <key>CFBundleIdentifier</key><string>local.deskpet.app</string>
    <key>CFBundleExecutable</key><string>DeskPet</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundleShortVersionString</key><string>0.1.0</string>
    <key>CFBundleVersion</key><string>1</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSDesktopFolderUsageDescription</key><string>桌宠需要把你喂给它的文件移到废纸篓。</string>
    <key>NSDocumentsFolderUsageDescription</key><string>桌宠需要把你喂给它的文件移到废纸篓。</string>
    <key>NSDownloadsFolderUsageDescription</key><string>桌宠需要把你喂给它的文件移到废纸篓。</string>
</dict>
</plist>
EOF

# 签名：这台 Mac 上有「DeskPet Local Signing」本地证书就用它（签名要求 = 这张证书，
# 重新打包后系统还认得是同一个 App，给过的权限不会丢）；没有就退回临时签名（每次都像新 App）
IDENTITY="DeskPet Local Signing"
if security find-identity -p codesigning 2>/dev/null | grep -q "\"$IDENTITY\"" \
   && codesign --force --sign "$IDENTITY" "$APP" >/dev/null 2>&1; then
  echo "🔏 用本地证书「$IDENTITY」签名"
else
  codesign --force --sign - "$APP" >/dev/null 2>&1 || true
  echo "⚠️  没找到本地证书，用临时签名（重新打包后系统权限可能要重新给）"
fi
echo "✅ 已生成 $APP"
