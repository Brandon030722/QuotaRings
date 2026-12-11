import AppKit

// Build a Finder icon from the same four battery rings as the panel.
let dir = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
for base in [16, 32, 128, 256, 512] {
    for multiplier in 1...2 {
        let size = base * multiplier
        let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8,
                                      samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
                                      bytesPerRow: 0, bitsPerPixel: 0)!
        let graphics = NSGraphicsContext(bitmapImageRep: bitmap)!
        NSGraphicsContext.current = graphics
        let context = graphics.cgContext
        context.scaleBy(x: CGFloat(size) / 512, y: CGFloat(size) / 512)
        let box = NSRect(x: 45, y: 45, width: 422, height: 422)
        let plate = NSBezierPath(roundedRect: box, xRadius: 102, yRadius: 102)
        context.saveGState()
        context.setShadow(offset: CGSize(width: 0, height: -9), blur: 14, color: NSColor.black.withAlphaComponent(0.32).cgColor)
        NSColor.darkGray.setFill()
        plate.fill()
        context.restoreGState()
        let gradient = NSGradient(starting: NSColor(srgbRed: 0.12, green: 0.15, blue: 0.17, alpha: 1),
                                  ending: NSColor(srgbRed: 0.44, green: 0.48, blue: 0.5, alpha: 1))!
        gradient.draw(in: plate, angle: 70)
        NSColor.white.withAlphaComponent(0.38).setStroke()
        plate.lineWidth = 3
        plate.stroke()
        for index in 0..<4 {
            let center = CGPoint(x: 173 + 166 * (index % 2), y: 339 - 166 * (index / 2))
            context.setLineCap(.round)
            context.setLineWidth(24)
            context.setStrokeColor(NSColor.white.withAlphaComponent(0.2).cgColor)
            context.strokeEllipse(in: CGRect(x: center.x - 59, y: center.y - 59, width: 118, height: 118))
            context.setStrokeColor(NSColor(srgbRed: 0.26, green: 0.94, blue: 0.53, alpha: 1).cgColor)
            let amount: CGFloat = [1.0, 0.74, 0.49, 0.26][index]
            context.addArc(center: center, radius: 59, startAngle: .pi / 2, endAngle: .pi / 2 - .pi * 2 * amount, clockwise: true)
            context.strokePath()
        }
        graphics.flushGraphics()
        let suffix = multiplier == 2 ? "@2x" : ""
        let output = dir.appendingPathComponent("icon_\(base)x\(base)\(suffix).png")
        try bitmap.representation(using: .png, properties: [:])!.write(to: output)
    }
}
