// Standalone user-acceptance fixture. No Monitor, account readers, network requests or relay jobs.
import AppKit

@main @MainActor final class DesktopDemo: NSObject {
    let card = GlassCard(frame: .init(origin: .zero, size: GlassCard.base))
    let window = NSPanel(contentRect: .init(origin: .zero, size: GlassCard.base), styleMask: [.borderless, .nonactivatingPanel],
                         backing: .buffered, defer: false)
    let inspector = DetailPanel()
    let prefs = UserDefaults.standard
    let sources: [Source] = [.codex, .gemini, .claude, .gateway("demo")]
    let models = ["gpt-5.4", "Gemini 4 Neon (High)", "claude-sonnet-4-6", "Nova"]
    var filter = CompletionFilter()
    let temp = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    lazy var history = QuotaHistory(file: temp.appendingPathComponent("test.sqlite"))
    lazy var bubbles = CompletionBubble(host: window, locate: { [weak self] s in
        guard let self, let index = self.sources.firstIndex(of: s) else { return nil }
        return self.card.ringCenter(index)
    }, avoiding: { [weak self] in self?.inspector.visibleFrame })

    static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.regular)
        let instance = DesktopDemo()
        instance.start()
        withExtendedLifetime(instance) { app.run() }
    }
    func start() {
        try? FileManager.default.createDirectory(at: temp, withIntermediateDirectories: true)
        let bar = NSMenu(), commands = NSMenu()
        commands.addItem(withTitle: "退出测试", action: #selector(quit), keyEquivalent: "q").target = self
        bar.addItem(withTitle: "测试", action: nil, keyEquivalent: "").submenu = commands
        let edit = NSMenu()
        for (name, action, key) in [("剪切","cut:","x"),("复制","copy:","c"),("粘贴","paste:","v"),("全选","selectAll:","a")] {
            edit.addItem(withTitle: name, action: NSSelectorFromString(action), keyEquivalent: key)
        }
        bar.addItem(withTitle: "编辑", action: nil, keyEquivalent: "").submenu = edit
        NSApp.mainMenu = bar
        let area = NSScreen.main!.visibleFrame
        window.title = "QuotaRingsTest"
        window.contentView = card
        window.setFrameOrigin(NSPoint(x: area.midX - 172, y: max(area.minY+345,area.midY+8)))
        window.isOpaque = false
        window.backgroundColor = .clear
        window.level = .floating
        window.hidesOnDeactivate = false
        window.acceptsMouseMovedEvents = true
        card.update(sources.enumerated().map { index, id in
            RingSlot(source: id, text: "\(76-index*8)%", fraction: 0.76-Double(index)*0.08, dim: false, hint: models[index])
        })
        for (i,source) in sources.enumerated() {
            let days = [0,3,9].map { Date().addingTimeInterval(-Double($0)*86400) }
            var events: [UsageEvent] = []
            for day in days {
                let parts = TokenParts(input: 10000, output: 2000, cached: 2000, written: 0)
                let report = source.isGateway ? Money(value: 0.33, currency:"CNY", origin:.charged) : nil
                events.append(UsageEvent(fingerprint: eventHash(UUID().uuidString), day: UsageDates.key(day), model: models[i],
                                         tokens: parts.total, bill: UsageBill(parts: parts, reported: report)))
                if i == 0 {
                    events.append(UsageEvent(fingerprint: eventHash(UUID().uuidString), day: UsageDates.key(day), model: "Nova",
                                             tokens: parts.total, bill: UsageBill(parts: parts)))
                }
            }
            if source.isGateway {
                let daily = days.map { UsageDay(date: UsageDates.key($0), tokens: 14000, requests: 1) }
                history.record(Reading(source:source, daily:daily, usageEvents:events))
            } else { history.recordSessions([source:events]) }
        }
        inspector.onDismiss = { [weak self] in self?.card.selected = nil; self?.bubbles.reposition() }
        card.openMenu = { [weak self] event, index in
            guard let self else { return }
            if let index { self.details(index); return }
            if !self.inspector.isPinned { self.inspector.hide() }
            let menu = NSMenu()
            menu.addItem(withTitle: "任务完成气泡", action: nil, keyEquivalent: "").submenu = self.bubbles.menu()
            menu.addItem(.separator())
            for (i,title) in ["完成 Codex 长标题并重复上报","完成 Gemini","完成 Claude","取消 Codex","依次完成三个任务"].enumerated() {
                let item = menu.addItem(withTitle: title, action: #selector(self.trigger(_:)), keyEquivalent: "")
                item.target = self; item.tag = i
            }
            menu.addItem(withTitle: "退出测试", action: #selector(self.quit), keyEquivalent: "").target = self
            NSMenu.popUpContextMenu(menu, with:event, for:self.card)
        }
        card.didMove = { [weak self] in self?.card.moving?() }
        card.moving = { [weak self] in
            guard let self else { return }
            if let index = self.card.selected { self.inspector.reposition(anchor:self.card.ringAnchor(index)) }
            self.bubbles.reposition()
        }
        bubbles.preview = { TurnDone(.codex,"gpt-5.4","示例 · 整理今日用量",Date(),UUID().uuidString) }
        window.orderFrontRegardless()
        if CommandLine.arguments.count == 3, CommandLine.arguments[1] == "--bubble-check" {
            card.dock.avoidWidgets = false
            Task { await self.checkBubbles(output: URL(fileURLWithPath: CommandLine.arguments[2])) }
        } else if CommandLine.arguments.count == 3, CommandLine.arguments[1] == "--edge-check" {
            card.dock.avoidWidgets = false // Existing edge fixtures run independently of the user's layout.
            Task { await self.checkEdges(output:URL(fileURLWithPath:CommandLine.arguments[2])) }
        } else if CommandLine.arguments.count == 3, CommandLine.arguments[1] == "--widget-check" {
            Task { await self.checkWidgets(output:URL(fileURLWithPath:CommandLine.arguments[2])) }
        } else { NSApp.activate(ignoringOtherApps:true) }
    }
    // Use real nonactivating windows for the cover, and save only synthetic bubble content.
    func checkBubbles(output: URL) async {
        func wait(_ ms: Int) async { try? await Task.sleep(for: .milliseconds(ms)) }
        func show(_ source: Source) {
            bubbles.enqueue(TurnDone(source, "Demo", "示例 · 整理今日用量", Date(), UUID().uuidString))
        }
        func find() -> NSWindow? {
            NSApp.windows.first { $0.isVisible && $0.title.hasSuffix("任务完成") }
        }
        func verify(_ edge: Bool, _ screen: NSScreen, _ name: String) {
            guard let alert = find(), let view = alert.contentView else { fatalError(name + ": no notification") }
            precondition(!alert.isKeyWindow && alert.ignoresMouseEvents && alert.alphaValue > 0.98)
            if edge {
                let active = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? screen
                let area = active.visibleFrame
                precondition(alert.frame.height == 56 && abs(alert.frame.minX - area.minX - 14) < 1, name)
                precondition(area.contains(alert.frame) && abs(alert.frame.midY - area.midY) < 1, name)
            } else {
                precondition(alert.level == window.level && alert.frame.height == 62 && alert.screen == screen, name)
                precondition(!alert.frame.intersects(window.frame), name)
            }
            view.layoutSubtreeIfNeeded()
            let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds)!
            view.cacheDisplay(in: view.bounds, to: bitmap)
            try! bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent(name + ".png"))
        }

        let cover = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        cover.hidesOnDeactivate = false
        cover.backgroundColor = .darkGray
        cover.level = .floating
        for (i, screen) in NSScreen.screens.enumerated() {
            let area = screen.visibleFrame
            window.setFrameOrigin(CGPoint(x: area.midX - 172, y: area.midY - 82))
            window.orderFrontRegardless()
            await wait(240)
            let frame = window.frame
            cover.setFrame(CGRect(x: frame.minX, y: frame.minY, width: 96, height: frame.height), display: true)
            cover.orderFrontRegardless()
            await wait(180)
            show(.claude)
            await wait(360)
            verify(false, screen, "attached-\(i)")
            cover.setFrame(frame, display: true)
            await wait(730)
            verify(true, screen, "moved-\(i)")
            bubbles.clear()
            show(.codex)
            await wait(360)
            verify(true, screen, "covered-\(i)")
            bubbles.clear()
            cover.setFrame(CGRect(x: frame.minX, y: frame.minY, width: 96, height: frame.height), display: true)
            await wait(160)
            show(.codex)
            await wait(360)
            verify(true, screen, "partial-\(i)")
            cover.orderOut(nil)
            await wait(180)
            verify(true, screen, "stable-\(i)")
            bubbles.clear()
            show(.claude)
            await wait(350)
            verify(false, screen, "restored-\(i)")
            // An almost transparent non-interactive test panel exercises the
            // borderless full-screen geometry without switching anyone's Space.
            cover.ignoresMouseEvents = true
            cover.alphaValue = 0.07
            cover.setFrame(screen.frame, display: true)
            cover.orderFrontRegardless()
            await wait(370)
            precondition(find() == nil, "dismiss already visible notification on full screen")
            show(.codex)
            precondition(find() == nil, "do not enqueue in full screen")
            cover.orderOut(nil)
            cover.alphaValue = 1
            await wait(260)
            precondition(find() == nil, "no full-screen backlog")
            bubbles.clear()
            window.orderOut(nil)
            show(.codex)
            precondition(find() == nil)
            print("PASS screen \(i) · exposed, partial cover, covered while open, full cover, restored, fullscreen suppression, hidden")
        }
        window.orderFrontRegardless()
        await wait(220)
        show(.deepseek)
        await wait(380)
        verify(true, window.screen!, "missing")
        show(.codex)
        await wait(3160)
        verify(false, window.screen!, "queue")
        bubbles.clear()
        await wait(300)
        precondition(find() == nil)
        print("PASS · unlisted source, timed dismissal, queue re-evaluation, no focus or click capture")
        quit()
    }

    // Send local mouse events to the actual view. Never synthesize system input or
    // capture another window. Only the synthetic ring panel is saved for inspection.
    func checkWidgets(output: URL) async {
        let dock = card.dock
        guard let field = WidgetAvoidance.read(), !field.frames.isEmpty else {
            print("SKIP · no visible widget cells")
            quit()
            return
        }
        func event(_ type: NSEvent.EventType, at point: CGPoint, option: Bool) -> NSEvent {
            NSEvent.mouseEvent(with: type, location: window.convertPoint(fromScreen: point),
                modifierFlags: option ? [.option] : [], timestamp: ProcessInfo.processInfo.systemUptime,
                windowNumber: window.windowNumber, context: nil, eventNumber: 1, clickCount: 1, pressure: 1)!
        }
        var hits = 0, samples = 0, joins = 0
        let motion = !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        func visibleFilm() -> NSWindow? {
            NSApp.windows.first { $0.isVisible && $0.contentView is MeniscusView }
        }
        let position = card.moving
        card.moving = { [weak self] in
            guard let self else { return }
            if self.card.dock.avoidWidgets {
                // Temporary overlap is allowed while dragging and returning.
                samples += 1
            }
            position?()
        }
        func outline() -> NSWindow? {
            NSApp.windows.first { $0.isVisible && $0.contentView is SlotView }
        }
        for (i, widget) in field.frames.enumerated() {
            let center = CGPoint(x:widget.midX, y:widget.midY)
            guard let screen = EdgeDock.screen(at: center) else { continue }
            let area = screen.visibleFrame
            let size = card.style.size
            let start = EdgeSnap.place(center: CGPoint(x: widget.midX, y: area.midY),
                                       size: size, in: area, edge: nil)
            guard !field.blocked(start) else { continue }
            dock.restore(origin: start.origin, previousHeight: size.height, scale: 1, saved: nil, firstUse: false)
            let from = CGPoint(x: window.frame.midX, y: window.frame.midY)
            let option = i % 2 == 0
            let originalLevel = window.level
            card.mouseDown(with: event(.leftMouseDown, at: from, option: option))
            for step in 1...12 {
                let t = CGFloat(step) / 12
                let pt = CGPoint(x:from.x + t*(center.x-from.x), y:from.y + t*(center.y-from.y))
                card.mouseDragged(with: event(.leftMouseDragged, at: pt, option: option))
                if let ghost = outline() {
                    precondition(!field.blocked(ghost.frame) && ghost.ignoresMouseEvents)
                }
                if let film = visibleFilm() {
                    precondition(!option && motion && film.ignoresMouseEvents && film.level == window.level)
                    joins += 1
                }
            }
            guard field.blocked(window.frame), window.frame.intersects(widget), let ghost = outline() else {
                fatalError("Drag should overlap the native widget with a separate landing slot")
            }
            let promised = ghost.frame
            precondition(area.contains(promised) && !field.blocked(promised))
            if let view = ghost.contentView {
                view.layoutSubtreeIfNeeded()
                let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds)!
                view.cacheDisplay(in: view.bounds, to: bitmap)
                try! bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent("slot-\(i).png"))
            }
            let atRelease = window.frame
            card.mouseUp(with: event(.leftMouseUp, at: center, option: option))
            if motion {
                try? await Task.sleep(for: .milliseconds(74))
                precondition(window.frame != atRelease && window.frame != promised)
            }
            try? await Task.sleep(for: .milliseconds(510))
            precondition(outline() == nil && window.level == originalLevel && window.frame == promised)
            card.mouseDown(with: event(.leftMouseDown, at: CGPoint(x: promised.midX, y: promised.midY), option: true))
            card.mouseDragged(with: event(.leftMouseDragged, at: center, option: true))
            dock.interrupt()
            precondition(outline() == nil && window.frame == promised && window.level == originalLevel)
            precondition(visibleFilm() == nil && !field.blocked(window.frame) && area.contains(window.frame))
            hits += 1
            let bitmap = card.bitmapImageRepForCachingDisplay(in: card.bounds)!
            card.cacheDisplay(in: card.bounds, to: bitmap)
            try! bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent("contact-\(i).png"))
            // Deliberately place our test card over a widget with avoidance off.
            let occupied = EdgeSnap.place(center: center, size: size, in: area, edge: nil)
            dock.avoidWidgets = false
            dock.restore(origin: occupied.origin, previousHeight: size.height, scale: 1, saved: nil, firstUse: false)
            precondition(field.blocked(window.frame))
            dock.avoidWidgets = true
            let rows = CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements], kCGNullWindowID) as! [[String:Any]]
            dock.updateWidgets(rows)
            precondition(!field.blocked(window.frame))
            let corrected = window.frame
            dock.updateWidgets(rows)
            precondition(window.frame == corrected)
            for edge in SnapEdge.allCases {
                dock.restore(origin: occupied.origin, previousHeight: size.height, scale: 1, saved: edge, firstUse: false)
                precondition(!field.blocked(window.frame))
                dock.reflow(scale: 1.25)
                precondition(!field.blocked(window.frame))
            }
            print("PASS · cell \(i), Option \(option), drag, lift, auto reflow, all edges, resize")
        }
        print("PASS · \(hits)/\(field.frames.count) native widget cells, \(samples) motion samples, \(joins) liquid contacts")
        quit()
    }

    // Exercise the real non-activating panel on each connected screen with synthetic readings only.
    func checkEdges(output: URL) async {
        func wait(_ ms: Int) async { try? await Task.sleep(for:.milliseconds(ms)) }
        func capture(_ view:NSView, _ name:String) {
            view.layoutSubtreeIfNeeded()
            guard let bmp = view.bitmapImageRepForCachingDisplay(in:view.bounds) else { fatalError("bitmap") }
            view.cacheDisplay(in:view.bounds, to:bmp)
            try! bmp.representation(using:.png,properties:[:])!.write(to:output.appendingPathComponent(name+".png"))
        }
        let dock = card.dock
        let motion = !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        await wait(450)
        capture(card,"horizontal")
        for (i,screen) in NSScreen.screens.enumerated() {
            let area = screen.visibleFrame
            dock.reset(on:screen)
            for edge in SnapEdge.allCases {
                let raw = EdgeSnap.place(center:CGPoint(x:area.midX,y:area.midY),size:window.frame.size,in:area,edge:edge)
                let near = edge.shift(raw,by:12)
                dock.drag(origin:near.origin,cursor:CGPoint(x:near.midX,y:near.midY),bypass:false)
                await wait(55)
                if motion, let film = NSApp.windows.first(where:{ $0.isVisible && $0.contentView is MeniscusView }) {
                    precondition(film.ignoresMouseEvents)
                    capture(film.contentView!,"contact-"+edge.rawValue)
                } else if motion { fatalError("Missing edge contact") }
                dock.settle()
                await wait(126)
                if motion && edge == .left {
                    precondition(card.portrait > 0 && card.portrait < 1)
                    capture(card,"transition")
                }
                await wait(440)
                precondition(!NSApp.windows.contains(where:{ $0.isVisible && $0.contentView is MeniscusView }))
                precondition(dock.edge == edge && card.vertical == edge.side && area.contains(window.frame))
                precondition(abs(edge.gap(window.frame,in:area)-10) < 1)
                for index in 0..<4 {
                    let p = card.style.ring(index,progress:card.portrait)
                    precondition(card.index(at:CGPoint(x:p.x, y:card.bounds.height-p.y)) == index)
                }
                if edge.side {
                    capture(card,"column-\(i)-"+edge.rawValue)
                    details(2)
                    await wait(180)
                    precondition(inspector.visibleFrame.map { area.contains($0) && !$0.intersects(window.frame) } == true)
                    bubbles.enqueue(TurnDone(.claude,"Claude","整理报告",Date(),UUID().uuidString))
                    await wait(230)
                    let alert = NSApp.windows.first { $0.isVisible && $0.title.hasSuffix("任务完成") }!
                    precondition(area.contains(alert.frame) && !alert.frame.intersects(window.frame))
                    precondition(!alert.frame.intersects(inspector.visibleFrame!))
                    capture(alert.contentView!, "bubble-"+edge.rawValue)
                    bubbles.clear()
                    inspector.hide()
                    let origin = window.frame.origin
                    dock.restore(origin:origin,previousHeight:window.frame.height,scale:1,saved:edge,firstUse:false)
                    precondition(window.frame.origin == origin && card.vertical)
                }
                print("PASS display \(i) \(edge.rawValue) \(window.frame)")
            }
            dock.drag(origin:CGPoint(x:area.minX+2,y:area.midY),cursor:CGPoint(x:area.minX+15,y:area.midY),bypass:true)
            dock.settle()
            await wait(460)
            precondition(dock.edge == nil && !card.vertical)
        }
        for layout in CardLayout.allCases {
            card.style = layout
            dock.pin(.right)
            dock.finish()
            dock.reflow(scale:1.25)
            await wait(50)
            capture(card,layout.rawValue)
            dock.pin(nil)
            dock.finish()
            precondition(!card.vertical)
            precondition(SnapEdge.right.gap(window.frame,in:window.screen!.visibleFrame) > EdgeSnap.capture)
        }
        EdgeDock.desktopMode(window,floating:false)
        precondition(window.level.rawValue < NSWindow.Level.normal.rawValue)
        print("PASS desktop level, animation, contacts, anchors, restore, resize and bypass")
        quit()
    }

    func data(_ index: Int) -> DetailData {
        let source = sources[index]
        let meter = Meter("5 小时", remaining: Double(76-index*8), reset: Date().addingTimeInterval(10500))!
        let reading = Reading(source:source, meters:[meter,Meter("每周", remaining:82)!],models:[models[index]])
        return DetailData(source:source, reading:reading, selected:meter,
                          activity:Activity(model:models[index],time:Date(),source:source),
                          message:nil,updating:false,automatic:true,daily:history.days[source] ?? [],
                          breakdowns:history.breakdowns[source] ?? [:],customRates:history.rates.custom)
    }
    func details(_ index: Int) {
        if inspector.source == sources[index] { inspector.hide(); return }
        let model = DetailModel(data(index))
        model.setRate = { [weak self] name,rate in
            guard let self else { return }
            self.history.setRate(rate,model:name)
            self.inspector.update(self.data(index))
        }
        card.selected = index
        inspector.show(model,beside:window,anchor:card.ringAnchor(index))
        bubbles.reposition()
    }
    @objc func trigger(_ sender: NSMenuItem) {
        var change = ConversationChanges()
        for index in sender.tag == 4 ? [0,1,2] : [sender.tag] {
            let session = UUID().uuidString, time = Date()
            if index == 0 || index == 3 {
                var c = ConversationCursor()
                for kind in index == 3 ? ["turn_aborted","task_complete"] : ["task_complete","task_complete"] {
                    c.codex(["timestamp":time.formatted(Date.ISO8601FormatStyle(includingFractionalSeconds:true)),
                             "type":"event_msg","payload":["type":kind,"turn_id":session]],
                            session:session,title:"整理本周各平台全部额度和费用并生成报告",fallback:models[0],into:&change)
                }
            } else {
                change.finished.append(TurnDone(sources[index],models[index],index == 1 ? "优化导航栏" : "审阅测试",time,session))
            }
        }
        for turn in filter.take(change.finished) { bubbles.enqueue(turn) }
    }
    @objc func quit() {
        try? FileManager.default.removeItem(at:temp)
        NSApp.terminate(nil)
    }
}
