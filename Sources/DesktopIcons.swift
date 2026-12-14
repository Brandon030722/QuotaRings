import AppKit

// Only Finder desktop-item positions. Names remain opaque object specifiers in memory.
// Never compile an item name as AppleScript or send a file operation.
enum FinderIcons {
    typealias AE = NSAppleEventDescriptor
    static func code(_ key: String) -> UInt32 { key.utf8.reduce(0) { ($0 << 8) | UInt32($1) } }
    static func spec(_ want: String, _ form: String, _ value: AE, _ parent: AE) -> AE {
        let object = AE.record()
        object.setDescriptor(AE(typeCode: code(want)), forKeyword: code("want"))
        object.setDescriptor(AE(enumCode: code(form)), forKeyword: code("form"))
        object.setDescriptor(value, forKeyword: code("seld"))
        object.setDescriptor(parent, forKeyword: code("from"))
        return object.coerce(toDescriptorType: code("obj "))!
    }
    static func property(_ key: String, of parent: AE = .null()) -> AE {
        spec("prop", "prop", AE(typeCode: code(key)), parent)
    }
    static func send(_ target: AE, value: AE? = nil) throws -> AE {
        let event = AE(eventClass: code("core"), eventID: code(value == nil ? "getd" : "setd"),
                       targetDescriptor: AE(bundleIdentifier: "com.apple.finder"), returnID: -1, transactionID: 0)
        event.setParam(target, forKeyword: code("----"))
        if let value { event.setParam(value, forKeyword: code("data")) }
        let reply = try event.sendEvent(options: [.waitForReply], timeout: 1)
        if let error = reply.paramDescriptor(forKeyword: code("errn")), error.int32Value != 0 {
            throw NSError(domain:"Finder", code:Int(error.int32Value))
        }
        return reply.paramDescriptor(forKeyword: code("----")) ?? .null()
    }
    enum Failure: Error { case sorted, unavailable }
    static func position(_ value: AE?, top: CGFloat) -> CGPoint? {
        guard let value, value.descriptorType == code("QDpt"), value.data.count == 4 else { return nil }
        return value.data.withUnsafeBytes { bytes in
            CGPoint(x: CGFloat(bytes.loadUnaligned(fromByteOffset: 2, as: Int16.self)),
                    y: top - CGFloat(bytes.loadUnaligned(as: Int16.self)))
        }
    }
    static func item(_ name: String) -> AE {
        property("dpos", of: spec("cobj", "name", AE(string: name), property("desk")))
    }

    static func read(top: CGFloat) throws -> IconLayout {
        let desk = property("desk")
        let view = property("icop", of: property("cwnd", of: desk))
        guard try send(property("iarr", of: view)).enumCodeValue == code("narr") else { throw Failure.sorted }
        let size = CGFloat(try send(property("lvis", of: view)).int32Value)
        let right = try send(property("lpos", of: view)).enumCodeValue == code("lrgt")
        guard (16...256).contains(size) else { throw Failure.unavailable }
        let all = AE(descriptorType: code("abso"), data: withUnsafeBytes(of:code("all ")) { Data($0) })!
        let items = spec("cobj", "indx", all, desk)
        let names = try send(property("pnam", of: items))
        let coords = try send(property("dpos", of: items))
        guard names.numberOfItems == coords.numberOfItems else { throw Failure.unavailable }
        var points = [String: CGPoint]()
        for i in 0..<names.numberOfItems {
            guard let name = names.atIndex(i + 1)?.stringValue, !name.isEmpty,
                  let p = position(coords.atIndex(i + 1), top: top), points[name] == nil else {
                throw Failure.unavailable
            }
            if p != CGPoint(x: -1, y: top + 1) { points[name] = p }
        }
        return IconLayout(points: points, size: size, right: right)
    }

    static func move(_ name: String, from: CGPoint, to: CGPoint, top: CGFloat) throws -> Bool {
        guard let y = Int16(exactly: top - to.y), let x = Int16(exactly: to.x) else { return false }
        let ref = item(name)
        // Do not overwrite a manual move or a replacement that appeared after our snapshot.
        guard position(try send(ref), top: top) == from else { return false }
        let data = [y,x].withUnsafeBytes { Data($0) }
        guard let point = AE(descriptorType: code("QDpt"), data: data) else { return false }
        _ = try send(ref, value: point)
        return true
    }
}

struct IconLayout {
    let points: [String: CGPoint]
    let size: CGFloat
    let right: Bool
    var step: CGSize {
        CGSize(width: right ? size + 155 : max(96, size + 32), height: size + (right ? 18 : 48))
    }
    func box(_ point: CGPoint) -> CGRect {
        CGRect(x: point.x - (right ? size / 2 + 6 : step.width / 2) + 3,
               y: point.y + size / 2 + 6 - step.height + 3, width: step.width - 6, height: step.height - 6)
    }

    // Each icon keeps its own origin, including loose arrangements and secondary displays.
    // Reserve untouched icons and return lanes before allocating any alternate slots.
    func destinations(home: [String: CGPoint], obstacles: [CGRect], areas: [CGRect], reserved: [CGRect] = []) -> [String: CGPoint] {
        let origins = home.mapValues(box)
        var taken = Array(origins.values) + reserved
        var result = home
        for key in home.keys.sorted() {
            guard let p = home[key], let original = origins[key], let pressure = obstacles.first(where: { $0.intersects(original) }),
                  let area = areas.first(where: { $0.contains(p) }) else { continue }
            var best: CGPoint?
            // At similar distances, push out from the card's centre. This lets
            // neighbouring icons fan out rather than all sliding to one side.
            let vx = original.midX - pressure.midX, vy = original.midY - pressure.midY
            let magnitude = max(1, hypot(vx, vy))
            var cost = CGFloat.infinity
            for radius in 1...12 {
                if CGFloat(radius) * min(step.width, step.height) > cost { break }
                for x in -radius...radius {
                    for y in -radius...radius where max(abs(x),abs(y)) == radius {
                        let dx = CGFloat(x) * step.width, dy = CGFloat(y) * step.height
                        let travel = hypot(dx,dy)
                        let outward = (dx * vx + dy * vy) / (travel * magnitude)
                        let d = travel + min(step.width, step.height) * 0.20 * (1 - outward)
                        guard d < cost else { continue }
                        let b = original.offsetBy(dx: dx, dy: dy)
                        guard area.contains(b), !obstacles.contains(where: { $0.intersects(b) }),
                              !taken.contains(where: { $0.intersects(b) }) else { continue }
                        cost = d
                        best = CGPoint(x: p.x + dx, y: p.y + dy)
                    }
                }
            }
            if let best {
                result[key] = best
                taken.append(box(best))
            }
        }
        return result
    }
}

// All Finder round trips run on a private serial queue. Only one movement frame may
// be outstanding. Faster mouse events replace the pending target instead of queuing.
final class IconMotion: @unchecked Sendable {
    struct Scene {
        var top: CGFloat
        var areas: [CGRect]
        var obstacles: [CGRect]
        var animated: Bool
        var reserved: [CGRect] = []
    }
    private var owned: [String: (home: CGPoint, last: CGPoint)] = [:]
    private var priorTop: CGFloat?
    private var manual = Set<String>()

    func step(_ scene: Scene, only names: Set<String>? = nil) throws -> Bool {
        if priorTop != scene.top { owned.removeAll(); manual.removeAll() }
        priorTop = scene.top
        if scene.obstacles.isEmpty && owned.isEmpty { return false }
        let live = try FinderIcons.read(top: scene.top)
        for (key, record) in owned where live.points[key] != record.last { manual.insert(key) }
        owned = owned.filter { live.points[$0.key] == $0.value.last }
        manual = manual.filter { key in
            guard let point = live.points[key] else { return false }
            return scene.obstacles.contains { $0.intersects(live.box(point)) }
        }
        var home = live.points
        for (key, saved) in owned { home[key] = saved.home }
        let goals = live.destinations(home: home, obstacles: scene.obstacles, areas: scene.areas, reserved: scene.reserved)
        var moving = false
        for (key, current) in live.points {
            guard !manual.contains(key), names?.contains(key) ?? true, let goal = goals[key], goal != current, let start = home[key] else { continue }
            // Never restore over an icon the user has since placed in the vacant spot.
            if goal == start && live.points.contains(where: { other, p in
                other != key && home[other] == p && abs(p.x - goal.x) < live.size && abs(p.y - goal.y) < live.size
            }) { continue }
            let next = scene.animated && hypot(goal.x - current.x, goal.y - current.y) > 3
                ? CGPoint(x: (current.x * 0.58 + goal.x * 0.42).rounded(), y: (current.y * 0.58 + goal.y * 0.42).rounded()) : goal
            if try FinderIcons.move(key, from: current, to: next, top: scene.top) {
                owned[key] = next == start ? nil : (start, next)
                moving = moving || next != goal
            }
        }
        return moving
    }
}

@MainActor final class DesktopIcons {
    private let queue = DispatchQueue(label: "local.quota-rings.finder", qos: .userInitiated)
    private let motion = IconMotion()
    private var latest: IconMotion.Scene?
    private var busy = false
    private var generation = 0
    var enabled = false
    var unavailable: ((Bool) -> Void)?

    func update(_ obstacles: [CGRect], reserved: [CGRect], animate: Bool) {
        guard enabled, let top = NSScreen.screens.first?.frame.maxY else { return }
        latest = IconMotion.Scene(top: top, areas: NSScreen.screens.map(\.visibleFrame),
                                  obstacles: obstacles, animated: animate, reserved: reserved)
        if !busy { advance() }
    }

    private func advance() {
        guard let scene = latest else { busy = false; return }
        busy = true
        latest = nil
        let ticket = generation
        queue.async { [motion, weak self] in
            let result = Result { try motion.step(scene) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.012) {
                guard let self, ticket == self.generation else { return }
                switch result {
                case .success(let more):
                    if more && self.latest == nil { self.latest = scene }
                case .failure(let error):
                    self.latest = nil
                    if self.enabled {
                        self.enabled = false
                        self.restore()
                        self.unavailable?(error as? FinderIcons.Failure == .sorted)
                    }
                }
                self.advance()
            }
        }
    }

    func restore() {
        generation += 1
        busy = false
        latest = nil
        guard let top = NSScreen.screens.first?.frame.maxY else { return }
        let scene = IconMotion.Scene(top: top, areas: NSScreen.screens.map(\.visibleFrame), obstacles: [], animated: false)
        queue.sync { _ = try? motion.step(scene) }
    }
}
