#!/bin/bash
# Run from the checkout with a logged-in macOS desktop, using synthetic assets only.
set -euo pipefail
cd "$(dirname "$0")/../.."
export DESKPET_NO_INSTALL=1 TUFTY_OFFSCREEN_TEST=1 TUFTY_TEXT_DIR="$PWD/text"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/data"
export DESKPET_DATA_DIR="$tmp/data" DESKPET_CRASH_DIR="$tmp/crash"
swift build -c release --arch arm64 --arch x86_64 >&2
b=.build/out/Products/Release
# SwiftPM derives package visibility from the checkout directory.
identity=$(basename "$PWD" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C sed -E 's/[^a-z0-9_]/_/g; s/^([0-9])/_\1/')
if [[ "${1:-}" == day ]]; then
  swiftc -O -swift-version 6 -package-name "$identity" -I "$b" tools/mac-soak/day.swift "$b"/Pet*.o -o "$tmp/day"
  "$tmp/day" --self-test-pets
  exit 0
fi
swiftc -swift-version 6 -package-name "$identity" -I "$b" tools/mac-soak/main.swift "$b"/Pet*.o -o "$tmp/probe"
if [[ "${1:-}" == steady ]]; then
  "$tmp/probe" --self-test-pets "${2:-1200}" 1 --steady
else
  "$tmp/probe" --self-test-pets "${1:-30}" "${2:-1}"
fi
