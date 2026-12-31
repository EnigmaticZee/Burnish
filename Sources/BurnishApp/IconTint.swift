import AppKit
import SwiftUI

/// The faint colour behind an app's details, taken from its own icon: the strongest hue in the
/// icon, at a lightness and strength that never change, so text reads the same on every app.
@MainActor
enum IconTint {
    private static var cache: [String: Double?] = [:]

    static func box(for url: URL) -> Color {
        let hue = hue(for: url)
        let light = srgb(lightness: 0.985, chroma: hue == nil ? 0 : 0.010, hue: hue ?? 0)
        let dark = srgb(lightness: 0.240, chroma: hue == nil ? 0 : 0.016, hue: hue ?? 0)
        return Color(nsColor: NSColor(name: nil) { appearance in
            let c = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? dark : light
            return NSColor(srgbRed: c.r, green: c.g, blue: c.b, alpha: 1)
        })
    }

    static func forget(_ url: URL) { cache[url.path] = nil }

    /// The icon's main hue in degrees, or nil for a grey icon.
    private static func hue(for url: URL) -> Double? {
        if let cached = cache[url.path] { return cached }
        let found = hue(of: AppIcons.icon(for: url))
        cache[url.path] = .some(found)
        return found
    }

    /// Colourful, reasonably bright pixels vote for a 10° slice; the best run of seven slices wins.
    static func hue(of icon: NSImage) -> Double? {
        let side = 64
        var pixels = [UInt8](repeating: 0, count: side * side * 4)
        let drawn = pixels.withUnsafeMutableBytes { buffer -> Bool in
            guard let context = CGContext(data: buffer.baseAddress, width: side, height: side, bitsPerComponent: 8, bytesPerRow: side * 4,
                                          space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
            else { return false }
            NSGraphicsContext.saveGraphicsState()
            defer { NSGraphicsContext.restoreGraphicsState() }
            NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
            NSGraphicsContext.current?.imageInterpolation = .high
            icon.draw(in: NSRect(x: 0, y: 0, width: side, height: side))
            return true
        }
        guard drawn else { return nil }

        var weight = [Double](repeating: 0, count: 36), x = weight, y = weight
        for i in stride(from: 0, to: pixels.count, by: 4) {
            let alpha = Double(pixels[i + 3])
            guard alpha >= 128 else { continue }
            let c = oklch(Double(pixels[i]) / alpha, Double(pixels[i + 1]) / alpha, Double(pixels[i + 2]) / alpha)
            guard c.chroma >= 0.06 else { continue }
            let w = c.chroma * pow(c.lightness, 3) * max(0, min(1, (c.lightness - 0.35) / 0.2))
            let slice = Int(c.hue / 10) % 36
            weight[slice] += w
            x[slice] += w * cos(c.hue * .pi / 180)
            y[slice] += w * sin(c.hue * .pi / 180)
        }
        func run(_ middle: Int) -> [Int] { (-3...3).map { (middle + $0 + 36) % 36 } }
        func total(_ values: [Double], _ slices: [Int]) -> Double { slices.reduce(0) { $0 + values[$1] } }
        guard let best = (0..<36).map(run).max(by: { total(weight, $0) < total(weight, $1) }), total(weight, best) >= 1 else { return nil }
        let degrees = atan2(total(y, best), total(x, best)) * 180 / .pi
        return degrees < 0 ? degrees + 360 : degrees
    }

    // OKLCH, so equal numbers look equally light and equally strong whatever the hue.

    private static func oklch(_ r: Double, _ g: Double, _ b: Double) -> (lightness: Double, chroma: Double, hue: Double) {
        func linear(_ c: Double) -> Double { c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
        let (r, g, b) = (linear(min(1, r)), linear(min(1, g)), linear(min(1, b)))
        let l = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        let m = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        let s = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        let lightness = 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s
        let a = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s
        let bb = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s
        let hue = atan2(bb, a) * 180 / .pi
        return (lightness, hypot(a, bb), hue < 0 ? hue + 360 : hue)
    }

    private static func srgb(lightness: Double, chroma: Double, hue: Double) -> (r: CGFloat, g: CGFloat, b: CGFloat) {
        let a = chroma * cos(hue * .pi / 180), b = chroma * sin(hue * .pi / 180)
        let l = pow(lightness + 0.3963377774 * a + 0.2158037573 * b, 3)
        let m = pow(lightness - 0.1055613458 * a - 0.0638541728 * b, 3)
        let s = pow(lightness - 0.0894841775 * a - 1.291485548 * b, 3)
        func gamma(_ c: Double) -> CGFloat { CGFloat(max(0, min(1, c <= 0.0031308 ? 12.92 * c : 1.055 * pow(max(c, 0), 1 / 2.4) - 0.055))) }
        return (gamma(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
                gamma(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
                gamma(-0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s))
    }
}
