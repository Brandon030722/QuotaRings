#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
make .build/QuotaRingsGo.js
stage=$(mktemp -d "$PWD/.build/phone.XXXXXX")
trap 'rm -rf "$stage"' EXIT
folder="$stage/QuotaRings-iOS"
mkdir "$folder"
cp .build/QuotaRingsGo.js iOS/README.md "$folder/"
cp -R iOS/images "$folder/"
cp iOS/QuotaRings.js iOS/Sync-iPhone.command iOS/Snapshot.js "$folder/"
ditto -c -k --norsrc --keepParent "$folder" "$stage/QuotaRings-iOS.zip"
mv "$stage/QuotaRings-iOS.zip" .build/
shasum -a 256 .build/QuotaRings-iOS.zip
