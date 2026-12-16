#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
stage=$(mktemp -d "$PWD/.build/package.XXXXXX")
trap 'rm -rf "$stage"' EXIT
installer="$stage/Install Quota Rings.app"
contents="$installer/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
payload="$contents/Resources/QuotaRings.app"
mkdir -p "$payload/Contents/MacOS" "$payload/Contents/Resources"
cp Info.plist "$payload/Contents/"
cp .build/Receipt.html ModelRates.tsv OpenAI-Blossom.svg .build/QuotaRings.icns .build/QuotaRingsGo.js iOS/Sync-iPhone.command iOS/Snapshot.js "$payload/Contents/Resources/"
cp Info.plist "$contents/"
cp .build/QuotaRings.icns "$contents/Resources/"
plutil -replace CFBundleIdentifier -string local.quota-rings.installer "$contents/Info.plist"
plutil -replace CFBundleExecutable -string Installer "$contents/Info.plist"
plutil -replace CFBundleName -string "Install Quota Rings" "$contents/Info.plist"
plutil -replace CFBundleDisplayName -string "Install Quota Rings" "$contents/Info.plist"
relay=(iOS/Remote/Transport.swift iOS/Remote/SignedRelay.swift iOS/Remote/Session.swift)
for arch in arm64 x86_64; do
    flags=(-parse-as-library -O -target "$arch-apple-macos14.0" -file-prefix-map "$PWD=.")
    xcrun swiftc "${flags[@]}" Sources/*.swift "${relay[@]}" iOS/Remote/Setup.swift -o "$stage/QuotaRings-$arch"
    xcrun swiftc "${flags[@]}" "${relay[@]}" iOS/Remote/Sender.swift -o "$stage/Sender-$arch"
    xcrun swiftc "${flags[@]}" Tools/Install.swift -o "$stage/Installer-$arch"
done
xcrun lipo -create "$stage"/QuotaRings-* -output "$payload/Contents/MacOS/QuotaRings"
xcrun lipo -create "$stage"/Installer-* -output "$contents/MacOS/Installer"
xcrun lipo -create "$stage"/Sender-* -output "$payload/Contents/Resources/QuotaSender"
codesign -fs - "$payload/Contents/Resources/QuotaSender"
codesign -fs - "$payload"
codesign -fs - "$installer"
codesign --verify --strict --deep "$installer"
ditto -c -k --norsrc --keepParent "$installer" "$stage/QuotaRings-macOS.zip"
mv "$stage/QuotaRings-macOS.zip" .build/
shasum -a 256 .build/QuotaRings-macOS.zip
