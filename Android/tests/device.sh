#!/usr/bin/env bash
set -euo pipefail
adb install .build/android/QuotaRings-test.apk
adb shell am start -W -n app.quotarings/.MainActivity
sleep 2
adb exec-out screencap -p > .build/android/connect.png
adb shell am start -W -n app.quotarings/.FixtureActivity
for attempt in {1..15}; do
    result=$(adb exec-out run-as app.quotarings cat files/test-result || true)
    if [[ "$result" == PASS* || "$result" == FAIL* ]]; then break; fi
    sleep 1
done
echo "$result"
[[ "$result" == PASS* ]]
adb exec-out run-as app.quotarings cat files/widget.png > .build/android/widget.png
adb shell am force-stop app.quotarings
adb shell am start -W -n app.quotarings/.MainActivity
sleep 2
adb exec-out screencap -p > .build/android/connected.png
adb shell uiautomator dump /sdcard/quota.xml
adb exec-out cat /sdcard/quota.xml | grep '添加到桌面' > /dev/null
adb shell dumpsys jobscheduler | grep 'app.quotarings/.RefreshJob' > /dev/null
adb uninstall app.quotarings
adb install .build/android/QuotaRings-debug.apk
adb shell am start -W -n app.quotarings/.MainActivity
sleep 2
adb shell uiautomator dump /sdcard/quota.xml
adb exec-out cat /sdcard/quota.xml | grep '扫描配对码' > /dev/null
