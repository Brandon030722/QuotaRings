import Foundation

enum CardLayout: String, CaseIterable {
    case standard, wide, compact

    var title: String {
        switch self {
        case .standard: return "标准 · 344 × 164"
        case .wide: return "加宽 · 428 × 128"
        case .compact: return "紧凑 · 214 × 102"
        }
    }

    var size: NSSize {
        switch self {
        case .standard: return NSSize(width: 344, height: 164)
        case .wide: return NSSize(width: 428, height: 128)
        case .compact: return NSSize(width: 214, height: 102)
        }
    }

    var centers: [CGFloat] {
        switch self {
        case .standard: return [51, 131.7, 212.3, 293]
        case .wide: return [61, 163, 265, 367]
        case .compact: return [31.5, 81.9, 132, 182.2]
        }
    }
    var radius: CGFloat { size.height * 0.164 }
    func corner(_ t: CGFloat) -> CGFloat {
        let resting = radius + (min(column.width * 0.245, 25) - radius) * t
        return resting + sin(.pi * t) * min(size.height, column.width) * 0.38
    }
    var ringY: CGFloat { self == .wide ? 51.5 : size.height * 0.405 }
    var ringScale: CGFloat { self == .standard ? 1.6 : (self == .wide ? 1.5 : 1) }
    var hitRadius: CGFloat { (centers[3] - centers[0]) / 6 }
}

enum SnapEdge: String, CaseIterable {
    case left, right, top, bottom
    var side: Bool { self == .left || self == .right }

    func gap(_ frame: CGRect, in area: CGRect) -> CGFloat {
        switch self {
        case .left: return frame.minX - area.minX
        case .right: return area.maxX - frame.maxX
        case .top: return area.maxY - frame.maxY
        case .bottom: return frame.minY - area.minY
        }
    }

    func shift(_ frame: CGRect, by amount: CGFloat) -> CGRect {
        switch self {
        case .left: return frame.offsetBy(dx: amount, dy: 0)
        case .right: return frame.offsetBy(dx: -amount, dy: 0)
        case .top: return frame.offsetBy(dx: 0, dy: -amount)
        case .bottom: return frame.offsetBy(dx: 0, dy: amount)
        }
    }
}

extension CardLayout {
    var column: CGSize {
        switch self {
        case .standard: return CGSize(width: 100, height: 404)
        case .wide: return CGSize(width: 110, height: 428)
        case .compact: return CGSize(width: 72, height: 282)
        }
    }

    func footprint(_ t: CGFloat) -> CGSize {
        CGSize(width: size.width + (column.width - size.width) * t,
               height: size.height + (column.height - size.height) * t)
    }

    // Local coordinates run down from the top of the material. Glyphs always stay upright.
    func ring(_ index: Int, progress t: CGFloat) -> CGPoint {
        let x = centers[index]
        let y = column.height / 4 * (CGFloat(index) + 0.5) - 7.5 * ringScale
        return CGPoint(x: x + (column.width / 2 - x) * t, y: ringY + (y - ringY) * t)
    }

    func hitBox(_ index: Int, vertical: Bool) -> CGRect {
        if vertical {
            let row = column.height / 4
            return CGRect(x: 0, y: CGFloat(index) * row, width: column.width, height: row)
        }
        return CGRect(x: centers[index] - hitRadius, y: 0, width: hitRadius * 2, height: size.height)
    }
}

enum EdgeSnap {
    static let margin: CGFloat = 10
    static let capture: CGFloat = 32
    static let release: CGFloat = 54
    static let reach: CGFloat = 66

    struct Pull {
        let frame: CGRect
        let candidate: SnapEdge?
        let edge: SnapEdge?
        let tension: CGFloat
    }

    // Measure the unsnapped rectangle. Measuring the attracted frame would trap the cursor.
    static func pull(_ raw: CGRect, in area: CGRect, latched: SnapEdge?, enabled: Bool) -> Pull {
        guard enabled else { return Pull(frame:raw, candidate:nil, edge:nil, tension:0) }
        let edge: SnapEdge
        if let latched, latched.gap(raw, in: area) <= release {
            edge = latched
        } else {
            edge = SnapEdge.allCases.min { $0.gap(raw, in: area) < $1.gap(raw, in: area) }!
        }
        let distance = edge.gap(raw, in: area)
        let locked = distance <= (latched == edge ? release : capture)
        let strength = smooth((reach - distance) / (reach - margin))
        let elastic = (distance - margin) * (1 - strength * (locked ? 0.86 : 0.66))
        let gap = max(2, margin + elastic)
        return Pull(frame:edge.shift(raw, by:gap-distance), candidate:locked ? edge : nil,
                    edge:strength > 0 ? edge : nil, tension:strength)
    }

    static func smooth(_ f: CGFloat) -> CGFloat {
        let t = min(1, max(0, f))
        return t * t * (3 - 2 * t)
    }

    static func place(center: CGPoint, size: CGSize, in area: CGRect, edge: SnapEdge?,
                      releasing: SnapEdge? = nil) -> CGRect {
        var frame = CGRect(x:center.x-size.width/2, y:center.y-size.height/2, width:size.width, height:size.height)
        if let edge { frame = edge.shift(frame, by:margin-edge.gap(frame, in:area)) }
        else if let releasing {
            // A column becomes much wider on release. Give the old edge room to avoid recapture.
            frame = releasing.shift(frame, by:max(0, capture + margin - releasing.gap(frame,in:area)))
        }
        return clamp(frame, in:area)
    }

    static func clamp(_ frame: CGRect, in area: CGRect) -> CGRect {
        var rect = frame
        rect.origin.x = max(area.minX, min(frame.minX.rounded(), area.maxX - frame.width))
        rect.origin.y = max(area.minY, min(frame.minY.rounded(), area.maxY - frame.height))
        return rect
    }

    static func interpolate(_ a: CGRect, _ b: CGRect, progress: CGFloat) -> CGRect {
        CGRect(x:a.minX + (b.minX - a.minX) * progress, y:a.minY + (b.minY - a.minY) * progress,
               width:a.width + (b.width - a.width) * progress, height:a.height + (b.height - a.height) * progress)
    }
}
