#!/bin/bash
# 出安装包：build/Tufty-<版本>.dmg（打开后左边 Tufty，右边「应用程序」文件夹，拖过去就装好了）
#
# 做法：先打好 Tufty.app（不装到「应用程序」）→ 建一个可写的磁盘镜像挂上（不在访达里显示）→
# 放 App、「应用程序」的快捷方式、背景图、卷图标 → 写访达的窗口布局（.DS_Store，不遥控访达）→
# 推出 → 压缩成只读的 .dmg → 签名、校验。
# 现在没有 Apple 开发者账号：用本机证书或临时签名，别人下载后打开会被系统拦（7.3 换成 Developer ID + 公证）
set -euo pipefail
cd "$(dirname "$0")"

NAME="Tufty"
DESKPET_NO_INSTALL=1 ./build_app.sh
APP="build/$NAME.app"
VERSION="$(plutil -extract CFBundleShortVersionString raw "$APP/Contents/Info.plist")"
OUT="build/$NAME-$VERSION.dmg"

if [ -e "/Volumes/$NAME" ]; then
  echo "❌ 已经挂着一个叫 $NAME 的磁盘（/Volumes/$NAME），先在访达里推出它再来"
  exit 1
fi

WORK="$(mktemp -d)"
MNT=""
cleanup() {
  if [ -n "$MNT" ] && [ -d "$MNT" ]; then hdiutil detach "$MNT" -quiet -force || true; fi
  rm -rf "${WORK:?}"
}
trap cleanup EXIT

# 背景图：1 倍 + 2 倍合成一个 TIFF（Retina 屏上也清楚）
# 调打包命令时也指一个空的数据副本：万一参数没认出来、App 整个跑起来，也碰不到真的数据
export DESKPET_DATA_DIR="$WORK/data"
BIN="$APP/Contents/MacOS/$NAME"      # 刚打好的那份（和装进去的一样）
"$BIN" --render-dmg-background "$WORK/bg" >/dev/null
tiffutil -cathidpicheck "$WORK/bg/background.png" "$WORK/bg/background@2x.png" -out "$WORK/background.tiff" >/dev/null 2>&1

# 可写镜像：App 大小再留 20 MB
MB=$(( $(du -sm "$APP" | cut -f1) + 20 ))
hdiutil create -quiet -size "${MB}m" -fs HFS+ -volname "$NAME" -ov "$WORK/rw.dmg"
MNT="$(hdiutil attach "$WORK/rw.dmg" -nobrowse -noautoopen -noverify 2>/dev/null | awk -F'\t' '/Apple_HFS/ {print $NF}')"
[ "$MNT" = "/Volumes/$NAME" ] || { echo "❌ 挂到了意外的位置：$MNT"; exit 1; }

ditto "$APP" "$MNT/$NAME.app"
ln -s /Applications "$MNT/Applications"
mkdir "$MNT/.background"
cp "$WORK/background.tiff" "$MNT/.background/background.tiff"
cp Resources/AppIcon.icns "$MNT/.VolumeIcon.icns"
# 卷图标：根目录的访达信息里打开「有自定义图标」
xattr -wx com.apple.FinderInfo "0000000000000000040000000000000000000000000000000000000000000000" "$MNT"
"$BIN" --dmg-layout "$MNT" "$NAME.app"
rm -rf "$MNT/.fseventsd" "$MNT/.Trashes" 2>/dev/null || true

hdiutil detach "$MNT" -quiet
MNT=""
rm -f "$OUT"
hdiutil convert "$WORK/rw.dmg" -quiet -format UDZO -imagekey zlib-level=9 -o "$OUT"

IDENTITY="DeskPet Local Signing"
if security find-identity -p codesigning 2>/dev/null | grep -q "\"$IDENTITY\""; then
  codesign --force --sign "$IDENTITY" --identifier "io.github.kayson-source.tufty.dmg" --timestamp=none "$OUT" >/dev/null 2>&1 || true
fi
hdiutil verify -quiet "$OUT"
echo "✅ 已生成 $OUT（$(du -h "$OUT" | cut -f1 | tr -d ' ')）"
