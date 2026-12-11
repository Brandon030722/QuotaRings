#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p .build
stage=$(mktemp -d "$PWD/.build/phone.XXXXXX")
trap 'rm -rf "$stage"' EXIT
app="$stage/Quota Rings Go.app"
contents="$app/Contents"
resources="$contents/Resources"
mkdir -p "$contents/MacOS" "$resources"
if [[ ! -d .build/go-deps/node_modules/@noble/ciphers || ! -d .build/go-deps/node_modules/esbuild ]]; then
    npm install --prefix .build/go-deps --no-audit --no-fund --ignore-scripts --no-save @noble/ciphers@2.5.0 esbuild@0.28.2
fi
node Tools/build-phone.mjs .build/QuotaRingsGo.js
make .build/QuotaRings.icns
cp .build/QuotaRingsGo.js .build/QuotaRings.icns iOS/Sync-iPhone.command iOS/Snapshot.js "$resources/"
plist="$contents/Info.plist"
cp Info.plist "$plist"
plutil -replace CFBundleIdentifier -string local.quota-rings.go "$plist"
plutil -replace CFBundleExecutable -string QuotaRingsGo "$plist"
plutil -replace CFBundleName -string "Quota Rings Go" "$plist"
plutil -replace CFBundleDisplayName -string "Quota Rings Go" "$plist"
plutil -replace CFBundleShortVersionString -string 1.0.0 "$plist"
plutil -replace CFBundleVersion -string 1 "$plist"
plutil -remove LSUIElement "$plist"
plutil -remove NSAppTransportSecurity "$plist"
common=(iOS/Remote/Transport.swift iOS/Remote/Session.swift)
for arch in arm64 x86_64; do
    flags=(-parse-as-library -O -target "$arch-apple-macos14.0" -file-prefix-map "$PWD=.")
    xcrun swiftc "${flags[@]}" "${common[@]}" iOS/Remote/Setup.swift -o "$stage/Setup-$arch"
    xcrun swiftc "${flags[@]}" "${common[@]}" iOS/Remote/Sender.swift -o "$stage/Sender-$arch"
done
xcrun lipo -create "$stage"/Setup-* -output "$contents/MacOS/QuotaRingsGo"
xcrun lipo -create "$stage"/Sender-* -output "$resources/QuotaSender"
codesign -fs - "$resources/QuotaSender"
codesign -fs - "$app"
codesign --verify --strict --deep "$app"
ditto -c -k --norsrc --keepParent "$app" "$stage/QuotaRings-Go.zip"
mv "$stage/QuotaRings-Go.zip" .build/
shasum -a 256 .build/QuotaRings-Go.zip
