import AppKit

// One grayscale sweep per turn. From 12 o'clock the first few degrees darken
// quickly, then the rest of the arc approaches black without another seam.
func ink(_ turn: Double) -> Double {
    6 + 186 * pow(1 - turn, 1.15) * (0.62 + 0.38 * exp(-turn / 0.058))
}

enum Plate { case desktop, web, touch }

func render(_ size: Int, _ plate: Plate) throws -> Data {
    let image = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size,
        bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
        colorSpaceName: .deviceRGB, bitmapFormat: .alphaNonpremultiplied, bytesPerRow: 0, bitsPerPixel: 0)!
    let pixels = image.bitmapData!
    let half = Double(size) / 2
    let width = Double(size) * (plate == .desktop ? 422.0 / 512 : plate == .web ? 0.94 : 1)
    let corner = width * 0.24
    let flat = width / 2 - corner
    let radius = width * 0.29
    let stroke = max(width * 0.126, 2.15)
    // An optically wider join keeps the ramp legible in small favicon and taskbar sizes.
    let seam = max(0.014 * width, min(0.92, Double(size) * 0.035))
    let edge = max(0.7, width * 0.004)
    func coverage(_ distance: Double) -> Double { min(1, max(0, 0.5 - distance)) }

    for row in 0..<size {
        let y = Double(row) + 0.5 - half
        for col in 0..<size {
            let x = Double(col) + 0.5 - half
            let dx = max(abs(x) - flat, 0)
            let distance = hypot(dx, max(abs(y) - flat, 0)) - corner
            let face = plate == .touch ? 1 : coverage(distance)
            var level = 255.0
            if plate != .touch {
                level -= (size <= 48 ? 48 : 28) * coverage(-distance - edge)
            }
            var alpha = face
            if plate == .desktop && face < 1 {
                let outside = max(0, hypot(dx, max(abs(y - 0.014 * width) - flat, 0)) - corner)
                let shadow = (1 - face) * 0.24 * exp(-outside * 32 / width)
                alpha += shadow
                if alpha > 0 { level *= face / alpha }
            }
            let band = coverage(abs(hypot(x, y) - radius) - stroke / 2)
            if band > 0 {
                let angle = atan2(x, -y)
                let turn = angle / (2 * .pi) + (angle < 0 ? 1 : 0)
                let amount = band * (y < 0 ? coverage(seam - abs(x)) : 1)
                level += amount * (ink(turn) - level)
            }
            let p = pixels.advanced(by: row * image.bytesPerRow + col * 4)
            let gray = UInt8(level.rounded())
            p[0] = gray
            p[1] = gray
            p[2] = gray
            p[3] = UInt8((255 * alpha).rounded())
        }
    }
    return image.representation(using: .png, properties: [:])!
}

// PNG-backed ICO entries preserve transparency from 16 through 256 pixels.
func windowsIcon() throws -> Data {
    let sizes = [16, 24, 32, 48, 64, 128, 256]
    var header = Data([0, 0, 1, 0, UInt8(sizes.count), 0])
    var payload = Data()
    let start = 6 + 16 * sizes.count
    for size in sizes {
        let png = try render(size, .web)
        let n = UInt8(truncatingIfNeeded: size)
        header.append(contentsOf: [n, n, 0, 0, 1, 0, 32, 0])
        for value in [png.count, start + payload.count] {
            withUnsafeBytes(of: UInt32(value).littleEndian) { header.append(contentsOf: $0) }
        }
        payload.append(png)
    }
    return header + payload
}

let dir = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
for base in [16, 32, 128, 256, 512] {
    for multiple in 1...2 {
        let suffix = multiple == 2 ? "@2x" : ""
        let file = dir.appendingPathComponent("icon_\(base)x\(base)\(suffix).png")
        try render(base * multiple, .desktop).write(to: file)
    }
}

// Only an explicit export updates checked-in branding. Normal Mac builds stay local.
if CommandLine.arguments.dropFirst(2).elementsEqual(["--export"]) {
    let icon = try render(256, .web)
    try icon.write(to: URL(fileURLWithPath: "Website/assets/icon.png"))
    try icon.write(to: URL(fileURLWithPath: "docs/app-icon.png"))
    try render(32, .web).write(to: URL(fileURLWithPath: "Website/assets/ring-32.png"))
    try render(180, .touch).write(to: URL(fileURLWithPath: "Website/assets/ring-180.png"))
    try windowsIcon().write(to: URL(fileURLWithPath: "Windows/QuotaRings.ico"))
}
