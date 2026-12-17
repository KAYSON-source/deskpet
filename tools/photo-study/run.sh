#!/bin/bash
set -euo pipefail
if [[ $# != 2 || ! -f "$1" || -e "$2" ]]; then
    echo "Usage: bash tools/photo-study/run.sh input.png NEW_OUTPUT_DIR" >&2
    exit 2
fi
root=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/Sources/Study" "$tmp/empty"
export DESKPET_DATA_DIR="$tmp/empty" TUFTY_TEXT_DIR="$root/text" TUFTY_LANG=zh-Hans
cp -R "$root/Sources/"{PetCore,PetStudio,PetRender} "$tmp/Sources/"
cp "$root/tools/photo-study/main.swift" "$tmp/Sources/Study/"
cat > "$tmp/Package.swift" <<'SWIFT'
// swift-tools-version:6.0
import PackageDescription
let package = Package(name: "Study", platforms: [.macOS(.v14)], targets: [
    .target(name: "PetCore"),
    .target(name: "PetStudio", dependencies: ["PetCore"]),
    .target(name: "PetRender", dependencies: ["PetCore"]),
    .executableTarget(name: "Study", dependencies: ["PetCore","PetStudio","PetRender"],
                      swiftSettings: [.swiftLanguageMode(.v6)])
], swiftLanguageModes: [.v5])
SWIFT
swift build --package-path "$tmp" -c release
mkdir "$2"
"$tmp/.build/release/Study" "$1" "$2"
