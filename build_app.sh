#!/bin/bash
# 编译并打包成 Tufty.app（放在 build/ 目录），再装一份到「应用程序」
# 不想装（只要 build/ 里的）：DESKPET_NO_INSTALL=1 ./build_app.sh
set -euo pipefail
cd "$(dirname "$0")"

NAME="Tufty"
BUNDLE_ID="io.github.kayson-source.tufty"
VERSION="1.0"
# 内部版本号：每次提交加一（自动更新靠它比新旧）
BUILD="$(git rev-list --count HEAD 2>/dev/null || echo 1)"

# 通用版：Apple 芯片和 Intel 的 Mac 都能跑（只装了命令行工具也行）
ARCHS=(--arch arm64 --arch x86_64)
swift build -c release "${ARCHS[@]}"
BIN_DIR="$(swift build -c release "${ARCHS[@]}" --show-bin-path)"

APP="build/$NAME.app"
rm -rf "$APP" "build/DeskPet.app"     # build/DeskPet.app：改名前的旧包
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN_DIR/$NAME" "$APP/Contents/MacOS/$NAME"
[ "$(lipo -archs "$APP/Contents/MacOS/$NAME")" = "x86_64 arm64" ] || { echo "❌ 不是通用版：$(lipo -archs "$APP/Contents/MacOS/$NAME")"; exit 1; }
cp Resources/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
# 文字表（Mac 和 Windows 共用的 text/，见 text/README.md）：只带各语言的 .json
for d in text/*/; do
    lang="$(basename "$d")"
    mkdir -p "$APP/Contents/Resources/text/$lang"
    cp "$d"*.json "$APP/Contents/Resources/text/$lang/"
done
[ -n "$(ls "$APP/Contents/Resources/text/zh-Hans/"*.json 2>/dev/null)" ] || { echo "❌ App 里没有文字表"; exit 1; }
# 系统弹窗的文字（权限说明、文件类型名）按语言写进 <语言>.lproj/InfoPlist.strings；
# 有了这些 .lproj，系统自带的面板（打开文件、权限弹窗）也会用 App 选的语言
python3 - "$APP/Contents/Resources" <<'PY' || { echo "❌ 写 InfoPlist.strings 失败"; exit 1; }
import json, os, sys
res = sys.argv[1]
def table(lang):
    d = {}
    folder = os.path.join("text", lang)
    for f in sorted(os.listdir(folder)):
        if f.endswith(".json"):
            d.update(json.load(open(os.path.join(folder, f), encoding="utf-8")))
    return d
zh = table("zh-Hans")
keys = {
    "NSDesktopFolderUsageDescription": "system.permission.desktop",
    "NSDocumentsFolderUsageDescription": "system.permission.documents",
    "NSDownloadsFolderUsageDescription": "system.permission.downloads",
    "NSCalendarsFullAccessUsageDescription": "system.permission.calendars",
    "NSCalendarsUsageDescription": "system.permission.calendars",
}
for lang in sorted(os.listdir("text")):
    if not os.path.isdir(os.path.join("text", lang)):
        continue
    t = table(lang)
    get = lambda k: t.get(k, zh[k])
    q = lambda s: '"' + s.replace("\\", "\\\\").replace('"', '\\"').replace("\n", "\\n") + '"'
    lines = [f"{q(plist)} = {q(get(key))};" for plist, key in keys.items()]
    # 文件类型名：系统用 Info.plist 里写的（中文）那句当键来找翻译
    lines += [f"{q(zh[k])} = {q(get(k))};" for k in ("system.filetype.pet", "system.filetype.petOld")]
    d = os.path.join(res, f"{lang}.lproj")
    os.makedirs(d, exist_ok=True)
    open(os.path.join(d, "InfoPlist.strings"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
PY

cat > "$APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>$NAME</string>
    <key>CFBundleDisplayName</key><string>$NAME</string>
    <key>CFBundleIdentifier</key><string>$BUNDLE_ID</string>
    <key>CFBundleExecutable</key><string>$NAME</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundleShortVersionString</key><string>$VERSION</string>
    <key>CFBundleVersion</key><string>$BUILD</string>
    <key>CFBundleDevelopmentRegion</key><string>zh_CN</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.entertainment</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSDesktopFolderUsageDescription</key><string>你把桌面上的文件喂给桌宠时，要把它移到废纸篓。</string>
    <key>NSDocumentsFolderUsageDescription</key><string>你把「文稿」里的文件喂给桌宠时，要把它移到废纸篓。</string>
    <key>NSDownloadsFolderUsageDescription</key><string>「下载完叼文件」要看「下载」文件夹里有没有新下好的文件（只看文件名，不打开文件）；你喂给桌宠的文件也会从这里移到废纸篓。</string>
    <key>NSCalendarsFullAccessUsageDescription</key><string>「会议前举牌提醒」要读你日历里日程的标题和时间，在开始前几分钟提醒你。只在这台 Mac 上读，不修改、不往外发。</string>
    <key>NSCalendarsUsageDescription</key><string>「会议前举牌提醒」要读你日历里日程的标题和时间，在开始前几分钟提醒你。只在这台 Mac 上读，不修改、不往外发。</string>
    <!-- 桌宠包（第 5 阶段「分享」）：.tufty 文件，双击用 Tufty 打开 -->
    <key>UTExportedTypeDeclarations</key>
    <array>
        <dict>
            <key>UTTypeIdentifier</key><string>$BUNDLE_ID.pet</string>
            <key>UTTypeDescription</key><string>Tufty 桌宠包</string>
            <key>UTTypeConformsTo</key><array><string>public.data</string><string>public.content</string></array>
            <key>UTTypeIconFile</key><string>AppIcon</string>
            <key>UTTypeTagSpecification</key>
            <dict><key>public.filename-extension</key><array><string>tufty</string></array></dict>
        </dict>
    </array>
    <!-- 改名前的 .deskpet 文件：还能双击打开 -->
    <key>UTImportedTypeDeclarations</key>
    <array>
        <dict>
            <key>UTTypeIdentifier</key><string>local.deskpet.pet</string>
            <key>UTTypeDescription</key><string>Tufty 桌宠包（旧版）</string>
            <key>UTTypeConformsTo</key><array><string>public.data</string><string>public.content</string></array>
            <key>UTTypeIconFile</key><string>AppIcon</string>
            <key>UTTypeTagSpecification</key>
            <dict><key>public.filename-extension</key><array><string>deskpet</string></array></dict>
        </dict>
    </array>
    <key>CFBundleDocumentTypes</key>
    <array>
        <dict>
            <key>CFBundleTypeName</key><string>Tufty 桌宠包</string>
            <key>CFBundleTypeRole</key><string>Viewer</string>
            <key>LSHandlerRank</key><string>Owner</string>
            <key>LSItemContentTypes</key><array><string>$BUNDLE_ID.pet</string><string>local.deskpet.pet</string></array>
        </dict>
    </array>
</dict>
</plist>
EOF
plutil -lint "$APP/Contents/Info.plist" >/dev/null

# 签名：打开加固运行时（公证必须开；要额外声明的权限在 Resources/Tufty.entitlements）。
# 这台 Mac 上有「DeskPet Local Signing」本地证书就用它（签名要求 = 这张证书，重新打包后系统还认得是同一个 App，
# 给过的权限不会丢）；没有就退回临时签名（每次都像新 App）。正式发布用 Developer ID 证书（7.3）
SIGN=(--force --options runtime --entitlements Resources/Tufty.entitlements --timestamp=none)
IDENTITY="DeskPet Local Signing"
if security find-identity -p codesigning 2>/dev/null | grep -q "\"$IDENTITY\"" \
   && codesign "${SIGN[@]}" --sign "$IDENTITY" "$APP" >/dev/null 2>&1; then
  echo "🔏 用本地证书「${IDENTITY}」签名（加固运行时）"
else
  codesign "${SIGN[@]}" --sign - "$APP" >/dev/null
  echo "⚠️  没找到本地证书，用临时签名（加固运行时；重新打包后系统权限可能要重新给）"
fi
codesign --verify --strict "$APP"
echo "✅ 已生成 ${APP}（${VERSION}，内部版本 ${BUILD}）"

LSREG=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister

# 装到「应用程序」：先完整复制到旁边（ditto 保留签名），再换掉旧的，中途失败旧的还在。
# build/ 里那份从启动台、聚焦搜索里去掉，免得出现两个 Tufty。
# 改名前装的 DeskPet.app 挪到废纸篓（不直接删，想找回从废纸篓拖回来就行）
if [ "${DESKPET_NO_INSTALL:-}" != "1" ]; then
  DEST="/Applications/$NAME.app"
  NEW="/Applications/.$NAME.app.new"
  if [ -w /Applications ] && rm -rf "${NEW:?}" && ditto "$APP" "$NEW"; then
    rm -rf "${DEST:?}" && mv "$NEW" "$DEST"
    "$LSREG" -f "$DEST" >/dev/null 2>&1 || true
    "$LSREG" -u "$APP" >/dev/null 2>&1 || true
    echo "📦 已装到 $DEST"
    OLD="/Applications/DeskPet.app"
    if [ -d "$OLD" ]; then
      TRASH="$HOME/.Trash/DeskPet.app"
      [ -e "$TRASH" ] && TRASH="$HOME/.Trash/DeskPet $(date +%Y%m%d-%H%M%S).app"
      "$LSREG" -u "$OLD" >/dev/null 2>&1 || true
      mv "$OLD" "$TRASH" && echo "🗑  改名前的 DeskPet.app 已挪到废纸篓"
    fi
  else
    rm -rf "${NEW:?}" 2>/dev/null || true
    echo "⚠️  没能装到「应用程序」（没有写入权限？），只在 $APP"
  fi
fi
