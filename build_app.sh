#!/bin/bash
# 编译并打包成 DeskPet.app（放在 build/ 目录），再装一份到「应用程序」
# 不想装（只要 build/ 里的）：DESKPET_NO_INSTALL=1 ./build_app.sh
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
    <key>NSDownloadsFolderUsageDescription</key><string>「下载完叼文件」要看「下载」文件夹里有没有新下好的文件（只看文件名，不打开文件）；你喂给桌宠的文件也会从这里移到废纸篓。</string>
    <key>NSCalendarsFullAccessUsageDescription</key><string>「会议前举牌提醒」要读你日历里日程的标题和时间，在开始前几分钟提醒你。只在这台 Mac 上读，不修改、不往外发。</string>
    <key>NSCalendarsUsageDescription</key><string>「会议前举牌提醒」要读你日历里日程的标题和时间，在开始前几分钟提醒你。只在这台 Mac 上读，不修改、不往外发。</string>
    <!-- 桌宠包（第 5 阶段「分享」）：.deskpet 文件，双击用桌宠打开 -->
    <key>UTExportedTypeDeclarations</key>
    <array>
        <dict>
            <key>UTTypeIdentifier</key><string>local.deskpet.pet</string>
            <key>UTTypeDescription</key><string>桌宠包</string>
            <key>UTTypeConformsTo</key><array><string>public.data</string><string>public.content</string></array>
            <key>UTTypeIconFile</key><string>AppIcon</string>
            <key>UTTypeTagSpecification</key>
            <dict><key>public.filename-extension</key><array><string>deskpet</string></array></dict>
        </dict>
    </array>
    <key>CFBundleDocumentTypes</key>
    <array>
        <dict>
            <key>CFBundleTypeName</key><string>桌宠包</string>
            <key>CFBundleTypeRole</key><string>Viewer</string>
            <key>LSHandlerRank</key><string>Owner</string>
            <key>LSItemContentTypes</key><array><string>local.deskpet.pet</string></array>
        </dict>
    </array>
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

# 装到「应用程序」：先完整复制到旁边（ditto 保留签名），再换掉旧的，中途失败旧的还在。
# build/ 里那份从启动台、聚焦搜索里去掉，免得出现两个「桌宠」
if [ "${DESKPET_NO_INSTALL:-}" != "1" ]; then
  DEST="/Applications/DeskPet.app"
  NEW="/Applications/.DeskPet.app.new"
  if [ -w /Applications ] && rm -rf "${NEW:?}" && ditto "$APP" "$NEW"; then
    rm -rf "${DEST:?}" && mv "$NEW" "$DEST"
    LSREG=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister
    "$LSREG" -f "$DEST" >/dev/null 2>&1 || true
    "$LSREG" -u "$APP" >/dev/null 2>&1 || true
    echo "📦 已装到 $DEST"
  else
    rm -rf "${NEW:?}" 2>/dev/null || true
    echo "⚠️  没能装到「应用程序」（没有写入权限？），只在 $APP"
  fi
fi
