import AppKit
import ServiceManagement

@MainActor
final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let monitor = Monitor()
    private let inspector = DetailPanel()
    private let gatewayEditor = GatewayEditor()
    private let phoneSetup = PhoneSetup()
    private let updates = UpdatePanel()
    private let receipt = ReceiptWindow()
    let card = GlassCard(frame: NSRect(origin: .zero, size: GlassCard.base))
    private let defaults = UserDefaults.standard
    private let panel = NSPanel(contentRect: NSRect(origin: .zero, size: GlassCard.base),
                                styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    private var status: NSStatusItem!
    private var focusTimer: Timer?
    private var current: [Source] = []
    private lazy var bubbles = CompletionBubble(host: panel, locate: { [weak self] source in
        guard let self, let index = self.current.firstIndex(of: source) else { return nil }
        return self.card.ringCenter(index)
    }, avoiding: { [weak self] in self?.inspector.visibleFrame })
    private var sources: [Source] {
        let stored = defaults.stringArray(forKey: "slots")?.compactMap(Source.init(rawValue:)) ?? []
        var result: [Source]
        if stored.count == 4 && Set(stored).count == 4 {
            result = stored
        } else {
            result = [.codex, .gemini, .partner, .deepseek]
            let additional: [Source] = GatewayCatalog.profiles.map(\.source) + [.claude, .openRouter]
            for id in additional where monitor.readings[id] != nil {
                if let empty = result.lastIndex(where: { monitor.readings[$0] == nil }) { result[empty] = id }
            }
        }
        if defaults.bool(forKey: "follow"), let id = monitor.recent?.source, monitor.readings[id] != nil {
            if let found = result.firstIndex(of: id) { result.swapAt(0, found) }
            else { result.insert(id, at: 0); result.removeLast() }
        }
        return result
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)
        let menu = NSMenu()
        let edit = NSMenu()
        for (name, action, key) in [("剪切", "cut:", "x"), ("复制", "copy:", "c"), ("粘贴", "paste:", "v"), ("全选", "selectAll:", "a")] {
            edit.addItem(withTitle: name, action: NSSelectorFromString(action), keyEquivalent: key)
        }
        menu.addItem(withTitle: "编辑", action: nil, keyEquivalent: "").submenu = edit
        NSApp.mainMenu = menu
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        status.button?.image = NSImage(systemSymbolName: "circle.dashed.inset.filled", accessibilityDescription: "模型额度")
        let statusMenu = NSMenu()
        statusMenu.delegate = self
        status.menu = statusMenu

        panel.title = "Quota Rings"
        panel.contentView = card
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.acceptsMouseMovedEvents = true
        panel.hasShadow = false
        panel.isMovableByWindowBackground = false
        panel.animationBehavior = .none
        applyLevel()
        let previousLayout: CardLayout = defaults.bool(forKey: "compact") ? .compact : .standard
        card.style = defaults.string(forKey: "cardLayout").flatMap(CardLayout.init(rawValue:)) ?? previousLayout
        card.didMove = { [weak self] in self?.savePosition() }
        card.moving = { [weak self] in self?.positionDetails() }
        let first = defaults.object(forKey: "snapEnabled") == nil
        card.dock.enabled = first || defaults.bool(forKey: "snapEnabled")
        card.dock.avoidWidgets = defaults.object(forKey: "avoidWidgets") as? Bool ?? true
        card.dock.icons.enabled = defaults.bool(forKey: "makeRoom")
        card.dock.icons.unavailable = { [weak self] sorted in
            guard let self else { return }
            self.defaults.set(false, forKey: "makeRoom")
            let message = sorted ? "请先在访达桌面将排序方式设为「无」，再开启图标让位。四环不会更改你的排序设置。"
                : "请检查系统设置 → 隐私与安全性 → 自动化中，是否允许 Quota Rings 控制访达。允许后可重新开启图标让位。"
            self.alert("桌面图标让位已暂停", info: message).runModal()
        }
        let scale = max(1, defaults.double(forKey: "scale"))
        let lastHeight = defaults.double(forKey: "height")
        card.dock.restore(origin: defaults.string(forKey: "origin").map { NSPointFromString($0) },
                          previousHeight: lastHeight > 0 ? lastHeight : 102 * scale, scale: scale,
                          saved: defaults.string(forKey: "snapEdge").flatMap(SnapEdge.init(rawValue:)), firstUse: first)
        inspector.onDismiss = { [weak self] in self?.card.selected = nil; self?.bubbles.reposition() }
        card.cycle = { [weak self] index, direction in self?.cycleWindow(index, direction) ?? false }
        card.exchange = { [weak self] from, to in
            guard let self, self.current.indices.contains(from), self.current.indices.contains(to) else { return }
            var list = self.current
            list.swapAt(from, to)
            self.saveOrder(list)
        }
        card.openMenu = { [weak self] event, index in
            guard let self else { return }
            if let index, self.current.indices.contains(index) {
                self.showDetails(for: self.current[index])
                return
            }
            if !self.inspector.isPinned { self.inspector.hide() }
            let menu = NSMenu()
            self.populate(menu)
            NSMenu.popUpContextMenu(menu, with: event, for: self.card)
        }
        monitor.onChange = { [weak self] in self?.render() }
        monitor.onFinished = { [weak self] turn in self?.bubbles.enqueue(turn) }
        bubbles.preview = { [weak self] in
            let id = self?.inspector.source ?? self?.current.first ?? .codex
            return TurnDone(id, self?.monitor.activities[id]?.model ?? id.name, "示例 · 整理今日用量", Date(), UUID().uuidString)
        }
        observeDesktopFocus()
        render()
        panel.orderFrontRegardless()
        card.dock.updateIcons()
        monitor.start()
        do {
            try SyncSession.migrateRelay()
        } catch {
            alert("手机同步服务未能更新", info: (error as? SyncError)?.rawValue ?? "请检查 Quota Rings 的后台权限，然后重新打开应用。").runModal()
        }
        phoneSetup.showOnce(defaults: defaults)
        updates.start(updated: CommandLine.arguments.contains("--updated"))
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(refresh),
                                                          name: NSWorkspace.didWakeNotification, object: nil)
        NotificationCenter.default.addObserver(self, selector: #selector(constrain),
                                                name: NSApplication.didChangeScreenParametersNotification, object: nil)
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        reveal()
        return true
    }

    private func applyLevel() {
        EdgeDock.desktopMode(panel, floating: defaults.bool(forKey: "float"))
    }

    private func observeDesktopFocus() {
        // A nonactivating panel has no key-window transition when the desktop gains focus.
        for event in [NSWorkspace.didActivateApplicationNotification, NSWorkspace.activeSpaceDidChangeNotification,
                      NSWorkspace.didWakeNotification] {
            NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(desktopChanged), name: event, object: nil)
        }
        NotificationCenter.default.addObserver(self, selector: #selector(desktopChanged),
                                               name: NSWindow.didChangeScreenNotification, object: panel)
        // Minimizing the last window or moving it to another display need not change the active app.
        let timer = Timer(timeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.updateDesktopFocus() }
        }
        timer.tolerance = 0.3
        RunLoop.main.add(timer, forMode: .common)
        focusTimer = timer
        updateDesktopFocus()
    }

    @objc private func desktopChanged(_ notification: Notification) {
        // Stage Manager reports the outgoing window while the new one is still sliding in.
        // Use activation as an early hint only on the focused display.
        if let app = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
           app.activationPolicy == .regular, panel.screen == NSScreen.main {
            if app.bundleIdentifier == "com.apple.finder" {
                updateDesktopFocus(onlyOwner: app.processIdentifier)
            } else {
                card.desktopDimmed = true
            }
        } else {
            updateDesktopFocus()
        }
        // Recheck the display once the transition has settled.
        focusTimer?.fireDate = Date(timeIntervalSinceNow: 0.45)
    }

    private func updateDesktopFocus(onlyOwner: pid_t? = nil) {
        guard let screen = panel.screen ?? NSScreen.main,
              let display = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID,
              let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements],
                                                       kCGNullWindowID) as? [[String: Any]] else { return }
        card.desktopDimmed = DesktopFocus.hasWindow(windows, on: CGDisplayBounds(display),
                                                    excluding: ProcessInfo.processInfo.processIdentifier, onlyOwner: onlyOwner)
        card.dock.updateWidgets(windows)
    }

    @objc private func constrain() { card.dock.reflow() }

    private func savePosition() {
        defaults.set(NSStringFromPoint(panel.frame.origin), forKey: "origin")
        defaults.set(panel.frame.height, forKey: "height")
        defaults.set(card.dock.zoom, forKey: "scale")
        defaults.set(card.dock.enabled, forKey: "snapEnabled")
        defaults.set(card.dock.edge?.rawValue, forKey: "snapEdge")
        positionDetails()
    }

    @objc private func restorePosition() {
        if let screen = NSScreen.main ?? NSScreen.screens.first { card.dock.reset(on: screen) }
    }

    func applicationWillTerminate(_ notification: Notification) {
        card.dock.interrupt()
        card.dock.icons.restore()
    }

    @objc private func toggleIcons() {
        let icons = card.dock.icons
        icons.enabled.toggle()
        defaults.set(icons.enabled, forKey: "makeRoom")
        if icons.enabled { card.dock.updateIcons() }
        else { icons.restore() }
    }

    @objc private func toggleAvoidance() {
        card.dock.avoidWidgets.toggle()
        defaults.set(card.dock.avoidWidgets, forKey: "avoidWidgets")
        if card.dock.avoidWidgets { updateDesktopFocus() }
    }

    @objc private func toggleSnap() {
        card.dock.enabled.toggle()
        if card.dock.enabled {
            card.dock.drag(origin: panel.frame.origin, cursor: CGPoint(x: panel.frame.midX, y: panel.frame.midY), bypass: false)
            card.dock.settle()
        } else {
            card.dock.reflow(detach: true, animate: true)
        }
    }

    @objc private func pinEdge(_ item: NSMenuItem) {
        let edge = (item.representedObject as? String).flatMap(SnapEdge.init(rawValue:))
        if edge != nil { card.dock.enabled = true }
        card.dock.pin(edge)
    }

    private func details(_ source: Source) -> [String] {
        var lines = [String]()
        if let model = monitor.activities[source] {
            lines.append("最近使用 · " + model.model + " · " + Self.dateTime.string(from: model.time))
        }
        if let sample = monitor.readings[source] {
            if sample.stale { lines.append("上次读数 · 等待更新") }
            for meter in sample.meters {
                var title = "\(meter.name)剩余 \(meter.text)"
                if let reset = meter.reset {
                    title += meter.expired ? " · 等待重置确认" : " · \(Self.dateTime.string(from: reset)) 重置"
                }
                lines.append(title)
                if let used = meter.used, let total = meter.total {
                    lines.append("已用 \(used.formatted()) / \(total.formatted())")
                }
            }
            for balance in sample.balances { lines.append("余额 \(balance.text) \(balance.currency)") }
            if let note = sample.note { lines.append(note) }
            lines.append("更新于 \(Self.time.string(from: sample.updated))")
        }
        if let message = monitor.messages[source] { lines.append(message) }
        else if monitor.readings[source] == nil {
            lines.append(source == .claude && ClaudeBridge.connected ? "等待 Claude Code 会话上报" : source.setupHint)
        }
        return lines
    }

    private static let dateTime: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "M月d日 HH:mm"
        return f
    }()
    private static let time: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "HH:mm:ss"
        return f
    }()

    private func displayValue(_ id: Source) -> Reading? {
        guard var reading = monitor.readings[id] else { return nil }
        if let name = defaults.string(forKey: "window." + id.rawValue),
           let selected = reading.meters.first(where: { $0.name == name }) {
            reading.meters = [selected]
        }
        return reading
    }

    private func detailData(_ id: Source) -> DetailData {
        let value = monitor.readings[id]
        let display = displayValue(id)
        let meter = display?.primary
        let preference = defaults.string(forKey: "window." + id.rawValue)
        let automatic = !(value?.meters.contains { $0.name == preference } ?? false)
        let waiting = id == .claude && ClaudeBridge.connected && value == nil
        return DetailData(source: id, reading: value, selected: meter, activity: monitor.activities[id],
                          message: monitor.messages[id] ?? (waiting ? "等待 Claude Code 会话上报" : nil),
                          updating: monitor.isRefreshing(id), automatic: automatic,
                          history: display?.metric.map { monitor.history.points(for: id, window: $0, hours: 720) } ?? [],
                          daily: monitor.history.days[id] ?? [], breakdowns: monitor.history.breakdowns[id] ?? [:],
                          customRates: monitor.history.rates.custom)
    }

    private func anchor(_ index: Int) -> CGFloat {
        card.ringAnchor(index)
    }

    private func positionDetails() {
        defer { bubbles.reposition() }
        guard let id = inspector.source else { return }
        guard let index = current.firstIndex(of: id) else { inspector.hide(); return }
        card.selected = index
        inspector.reposition(anchor: anchor(index))
    }

    private func showDetails(for id: Source) {
        guard inspector.source != id, let index = current.firstIndex(of: id) else { inspector.hide(); return }
        let model = DetailModel(detailData(id))
        model.setRate = { [weak self] name, rate in self?.monitor.setRate(rate, for: name) }
        model.reload = { [weak self] in self?.monitor.refresh(id) }
        model.select = { [weak self] name in self?.setWindow(name, for: id) }
        model.configure = { [weak self] in
            guard let self else { return }
            self.inspector.hide()
            if id == .claude { self.claude() }
            else if id.isGateway { self.editGateway(GatewayCatalog.profile(id)) }
            else { self.editKey(for: id) }
        }
        model.addGateway = { [weak self] in
            self?.inspector.hide()
            self?.editGateway(nil, replacing: id)
        }
        model.replace = { [weak self] replacement in
            guard let self, replacement != id, let slot = self.current.firstIndex(of: id) else { return }
            var list = self.current
            if let existing = list.firstIndex(of: replacement) { list.swapAt(existing, slot) }
            else { list[slot] = replacement }
            self.inspector.hide()
            self.saveOrder(list)
            self.showDetails(for: replacement)
        }
        card.selected = index
        inspector.show(model, beside: panel, anchor: anchor(index))
        bubbles.reposition()
    }

    func render() {
        let previous = current
        current = sources
        let slots = current.map { id -> RingSlot in
            let value = displayValue(id)
            let hint = ([id.name] + details(id)).joined(separator: "\n")
            return RingSlot(source: id, text: value?.value, fraction: value?.fraction, dim: value?.stale ?? false,
                            hint: hint, period: value?.primary?.name, reset: value?.primary?.reset)
        }
        card.update(slots)
        if previous != current { positionDetails() }
        if let id = inspector.source {
            inspector.update(detailData(id))
        }
        status.button?.toolTip = slots.map { "\($0.source.name)  \($0.text ?? "—")" }.joined(separator: "\n")
    }

    func menuNeedsUpdate(_ menu: NSMenu) { populate(menu) }

    @discardableResult
    private func add(_ menu: NSMenu, _ title: String, _ selector: Selector? = nil, object: Any? = nil,
                     checked: Bool = false) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: selector, keyEquivalent: "")
        item.target = self
        item.representedObject = object
        item.state = checked ? .on : .off
        if selector == nil { item.isEnabled = false }
        menu.addItem(item)
        return item
    }

    private func branch(_ menu: NSMenu, _ title: String) -> NSMenu {
        let child = NSMenu(title: title)
        let item = add(menu, title)
        item.isEnabled = true
        item.submenu = child
        return child
    }

    private func addInfo(_ menu: NSMenu, _ text: String) {
        let item = add(menu, text)
        let label = NSTextField(labelWithString: text)
        let isValue = text.contains("剩余") || text.hasPrefix("余额 ")
        label.font = .systemFont(ofSize: 13, weight: isValue ? .medium : .regular)
        label.textColor = isValue ? .labelColor : .labelColor.withAlphaComponent(0.78)
        label.lineBreakMode = .byTruncatingMiddle
        label.sizeToFit()
        let width = min(480, label.frame.width + 32)
        let wrapper = NSView(frame: NSRect(x: 0, y: 0, width: width, height: 24))
        label.frame = NSRect(x: 14, y: 4, width: width - 28, height: 17)
        label.autoresizingMask = [.width]
        wrapper.addSubview(label)
        item.view = wrapper
    }

    private func fillDetails(_ menu: NSMenu, _ id: Source) {
        for line in details(id) { addInfo(menu, line) }
        if let meters = monitor.readings[id]?.meters, meters.count > 1 {
            let list = branch(menu, "圆环显示的额度")
            let key = "window." + id.rawValue
            let choice = defaults.string(forKey: key)
            add(list, "剩余较少的一项", #selector(selectWindow(_:)), object: [id.rawValue, ""],
                checked: !meters.contains { $0.name == choice })
            for meter in meters {
                add(list, meter.name, #selector(selectWindow(_:)), object: [id.rawValue, meter.name], checked: meter.name == choice)
            }
        }
        if let models = monitor.readings[id]?.models, !models.isEmpty {
            let list = branch(menu, id == .codex ? "其他额度组" : "共用额度的模型（\(models.count)）")
            for name in models { addInfo(list, name) }
        }
        if id == .deepseek || id == .openRouter {
            menu.addItem(.separator())
            add(menu, "设置 API 密钥…", #selector(editKey(_:)), object: id)
        } else if id.isGateway {
            menu.addItem(.separator())
            add(menu, "编辑网关…", #selector(configureGateway(_:)), object: id)
            add(menu, "移除网关…", #selector(removeGateway(_:)), object: id)
        } else if id == .claude {
            menu.addItem(.separator())
            add(menu, ClaudeBridge.connected ? "断开 Claude Code 状态栏…" : "连接 Claude Code 状态栏…", #selector(claude))
        }
    }

    private func populate(_ menu: NSMenu) {
        menu.removeAllItems()
        add(menu, "今日 AI 账单…", #selector(showReceipt)).image = NSImage(systemSymbolName: "receipt", accessibilityDescription: nil)
        add(menu, "立即刷新", #selector(refresh)).image = NSImage(systemSymbolName: "arrow.clockwise", accessibilityDescription: nil)
        let providers = branch(menu, "来源与额度")
        menu.items.last?.image = NSImage(systemSymbolName: "circle.grid.2x2", accessibilityDescription: nil)
        if let recent = monitor.recent {
            providers.addItem(.sectionHeader(title: "最近使用 · \(recent.model)"))
            if recent.source == nil { add(providers, "代理模型 · 计费账户待确认") }
        } else { providers.addItem(.sectionHeader(title: "模型剩余额度")) }
        for id in Source.allCases {
            let value = displayValue(id)
            let suffix = value.map { ($0.stale ? "上次 " : "") + ($0.value ?? "—") } ?? "—"
            let sub = branch(providers, id.name + "    " + suffix)
            fillDetails(sub, id)
        }
        providers.addItem(.separator())
        add(providers, "添加自定义网关…", #selector(addGateway))
        add(providers, "最近使用的模型排在首位", #selector(follow), checked: defaults.bool(forKey: "follow"))
        if monitor.history.storageError { addInfo(menu, "历史保存出错，请检查本地存储") }
        menu.addItem(.separator())
        let display = branch(menu, "桌面显示")
        add(display, "保持置顶", #selector(toggleLevel), checked: defaults.bool(forKey: "float"))
        add(display, "靠近屏幕或组件边缘自动吸附", #selector(toggleSnap), checked: card.dock.enabled)
        add(display, "自动避让桌面小组件", #selector(toggleAvoidance), checked: card.dock.avoidWidgets)
        add(display, "让桌面图标自动让位", #selector(toggleIcons), checked: card.dock.icons.enabled)
        let edges = branch(display, "贴边位置")
        for (edge, name) in zip(SnapEdge.allCases, ["左侧 · 竖排", "右侧 · 竖排", "顶部 · 横排", "底部 · 横排"]) {
            add(edges, name, #selector(pinEdge(_:)), object: edge.rawValue, checked: card.dock.edge == edge)
        }
        add(edges, "自由放置 · 横排", #selector(pinEdge(_:)), checked: card.dock.edge == nil)
        display.addItem(.separator())
        for layout in CardLayout.allCases {
            add(display, layout.title, #selector(selectLayout(_:)), object: layout.rawValue, checked: card.style == layout)
        }
        display.addItem(.separator())
        add(display, "移到当前屏幕左上角", #selector(restorePosition))
        add(display, "恢复自动排列", #selector(resetSlots))
        display.addItem(.separator())
        let scale = defaults.double(forKey: "scale")
        for k in [100, 125, 150, 175, 200] {
            add(display, "\(k)%", #selector(resize(_:)), object: k, checked: Int((scale * 100).rounded()) == k)
        }
        add(menu, "任务完成气泡").submenu = bubbles.menu()
        add(menu, panel.isVisible ? "隐藏小组件" : "显示小组件", #selector(toggleVisible))
        menu.addItem(.separator())
        add(menu, "连接手机…", #selector(connectPhone))
        let preferences = branch(menu, "偏好设置")
        add(preferences, "在访达中显示历史数据库", #selector(showHistory))
        let login = SMAppService.mainApp.status
        let startup = add(preferences, "开机自启动", #selector(toggleStartup), checked: login == .enabled)
        if login == .requiresApproval {
            startup.state = .mixed
            startup.toolTip = "在系统设置中允许登录时打开，或取消申请。"
        }
        add(menu, "检查更新…", #selector(checkForUpdates))
        menu.addItem(.separator())
        add(menu, "退出 Quota Rings", #selector(quit)).keyEquivalent = "q"
    }

    @objc private func showReceipt() {
        if !inspector.isPinned { inspector.hide() }
        do {
            let data = try ReceiptLedger.data(history: monitor.history, readings: monitor.readings)
            try receipt.show(snapshot: data)
        } catch {
            alert("无法打开今日账单", info: "请检查本地用量记录，或重新安装完整的应用。").runModal()
        }
    }

    @objc private func refresh() { monitor.refresh() }
    @objc private func connectPhone() { phoneSetup.show() }
    @objc private func checkForUpdates() { updates.show() }
    @objc private func toggleStartup() {
        let service = SMAppService.mainApp
        do {
            if service.status == .enabled {
                try service.unregister()
                return
            }
            if service.status != .requiresApproval { try service.register() }
            if service.status == .requiresApproval {
                let prompt = alert("请允许登录时打开", info: "在「系统设置 → 通用 → 登录项与扩展」中允许 Quota Rings 登录时打开。")
                prompt.addButton(withTitle: "打开系统设置")
                prompt.addButton(withTitle: "取消自启动")
                if prompt.runModal() == .alertFirstButtonReturn {
                    SMAppService.openSystemSettingsLoginItems()
                } else {
                    try service.unregister()
                }
            }
        } catch {
            alert("未能更改开机自启动", info: error.localizedDescription).runModal()
        }
    }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func showHistory() {
        NSWorkspace.shared.activateFileViewerSelecting([support.appendingPathComponent("History.sqlite3")])
    }

    @objc private func addGateway() { editGateway(nil) }
    @objc private func configureGateway(_ item: NSMenuItem) {
        guard let source = item.representedObject as? Source, let profile = GatewayCatalog.profile(source) else { return }
        editGateway(profile)
    }

    private func editGateway(_ existing: GatewayProfile?, replacing: Source? = nil) {
        inspector.hide()
        gatewayEditor.show(existing) { [weak self] profile, sample in
            guard let self else { return }
            var list = self.current
            let empty = list.lastIndex { self.monitor.readings[$0] == nil }
            let destination = replacing.flatMap { list.firstIndex(of: $0) } ?? empty
            self.monitor.changeGateway(profile.source, reading: sample)
            if existing == nil, let destination, !list.contains(profile.source) {
                list[destination] = profile.source
                self.defaults.set(list.map(\.rawValue), forKey: "slots")
            }
            self.render()
        }
    }

    @objc private func removeGateway(_ item: NSMenuItem) {
        guard let id = item.representedObject as? Source, let profile = GatewayCatalog.profile(id) else { return }
        let text = profile.providerID == nil ? "将移除本应用保存的密钥。历史采样会保留在本机。" : "将断开本应用的连接。CC Switch 配置和本机历史采样会保留。"
        let dialog = alert("移除「\(profile.name)」？", info: text)
        dialog.addButton(withTitle: "取消")
        dialog.addButton(withTitle: "移除").hasDestructiveAction = true
        guard dialog.runModal() == .alertSecondButtonReturn else { return }
        do {
            try GatewayCatalog.remove(profile)
            if inspector.source == id { inspector.hide() }
            if let position = current.firstIndex(of: id), let next = Source.allCases.first(where: { !current.contains($0) }) {
                var list = current
                list[position] = next
                defaults.set(list.map(\.rawValue), forKey: "slots")
            }
            defaults.removeObject(forKey: "window." + id.rawValue)
            monitor.changeGateway(id, reading: nil)
        } catch { alert("移除失败", info: "请检查登录钥匙串权限。").runModal() }
    }

    private func cycleWindow(_ index: Int, _ direction: Int) -> Bool {
        guard current.indices.contains(index) else { return false }
        let id = current[index]
        guard let meters = monitor.readings[id]?.meters, meters.count > 1,
              let selected = displayValue(id)?.primary,
              let start = meters.firstIndex(of: selected) else { return false }
        let destination = (start + direction + meters.count) % meters.count
        setWindow(meters[destination].name, for: id)
        return true
    }

    @objc private func selectWindow(_ item: NSMenuItem) {
        guard let pair = item.representedObject as? [String], pair.count == 2,
              let id = Source(rawValue: pair[0]) else { return }
        setWindow(pair[1].isEmpty ? nil : pair[1], for: id)
    }

    private func setWindow(_ name: String?, for id: Source) {
        defaults.set(name, forKey: "window." + id.rawValue)
        render()
    }

    private func saveOrder(_ list: [Source]) {
        defaults.set(false, forKey: "follow")
        defaults.set(list.map(\.rawValue), forKey: "slots")
        render()
    }

    @objc private func follow() {
        defaults.set(!defaults.bool(forKey: "follow"), forKey: "follow")
        render()
    }
    @objc private func resetSlots() {
        defaults.removeObject(forKey: "slots")
        defaults.set(false, forKey: "follow")
        render()
    }
    @objc private func resize(_ item: NSMenuItem) {
        guard let size = item.representedObject as? Int else { return }
        card.dock.reflow(scale: Double(size) / 100)
        render()
    }
    @objc private func selectLayout(_ item: NSMenuItem) {
        guard let key = item.representedObject as? String, let layout = CardLayout(rawValue: key) else { return }
        card.style = layout
        defaults.set(key, forKey: "cardLayout")
        card.dock.reflow(scale: defaults.double(forKey: "scale"))
        render()
    }
    @objc private func toggleLevel() {
        defaults.set(!defaults.bool(forKey: "float"), forKey: "float")
        applyLevel()
        reveal()
    }
    private func reveal() { panel.orderFrontRegardless(); constrain() }
    @objc private func toggleVisible() {
        if panel.isVisible {
            card.dock.interrupt()
            bubbles.clear()
            inspector.hide()
            panel.orderOut(nil)
            card.dock.icons.restore()
        } else { reveal() }
    }

    private func alert(_ title: String, info: String) -> NSAlert {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = info
        return alert
    }

    @objc private func editKey(_ item: NSMenuItem) {
        guard let id = item.representedObject as? Source else { return }
        editKey(for: id)
    }

    private func editKey(for id: Source) {
        let host = id == .deepseek ? "api.deepseek.com" : "openrouter.ai"
        let dialog = alert(id.name, info: "密钥保存到此 Mac 的钥匙串，仅向 \(host) 查询余额。")
        let entry = NSSecureTextField(frame: NSRect(x: 0, y: 0, width: 306, height: 26))
        entry.placeholderString = "API 密钥"
        dialog.accessoryView = entry
        dialog.window.initialFirstResponder = entry
        dialog.addButton(withTitle: "保存")
        dialog.addButton(withTitle: "取消")
        dialog.addButton(withTitle: "移除密钥").hasDestructiveAction = true
        let result = dialog.runModal()
        let key = entry.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        guard result == .alertThirdButtonReturn || (result == .alertFirstButtonReturn && !key.isEmpty) else { return }
        do {
            try Vault.set(result == .alertThirdButtonReturn ? nil : key, for: id)
            monitor.changedKey(id)
        } catch {
            alert("钥匙串写入失败", info: "请检查登录钥匙串的访问权限。").runModal()
        }
    }

    @objc private func claude() {
        let enable = !ClaudeBridge.connected
        let info = enable
            ? "将向 ~/.claude/settings.json 添加 statusLine 命令。Claude Code 运行时会显示模型和剩余额度，并把这两项同步给桌面。已存在的其他状态栏命令会保留。"
            : "移除 Quota Rings 的状态栏命令和本机额度快照。重启 Claude Code 后生效。"
        let dialog = alert(enable ? "连接 Claude Code 状态栏？" : "断开 Claude Code 状态栏？", info: info)
        dialog.addButton(withTitle: enable ? "连接" : "断开")
        dialog.addButton(withTitle: "取消")
        guard dialog.runModal() == .alertFirstButtonReturn else { return }
        do {
            try ClaudeBridge.configure(enabled: enable)
            if !enable { monitor.forgetClaude() }
            render()
        } catch {
            let reason = (error as? ReadError)?.message ?? "请检查 Claude Code 设置文件的权限。"
            alert("无法更新状态栏", info: reason).runModal()
        }
    }
}
