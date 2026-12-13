import AppKit

/// One controller for the real card and the isolated UI fixture. It never reads account data.
@MainActor final class EdgeDock {
    private weak var card: GlassCard?
    private var window: NSWindow? { card?.window }
    private(set) var edge: SnapEdge?
    private(set) var zoom: CGFloat = 1
    var enabled = true
    var avoidWidgets = true {
        didSet { if !avoidWidgets { widgets = WidgetAvoidance() } }
    }
    private var widgets = WidgetAvoidance()
    private var touchingWidget = false
    private var widgetContact: WidgetAvoidance.Contact?
    private var pull: EdgeSnap.Pull?
    private var dragArea: CGRect?
    private var bypassed = false
    private var timer: Timer?
    private var endFrame: CGRect?
    private let film = LiquidContact()
    private var reduced: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
    init(card: GlassCard) { self.card = card }

    private func sampleWidgets(_ windows: [[String: Any]]? = nil) {
        if avoidWidgets, let current = WidgetAvoidance.read(windows) { widgets = current }
    }

    // Reuse the desktop focus snapshot. Let macOS finish moving a widget before
    // moving our panel, and never change the user's position while it is already clear.
    func updateWidgets(_ windows: [[String: Any]]) {
        guard avoidWidgets else { return }
        sampleWidgets(windows)
        guard let window, window.isVisible, pull == nil, timer == nil, NSEvent.pressedMouseButtons & 1 == 0,
              widgets.blocked(window.frame), let area = window.screen?.visibleFrame else { return }
        move(to: edge, from: window.frame, area: area, animate: false, refresh: false)
    }

    private func size(for edge: SnapEdge?, in area: CGRect) -> CGSize {
        guard let card else { return .zero }
        let design = (edge?.side == true) ? card.style.column : card.style.size
        let factor = min(zoom, max(1, area.width - 20) / design.width, max(1, area.height - 20) / design.height)
        return CGSize(width: (design.width * factor).rounded(), height: (design.height * factor).rounded())
    }

    static func screen(at point: CGPoint) -> NSScreen? {
        NSScreen.screens.first { NSMouseInRect(point, $0.frame, false) }
    }

    static func desktopMode(_ panel: NSPanel, floating: Bool) {
        panel.collectionBehavior = floating
            ? [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenAuxiliary]
            : [.canJoinAllSpaces, .stationary, .ignoresCycle]
        panel.level = floating ? .floating :
            NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
    }

    func restore(origin: CGPoint?, previousHeight: CGFloat, scale: CGFloat, saved: SnapEdge?, firstUse: Bool) {
        guard let card, let fallback = NSScreen.main ?? NSScreen.screens.first else { return }
        cancel()
        zoom = min(2, max(1, scale))
        let savedEdge = enabled ? saved : nil
        let original = savedEdge?.side == true ? card.style.column : card.style.size
        guard let origin, let display = Self.screen(at: CGPoint(x: origin.x + original.width * zoom / 2,
                      y: origin.y + max(1, previousHeight) / 2)) else {
            reset(on: fallback)
            return
        }
        let area = display.visibleFrame
        let size = size(for: savedEdge, in: area)
        let old = CGRect(x:origin.x, y:origin.y + previousHeight - size.height, width:size.width, height:size.height)
        let target = firstUse ? EdgeSnap.pull(old, in:area, latched:nil, enabled:enabled).candidate : savedEdge
        move(to: target, from: old, area: area, animate:false)
    }

    func reset(on screen: NSScreen) {
        let area = screen.visibleFrame
        let size = size(for:nil, in:area)
        let origin = CGPoint(x:area.minX + 24, y:area.maxY - size.height - 24)
        move(to:nil, from:CGRect(origin:origin, size:size), area:area, animate:false)
    }

    func reflow(scale: CGFloat? = nil, detach: Bool = false, animate: Bool = false) {
        guard let window else { return }
        finish()
        guard let display = Self.screen(at: CGPoint(x:window.frame.midX, y:window.frame.midY)) ?? window.screen else {
            if let screen = NSScreen.main ?? NSScreen.screens.first { reset(on:screen) }
            return
        }
        if let scale { zoom = min(2, max(1,scale)) }
        var frame = window.frame
        if edge == nil && !detach {
            let size = size(for:nil, in:display.visibleFrame)
            frame.origin.y += frame.height - size.height
            frame.size = size
        }
        move(to:detach ? nil : edge, from:frame, area:display.visibleFrame, animate:animate)
    }

    func pin(_ edge: SnapEdge?) {
        finish()
        guard let window, let area = window.screen?.visibleFrame else { return }
        move(to:edge, from:window.frame, area:area, animate:true)
    }

    func drag(origin: CGPoint, cursor: CGPoint, bypass: Bool) {
        guard let window, let display = Self.screen(at:cursor) ?? window.screen else { return }
        let area = display.visibleFrame
        let raw = CGRect(origin:origin, size:window.frame.size)
        let last = pull == nil ? edge : (dragArea == area ? pull?.candidate : nil)
        let next = EdgeSnap.pull(raw, in:area, latched:last, enabled:enabled && !bypass)
        if pull == nil { sampleWidgets() }
        // A shared border is not a wall. The pointer may lead the card onto the next screen.
        let spanning = NSScreen.screens.contains { $0 != display && $0.frame.intersects(raw.insetBy(dx: 7, dy: 7)) }
        let target = spanning ? raw : EdgeSnap.clamp(next.frame, in: area)
        var frame = widgets.slide(from: window.frame, toward: target)
        if widgets.blocked(frame) {
            frame = widgets.nearest(frame, in: area) ?? window.frame
        }
        let blocked = abs(frame.minX - target.minX) > 0.5 || abs(frame.minY - target.minY) > 0.5
        // If another widget stopped us on the original display, the mouse alone
        // cannot transfer the panel or engage a magnet on the other display.
        let landing = blocked && frame.intersection(area).isEmpty ? window.screen?.visibleFrame ?? area : area
        let contact = next.edge.flatMap { landing == area && (!blocked || abs($0.gap(frame, in: area)) <= EdgeSnap.reach) ? $0 : nil }
        let candidate = contact.flatMap { !blocked || abs($0.gap(frame, in: area)) <= EdgeSnap.release ? next.candidate : nil }
        if enabled && !bypass && !spanning && candidate == nil {
            frame = widgets.aligned(frame, in: landing)
        }
        // Preserve the screen magnet along its normal, but allow a second, perpendicular
        // contact when sliding past a widget on the same edge of the desktop.
        let nearby = enabled && !bypass && !spanning && !reduced
            ? widgets.contact(frame, in: landing, cursor: cursor, previous: widgetContact) : nil
        widgetContact = nearby
        if let nearby, candidate == nil || candidate?.side != nearby.edge.side {
            let attracted = nearby.pulled(frame, settling: false)
            if landing.contains(attracted), widgets.slide(from: frame, toward: attracted) == attracted,
               !widgets.blocked(attracted) { frame = attracted }
        }
        let touching = blocked || nearby?.latched == true
        if !reduced && ((touching && !touchingWidget) || (candidate != nil && candidate != last && area.contains(raw))) {
            NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime:.now)
        }
        touchingWidget = touching
        bypassed = bypass
        let tension = contact == nil ? 0 : next.tension
        pull = EdgeSnap.Pull(frame: frame, candidate: candidate, edge: contact, tension: tension)
        dragArea = landing
        window.setFrameOrigin(frame.origin)
        if let nearby, let projected = widgets.contact(window.frame, in: landing, cursor: cursor, previous: nearby),
           projected.widget == nearby.widget, projected.edge == nearby.edge, nearby.strength > 0.015 {
            film.show(host: window, rect: projected.bridge, edge: projected.edge, strength: nearby.strength)
        } else {
            film.show(host:window, area:area, edge:contact, strength:reduced || spanning ? 0 : tension, widgets:widgets)
        }
        card?.moving?()
    }

    func settle() {
        guard let pull, let area = dragArea else { return }
        move(to:pull.candidate, from:pull.frame, area:area, animate:true)
    }

    private func move(to requested: SnapEdge?, from frame: CGRect, area: CGRect, animate: Bool, refresh: Bool = true) {
        guard let window, let card else { return }
        if refresh { sampleWidgets() }
        let start = window.frame
        let initial = card.portrait
        func place(_ target: SnapEdge?) -> CGRect {
            EdgeSnap.place(center:CGPoint(x:frame.midX, y:frame.midY),
                           size:size(for:target, in:area), in:area, edge:target,
                           releasing:enabled && !bypassed ? edge : nil)
        }
        // Resolve the *final* footprint. Prefer sliding along the requested edge to
        // detaching. A completely occupied edge should not force a column over a widget.
        var next = requested
        var safe = widgets.nearest(place(next), in: area, pinned: next)
        if safe == nil && next != nil {
            next = nil
            safe = widgets.nearest(place(nil), in: area)
        }
        if safe == nil && !widgets.blocked(start) && start.size == size(for: edge, in: area)
            && NSScreen.screens.contains(where: { $0.visibleFrame.contains(start) }) {
            next = edge
            safe = start
        }
        // If the entire display is full on first launch, keep the controls reachable.
        var goal = safe ?? place(requested)
        let neighbor = widgetContact.flatMap { widgets.frames.contains($0.widget) ? $0 : nil }
        if let neighbor, neighbor.latched, (next == nil || next?.side != neighbor.edge.side),
           let finalContact = widgets.contact(goal, in: area, cursor: neighbor.cursor, previous: neighbor),
           finalContact.widget == neighbor.widget, finalContact.edge == neighbor.edge, finalContact.latched {
            let anchored = finalContact.pulled(goal, settling: true)
            if area.contains(anchored), !widgets.blocked(anchored),
               widgets.slide(from: goal, toward: anchored) == anchored { goal = anchored }
        }
        let destination = safe == nil ? requested : next
        let targetProgress: CGFloat = destination?.side == true ? 1 : 0
        let contact = pull?.edge
        let tension = pull?.tension ?? 0
        cancel()
        edge = destination
        endFrame = goal
        guard animate && !reduced && (start != goal || destination != nil || contact != nil || neighbor != nil) else { finish(); return }
        let begin = ProcessInfo.processInfo.systemUptime
        let duration: Double = initial == targetProgress ? 0.30 : 0.41
        let timer = Timer(timeInterval:1.0 / 90, repeats:true) { [weak self] tick in
            MainActor.assumeIsolated {
                guard let self, let window = self.window, let card = self.card else { tick.invalidate(); return }
                let t = (ProcessInfo.processInfo.systemUptime - begin) / duration
                guard t < 1 else { self.finish(); return }
                let p = EdgeSnap.smooth(min(1,t / 0.74))
                var frame = EdgeSnap.interpolate(start, goal, progress:p)
                if let next = destination {
                    // Keep the moving rim near its boundary while the four rings fold into a column.
                    let wave = sin(t * .pi * 2.5) * pow(1-t,2)
                    frame = next.shift(frame, by: -8 * wave)
                }
                if let neighbor, neighbor.latched, destination == nil {
                    // One damped recoil, always away from the obstacle. The rings stay upright.
                    let bounce = 5 * sin(.pi * min(1, t / 0.68)) * pow(1 - t, 2)
                    let recoiled = neighbor.edge.shift(frame, by: bounce.rounded())
                    if area.contains(recoiled) && !self.widgets.blocked(recoiled) { frame = recoiled }
                }
                if self.widgets.blocked(frame) {
                    guard let free = self.widgets.nearest(frame, in: area) else { self.finish(); return }
                    frame = free
                }
                card.portrait = initial + (targetProgress - initial) * p
                window.setFrame(frame, display:true)
                let flash = destination == nil ? tension * (1-t) : min(1, tension + t * 5) * (1 - EdgeSnap.smooth((t-0.32)/0.68))
                if let neighbor {
                    if let shape = self.widgets.contact(window.frame, in: area, cursor: neighbor.cursor, previous: neighbor),
                       shape.widget == neighbor.widget, shape.edge == neighbor.edge {
                        let fade = 1 - EdgeSnap.smooth((t - 0.12) / 0.82)
                        self.film.show(host: window, rect: shape.bridge, edge: shape.edge, strength: neighbor.strength * fade)
                    } else { self.film.hide() }
                } else {
                    self.film.show(host:window, area:area, edge:destination ?? contact, strength:flash, widgets:self.widgets)
                }
                card.moving?()
            }
        }
        self.timer = timer
        RunLoop.main.add(timer, forMode:.common)
    }

    private func cancel() {
        timer?.invalidate()
        timer = nil
        pull = nil
        dragArea = nil
        bypassed = false
        touchingWidget = false
        widgetContact = nil
        endFrame = nil
        film.hide()
    }

    func finish() {
        guard let target = endFrame else { return }
        cancel()
        card?.portrait = edge?.side == true ? 1 : 0
        window?.setFrame(target, display:true)
        card?.didMove?()
    }
}

/// Short-lived meniscus between the glass and the work-area edge. Never catches clicks.
@MainActor private final class LiquidContact {
    private var overlay: NSPanel?
    func hide() { overlay?.orderOut(nil) }
    func show(host: NSWindow, area: CGRect, edge: SnapEdge?, strength: CGFloat, widgets: WidgetAvoidance) {
        guard let edge, strength > 0.015, host.isVisible else { hide(); return }
        let frame = host.frame
        let d = edge.gap(frame, in:area)
        guard d > 0 && d < 68 else { hide(); return }
        let span = min(108, (edge.side ? frame.height : frame.width) * 0.72)
        let rect: CGRect
        switch edge {
        case .left: rect = CGRect(x:area.minX, y:frame.midY-span/2, width:d+1, height:span)
        case .right: rect = CGRect(x:frame.maxX-1, y:frame.midY-span/2, width:d+1, height:span)
        case .top: rect = CGRect(x:frame.midX-span/2, y:frame.maxY-1, width:span, height:d+1)
        case .bottom: rect = CGRect(x:frame.midX-span/2, y:area.minY, width:span, height:d+1)
        }
        guard !widgets.blocked(rect) else { hide(); return }
        show(host: host, rect: rect, edge: edge, strength: strength)
    }

    func show(host: NSWindow, rect: CGRect, edge: SnapEdge, strength: CGFloat) {
        guard strength > 0.015, host.isVisible else { hide(); return }
        if overlay == nil {
            let panel = NSPanel(contentRect:rect, styleMask:[.borderless,.nonactivatingPanel], backing:.buffered, defer:false)
            panel.ignoresMouseEvents = true
            panel.animationBehavior = .none
            panel.backgroundColor = .clear
            panel.isOpaque = false
            panel.hasShadow = false
            panel.hidesOnDeactivate = false
            panel.isReleasedWhenClosed = false
            panel.contentView = MeniscusView(frame:CGRect(origin:.zero,size:rect.size))
            overlay = panel
        }
        guard let overlay, let view = overlay.contentView as? MeniscusView else { return }
        if !overlay.isVisible {
            overlay.collectionBehavior = host.collectionBehavior
            overlay.level = host.level
        }
        view.edge = edge
        view.strength = strength
        overlay.setFrame(rect, display:false)
        view.needsDisplay = true
        if !overlay.isVisible { overlay.orderFrontRegardless() }
    }
}

final class MeniscusView: NSView {
    var edge: SnapEdge = .left
    var strength: CGFloat = 0

    override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        // Work across the gap in local coordinates, with the display boundary at x = 0.
        let d = edge.side ? bounds.width : bounds.height
        let h = (edge.side ? bounds.height : bounds.width) / 2
        ctx.translateBy(x:bounds.midX, y:bounds.midY)
        switch edge {
        case .left: break
        case .right: ctx.rotate(by:.pi)
        case .bottom: ctx.rotate(by:.pi/2)
        case .top: ctx.rotate(by:-.pi/2)
        }
        ctx.translateBy(x:-d/2,y:0)
        let outer = h * (0.34 + 0.63 * strength)
        let inner = outer * 0.86
        let throat = h * (0.035 + 0.31 * strength)
        let line = CGMutablePath()
        line.move(to:CGPoint(x:0,y:-outer))
        func sweep(_ sign: CGFloat) {
            line.addCurve(to:CGPoint(x:d*0.45,y:sign*throat),
                          control1:CGPoint(x:0,y:sign*throat), control2:CGPoint(x:d*0.19,y:sign*throat))
            line.addCurve(to:CGPoint(x:d,y:sign*inner),
                          control1:CGPoint(x:d*0.80,y:sign*throat), control2:CGPoint(x:d,y:sign*throat))
        }
        sweep(-1)
        let both = CGMutablePath()
        both.addPath(line)
        both.addLine(to:CGPoint(x:d,y:inner))
        both.addCurve(to:CGPoint(x:d*0.45,y:throat),control1:CGPoint(x:d,y:throat),control2:CGPoint(x:d*0.80,y:throat))
        both.addCurve(to:CGPoint(x:0,y:outer),control1:CGPoint(x:d*0.19,y:throat),control2:CGPoint(x:0,y:throat))
        both.closeSubpath()
        ctx.setAlpha(strength)
        ctx.saveGState()
        ctx.addPath(both); ctx.clip()
        let colors = [NSColor.white.withAlphaComponent(0.50), NSColor(calibratedWhite:0.7,alpha:0.52),
                      NSColor(calibratedWhite:0.16,alpha:0.48),NSColor.white.withAlphaComponent(0.56)]
        let ramp = CGGradient(colorsSpace:CGColorSpaceCreateDeviceRGB(),colors:colors.map(\.cgColor) as CFArray,
                              locations:[0,0.26,0.71,1])!
        ctx.drawLinearGradient(ramp,start:CGPoint(x:0,y:-throat),end:CGPoint(x:d,y:throat),options:[.drawsBeforeStartLocation,.drawsAfterEndLocation])
        ctx.restoreGState()
        ctx.setStrokeColor(NSColor.white.withAlphaComponent(0.68).cgColor)
        ctx.setLineWidth(1)
        ctx.addPath(line);ctx.strokePath()
        ctx.scaleBy(x:1,y:-1)
        ctx.addPath(line);ctx.strokePath()
    }
}
