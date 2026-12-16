import AppKit
import SwiftUI

// Quartz lists windows front to back, with its origin on the primary display.
// Consider only window geometry, never titles or pixels.
enum BubbleVisibility {
    case attached, left, quiet

    static func route(point: CGPoint?, primaryTop: CGFloat, displays: [CGRect],
                      windows: [[String: Any]], host: Int, bubble: Int) -> Self {
        var reachedHost = false
        var obscured = point == nil
        for row in windows {
            guard let id = row[kCGWindowNumber as String] as? Int else { continue }
            if id == host { reachedHost = true; continue }
            // Display-sized transparent system surfaces can report alpha 1.
            guard id != bubble, let level = row[kCGWindowLayer as String] as? Int,
                  (0...Int(CGWindowLevelForKey(.floatingWindow))).contains(level),
                  (row[kCGWindowAlpha as String] as? Double ?? 1) > 0.05,
                  (row[kCGWindowIsOnscreen as String] as? Bool ?? true),
                  let bounds = row[kCGWindowBounds as String] as? NSDictionary,
                  let raw = CGRect(dictionaryRepresentation: bounds) else { continue }
            let rect = CGRect(x: raw.minX, y: primaryTop - raw.maxY, width: raw.width, height: raw.height)
            // Compare with the entire screen, not the work area of a maximized app.
            if displays.contains(where: { rect.contains($0.insetBy(dx: 2, dy: 2)) }) { return .quiet }
            if !reachedHost, let point, rect.contains(point) { obscured = true }
        }
        return reachedHost && !obscured ? .attached : .left
    }
}

// Placement uses AppKit screen coordinates. A left-edge notification has no tail.
struct BubblePlacement {
    let rect: NSRect
    let pointer: CGFloat?
    let above: Bool
    let side: SnapEdge?
    let detached: Bool

    init(leftOf screen: NSRect, width: CGFloat) {
        detached = true
        side = nil
        pointer = nil
        above = true
        rect = CGRect(x: screen.minX + 14, y: (screen.midY - 28).rounded(),
                      width: min(width, max(1, screen.width - 28)), height: 56)
    }

    init(host: NSRect, anchor: CGFloat?, screen: NSRect, avoiding inspector: NSRect?, width: CGFloat) {
        detached = false
        let bounds = screen.insetBy(dx: 6, dy: 6)
        if host.height > host.width {
            let left = host.midX < bounds.midX
            let target = host.maxY - (anchor ?? host.height / 2)
            var frame = CGRect(x: left ? host.maxX + 3 : host.minX - width - 10,
                               y: min(max(bounds.minY, target - 32), bounds.maxY - 64).rounded(),
                               width: width + 7, height: 64)
            var offset = false
            if let inspector, frame.intersects(inspector) {
                let x = left ? inspector.maxX + 4 : inspector.minX - frame.width - 4
                if x >= bounds.minX && x + frame.width <= bounds.maxX { frame.origin.x = x }
                else {
                    let y = inspector.maxY + 4 + frame.height <= bounds.maxY
                        ? inspector.maxY + 4 : inspector.minY - frame.height - 4
                    frame.origin.y = min(max(bounds.minY, y), bounds.maxY - frame.height)
                    offset = true
                }
            }
            frame.origin.x = max(bounds.minX, min(frame.minX, bounds.maxX - frame.width))
            rect = frame
            pointer = offset ? nil : anchor.map { _ in max(24, min(40, frame.maxY - target)) }
            above = true
            side = left ? .left : .right
            return
        }
        side = nil
        let center = host.minX + (anchor ?? host.width / 2)
        let height: CGFloat = 62
        let x = min(max(bounds.minX, center - width / 2), bounds.maxX - width).rounded()
        let top = NSRect(x: x, y: host.maxY + 3, width: width, height: height)
        let bottom = NSRect(x: x, y: host.minY - height - 3, width: width, height: height)
        let fitsTop = top.maxY <= bounds.maxY
        let fitsBottom = bottom.minY >= bounds.minY
        above = !fitsBottom || (fitsTop && inspector?.intersects(top) != true) ||
            (inspector?.intersects(bottom) == true && fitsTop)
        var frame = above ? top : bottom
        if let inspector, frame.intersects(inspector) {
            // A pinned inspector can occupy the only free side on a short screen.
            frame.origin.y = above ? inspector.maxY + 4 : inspector.minY - height - 4
        }
        frame.origin.y = min(max(frame.origin.y, bounds.minY), bounds.maxY - height)
        rect = frame
        pointer = anchor.map { _ in max(25, min(center - x, width - 25)) }
    }
}

struct BubbleShape: Shape {
    let pointer: CGFloat?
    let above: Bool
    var side: SnapEdge? = nil
    var detached = false

    func path(in rect: CGRect) -> Path {
        if detached { return RoundedRectangle(cornerRadius: 18, style: .continuous).path(in: rect.insetBy(dx: 0.5, dy: 0.5)) }
        // Trace the tip as part of the outside edge. Closing a second shape would
        // stroke both its base and the body underneath it.
        let left: CGFloat = 0.5, top: CGFloat = 0.5
        let right = (side == nil ? rect.width : rect.height) - 0.5
        let bottom = (side == nil ? rect.height : rect.width) - 7.5
        let radius: CGFloat = 17
        func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            if let side { return CGPoint(x: side == .left ? rect.maxX - y : rect.minX + y, y: rect.minY + x) }
            return CGPoint(x: rect.minX + x, y: above ? rect.minY + y : rect.maxY - y)
        }
        var path = Path()
        path.move(to: point(left + radius, top))
        path.addArc(tangent1End: point(right, top), tangent2End: point(right, bottom), radius: radius)
        path.addArc(tangent1End: point(right, bottom), tangent2End: point(left, bottom), radius: radius)
        if let x = pointer {
            let wing = min(10, x - left - radius, right - radius - x)
            let tip = bottom + 7
            path.addLine(to: point(x + wing, bottom))
            path.addCurve(to: point(x, tip), control1: point(x + wing * 0.53, bottom),
                          control2: point(x + 1.7, tip))
            path.addCurve(to: point(x - wing, bottom), control1: point(x - 1.7, tip),
                          control2: point(x - wing * 0.53, bottom))
        }
        path.addArc(tangent1End: point(left, bottom), tangent2End: point(left, top), radius: radius)
        path.addArc(tangent1End: point(left, top), tangent2End: point(right, top), radius: radius)
        path.closeSubpath()
        return path
    }
}

private struct BubbleView: View {
    let text: String
    let caption: String
    let placement: BubblePlacement

    var body: some View {
        let shape = BubbleShape(pointer: placement.pointer, above: placement.above, side: placement.side, detached: placement.detached)
        HStack(spacing: 10) {
            Image(systemName: "checkmark.circle.fill").font(.system(size: 23, weight: .medium))
                .symbolRenderingMode(.palette).foregroundStyle(Color(white: 0.11), Color(red: 0.42, green: 0.94, blue: 0.63))
            VStack(alignment: .leading, spacing: 3) {
                Text(text).font(.system(size: 13, weight: .semibold)).foregroundStyle(.white)
                    .lineLimit(1).minimumScaleFactor(0.82).truncationMode(.middle)
                Text(caption).font(.system(size: 11)).foregroundStyle(.white.opacity(0.72)).lineLimit(1).truncationMode(.middle)
            }
            Spacer(minLength: 0)
        }.padding(.horizontal, 13).frame(width: placement.rect.width - (placement.side == nil ? 0 : 7),
                                         height: placement.detached ? 56 : (placement.side == nil ? 55 : 64))
            .padding(placement.side == .left ? .leading : (placement.side == .right ? .trailing :
                       (placement.above ? .bottom : .top)), placement.detached ? 0 : 7)
            .background(.ultraThinMaterial, in: shape)
            .background(Color(white: 0.055).opacity(0.95), in: shape)
            .overlay(shape.stroke(.white.opacity(0.22), lineWidth: 0.75))
            .environment(\.colorScheme, .dark)
    }
}

@MainActor
final class CompletionBubble: NSObject {
    private let panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    private weak var host: NSWindow?
    private let defaults: UserDefaults
    private let locate: (Source) -> CGPoint?
    private let avoiding: () -> NSRect?
    private var pending: [TurnDone] = []
    private var current: TurnDone?
    private var timer: Timer?
    private var visibilityTimer: Timer?
    private var detachedScreen: NSScreen?
    private var hiding = false
    private var mode: BubbleMode {
        BubbleMode(rawValue: defaults.string(forKey: BubbleMode.defaultsKey) ?? "") ?? .title
    }
    var preview: (() -> TurnDone)?

    init(host: NSWindow, defaults: UserDefaults = .standard, locate: @escaping (Source) -> CGPoint?, avoiding: @escaping () -> NSRect?) {
        self.host = host
        self.defaults = defaults
        self.locate = locate
        self.avoiding = avoiding
        super.init()
        panel.title = "Quota Rings · 任务完成"
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.animationBehavior = .none
        panel.sharingType = .none
    }

    func menu() -> NSMenu {
        let list = NSMenu(title: "任务完成气泡")
        list.autoenablesItems = false
        for value in BubbleMode.allCases {
            let item = list.addItem(withTitle: value.label, action: #selector(selectMode(_:)), keyEquivalent: "")
            item.target = self
            item.state = mode == value ? .on : .off
            item.representedObject = value.rawValue
        }
        list.addItem(.separator())
        let sample = list.addItem(withTitle: "预览气泡", action: #selector(sample), keyEquivalent: "")
        sample.target = self
        sample.isEnabled = mode != .off && host?.isVisible == true
        return list
    }

    @objc private func selectMode(_ sender: NSMenuItem) {
        guard let key = sender.representedObject as? String, let value = BubbleMode(rawValue: key) else { return }
        clear()
        defaults.set(value.rawValue, forKey: BubbleMode.defaultsKey)
    }
    @objc private func sample() { if let event = preview?() { enqueue(event) } }

    func enqueue(_ event: TurnDone) {
        guard mode != .off, host?.isVisible == true else { return }
        pending.append(event)
        if pending.count > 20 { pending.removeFirst() }
        if current == nil { next() }
    }

    func clear() {
        pending.removeAll()
        stopTimers()
        detachedScreen = nil
        current = nil
        panel.orderOut(nil)
        panel.contentView = nil
    }

    private func stopTimers() {
        timer?.invalidate()
        timer = nil
        visibilityTimer?.invalidate()
        visibilityTimer = nil
    }

    private func next() {
        stopTimers()
        guard !pending.isEmpty, mode != .off, host?.isVisible == true else { clear(); return }
        current = pending.removeFirst()
        detachedScreen = nil
        hiding = false
        refreshVisibility(starting: true)
    }

    // Recheck only during a live notification, including a switch into full screen.
    private func refreshVisibility(starting: Bool) {
        guard let item = current, let host, host.isVisible, !hiding,
              !NSApp.currentSystemPresentationOptions.contains(.fullScreen),
              let top = NSScreen.screens.first?.frame.maxY,
              let active = detachedScreen ?? NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) })
                ?? NSScreen.main ?? host.screen,
              let windows = CGWindowListCopyWindowInfo(.optionOnScreenOnly, kCGNullWindowID) as? [[String: Any]]
        else { clear(); return }
        var point: CGPoint?
        if host.isOnActiveSpace, !host.isMiniaturized, host.occlusionState.contains(.visible),
           let center = locate(item.source) {
            let hit = CGPoint(x: host.frame.minX + center.x, y: host.frame.maxY - center.y)
            if host.screen?.frame.contains(hit) == true { point = hit }
        }
        let route = BubbleVisibility.route(point: point, primaryTop: top,
            displays: [host.screen?.frame, active.frame].compactMap { $0 }, windows: windows,
            host: host.windowNumber, bubble: panel.windowNumber)
        guard route != .quiet else { clear(); return }
        // Once detached, stay on the same display until this task expires.
        if !starting && (route == .attached || detachedScreen != nil) { return }
        if route == .left { detachedScreen = active }
        stopTimers()
        let detached = detachedScreen != nil
        // A detached panel is a short-lived overlay. The normal bubble shares
        // the card’s layer and never raises the desktop card to the foreground.
        panel.level = detached ? .floating : host.level
        panel.collectionBehavior = detached
            ? [.canJoinAllSpaces, .ignoresCycle]
            : host.collectionBehavior.subtracting(.fullScreenAuxiliary)
        layout(item, host: host)
        let motion = !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        panel.alphaValue = motion ? 0 : 1
        panel.orderFrontRegardless()
        if motion { animate(entering: true) }

        let watch = Timer(timeInterval: 0.25, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshVisibility(starting: false) }
        }
        visibilityTimer = watch
        RunLoop.main.add(watch, forMode: .common)
        let timer = Timer(timeInterval: detached || !pending.isEmpty ? 3 : 4.2, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.current?.key == item.key else { return }
                self.stopTimers()
                self.hiding = true
                if motion { self.animate(entering: false) }
                else { self.next() }
            }
        }
        self.timer = timer
        RunLoop.main.add(timer, forMode: .common)
    }

    private func animate(entering: Bool) {
        let key = current?.key
        let duration = entering ? (detachedScreen == nil ? 0.16 : 0.26) : 0.22
        if detachedScreen != nil, let view = panel.contentView {
            // Animate inside the panel, never off the edge onto the next monitor.
            view.wantsLayer = true
            let slide = CABasicAnimation(keyPath: "transform.translation.x")
            slide.fromValue = entering ? -view.frame.width : 0
            slide.toValue = entering ? 0 : -view.frame.width
            slide.duration = duration
            slide.timingFunction = CAMediaTimingFunction(name: entering ? .easeOut : .easeIn)
            slide.fillMode = .forwards
            slide.isRemovedOnCompletion = false
            view.layer?.add(slide, forKey: "edge")
        }
        NSAnimationContext.runAnimationGroup { context in
            context.duration = duration
            panel.animator().alphaValue = entering ? 1 : 0
        } completionHandler: { [weak self] in
            guard !entering else { return }
            Task { @MainActor in
                if let self, self.hiding, self.current?.key == key { self.next() }
            }
        }
    }

    func reposition() {
        guard let item = current, let host, !hiding else { return }
        if let screen = detachedScreen {
            if NSScreen.screens.contains(screen), screen.visibleFrame.contains(panel.frame) { return }
            detachedScreen = NSScreen.main ?? host.screen
        } else {
            panel.level = host.level
            panel.collectionBehavior = host.collectionBehavior.subtracting(.fullScreenAuxiliary)
        }
        layout(item, host: host)
    }

    private func layout(_ item: TurnDone, host: NSWindow) {
        guard let area = (detachedScreen ?? host.screen)?.visibleFrame else { return }
        let name = item.text(mode)
        let caption = item.name != nil && mode == .title ? item.displayModel : item.source.name
        let textWidth = (name as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 13, weight: .semibold)]).width
        let captionWidth = (caption as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 11)]).width
        let width = min(350, max(198, ceil(max(textWidth, captionWidth)) + 64))
        let anchor = locate(item.source).map { host.frame.height > host.frame.width ? $0.y : $0.x }
        let pos = detachedScreen == nil
            ? BubblePlacement(host: host.frame, anchor: anchor, screen: area, avoiding: avoiding(), width: width)
            : BubblePlacement(leftOf: area, width: width)
        let content = NSHostingView(rootView: BubbleView(text: name, caption: caption, placement: pos))
        content.sizingOptions = []
        panel.setFrame(pos.rect, display: false)
        content.frame = NSRect(origin: .zero, size: pos.rect.size)
        panel.contentView = content
        panel.invalidateShadow()
    }
}
