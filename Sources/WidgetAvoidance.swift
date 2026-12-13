import AppKit

/// Desktop widget windows include an invisible rim. Reserving another rim on our side
/// leaves the same gap as two consecutive native cells. Coordinates are AppKit points.
struct WidgetAvoidance {
    private static let rim: CGFloat = 8
    let frames: [CGRect]
    private let blocks: [CGRect]

    init(_ frames: [CGRect] = []) {
        self.frames = frames
        blocks = frames.map { $0.integral.insetBy(dx: -Self.rim, dy: -Self.rim) }
    }

    @MainActor static func read(_ snapshot: [[String: Any]]? = nil) -> WidgetAvoidance? {
        guard let top = NSScreen.screens.first?.frame.maxY,
              let windows = snapshot ?? (CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements],
                                                                     kCGNullWindowID) as? [[String: Any]]) else { return nil }
        let owners = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.notificationcenterui")
        return extract(windows, hosts: Set(owners.map(\.processIdentifier)), primaryTop: top, screens: NSScreen.screens.map(\.frame))
    }

    // Notification Center also owns banners and full-screen overlays. Only its desktop
    // windows qualify. Never use the active display as the Quartz coordinate origin.
    static func extract(_ windows: [[String: Any]], hosts: Set<pid_t>, primaryTop: CGFloat, screens: [CGRect]) -> WidgetAvoidance {
        let desktop = Int(CGWindowLevelForKey(.desktopIconWindow))
        return WidgetAvoidance(windows.compactMap { row in
            guard let layer = row[kCGWindowLayer as String] as? Int, (desktop...desktop+5).contains(layer),
                  let pid = row[kCGWindowOwnerPID as String] as? pid_t, hosts.contains(pid),
                  (row[kCGWindowAlpha as String] as? Double ?? 1) > 0,
                  (row[kCGWindowIsOnscreen as String] as? Bool ?? true),
                  let bounds = row[kCGWindowBounds as String] as? NSDictionary,
                  let raw = CGRect(dictionaryRepresentation: bounds), raw.width >= 64, raw.height >= 64,
                  !raw.isInfinite, !raw.isNull else { return nil }
            let frame = CGRect(x: raw.minX, y: primaryTop - raw.maxY, width: raw.width, height: raw.height)
            guard screens.contains(where: { $0.contains(CGPoint(x: frame.midX, y: frame.midY)) &&
                (frame.width < $0.width * 0.9 || frame.height < $0.height * 0.9) }) else { return nil }
            return frame
        })
    }

    func blocked(_ frame: CGRect) -> Bool {
        blocks.contains { !$0.intersection(frame).isEmpty }
    }

    /// If the nearest position is occupied, a closest free origin lies on a face of
    /// one obstacle or at two intersecting faces. Pinned cards slide on one axis only.
    func nearest(_ frame: CGRect, in area: CGRect, pinned: SnapEdge? = nil) -> CGRect? {
        guard frame.width <= area.width, frame.height <= area.height else { return nil }
        let goal = EdgeSnap.clamp(frame, in: area)
        guard blocked(goal) else { return goal }
        var xs = [goal.minX], ys = [goal.minY]
        for block in blocks where !block.intersection(area).isEmpty {
            if pinned?.side != true { xs += [floor(block.minX - goal.width), block.maxX] }
            if pinned?.side != false { ys += [floor(block.minY - goal.height), block.maxY] }
        }
        var best: CGRect?
        var distance = CGFloat.infinity
        for x in xs where x >= area.minX && x + goal.width <= area.maxX {
            for y in ys where y >= area.minY && y + goal.height <= area.maxY {
                let d = (goal.minX - x) * (goal.minX - x) + (goal.minY - y) * (goal.minY - y)
                guard d < distance else { continue }
                let rect = CGRect(origin: CGPoint(x: x, y: y), size: goal.size)
                if !blocked(rect) { best = rect; distance = d }
            }
        }
        return best
    }

    /// Sweep the full path, even if two consecutive mouse events straddle a widget.
    /// At first contact, stop the normal motion but allow the remaining tangential motion.
    func slide(from start: CGRect, toward target: CGRect) -> CGRect {
        guard !blocks.isEmpty, !blocked(start) else { return target }
        var frame = start
        var dx = target.minX - start.minX, dy = target.minY - start.minY
        for _ in 0..<2 {
            var first: CGFloat = 1
            var hitX: CGFloat?, hitY: CGFloat?
            for b in blocks {
                guard let x = Self.interval(frame.minX, frame.maxX, b.minX, b.maxX, dx),
                      let y = Self.interval(frame.minY, frame.maxY, b.minY, b.maxY, dy) else { continue }
                let entry = max(x.lowerBound, y.lowerBound)
                guard entry >= 0, entry < first, entry < min(x.upperBound, y.upperBound) else { continue }
                first = entry
                hitX = x.lowerBound >= y.lowerBound ? (dx > 0 ? b.minX - frame.width : b.maxX) : nil
                hitY = y.lowerBound >= x.lowerBound ? (dy > 0 ? b.minY - frame.height : b.maxY) : nil
            }
            frame = frame.offsetBy(dx: dx * first, dy: dy * first)
            if let hitX { frame.origin.x = hitX; dx = 0 } else { dx *= 1 - first }
            if let hitY { frame.origin.y = hitY; dy = 0 } else { dy *= 1 - first }
            if first == 1 || (dx == 0 && dy == 0) { break }
        }
        return frame
    }

    private static func interval(_ lo: CGFloat, _ hi: CGFloat, _ a: CGFloat, _ b: CGFloat,
                                 _ delta: CGFloat) -> ClosedRange<CGFloat>? {
        if delta == 0 { return lo < b && hi > a ? -CGFloat.infinity...CGFloat.infinity : nil }
        let enter = (a - hi) / delta, exit = (b - lo) / delta
        return min(enter, exit)...max(enter, exit)
    }

    // Gently line up adjacent glass edges. Do not attract a card at a distance.
    func aligned(_ frame: CGRect, in area: CGRect) -> CGRect {
        var best = frame, distance: CGFloat = 11
        func consider(_ offset: CGFloat, horizontal: Bool) {
            guard abs(offset) < distance else { return }
            let next = frame.offsetBy(dx: horizontal ? offset : 0, dy: horizontal ? 0 : offset)
            if area.contains(next) && !blocked(next) { best = next; distance = abs(offset) }
        }
        for block in blocks {
            let glass = block.insetBy(dx: 2 * Self.rim, dy: 2 * Self.rim)
            if min(abs(frame.maxY - block.minY), abs(frame.minY - block.maxY)) <= 10 {
                consider(glass.minX - frame.minX, horizontal: true)
                consider(glass.maxX - frame.maxX, horizontal: true)
            }
            if min(abs(frame.maxX - block.minX), abs(frame.minX - block.maxX)) <= 10 {
                consider(glass.minY - frame.minY, horizontal: false)
                consider(glass.maxY - frame.maxY, horizontal: false)
            }
        }
        return best
    }
}
