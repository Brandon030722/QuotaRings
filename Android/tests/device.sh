#!/usr/bin/env bash
set -euo pipefail
wait_for_app() {
    python3 - "$1" <<'PY'
import re
import subprocess
import sys
import time
from xml.etree import ElementTree

for _ in range(10):
    time.sleep(1)
    dump = subprocess.run(["adb", "shell", "uiautomator", "dump", "/sdcard/quota.xml"], capture_output=True)
    if dump.returncode:
        continue
    raw = subprocess.check_output(["adb", "exec-out", "cat", "/sdcard/quota.xml"])
    try:
        nodes = list(ElementTree.fromstring(raw).iter("node"))
    except ElementTree.ParseError:
        continue
    # A slow cold boot can leave the emulator launcher dialog over the test app.
    if any("Quickstep isn't responding" in n.get("text", "") for n in nodes):
        close = next((n for n in nodes if n.get("resource-id") == "android:id/aerr_close"
                      or n.get("text") == "Close app"), None)
        if close is not None:
            x1, y1, x2, y2 = map(int, re.findall(r"\d+", close.get("bounds")))
            subprocess.run(["adb", "shell", "input", "tap", str((x1+x2)//2), str((y1+y2)//2)], check=True)
        continue
    if any(n.get("package") == "app.quotarings" and n.get("text") == sys.argv[1] for n in nodes):
        print("PASS visible action", sys.argv[1])
        break
else:
    sys.exit("Expected Quota Rings control missing: " + sys.argv[1])
PY
}

adb install .build/android/QuotaRings-test.apk
adb shell am start -W -n app.quotarings/.MainActivity
wait_for_app '扫描配对码'
adb exec-out screencap -p > .build/android/connect.png
# Give only the isolated fixture APK permission to host its own widget in this emulator.
adb shell appwidget grantbind --package app.quotarings --user 0
trap 'adb shell appwidget revokebind --package app.quotarings --user 0' EXIT
adb shell am start -W -n app.quotarings/.FixtureActivity
for attempt in {1..60}; do
    result=$(adb exec-out run-as app.quotarings cat files/test-result || true)
    if [[ "$result" == PASS* || "$result" == FAIL* ]]; then break; fi
    sleep 1
done
adb shell appwidget revokebind --package app.quotarings --user 0
trap - EXIT
echo "$result"
if [[ "$result" != PASS* ]]; then
    # Keep the full assertion and capture crash diagnostics for slow, cold emulator starts.
    adb logcat -d -b crash -t 50 || true
    exit 1
fi
adb exec-out run-as app.quotarings cat files/widget.png > .build/android/widget.png
adb shell am force-stop app.quotarings
adb shell am start -W -n app.quotarings/.MainActivity
wait_for_app '添加到桌面'
adb exec-out screencap -p > .build/android/connected.png
adb shell dumpsys jobscheduler | grep -F 'RefreshJob' | grep -F 'app.quotarings' > /dev/null
echo "PASS background job registered"
adb uninstall app.quotarings
adb install .build/android/QuotaRings-debug.apk
adb shell am start -W -n app.quotarings/.MainActivity
wait_for_app '扫描配对码'
