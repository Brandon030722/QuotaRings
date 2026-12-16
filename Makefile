APP := .build/QuotaRings.app
.DEFAULT_GOAL := build
CORE := Sources/ReceiptLedger.swift Sources/Quota.swift Sources/QuotaHistory.swift Sources/HistoryStore.swift Sources/ModelCosts.swift Sources/Conversations.swift Sources/Gateway.swift Sources/LocalActivity.swift Sources/Remote.swift Sources/ClaudeBridge.swift Sources/MacUpdate.swift
SWIFT := xcrun swiftc -target $(shell uname -m)-apple-macos14.0
RELAY := iOS/Remote/Transport.swift iOS/Remote/SignedRelay.swift iOS/Remote/Session.swift
DESKTOP := $(wildcard Sources/*.swift) $(RELAY) iOS/Remote/Setup.swift
RECEIPT := .build/Receipt.html
PHONE := .build/QuotaRingsGo.js iOS/Sync-iPhone.command iOS/Snapshot.js

.PHONY: build check live run package phone sign-update

.PHONY: desktop-demo
DEMO := .build/QuotaRingsTest.app/Contents
desktop-demo: $(DEMO)/MacOS/QuotaRingsTest

$(DEMO)/MacOS/QuotaRingsTest: $(CORE) Sources/CompletionBubble.swift Sources/SpendView.swift Sources/DetailPanel.swift Sources/TrendView.swift Sources/GlassCard.swift Sources/EdgeDock.swift Sources/EdgeSnap.swift Sources/WidgetAvoidance.swift Sources/DesktopIcons.swift Tests/DesktopDemo.swift OpenAI-Blossom.svg ModelRates.tsv Makefile
	mkdir -p $(DEMO)/MacOS $(DEMO)/Resources
	cp OpenAI-Blossom.svg ModelRates.tsv $(DEMO)/Resources/
	printf '%s\n' '{ CFBundleExecutable = QuotaRingsTest; CFBundleIdentifier = "local.quota-rings.test"; CFBundleName = QuotaRingsTest; CFBundlePackageType = APPL; }' > $(DEMO)/Info.plist
	plutil -convert xml1 $(DEMO)/Info.plist
	$(SWIFT) -parse-as-library $(filter %.swift,$^) -o $@
	codesign --force --sign - .build/QuotaRingsTest.app

$(RECEIPT): $(wildcard Receipt/*) Tools/build-receipt.mjs OpenAI-Blossom.svg
	mkdir -p .build
	node Tools/build-receipt.mjs $@

package: build phone
	bash Tools/package-mac.sh

.build/sign-update: Tools/SignUpdate.swift
	mkdir -p .build
	$(SWIFT) -parse-as-library -O $< -o $@

sign-update: .build/sign-update
	.build/sign-update .build/QuotaRings-macOS.zip

build: $(APP)/Contents/MacOS/QuotaRings

.build/QuotaRings.icns: Tools/Icon.swift
	mkdir -p .build
	xcrun swift Tools/Icon.swift .build/QuotaRings.iconset
	iconutil -c icns .build/QuotaRings.iconset -o $@

.build/QuotaRingsGo.js: iOS/QuotaRings.js iOS/Remote/Phone.js Tools/build-phone.mjs Makefile
	npm install --prefix .build/go-deps --no-audit --no-fund --ignore-scripts --no-save @noble/ciphers@2.5.0 esbuild@0.28.2
	node Tools/build-phone.mjs $@

phone: $(PHONE)
	bash Tools/package-phone.sh

.build/QuotaSender: $(RELAY) iOS/Remote/Sender.swift Makefile
	mkdir -p .build
	$(SWIFT) -parse-as-library -O $(RELAY) iOS/Remote/Sender.swift -o $@
	codesign --force --sign - $@

$(APP)/Contents/MacOS/QuotaRings: $(DESKTOP) $(PHONE) $(RECEIPT) .build/QuotaSender Info.plist Makefile OpenAI-Blossom.svg ModelRates.tsv .build/QuotaRings.icns
	mkdir -p $(APP)/Contents/MacOS $(APP)/Contents/Resources
	cp ModelRates.tsv OpenAI-Blossom.svg .build/QuotaRings.icns .build/QuotaSender $(PHONE) $(RECEIPT) $(APP)/Contents/Resources/
	cp Info.plist $(APP)/Contents/Info.plist
	$(SWIFT) -parse-as-library -O $(DESKTOP) -o $@
	codesign --force --sign - $(APP)

.build/checks: $(CORE) Sources/EdgeSnap.swift Sources/WidgetAvoidance.swift Sources/DesktopIcons.swift Sources/DesktopFocus.swift Sources/CompletionBubble.swift Sources/SpendView.swift Sources/DetailPanel.swift Sources/TrendView.swift Tests/Checks.swift Tests/DesktopChecks.swift Tests/UpdateChecks.swift Makefile ModelRates.tsv
	mkdir -p .build
	cp ModelRates.tsv .build/
	$(SWIFT) -parse-as-library $(filter %.swift,$^) -o $@

.build/relay-fixture: iOS/Remote/Transport.swift Tests/RelayFixture.swift Makefile
	mkdir -p .build
	$(SWIFT) -parse-as-library iOS/Remote/Transport.swift Tests/RelayFixture.swift -o $@

.build/profile-checks: iOS/Remote/Transport.swift iOS/Remote/SignedRelay.swift Tests/RelayProfile.swift Makefile
	mkdir -p .build
	$(SWIFT) -parse-as-library $(filter %.swift,$^) -o $@

check: $(RECEIPT) .build/checks .build/relay-fixture .build/QuotaRingsGo.js .build/profile-checks
	.build/profile-checks
	.build/checks
	node Tests/receipt.mjs
	node Tests/widget.mjs
	node Tests/relay.mjs

live: .build/checks
	.build/checks --live

run: build
	open $(APP)
