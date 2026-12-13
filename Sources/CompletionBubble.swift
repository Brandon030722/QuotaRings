import AppKit
import SwiftUI

// Coordinates are in screen points. Omit the pointer for a source not in the four current slots.
struct BubblePlacement {
    let rect: NSRect
    let pointer: CGFloat?
    let above: Bool
    let side: SnapEdge?

    init(host: NSRect, anchor: CGFloat?, screen: NSRect, avoiding inspector: NSRect?, width: CGFloat) {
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

    func path(in rect: CGRect) -> Path {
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
        let shape = BubbleShape(pointer: placement.pointer, above: placement.above, side: placement.side)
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
                                         height: placement.side == nil ? 55 : 64)
            .padding(placement.side == .left ? .leading : (placement.side == .right ? .trailing :
                       (placement.above ? .bottom : .top)), 7)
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
    private let locate: (Source) -> CGFloat?
    private let avoiding: () -> NSRect?
    private var pending: [TurnDone] = []
    private var current: TurnDone?
    private var timer: Timer?
    private var mode: BubbleMode {
        BubbleMode(rawValue: defaults.string(forKey: BubbleMode.defaultsKey) ?? "") ?? .title
    }
    var preview: (() -> TurnDone)?

    init(host: NSWindow, defaults: UserDefaults = .standard, locate: @escaping (Source) -> CGFloat?, avoiding: @escaping () -> NSRect?) {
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
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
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
        timer?.invalidate()
        timer = nil
        current = nil
        panel.orderOut(nil)
        panel.contentView = nil
    }

    private func next() {
        guard !pending.isEmpty, mode != .off, host?.isVisible == true else { clear(); return }
        let item = pending.removeFirst()
        current = item
        reposition()
        let motion = !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        panel.alphaValue = motion ? 0 : 1
        panel.orderFrontRegardless()
        if motion {
            NSAnimationContext.runAnimationGroup { context in
                context.duration = 0.16
                panel.animator().alphaValue = 1
            }
        }
        let timer = Timer(timeInterval: pending.isEmpty ? 4.2 : 3, repeats: false) { [weak self] _ in
            Task { @MainActor in
                guard let self, self.current?.key == item.key else { return }
                if !motion { self.next(); return }
                NSAnimationContext.runAnimationGroup { context in
                    context.duration = 0.22
                    self.panel.animator().alphaValue = 0
                } completionHandler: { [weak self] in
                    Task { @MainActor in
                        if self?.current?.key == item.key { self?.next() }
                    }
                }
            }
        }
        self.timer = timer
        RunLoop.main.add(timer, forMode: .common)
    }

    func reposition() {
        guard let item = current, let host, let area = host.screen?.visibleFrame else { return }
        let name = item.text(mode)
        let caption = item.name != nil && mode == .title ? item.displayModel : item.source.name
        let textWidth = (name as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 13, weight: .semibold)]).width
        let captionWidth = (caption as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 11)]).width
        let width = min(350, max(198, ceil(max(textWidth, captionWidth)) + 64))
        let pos = BubblePlacement(host: host.frame, anchor: locate(item.source), screen: area, avoiding: avoiding(), width: width)
        let content = NSHostingView(rootView: BubbleView(text: name, caption: caption, placement: pos))
        content.sizingOptions = []
        panel.setFrame(pos.rect, display: false)
        content.frame = NSRect(origin: .zero, size: pos.rect.size)
        panel.contentView = content
        panel.invalidateShadow()
    }
}
