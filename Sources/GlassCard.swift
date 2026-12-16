import AppKit

struct RingSlot: Equatable {
    let source: Source
    let text: String?
    let fraction: Double?
    let dim: Bool
    let hint: String
    var period: String? = nil
    var reset: Date? = nil

    var caption: String {
        let names: [Source: String] = [.codex: "Codex", .gemini: "Gemini", .partner: "Claude/GPT",
                                       .claude: "Claude", .deepseek: "DeepSeek", .openRouter: "OpenRouter"]
        let name = names[source] ?? String(source.name.prefix(9))
        guard text != nil else { return name }
        guard let period else { return name }
        return name + " · " + (period == "5 小时" ? "5h" : period)
    }
}

final class GlassCard: NSView, NSViewToolTipOwner {
    static let base = CardLayout.standard.size
    var style = CardLayout.standard {
        didSet { drawing.style = style; needsLayout = true }
    }
    private let backdrop = NSView()
    private let glass: NSView
    private let drawing = RingDrawing()
    private var tracking: NSTrackingArea?
    private var dragStart: NSPoint?
    private var original: NSPoint?
    private var dragSlot: Int?
    private var holdTimer: Timer?
    private var comparisonTimer: Timer?
    private var dragged = false
    private var lastScroll: TimeInterval = 0
    private var lastWheelEvent: TimeInterval = 0
    private var scrollDistance: CGFloat = 0
    var exchange: ((Int, Int) -> Void)?
    var cycle: ((Int, Int) -> Bool)?
    var openMenu: ((NSEvent, Int?) -> Void)?
    var didMove: (() -> Void)?
    var moving: (() -> Void)?
    lazy var dock = EdgeDock(card: self)
    var portrait: CGFloat {
        get { drawing.portrait }
        set {
            guard newValue != drawing.portrait else { return }
            drawing.portrait = newValue
            needsLayout = true
        }
    }
    var vertical: Bool { portrait >= 0.5 }
    // In points from the material’s top left, including an in-progress edge fold.
    func ringCenter(_ index: Int) -> CGPoint {
        let point = style.ring(index, progress: portrait)
        let size = style.footprint(portrait)
        return CGPoint(x: point.x * bounds.width / size.width, y: point.y * bounds.height / size.height)
    }
    func ringAnchor(_ index: Int) -> CGFloat {
        let center = ringCenter(index)
        return vertical ? center.y : center.x
    }
    var selected: Int? { didSet { drawing.selected = selected } }
    var desktopDimmed: Bool {
        get { drawing.desktopDimmed }
        set { drawing.desktopDimmed = newValue }
    }

    private static func makeGlass() -> NSView {
        #if compiler(>=6.2)
        if #available(macOS 26.0, *) {
            let surface = NSGlassEffectView()
            surface.style = .clear
            surface.contentView = NSView()
            return surface
        }
        #endif
        let surface = NSVisualEffectView()
        surface.material = .hudWindow
        surface.blendingMode = .behindWindow
        surface.state = .active
        surface.wantsLayer = true
        surface.layer?.masksToBounds = true
        surface.layer?.cornerCurve = .continuous
        return surface
    }

    override init(frame: NSRect) {
        glass = Self.makeGlass()
        super.init(frame: frame)
        glass.appearance = NSAppearance(named: .darkAqua)
        backdrop.addSubview(glass)
        addSubview(backdrop)
        addSubview(drawing)
        setAccessibilityElement(true)
        setAccessibilityRole(.group)
        setAccessibilityLabel("模型剩余额度")
    }

    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        backdrop.frame = bounds
        let radius = style.corner(portrait)
            * bounds.width / style.footprint(portrait).width
        #if compiler(>=6.2)
        if #available(macOS 26.0, *), let surface = glass as? NSGlassEffectView {
            // Scale only the material so the wallpaper retains the fine detail of a desktop widget.
            let factor: CGFloat = 6
            backdrop.bounds.size = NSSize(width: bounds.width * factor, height: bounds.height * factor)
            surface.cornerRadius = radius * factor
        }
        #endif
        glass.frame = backdrop.bounds
        if glass is NSVisualEffectView { glass.layer?.cornerRadius = radius }
        drawing.frame = bounds
        drawing.needsDisplay = true
        window?.invalidateShadow()
        if portrait == 0 || portrait == 1 { installTips() }
    }

    func update(_ slots: [RingSlot]) {
        guard slots != drawing.slots else { return }
        drawing.display(slots)
        setAccessibilityValue(slots.map(\.hint).joined(separator: "，"))
    }

    private func installTips() {
        removeAllToolTips()
        let size = vertical ? style.column : style.size
        let scale = bounds.width / size.width
        for i in 0..<4 {
            let box = style.hitBox(i, vertical: vertical).insetBy(dx: 1, dy: 2)
            let rect = NSRect(x: box.minX * scale, y: bounds.height - box.maxY * scale,
                              width: box.width * scale, height: box.height * scale)
            addToolTip(rect, owner: self, userData: nil)
        }
    }

    override func hitTest(_ point: NSPoint) -> NSView? { self }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    func index(at point: NSPoint) -> Int? {
        guard bounds.contains(point) else { return nil }
        let size = vertical ? style.column : style.size
        let p = CGPoint(x: point.x * size.width / bounds.width,
                        y: (bounds.height - point.y) * size.height / bounds.height)
        return (0..<4).first { style.hitBox($0, vertical: vertical).contains(p) }
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let tracking { removeTrackingArea(tracking) }
        let region = NSTrackingArea(rect: .zero, options: [.activeAlways, .mouseEnteredAndExited, .mouseMoved, .inVisibleRect],
                                    owner: self, userInfo: nil)
        addTrackingArea(region)
        tracking = region
    }

    override func mouseEntered(with event: NSEvent) { mouseMoved(with: event) }
    override func mouseMoved(with event: NSEvent) {
        drawing.highlight(index(at: convert(event.locationInWindow, from: nil)))
    }
    override func mouseExited(with event: NSEvent) { drawing.highlight(nil) }

    override func scrollWheel(with event: NSEvent) {
        guard event.momentumPhase.isEmpty, let i = index(at: convert(event.locationInWindow, from: nil)) else { return }
        if event.phase == .began || event.timestamp - lastWheelEvent > 0.35 { scrollDistance = 0 }
        lastWheelEvent = event.timestamp
        if event.timestamp - lastScroll < 0.35 { return }
        scrollDistance += event.scrollingDeltaY
        guard abs(scrollDistance) >= (event.hasPreciseScrollingDeltas ? 10 : 0.5) else { return }
        if cycle?(i, scrollDistance > 0 ? 1 : -1) == true {
            drawing.pulse(i)
            NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now)
        }
        drawing.highlight(i)
        lastScroll = event.timestamp
        scrollDistance = 0
    }

    func view(_ view: NSView, stringForToolTip tag: NSView.ToolTipTag, point: NSPoint,
                       userData data: UnsafeMutableRawPointer?) -> String {
        guard let i = index(at: point), i < drawing.slots.count else { return "" }
        if selected != nil || drawing.comparing { return "" }
        let slot = drawing.slots[i]
        return slot.text == nil ? "\(slot.source.name) · 点击连接" : "\(slot.source.name) · 长按对比重置时间"
    }

    // Read the event location before moving the window. The live cursor may already be ahead
    // of queued drag events, or may be stationary with indirect input devices.
    private func screenPoint(_ event: NSEvent) -> NSPoint {
        event.window?.convertPoint(toScreen: event.locationInWindow) ?? event.locationInWindow
    }

    func cancelDrag() {
        stopComparison()
        drawing.dragging = nil
        dragSlot = nil
        dragStart = nil
        original = nil
        dragged = false
    }

    override func mouseDown(with event: NSEvent) {
        dock.interrupt()
        dragStart = screenPoint(event)
        original = window?.frame.origin
        dragSlot = event.modifierFlags.contains(.command) ? index(at: convert(event.locationInWindow, from: nil)) : nil
        dragged = false
        stopComparison()
        guard dragSlot == nil else { return }
        holdTimer = Timer.scheduledTimer(withTimeInterval: 0.42, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.compare() }
        }
    }

    private func compare() {
        guard dragStart != nil, !dragged else { return }
        drawing.comparing = true
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        comparisonTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.drawing.needsDisplay = true }
        }
    }

    private func stopComparison() {
        holdTimer?.invalidate()
        holdTimer = nil
        comparisonTimer?.invalidate()
        comparisonTimer = nil
        drawing.comparing = false
    }

    override func mouseDragged(with event: NSEvent) {
        guard let start = dragStart, let origin = original else { return }
        let cursor = screenPoint(event)
        let dx = cursor.x - start.x, dy = cursor.y - start.y
        guard dragged || hypot(dx, dy) > (drawing.comparing ? 12 : 4) else { return }
        if drawing.comparing { stopComparison() }
        holdTimer?.invalidate()
        dragged = true
        if let dragSlot {
            drawing.dragging = dragSlot
            drawing.highlight(index(at: convert(event.locationInWindow, from: nil)))
            return
        }
        drawing.highlight(nil)
        dock.drag(origin: NSPoint(x: origin.x + dx, y: origin.y + dy), cursor: cursor,
                  bypass: event.modifierFlags.contains(.option))
    }

    override func mouseUp(with event: NSEvent) {
        guard dragStart != nil else { return }
        let destination = index(at: convert(event.locationInWindow, from: nil))
        let wasComparing = drawing.comparing
        stopComparison()
        drawing.dragging = nil
        if dragged, let from = dragSlot {
            if let to = destination, to != from {
                exchange?(from, to)
                drawing.pulse(to)
                NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now)
            }
        } else if dragged {
            let cursor = screenPoint(event)
            if let start = dragStart, let origin = original {
                dock.drag(origin: NSPoint(x: origin.x + cursor.x - start.x, y: origin.y + cursor.y - start.y),
                          cursor: cursor, bypass: event.modifierFlags.contains(.option))
            }
            dock.settle()
        }
        else if !wasComparing {
            drawing.highlight(nil)
            if let destination { drawing.pulse(destination) }
            openMenu?(event, destination)
        }
        dragSlot = nil
        dragStart = nil
        original = nil
    }

    override func rightMouseDown(with event: NSEvent) {
        dock.finish()
        drawing.highlight(nil)
        openMenu?(event, nil)
    }
}

private final class RingDrawing: NSView {
    var portrait: CGFloat = 0 { didSet { needsDisplay = true } }
    private static let blossom = Bundle.main.url(forResource: "OpenAI-Blossom", withExtension: "svg")
        .flatMap(NSImage.init(contentsOf:))
    var style = CardLayout.standard
    private(set) var slots: [RingSlot] = []
    var dragging: Int? { didSet { needsDisplay = true } }
    var selected: Int? { didSet { needsDisplay = true } }
    var comparing = false { didSet { needsDisplay = true } }
    private var focused: Int?
    var desktopDimmed = false {
        didSet {
            guard oldValue != desktopDimmed else { return }
            if slots.isEmpty { dimAmount = desktopDimmed ? 1 : 0 }
            else { animate() }
        }
    }
    private var dimAmount: CGFloat = 0
    private var foregroundAlpha: CGFloat { 0.85 - 0.20 * dimAmount }
    private var lift = [CGFloat](repeating: 0, count: 4)
    private var levels = [CGFloat](repeating: 0, count: 4)
    private var animator: Timer?
    private var lastFrame: TimeInterval = 0
    private var pulseIndex: Int?
    private var pulseStart: TimeInterval = 0
    private let pulseDuration = 0.46
    override var isFlipped: Bool { true }

    func display(_ new: [RingSlot]) {
        for i in new.indices where !slots.indices.contains(i) || slots[i].source != new[i].source || slots[i].fraction == nil {
            levels[i] = new[i].fraction ?? 0
        }
        slots = new
        animate()
    }

    func highlight(_ index: Int?) {
        guard focused != index else { return }
        focused = index
        animate()
    }

    func pulse(_ index: Int) {
        guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion else { return }
        pulseIndex = index
        pulseStart = ProcessInfo.processInfo.systemUptime
        animate()
    }

    private func animate() {
        needsDisplay = true
        if animator != nil { return }
        lastFrame = ProcessInfo.processInfo.systemUptime
        if NSWorkspace.shared.accessibilityDisplayShouldReduceMotion {
            advance(immediate: true)
            return
        }
        let timer = Timer(timeInterval: 1.0 / 60, repeats: true) { [weak self] timer in
            guard let self else { timer.invalidate(); return }
            MainActor.assumeIsolated { self.advance(immediate: false) }
        }
        animator = timer
        RunLoop.main.add(timer, forMode: .common)
    }

    private func advance(immediate: Bool) {
        let now = ProcessInfo.processInfo.systemUptime
        let dt = now - lastFrame
        lastFrame = now
        var changing = false
        func tween(_ value: CGFloat, to goal: CGFloat, speed: CGFloat) -> CGFloat {
            if immediate || abs(goal - value) < 0.0005 { return goal }
            changing = true
            return value + (goal - value) * (1 - exp(-speed * dt))
        }
        dimAmount = tween(dimAmount, to: desktopDimmed ? 1 : 0, speed: 21)
        for i in slots.indices {
            lift[i] = tween(lift[i], to: i == focused ? 1 : 0, speed: 23)
            levels[i] = tween(levels[i], to: slots[i].fraction ?? 0, speed: 14)
        }
        if immediate || now - pulseStart >= pulseDuration { pulseIndex = nil }
        if !changing && pulseIndex == nil { animator?.invalidate(); animator = nil }
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.saveGState()
        let size = style.footprint(portrait)
        ctx.scaleBy(x: bounds.width / size.width, y: bounds.height / size.height)
        let rect = CGRect(origin: .zero, size: size)
        let radius = style.corner(portrait) - 1.5
        let shape = CGPath(roundedRect: rect.insetBy(dx: 0.5, dy: 0.5), cornerWidth: radius, cornerHeight: radius, transform: nil)
        ctx.saveGState()
        ctx.addPath(shape)
        ctx.clip()
        if portrait > 0 {
            ctx.setFillColor(NSColor.black.withAlphaComponent(0.16 * portrait).cgColor)
            ctx.fill(rect)
        }
        let highlight = NSColor(srgbRed: 1, green: 0.91, blue: 0.74, alpha: 1)
        let sheen = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(),
                               colors: [0.01, 0.015, 0.12].map { highlight.withAlphaComponent($0).cgColor } as CFArray,
                               locations: [0, 0.32, 0.86])!
        ctx.drawLinearGradient(sheen, start: .zero, end: CGPoint(x: 0, y: rect.height), options: .drawsAfterEndLocation)
        ctx.restoreGState()
        // The hairline follows the glass perimeter, with brighter reflections at the shoulders.
        ctx.saveGState()
        ctx.addPath(shape)
        ctx.setLineWidth(0.9)
        ctx.replacePathWithStrokedPath()
        ctx.clip()
        let rim = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(),
                             colors: [0.12, 0.10, 0.08, 0.41].map { NSColor.white.withAlphaComponent($0).cgColor } as CFArray,
                             locations: [0, 0.17, 0.72, 1])!
        ctx.drawLinearGradient(rim, start: .zero, end: CGPoint(x: 4, y: rect.height), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
        ctx.restoreGState()

        for idx in 0..<4 {
            ctx.saveGState()
            defer { ctx.restoreGState() }
            let hover = comparing ? 1 : max(lift[idx], selected == idx ? 1 : 0)
            let wide = style == .wide
            let placement = style.ring(idx, progress: portrait)
            let x = placement.x
            let center = CGPoint(x: x, y: placement.y - (3 - portrait) * hover)
            if hover > 0.01, portrait == 0, style != .compact, slots.indices.contains(idx) {
                let caption = slots[idx].caption as NSString
                let paragraph = NSMutableParagraphStyle()
                paragraph.alignment = .center
                paragraph.lineBreakMode = .byTruncatingTail
                let attrs: [NSAttributedString.Key: Any] = [
                    .font: NSFont.systemFont(ofSize: 10.5, weight: .medium),
                    .paragraphStyle: paragraph,
                    .foregroundColor: NSColor.white.withAlphaComponent(0.86 * hover)
                ]
                let half = style.hitRadius - 1
                caption.draw(in: CGRect(x: x - half, y: wide ? 105 : 135, width: 2 * half, height: 16), withAttributes: attrs)
            }
            if dragging == idx { ctx.setAlpha(0.38) }
            let fold = sin(.pi * portrait)
            let scale = style.ringScale * (1 + 0.065 * hover - 0.16 * fold)
            ctx.translateBy(x: x, y: center.y)
            ctx.scaleBy(x: scale, y: scale)
            ctx.translateBy(x: -x, y: -center.y)
            let circle = CGRect(x: x - 17.7, y: center.y - 17.7, width: 35.4, height: 35.4)
            if pulseIndex == idx {
                let t = min(1, (ProcessInfo.processInfo.systemUptime - pulseStart) / pulseDuration)
                let radius = 1.5 + (wide ? 7.5 : 4.5) * (1 - pow(1 - t, 3))
                ctx.setStrokeColor(NSColor.white.withAlphaComponent(0.48 * (1 - t) * (1 - t)).cgColor)
                ctx.setLineWidth(1.25 - 0.7 * t)
                ctx.strokeEllipse(in: circle.insetBy(dx: -radius, dy: -radius))
            }
            ctx.setLineWidth(style == .standard ? 3.75 : 3.9)
            ctx.setLineCap(.round)
            ctx.setStrokeColor(NSColor.white.withAlphaComponent(0.115 - 0.025 * dimAmount + 0.13 * hover).cgColor)
            ctx.strokeEllipse(in: circle)
            guard idx < slots.count, slots[idx].fraction != nil, let text = slots[idx].text else {
                if hover > 0.01 && !comparing {
                    ctx.setStrokeColor(NSColor.white.withAlphaComponent(0.86 * hover).cgColor)
                    ctx.setLineWidth(1.5)
                    ctx.move(to: CGPoint(x: x - 5, y: center.y))
                    ctx.addLine(to: CGPoint(x: x + 5, y: center.y))
                    ctx.move(to: CGPoint(x: x, y: center.y - 5))
                    ctx.addLine(to: CGPoint(x: x, y: center.y + 5))
                    ctx.strokePath()
                }
                continue
            }
            let fraction = levels[idx]
            let slot = slots[idx]
            ctx.saveGState()
            if slot.dim { ctx.setAlpha(0.5) }
            drawProgress(in: circle, fraction: fraction, hover: hover, ctx)
            if comparing, slot.period != nil {
                let timer = NSImage(systemSymbolName: "timer", accessibilityDescription: nil)?
                    .withSymbolConfiguration(.init(paletteColors: [.white]))
                timer?.draw(in: CGRect(x: x - 8, y: center.y - 8, width: 16, height: 16), from: .zero,
                            operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
            } else {
                let opacity: CGFloat = slot.dim ? 0.5 : (dragging == idx ? 0.38 : 1)
                drawIcon(slot.source, center, opacity: opacity * foregroundAlpha, ctx)
            }
            var size: CGFloat = style == .standard ? 10 : 10.5
            var attributes: [NSAttributedString.Key: Any] = [
                .foregroundColor: NSColor.white.withAlphaComponent(foregroundAlpha * (1 - EdgeSnap.smooth((fold - 0.2) / 0.54))),
                .font: NSFont.systemFont(ofSize: size, weight: .medium),
                .kern: -0.25
            ]
            let time = slot.reset == nil && fraction == 1 ? "已满" : ResetClock.compact(slot.reset)
            let value = (comparing && slot.period != nil ? time : text) as NSString
            while value.size(withAttributes: attributes).width > (portrait > 0.5 ? 54 : (wide ? 57 : 46)) && size > 7 {
                size -= 0.5
                attributes[.font] = NSFont.systemFont(ofSize: size, weight: .medium)
            }
            let extent = value.size(withAttributes: attributes)
            let offset: CGFloat = wide ? 31 - 2.5 * hover : 34.5
            let labelY = center.y + offset + (27 - offset) * portrait
            value.draw(at: NSPoint(x: center.x - extent.width / 2, y: labelY - extent.height / 2), withAttributes: attributes)
            ctx.restoreGState()
        }
        ctx.restoreGState()
    }

    private func drawProgress(in circle: CGRect, fraction: CGFloat, hover: CGFloat, _ ctx: CGContext) {
        guard fraction > 0 else { return }
        ctx.saveGState()
        defer { ctx.restoreGState() }
        let green = NSColor(srgbRed: 48/255, green: 209/255, blue: 88/255, alpha: 1)
        let accent = fraction > 0.2 ? green : (fraction > 0.1 ? NSColor.systemYellow : NSColor.systemRed)
        let center = CGPoint(x: circle.midX, y: circle.midY)
        if hover > 0.01 {
            let glow = accent.blended(withFraction: dimAmount, of: .white) ?? accent
            ctx.setShadow(offset: .zero, blur: 5, color: glow.withAlphaComponent(0.4 * hover).cgColor)
            // Composite the glow outside the clipped arc.
            ctx.beginTransparencyLayer(in: circle.insetBy(dx: -4, dy: -4), auxiliaryInfo: nil)
        }
        defer { if hover > 0.01 { ctx.endTransparencyLayer() } }
        if fraction >= 1 {
            ctx.addEllipse(in: circle)
        } else {
            ctx.addArc(center: center, radius: circle.width / 2, startAngle: -.pi/2,
                       endAngle: -.pi/2 + 2 * .pi * fraction, clockwise: false)
        }
        guard dimAmount > 0 else {
            ctx.setStrokeColor(accent.cgColor)
            ctx.strokePath()
            return
        }
        // A soft white reflection tapers towards the lower edge of the glass.
        let top = NSColor(srgbRed: 1, green: 0.995, blue: 0.955, alpha: 0.97)
        let bottom = NSColor(srgbRed: 1, green: 0.982, blue: 0.97, alpha: 0.90)
        let colors = [top, bottom].map { (accent.blended(withFraction: dimAmount, of: $0) ?? $0).cgColor }
        let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors as CFArray, locations: nil)!
        ctx.replacePathWithStrokedPath()
        ctx.clip()
        ctx.drawLinearGradient(gradient, start: CGPoint(x: center.x, y: circle.minY),
                               end: CGPoint(x: center.x, y: circle.maxY), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
    }

    private func drawIcon(_ source: Source, _ center: CGPoint, opacity: CGFloat, _ ctx: CGContext) {
        ctx.saveGState()
        defer { ctx.restoreGState() }
        ctx.translateBy(x: center.x, y: center.y)
        ctx.scaleBy(x: 0.95, y: 0.95)
        // Fade each symbol as a whole, including overlapping strokes and gateway nodes.
        ctx.setAlpha(opacity)
        ctx.beginTransparencyLayer(in: CGRect(x: -22, y: -22, width: 44, height: 44), auxiliaryInfo: nil)
        defer { ctx.endTransparencyLayer() }
        let white = NSColor.white
        ctx.setFillColor(white.cgColor)
        ctx.setStrokeColor(white.cgColor)
        switch source {
        case .gemini:
            ctx.move(to: CGPoint(x: 0, y: -9.4))
            for _ in 0..<4 {
                ctx.addCurve(to: CGPoint(x: 9.4, y: 0), control1: CGPoint(x: 1.25, y: -3.5),
                             control2: CGPoint(x: 3.5, y: -1.25))
                ctx.rotate(by: .pi / 2)
            }
            ctx.closePath()
            ctx.fillPath()
        case .partner, .claude:
            ctx.setLineCap(.round)
            ctx.setLineWidth(1.85)
            for i in 0..<12 {
                ctx.move(to: CGPoint(x: 0, y: 0))
                ctx.addLine(to: CGPoint(x: i.isMultiple(of: 3) ? 1.3 : 0.2, y: i.isMultiple(of: 2) ? -8.1 : -7.2))
                ctx.strokePath()
                ctx.rotate(by: .pi / 6)
            }
        case .codex:
            // The official artwork has a half-width mark centered in transparent clear space.
            Self.blossom?.draw(in: CGRect(x: -21.5, y: -21.5, width: 43, height: 43), from: .zero,
                               operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
        case .gateway:
            let nodes = [CGPoint(x: 0, y: -6), CGPoint(x: -6.2, y: 4.7), CGPoint(x: 6.2, y: 4.7)]
            ctx.setLineWidth(1.7)
            ctx.addLines(between: nodes)
            ctx.closePath()
            ctx.strokePath()
            for point in nodes {
                ctx.fillEllipse(in: CGRect(x: point.x - 2.8, y: point.y - 2.8, width: 5.6, height: 5.6))
            }
        case .deepseek, .openRouter:
            let symbol = source == .deepseek ? "water.waves" : "arrow.triangle.branch"
            let width: CGFloat = 17
            guard let icon = NSImage(systemSymbolName: symbol, accessibilityDescription: nil)?
                .withSymbolConfiguration(NSImage.SymbolConfiguration(paletteColors: [white])) else { return }
            let h = icon.size.height * width / icon.size.width
            let r = CGRect(x: -width / 2, y: -h / 2, width: width, height: h)
            icon.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
        }
    }
}
