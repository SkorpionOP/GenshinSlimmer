#!/bin/bash
# Builds SlimmerLauncher.app, a drag-to-Applications .dmg and a zip in dist/. Usage: ./build-app.sh [arm64|x64]
# Set CODESIGN_IDENTITY to a "Developer ID Application" certificate to replace the default ad-hoc signature.
set -euo pipefail
cd "$(dirname "$0")"

arch="${1:-arm64}"
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' SlimmerLauncher.Desktop.csproj)"
out="dist/$arch"
app="$out/SlimmerLauncher.app"
rm -rf "$out"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

dotnet publish -c Release -r "osx-$arch" --self-contained -p:PublishSingleFile=true -p:DebugType=none -o "$out/publish"
cp "$out/publish/SlimmerLauncher" "$out/publish/"*.dylib "$app/Contents/MacOS/"
chmod +x "$app/Contents/MacOS/SlimmerLauncher"

iconset="$out/app.iconset"
mkdir -p "$iconset"
for s in 16 32 128 256 512; do
  sips -z $s $s ../SlimmerLauncher/Assets/logo_circle.png --out "$iconset/icon_${s}x${s}.png" >/dev/null
  [ $s -lt 512 ] && sips -z $((s * 2)) $((s * 2)) ../SlimmerLauncher/Assets/logo_circle.png --out "$iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/app.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>SlimmerLauncher</string>
  <key>CFBundleDisplayName</key><string>SlimmerLauncher</string>
  <key>CFBundleIdentifier</key><string>io.github.dnullptr.slimmerlauncher</string>
  <key>CFBundleExecutable</key><string>SlimmerLauncher</string>
  <key>CFBundleIconFile</key><string>app.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleVersion</key><string>${version%%-*}</string>
  <key>CFBundleShortVersionString</key><string>${version%%-*}</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

identity="${CODESIGN_IDENTITY:--}"
for lib in "$app/Contents/MacOS/"*.dylib; do codesign --force --sign "$identity" "$lib"; done
codesign --force --sign "$identity" "$app"
codesign --verify --deep --strict --verbose=2 "$app"

zip="dist/SlimmerLauncher-v$version-macos-$arch.zip"
rm -f "$zip"
ditto -c -k --keepParent "$app" "$zip"

# Disk image: the app next to a shortcut to Applications.
dmg="dist/SlimmerLauncher-v$version-macos-$arch.dmg"
mkdir -p "$out/dmg"
ditto "$app" "$out/dmg/SlimmerLauncher.app"
ln -s /Applications "$out/dmg/Applications"
for try in 1 2 3; do # hdiutil sometimes reports "Resource busy" on build machines
  hdiutil create -volname SlimmerLauncher -srcfolder "$out/dmg" -fs HFS+ -format UDZO -ov "$dmg" && break
  [ $try = 3 ] && exit 1
  sleep 5
done
hdiutil verify "$dmg"
echo "Built $zip and $dmg"
