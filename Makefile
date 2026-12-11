APP := .build/QuotaRings.app
.DEFAULT_GOAL := build
CORE := Sources/Quota.swift Sources/QuotaHistory.swift Sources/HistoryStore.swift Sources/Gateway.swift Sources/LocalActivity.swift Sources/Remote.swift Sources/ClaudeBridge.swift
SWIFT := xcrun swiftc -target $(shell uname -m)-apple-macos14.0

.PHONY: build check live run package

package: build
	bash Tools/package-mac.sh

build: $(APP)/Contents/MacOS/QuotaRings

.build/QuotaRings.icns: Tools/Icon.swift
	mkdir -p .build
	xcrun swift Tools/Icon.swift .build/QuotaRings.iconset
	iconutil -c icns .build/QuotaRings.iconset -o $@

$(APP)/Contents/MacOS/QuotaRings: $(wildcard Sources/*.swift) Info.plist Makefile OpenAI-Blossom.svg .build/QuotaRings.icns
	mkdir -p $(APP)/Contents/MacOS $(APP)/Contents/Resources
	cp OpenAI-Blossom.svg .build/QuotaRings.icns $(APP)/Contents/Resources/
	cp Info.plist $(APP)/Contents/Info.plist
	$(SWIFT) -parse-as-library -O Sources/*.swift -o $@
	codesign --force --sign - $(APP)

.build/checks: $(CORE) Tests/Checks.swift Makefile
	mkdir -p .build
	$(SWIFT) -parse-as-library $(CORE) Tests/Checks.swift -o $@

check: .build/checks
	.build/checks

live: .build/checks
	.build/checks --live

run: build
	open $(APP)
