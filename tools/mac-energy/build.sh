#!/bin/bash
# Compile an instrumented copy. The shipping modules contain no measurement hooks.
set -euo pipefail
cd "$(dirname "$0")/../.."
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
unset TUFTY_TEST_CLOCK
export DESKPET_NO_INSTALL=1 TUFTY_OFFSCREEN_TEST=1 TUFTY_TEXT_DIR="$PWD/text"
mkdir "$out/data"
export DESKPET_DATA_DIR="$out/data" DESKPET_CRASH_DIR="$out/crash"
swift build -c release --arch arm64 --arch x86_64 >&2
b=.build/out/Products/Release
identity=$(basename "$PWD" | LC_ALL=C tr '[:upper:]' '[:lower:]' | LC_ALL=C sed -E 's/[^a-z0-9_]/_/g; s/^([0-9])/_\1/')
cp -R Sources/PetRender "$out/Render"
cp -R Sources/PetStage "$out/Stage"
cp tools/mac-energy/main.swift "$out/Stage/"
# Count position and transform setter calls for paired sticker layers.
sed -i '' -E '/^ *[[:alnum:]]+\.(position = pivot|setAffineTransform\(t\))/s/^([ ]*)/\1placementWrites += 1; /' "$out/Render/Sticker.swift"
echo '@MainActor package var placementWrites = 0' >> "$out/Render/Sticker.swift"
grep -q 'placementWrites +=' "$out/Render/Sticker.swift"
sed -i '' 's/if Self.logFPS { logFrame(now) }/frames.append(now)/' "$out/Stage/Stage.swift"
grep -q 'frames.append(now)' "$out/Stage/Stage.swift"
opts=(-O -whole-module-optimization -swift-version 6 -package-name "$identity" -I "$out" -I "$b")
swiftc "${opts[@]}" -module-name PetRender -emit-module -emit-module-path "$out/PetRender.swiftmodule" -emit-object "$out"/Render/*.swift -o "$out/Render.o"
swiftc "${opts[@]}" -module-name PetStage "$out"/Stage/*.swift "$out/Render.o" "$b"/Pet{Core,Studio}.o -o "$out/probe"
"$out/probe" --self-test-pets "${1:-3}"
