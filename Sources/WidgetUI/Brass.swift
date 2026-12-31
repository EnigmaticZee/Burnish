import AppKit
import SwiftUI

/// Burnish's colour: the brass of a front-desk bell, matching the website's palette in light and
/// dark. It tints the widget; the app's own colours are in `Look`.
public extension Color {
    static let brass = Color(light: 0xC47A24, dark: 0xEAA64A)

    init(light: UInt32, dark: UInt32) {
        self.init(nsColor: NSColor(name: nil) { appearance in
            let hex = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? dark : light
            return NSColor(red: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
                           blue: CGFloat(hex & 0xFF) / 255, alpha: 1)
        })
    }
}
