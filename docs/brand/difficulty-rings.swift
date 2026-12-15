// Draws the difficulty rings for the daily email (PRD 15): the same drawing as the site's
// DifficultyBadge.razor, a stump's rings in the level's colour, as pictures, because mail apps
// don't all show the SVG the site draws them with. The bark ring, then one more for each step up;
// the radii and the stroke are DifficultyBadge's, on its 20-unit square, drawn three times over so
// they stay sharp on a phone's screen. Transparent around the rings, so they sit on any paper.
//
// Usage, from the repo root:
//   swift -sdk /Library/Developer/CommandLineTools/SDKs/MacOSX15.5.sdk docs/brand/difficulty-rings.swift \
//       OneADay/wwwroot/img
// (The -sdk is needed only while the newest SDK is ahead of the installed Swift.)
import AppKit

let args = CommandLine.arguments
guard args.count == 2 else {
    fatalError("usage: difficulty-rings.swift <out-folder>")
}

func colour(_ hex: Int) -> NSColor {
    NSColor(srgbRed: CGFloat((hex >> 16) & 255) / 255, green: CGFloat((hex >> 8) & 255) / 255,
            blue: CGFloat(hex & 255) / 255, alpha: 1)
}

// DifficultyBadge.Rings and the app.css colours: --green-deep, --amber, --red, --plum.
let levels: [(name: String, rings: [CGFloat], colour: NSColor)] = [
    ("easy", [9], colour(0x256B49)),
    ("medium", [9, 5.5], colour(0x9A6700)),
    ("hard", [9, 6, 3], colour(0xB03A2E)),
    ("diabolical", [9, 6.8, 4.6, 2.4], colour(0x5B2A86)),
]
let scale: CGFloat = 3, units: CGFloat = 20, stroke: CGFloat = 1.6, core: CGFloat = 1.3
let side = Int(units * scale)

for level in levels {
    let rep = NSBitmapImageRep(
        bitmapDataPlanes: nil, pixelsWide: side, pixelsHigh: side, bitsPerSample: 8,
        samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
        bytesPerRow: 0, bitsPerPixel: 0)!
    rep.size = NSSize(width: side, height: side)

    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    NSColor.clear.setFill()
    NSRect(x: 0, y: 0, width: side, height: side).fill()

    let centre = units / 2 * scale
    level.colour.setStroke()
    level.colour.setFill()
    for r in level.rings {
        let ring = NSBezierPath(ovalIn: NSRect(
            x: centre - r * scale, y: centre - r * scale, width: 2 * r * scale, height: 2 * r * scale))
        ring.lineWidth = stroke * scale
        ring.stroke()
    }
    NSBezierPath(ovalIn: NSRect(
        x: centre - core * scale, y: centre - core * scale, width: 2 * core * scale, height: 2 * core * scale)).fill()

    NSGraphicsContext.restoreGraphicsState()
    let out = URL(fileURLWithPath: args[1]).appendingPathComponent("rings-\(level.name).png")
    try rep.representation(using: .png, properties: [:])!.write(to: out)
    print("wrote \(out.path), \(side) × \(side)")
}
