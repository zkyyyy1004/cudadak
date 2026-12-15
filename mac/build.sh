#!/bin/bash
# Builds download/Cudadak-mac.zip (universal: Apple Silicon + Intel). Run on a Mac with Xcode command line tools.
set -euo pipefail
cd "$(dirname "$0")/.."
APP=build/Cudadak.app
rm -rf build && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" build/AppIcon.iconset
for a in arm64 x86_64; do
  swiftc -O -parse-as-library -target "$a-apple-macos13" mac/Cudadak.swift -o "build/Cudadak-$a"
done
lipo -create build/Cudadak-arm64 build/Cudadak-x86_64 -output "$APP/Contents/MacOS/Cudadak"
cp mac/Info.plist "$APP/Contents/"
cp -R sounds "$APP/Contents/Resources/sounds"
cp src/chara.png "$APP/Contents/Resources/"
for s in 16 32 128 256 512; do
  sips -z $s $s mac/icon.png --out "build/AppIcon.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) mac/icon.png --out "build/AppIcon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns build/AppIcon.iconset -o "$APP/Contents/Resources/AppIcon.icns"
codesign --force --deep -s - "$APP"   # ad-hoc signature: required to run on Apple Silicon
mkdir -p download
rm -f download/Cudadak-mac.zip
(cd build && ditto -c -k --keepParent Cudadak.app ../download/Cudadak-mac.zip)
echo "built download/Cudadak-mac.zip"
