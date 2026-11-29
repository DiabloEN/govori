#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
[[ "$(uname -m)" == arm64 ]] || { echo 'Build on an Apple Silicon Mac.' >&2; exit 1; }
mkdir -p .build dist
CMAKE="${CMAKE:-$ROOT/.build/tools/bin/cmake}"
if [[ ! -x "$CMAKE" ]]; then
  if command -v cmake >/dev/null; then CMAKE="$(command -v cmake)"; else
    python3 -m venv .build/tools
    .build/tools/bin/pip install --no-cache-dir cmake==3.31.6
  fi
fi
WHISPER_COMMIT=4979e04f5dcaccb36057e059bbaed8a2f5288315
if [[ ! -d .build/whisper.cpp/.git ]]; then git clone --depth 1 --branch v1.8.2 https://github.com/ggml-org/whisper.cpp.git .build/whisper.cpp; fi
[[ "$(git -C .build/whisper.cpp rev-parse HEAD)" == "$WHISPER_COMMIT" ]] || { echo 'Unexpected whisper.cpp revision' >&2; exit 1; }
"$CMAKE" -S .build/whisper.cpp -B .build/whisper-build -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=arm64 -DCMAKE_OSX_DEPLOYMENT_TARGET=14.0 -DBUILD_SHARED_LIBS=OFF -DGGML_METAL=ON -DGGML_METAL_EMBED_LIBRARY=ON -DWHISPER_BUILD_TESTS=OFF -DWHISPER_BUILD_EXAMPLES=ON -DGGML_NATIVE=OFF -DWHISPER_CURL=OFF
"$CMAKE" --build .build/whisper-build --config Release --target whisper-cli -j 4
bash scripts/build-ffmpeg.sh
python3 scripts/port-cassette.py
APP="$ROOT/dist/Govori.app"
mkdir -p "$APP/Contents/"{MacOS,Resources,Helpers}
cp Info.plist "$APP/Contents/Info.plist"
python3 scripts/sync-version.py "$APP/Contents/Info.plist"
cp -R Resources/* "$APP/Contents/Resources/"
cp ../LICENSE "$APP/Contents/Resources/LICENSE"
cp .build/whisper.cpp/LICENSE "$APP/Contents/Resources/whisper-LICENSE"
cp .build/whisper.cpp/samples/jfk.wav "$APP/Contents/Resources/test-speech.wav"
cp .build/whisper-build/bin/whisper-cli "$APP/Contents/Helpers/"
cp .build/ffmpeg-build/ffmpeg "$APP/Contents/Helpers/"
mkdir -p "$APP/Contents/Resources/ThirdParty"
cp .build/ffmpeg/COPYING.LGPLv2.1 "$APP/Contents/Resources/ThirdParty/FFmpeg-LICENSE"
cp scripts/build-ffmpeg.sh "$APP/Contents/Resources/ThirdParty/"
git -C .build/ffmpeg archive HEAD | gzip > "$APP/Contents/Resources/ThirdParty/ffmpeg-7.1.1-source.tar.gz"
python3 scripts/swift-toolchain-overlay.py
xcrun swiftc -explicit-module-build -j 4 -vfsoverlay "$ROOT/.build/toolchain-overlay.json" -Xcc -ivfsoverlay -Xcc "$ROOT/.build/toolchain-overlay.json" -O -swift-version 5 -target arm64-apple-macos14.0 -module-cache-path "$ROOT/.build/fixed-module-cache" -parse-as-library Sources/UpdateTransaction.swift UpdaterHelper/main.swift -o "$APP/Contents/Helpers/GovoriUpdater" -framework AppKit -framework WebKit -framework AVFoundation -framework Security -framework CryptoKit
xcrun swiftc -explicit-module-build -j 4 -vfsoverlay "$ROOT/.build/toolchain-overlay.json" -Xcc -ivfsoverlay -Xcc "$ROOT/.build/toolchain-overlay.json" -O -swift-version 5 -target arm64-apple-macos14.0 -module-cache-path "$ROOT/.build/fixed-module-cache" Sources/*.swift -o "$APP/Contents/MacOS/Govori" -framework AppKit -framework WebKit -framework AVFoundation -framework Security -framework CryptoKit
mkdir -p .build/Govori.iconset
sips -s format png ../Govori.ico --out .build/icon.png >/dev/null
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" .build/icon.png --out ".build/Govori.iconset/icon_${n}x${n}.png" >/dev/null
  n2=$((n*2)); sips -z "$n2" "$n2" .build/icon.png --out ".build/Govori.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns .build/Govori.iconset -o "$APP/Contents/Resources/Govori.icns"
SIGN_IDENTITY="${SIGN_IDENTITY:--}"
codesign --force --sign "$SIGN_IDENTITY" "$APP/Contents/Helpers/whisper-cli"
codesign --force --sign "$SIGN_IDENTITY" "$APP/Contents/Helpers/ffmpeg"
codesign --force --sign "$SIGN_IDENTITY" "$APP/Contents/Helpers/GovoriUpdater"
codesign --force --sign "$SIGN_IDENTITY" "$APP"
codesign --verify --deep --strict "$APP"
echo "Built $APP"
