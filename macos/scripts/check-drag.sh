#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
mkdir -p .build/drag-check .build/DragCheck.app/Contents/MacOS
cp Tests/DragCheck.swift .build/drag-check/main.swift
cp dist/Govori.app/Contents/Info.plist .build/DragCheck.app/Contents/Info.plist
/usr/libexec/PlistBuddy -c 'Set :CFBundleIdentifier com.diabloen.govori.dragcheck' .build/DragCheck.app/Contents/Info.plist
/usr/libexec/PlistBuddy -c 'Set :CFBundleName Govori Drag Check' .build/DragCheck.app/Contents/Info.plist
/usr/libexec/PlistBuddy -c 'Set :CFBundleDisplayName Govori Drag Check' .build/DragCheck.app/Contents/Info.plist
cp -R Resources .build/DragCheck.app/Contents/
cp dist/Govori.app/Contents/Resources/Govori.icns .build/DragCheck.app/Contents/Resources/
mkdir -p /private/tmp/Govori-QA
cp .build/whisper.cpp/samples/jfk.wav /private/tmp/Govori-QA/Test-speech.wav
sources=()
for source in Sources/*.swift; do [[ "$source" == Sources/main.swift ]] || sources+=("$source"); done
xcrun swiftc -explicit-module-build -j 4 -swift-version 5 -target arm64-apple-macos14.0 -module-cache-path .build/fixed-module-cache -vfsoverlay "$ROOT/.build/toolchain-overlay.json" -Xcc -ivfsoverlay -Xcc "$ROOT/.build/toolchain-overlay.json" "${sources[@]}" .build/drag-check/main.swift -o .build/DragCheck.app/Contents/MacOS/Govori -framework AppKit -framework WebKit -framework AVFoundation -framework Security -framework CryptoKit
codesign --force --sign - .build/DragCheck.app
echo "Open $ROOT/.build/DragCheck.app and drag the top button into the drop area."
