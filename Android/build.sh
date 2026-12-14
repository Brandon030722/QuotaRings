#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
mode=${1:-debug}
case "$mode" in
    debug|unsigned|test) ;;
    *) echo "Usage: bash Android/build.sh [debug|unsigned|test]" >&2; exit 2 ;;
esac
: "${ANDROID_HOME:?Set ANDROID_HOME to the Android SDK}"
: "${JAVA_HOME:?Set JAVA_HOME to a JDK 17 installation}"
tools="$ANDROID_HOME/build-tools/35.0.0"
platform="$ANDROID_HOME/platforms/android-35/android.jar"
out="$PWD/.build/android"
mkdir -p "$out"
stage=$(mktemp -d "$out/compile.XXXXXX")
trap 'rm -rf "$stage"' EXIT
mkdir -p "$stage"/{classes,dex,gen}
lib=${ZXING_JAR:-"$out/core-3.5.3.jar"}
if [[ ! -f "$lib" ]]; then
    path=com/google/zxing/core/3.5.3/core-3.5.3.jar
    # On Maven Central rate limiting, use its Google mirror. Both must pass the same pinned hash below.
    curl --retry 2 -fsSL -o "$stage/core.jar" "https://repo.maven.apache.org/maven2/$path" ||
        curl --retry 2 -fsSL -o "$stage/core.jar" "https://maven-central.storage-download.googleapis.com/maven2/$path"
    mv "$stage/core.jar" "$lib"
fi
python3 - "$stage" "$lib" "$mode" <<'PY'
from pathlib import Path
import hashlib, sys, shutil, xml.etree.ElementTree as ET
stage, lib, mode = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3]
if hashlib.sha256(lib.read_bytes()).hexdigest() != "8d8064c1636fdaef7189dd9055c7d59950a8940a12f2293956446ec3c109fd82":
    sys.exit("ZXing checksum mismatch")
shutil.copytree("Android/res", stage / "res")
path = ET.parse("OpenAI-Blossom.svg").getroot()[0].attrib["d"]
(stage / "res/drawable/blossom.xml").write_text(
    '<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="64dp" android:height="64dp" '
    'android:viewportWidth="716" android:viewportHeight="716"><path android:fillColor="#FFFFFFFF" '
    'android:pathData="' + path + '"/></vector>')
manifest = Path("Android/AndroidManifest.xml").read_text()
if mode == "test":
    # The fixture tests cached data and must never contact the live relay.
    manifest = manifest.replace('<uses-permission android:name="android.permission.INTERNET" />', '')
    manifest = manifest.replace("<application ", '<application android:debuggable="true" ')
    manifest = manifest.replace("</application>", '<activity android:name=".FixtureActivity" android:exported="true"/></application>')
(stage / "AndroidManifest.xml").write_text(manifest)
PY
"$tools/aapt2" compile --dir "$stage/res" -o "$stage/resources.zip"
cp -R Android/assets "$stage/assets"
if [[ "$mode" == test ]]; then
    node Android/tests/fixture.mjs > "$stage/assets/fixture.json"
fi
"$tools/aapt2" link --manifest "$stage/AndroidManifest.xml" -I "$platform" --java "$stage/gen" \
    -A "$stage/assets" -o "$stage/app.apk" "$stage/resources.zip"
sources=(Android/src/app/quotarings/*.java "$stage/gen/app/quotarings/R.java")
if [[ "$mode" == test ]]; then sources+=(Android/tests/FixtureActivity.java); fi
"$JAVA_HOME/bin/javac" -encoding UTF-8 --release 11 -classpath "$platform:$lib" \
    -d "$stage/classes" "${sources[@]}"
"$JAVA_HOME/bin/jar" cf "$stage/classes.jar" -C "$stage/classes" .
"$tools/d8" --release --min-api 28 --lib "$platform" --output "$stage/dex" "$stage/classes.jar" "$lib"
zip -q -j "$stage/app.apk" "$stage/dex/classes.dex"
"$tools/zipalign" -f 4 "$stage/app.apk" "$stage/aligned.apk"
apk="$out/QuotaRings-$mode.apk"
if [[ "$mode" == unsigned ]]; then
    mv "$stage/aligned.apk" "$apk"
else
    # Disposable test certificates are never used for public packages.
    "$JAVA_HOME/bin/keytool" -genkeypair -keystore "$stage/test.p12" -storepass android \
        -alias androiddebugkey -keyalg RSA -keysize 2048 -validity 30 -dname "CN=Android Debug"
    "$tools/apksigner" sign --ks "$stage/test.p12" --ks-pass pass:android --out "$apk" "$stage/aligned.apk"
    "$tools/apksigner" verify "$apk"
fi
echo "Built .build/android/QuotaRings-$mode.apk"
