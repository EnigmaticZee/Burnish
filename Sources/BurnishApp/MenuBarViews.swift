import AppKit
import BurnishCore
import SwiftUI

/// The menu bar item: an outline icon, the count beside it in the normal text colour (never red),
/// a gentle animation while checking, and a small dot when something needs the person.
struct MenuBarLabel: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        let count = model.outdated.count
        HStack(spacing: 3) {
            Image(nsImage: MenuBarIcon.image(checking: model.isChecking, frame: model.animationFrame, dot: model.needsAppManagement || SelfUpdater.shared.available != nil))
            if count > 0 { Text(count, format: .number).monospacedDigit() }
        }
        .accessibilityLabel(count > 0 ? "Burnish, \(count) updates" : "Burnish")
        .modifier(WindowOpenerBridge())
    }
}

enum MenuBarIcon {
    /// The app icon's service bell as a template image, so macOS tints it for light, dark and
    /// highlighted menu bars. While checking, the bell rings: its arcs build up frame by frame.
    @MainActor
    static func image(checking: Bool, frame: Int, dot: Bool) -> NSImage {
        let image = NSImage(size: NSSize(width: 18, height: 16), flipped: false) { rect in
            NSColor.black.set()
            // Base, dome and knob.
            NSBezierPath(roundedRect: NSRect(x: 2, y: 1.5, width: 14, height: 2), xRadius: 1, yRadius: 1).fill()
            let dome = NSBezierPath()
            dome.appendArc(withCenter: NSPoint(x: 9, y: 4.4), radius: 5.4, startAngle: 0, endAngle: 180)
            dome.close()
            dome.fill()
            NSBezierPath(rect: NSRect(x: 8.4, y: 9.4, width: 1.2, height: 1.6)).fill()
            NSBezierPath(ovalIn: NSRect(x: 7.1, y: 10.6, width: 3.8, height: 1.7)).fill()

            // Ringing: no arcs, then the inner pair, then both pairs.
            let rings = checking ? frame % 3 : 0
            for (index, radius) in [CGFloat(7.4), 9.2].enumerated() where index < rings {
                for (start, end) in [(CGFloat(32), CGFloat(58)), (122, 148)] {
                    let arc = NSBezierPath()
                    arc.appendArc(withCenter: NSPoint(x: 9, y: 5.6), radius: radius, startAngle: start, endAngle: end)
                    arc.lineWidth = 1.3
                    arc.lineCapStyle = .round
                    arc.stroke()
                }
            }

            // Something needs the person (App Management, or a new version of Burnish): a small dot at the bottom right.
            if dot {
                NSBezierPath(ovalIn: NSRect(x: rect.width - 5, y: 0, width: 5, height: 5)).fill()
            }
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "Burnish"
        return image
    }
}

/// The popover under the menu bar item.
struct PopoverView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openWindow) private var openWindow
    @Environment(\.openSettings) private var openSettings

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
            VStack(spacing: 7) { banners }.padding(.horizontal, 20).padding(.bottom, 7)
            content
            footer
        }
        .frame(width: 328)
        .font(Look.font(13))
        .foregroundStyle(Look.ink)
        .background(PopoverShape())
    }

    private var header: some View {
        HStack(alignment: .center, spacing: 7) {
            VStack(alignment: .leading, spacing: 3) {
                Text(verbatim: title).font(Look.font(20, .bold)).tracking(-0.4).lineLimit(1).minimumScaleFactor(0.7)
                    .accessibilityAddTraits(.isHeader)
                Text(verbatim: model.checkedLine).font(Look.font(12)).foregroundStyle(Look.quiet).monospacedDigit()
            }
            Spacer(minLength: 8)
            Button { Task { await model.check() } } label: { Label("Check Now", systemImage: "arrow.clockwise") }
                .disabled(model.isChecking)
                .help("Check Now")
            Menu {
                Button("Settings…") {
                    openSettings()
                    WindowFront.bringSettings()
                }
                Button("What's New in Burnish") { WhatsNew.open() }
                Button("Check for Burnish Updates…") { SelfUpdater.shared.checkForUpdates() }
                Divider()
                Button("Quit Burnish") { NSApp.terminate(nil) }
            } label: {
                Label("More", systemImage: "ellipsis")
            }
            .menuStyle(.button)
            .menuIndicator(.hidden)
            .fixedSize()
        }
        .buttonStyle(RoundButton())
        .padding(.horizontal, 20)
        .padding(.top, 18)
        .padding(.bottom, 11)
    }

    private var title: String {
        if model.isChecking && model.results.isEmpty { return String(localized: "Checking…") }
        let count = model.outdated.count
        return count == 0 ? String(localized: "Up to date") : String(localized: "\(count) updates")
    }

    @ViewBuilder
    private var banners: some View {
        if let version = model.justUpdatedTo {
            Banner(text: String(localized: "Burnish is now version \(version)."), symbol: "bell", action: (String(localized: "What's New"), {
                WhatsNew.open()
                model.justUpdatedTo = nil
            }))
        }
        BurnishUpdateBanner(version: SelfUpdater.shared.available)
        OfflineBanner()
        AppManagementBanner()
        AppStoreBanner()
        if model.isChecking, model.totalCount > 0 {
            ProgressView(value: Double(model.checkedCount), total: Double(max(model.totalCount, 1)))
                .progressViewStyle(.amberBar)
        }
    }

    @ViewBuilder
    private var content: some View {
        let outdated = model.outdated.sorted { $0.app.name.localizedCaseInsensitiveCompare($1.app.name) == .orderedAscending }
        if outdated.isEmpty {
            VStack(spacing: 10) {
                BellMark(size: 46).foregroundStyle(Look.mark)
                Text(model.isChecking ? "Looking for updates" : "Everything's up to date").foregroundStyle(Look.quiet)
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 23)
        } else {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(model.sections(outdated)) { section in
                        UpdateGroupHeader(group: section.group, count: section.results.count)
                            .padding(.horizontal, 11)
                        ForEach(section.results) { PopoverRow(result: $0) }
                    }
                }
            }
            // As tall as the list up to a limit, then it scrolls. A scroll view left to size
            // itself in a popover collapses to nothing once the list is long.
            .scrollIndicators(.never)
            .frame(maxHeight: 361)
            .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var footer: some View {
        HStack(spacing: 8) {
            Button {
                NSApp.activate(ignoringOtherApps: true)
                openWindow(id: "main")
            } label: {
                Text("Open Burnish").frame(maxWidth: .infinity)
            }
            .buttonStyle(PillButton(kind: .quiet, height: 41))
            Button { Task { await model.updateAll() } } label: { Text("Update All").frame(maxWidth: .infinity) }
                .buttonStyle(PillButton(kind: .main, height: 41))
                .disabled(!model.canUpdateAll)
                .help(UpdateAllHelp.text)
        }
        .padding(.horizontal, 20)
        .padding(.top, 11)
        .padding(.bottom, 18)
    }
}

/// The pop-up's own colour, with round corners. macOS rounds only the background it draws itself, so
/// a plain fill on top of it would show square corners; this rounds the window's whole content.
private struct PopoverShape: NSViewRepresentable {
    final class Backdrop: NSView {
        static let radius: CGFloat = 18

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            guard let window, window is NSPanel, let frame = window.contentView?.superview ?? window.contentView else { return }
            window.isOpaque = false
            window.backgroundColor = .clear
            frame.wantsLayer = true
            frame.layer?.cornerRadius = Self.radius
            frame.layer?.cornerCurve = .continuous
            frame.layer?.masksToBounds = true
            window.invalidateShadow()
        }

        override var wantsUpdateLayer: Bool { true }
        override func updateLayer() { layer?.backgroundColor = NSColor(Look.window).cgColor }
    }

    func makeNSView(context: Context) -> Backdrop {
        let view = Backdrop()
        view.wantsLayer = true
        return view
    }

    func updateNSView(_ view: Backdrop, context: Context) {}
}

struct PopoverRow: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openWindow) private var openWindow
    let result: AppCheckResult

    var body: some View {
        HStack(spacing: 8) {
            // Clicking a row (not its button) opens that app's details.
            Button {
                NSApp.activate(ignoringOtherApps: true)
                model.reveal(result)
                openWindow(id: "main")
            } label: {
                HStack(spacing: 11) {
                    AppIconView(url: result.app.url, size: 41)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(verbatim: result.app.name).font(Look.font(13, .semibold)).lineLimit(1)
                        RowLine(result: result).font(Look.font(11))
                    }
                    Spacer(minLength: 0)
                }
                .frame(height: 51)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            UpdateControl(result: result).layoutPriority(1)
        }
        .padding(.leading, 17)
        .padding(.trailing, 20)
        .contextMenu { RowActions(result: result) }
    }
}

/// Something worth knowing, above a list, with an underlined way to deal with it.
struct Banner: View {
    let text: String
    let symbol: String
    var action: (String, () -> Void)?

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Mark(symbol: symbol).font(Look.font(13)).foregroundStyle(Look.mark).frame(width: 16)
            VStack(alignment: .leading, spacing: 3) {
                Text(verbatim: text).font(Look.font(12)).fixedSize(horizontal: false, vertical: true)
                if let action { Button(action.0, action: action.1).buttonStyle(TextLink()) }
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 13)
        .padding(.vertical, 10)
        .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(Look.pill))
    }
}

/// Every notice the main window can show, above its list.
struct Notices: View {
    @Environment(AppModel.self) private var model
    let items: [AppCheckResult]

    var body: some View {
        BurnishUpdateBanner(version: SelfUpdater.shared.available)
        OfflineBanner()
        AppManagementBanner()
        AppStoreBanner()
        // Only over a list that has such an app in it, so it doesn't follow you around.
        if model.intelOnlyCount > 0, items.contains(where: \.app.isIntelOnly) {
            Banner(text: String(localized: "\(model.intelOnlyCount) apps only run on Intel chips, through Rosetta, which Apple is retiring for most apps after macOS 27."),
                   symbol: "cpu")
        }
    }
}

/// A new version of Burnish itself, until it's installed or skipped.
struct BurnishUpdateBanner: View {
    let version: String?

    var body: some View {
        if let version {
            Banner(text: String(localized: "Burnish \(version) is available."), symbol: "bell",
                   action: (String(localized: "See What's New and Update…"), { SelfUpdater.shared.checkForUpdates() }))
        }
    }
}

/// "You're offline", or which day's data Burnish is using, in the popover and the main window alike.
struct OfflineBanner: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        if let offline = model.offlineBanner { Banner(text: offline, symbol: "wifi.slash") }
    }
}

/// An install failed for want of App Management; the button opens that pane of System Settings.
struct AppManagementBanner: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        if model.needsAppManagement {
            Banner(text: String(localized: "Burnish needs App Management to replace apps."), symbol: "lock",
                   action: (String(localized: "Open Settings"), Permissions.openAppManagement))
        }
    }
}

/// Several App Store updates waiting: one trip to the App Store's Updates page instead of one per app.
struct AppStoreBanner: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        let count = model.appStoreUpdates.count
        if count >= 2 {
            Banner(text: String(localized: "\(count) updates are waiting in the App Store."), symbol: "bag",
                   action: (String(localized: "Open App Store"), model.openAppStoreUpdates))
        }
    }
}

enum UpdateAllHelp {
    static let text = String(localized: "Installs everything Burnish can update itself, except major upgrades that may be paid, then opens the App Store and developers' own updaters for the rest")
}

enum Permissions {
    /// System Settings → Privacy & Security → App Management.
    static func openAppManagement() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_AppBundles") {
            NSWorkspace.shared.open(url)
        }
    }
}
