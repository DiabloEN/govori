#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
[[ -d dist/Govori.app ]] || { echo 'Run scripts/build.sh first.' >&2; exit 1; }
codesign --verify --deep --strict dist/Govori.app
mkdir -p .build/package
VERSION="$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' dist/Govori.app/Contents/Info.plist)"
mkdir -p .build/package/root/Applications
ditto dist/Govori.app .build/package/root/Applications/Govori.app
pkgbuild --analyze --root .build/package/root .build/package/components.plist
/usr/libexec/PlistBuddy -c 'Set :0:BundleIsRelocatable false' .build/package/components.plist
pkgbuild --root .build/package/root --component-plist .build/package/components.plist --identifier com.diabloen.govori --version "$VERSION" --install-location / .build/package/Govori-component.pkg
cat > .build/package/Distribution.xml <<XML
<?xml version="1.0" encoding="utf-8"?>
<installer-gui-script minSpecVersion="2">
<title>ГОВОРИ! / SPEAK! — Apple Silicon</title>
<options customize="never" require-scripts="false" hostArchitectures="arm64"/>
<domains enable_anywhere="false" enable_currentUserHome="true" enable_localSystem="false"/>
<allowed-os-versions><os-version min="14.0"/></allowed-os-versions>
<choices-outline><line choice="default"/></choices-outline>
<choice id="default" visible="false"><pkg-ref id="com.diabloen.govori"/></choice>
<pkg-ref id="com.diabloen.govori" version="$VERSION" onConclusion="none">Govori-component.pkg</pkg-ref>
</installer-gui-script>
XML
productbuild --distribution .build/package/Distribution.xml --package-path .build/package dist/Govori-macOS-arm64.pkg
pkgutil --check-signature dist/Govori-macOS-arm64.pkg || true
printf 'Built %s\n' "$ROOT/dist/Govori-macOS-arm64.pkg"

# Application archives are used only for in-place updates; PKG is for first installation.
/usr/bin/ditto -c -k --norsrc --keepParent dist/Govori.app dist/Govori-macOS-arm64.zip
