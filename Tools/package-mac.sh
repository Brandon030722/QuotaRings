#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
stage=$(mktemp -d "$PWD/.build/package.XXXXXX")
trap 'rm -rf "$stage"' EXIT
installer="$stage/Install Quota Rings.app"
contents="$installer/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
payload="$contents/Resources/QuotaRings.app"
ditto --noextattr --noqtn .build/QuotaRings.app "$payload"
cp Info.plist "$contents/"
cp .build/QuotaRings.icns "$contents/Resources/"
plutil -replace CFBundleIdentifier -string local.quota-rings.installer "$contents/Info.plist"
plutil -replace CFBundleExecutable -string Installer "$contents/Info.plist"
plutil -replace CFBundleName -string "Install Quota Rings" "$contents/Info.plist"
plutil -replace CFBundleDisplayName -string "Install Quota Rings" "$contents/Info.plist"
for arch in arm64 x86_64; do
    flags=(-parse-as-library -O -target "$arch-apple-macos14.0" -file-prefix-map "$PWD=.")
    xcrun swiftc "${flags[@]}" Sources/*.swift -o "$stage/QuotaRings-$arch"
    xcrun swiftc "${flags[@]}" Tools/Install.swift -o "$stage/Installer-$arch"
done
xcrun lipo -create "$stage"/QuotaRings-* -output "$payload/Contents/MacOS/QuotaRings"
xcrun lipo -create "$stage"/Installer-* -output "$contents/MacOS/Installer"
codesign -fs - "$payload"
codesign -fs - "$installer"
codesign --verify --strict --deep "$installer"
ditto -c -k --norsrc --keepParent "$installer" "$stage/QuotaRings-macOS.zip"
mv "$stage/QuotaRings-macOS.zip" .build/
shasum -a 256 .build/QuotaRings-macOS.zip
