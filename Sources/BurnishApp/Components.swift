import AppKit
import BurnishCore
import Installer
import SwiftUI
import UpdateSources

/// App icons from Finder, cached by path.
@MainActor
enum AppIcons {
    private static var cache: [String: NSImage] = [:]

    static func icon(for url: URL) -> NSImage {
        if let cached = cache[url.path] { return cached }
        let icon = NSWorkspace.shared.icon(forFile: url.path)
        icon.size = NSSize(width: 210, height: 210)
        cache[url.path] = icon
        return icon
    }

    static func forget(_ url: URL) { cache[url.path] = nil }
}

struct AppIconView: View {
    let url: URL
    var size: CGFloat = 23

    var body: some View {
        Image(nsImage: AppIcons.icon(for: url))
            .resizable()
            .interpolation(.high)
            .frame(width: size, height: size)
            .accessibilityHidden(true)
    }
}

/// "6.5.0 · May be paid": the quiet line under an app's name in a list.
struct RowLine: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult

    var body: some View {
        Text(verbatim: parts.joined(separator: " · "))
            .monospacedDigit()
            .foregroundStyle(Look.quiet)
            .lineLimit(1)
            .truncationMode(.tail)
            .help(parts.joined(separator: " · "))
    }

    private var parts: [String] {
        var parts: [String]
        switch result.status {
        case .outdated(let candidate):
            parts = [candidate.displayVersion]
            if candidate.isMajorUpgrade { parts.append(String(localized: "May be paid")) }
            if candidate.release.isCritical { parts.append(String(localized: "Security update")) }
        case .upToDate: parts = [result.app.version.display]
        case .needsConfirmation(let match): return [String(localized: "Is this Homebrew's \(match.token)?")]
        case .cantCheck(let reason): return [reason]
        case .ignored(.version(let version), _): return [String(localized: "Ignoring version \(version)")]
        case .ignored(.app, _): return [String(localized: "Ignored")]
        }
        if model.isAppleSilicon, result.app.isIntelOnly { parts.append(String(localized: "Intel")) }
        if result.app.isManagedByHomebrew, !result.status.isOutdated { parts.append(String(localized: "Installed by Homebrew")) }
        return parts
    }
}

/// What stands at the right of an update: its button or tick, its progress, or how it went.
struct UpdateControl: View {
    enum Place { case list, popover, details }
    @Environment(AppModel.self) private var model
    let result: AppCheckResult
    var place = Place.popover

    var body: some View {
        switch model.installStates[result.id] {
        case .running(let phase)?:
            VStack(alignment: .trailing, spacing: 4) {
                quiet(Text(verbatim: phase.label))
                ProgressView(value: phase.fraction).progressViewStyle(.amberBar).frame(width: 92)
            }
        case .done(let relaunched)?:
            HStack(spacing: 6) {
                Image(systemName: "checkmark.seal.fill").font(Look.font(13)).foregroundStyle(Look.mark)
                quiet(Text(relaunched ? "Done, relaunched" : "Done"))
            }
            .accessibilityElement(children: .combine)
        case .openedInstaller?:
            quiet(Text("Opened in Installer"))
        case .handedOver(let file)?:
            Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([file]) }
                .buttonStyle(PillButton(kind: place == .details ? .soft : .plain, height: height))
        case .refused(let refusal)?:
            Button("Download Page") {
                if let url = refusal.downloadPage ?? result.downloadPage { NSWorkspace.shared.open(url) }
            }
            .buttonStyle(PillButton(kind: place == .details ? .soft : .plain, height: height))
            .help(refusal.message)
        case .failed(let message)? where place != .details:
            quiet(Text(verbatim: message)).lineLimit(2).frame(maxWidth: 107, alignment: .trailing).help(message)
        case .failed?, nil:
            if model.isWaiting(result) { quiet(Text("Waiting")) } else { button }
        }
    }

    private var height: CGFloat { place == .details ? 36 : 30 }

    private func quiet(_ text: Text) -> some View {
        text.font(Look.font(11)).monospacedDigit().foregroundStyle(Look.quiet).lineLimit(1)
    }

    @ViewBuilder
    private var button: some View {
        let action = model.action(for: result)
        switch action {
        case .none:
            EmptyView()
        case .managedByHomebrew(let token):
            if place != .details {
                quiet(Text(verbatim: action.buttonTitle))
                    .help("Update with `brew upgrade --cask \(token)`, or turn on Homebrew updates in Settings.")
            }
        case .install where place == .list && isTickable, .brewUpgrade where place == .list && isTickable:
            Toggle(isOn: ticked) { Text("Include \(result.app.name)") }
                .toggleStyle(TickStyle())
                .disabled(model.batch != nil)
        default:
            Button(action.buttonTitle) { Task { await model.update(result) } }
                .buttonStyle(PillButton(kind: .soft, height: height))
                .disabled(action.needsNetwork && !model.isOnline)
                .help(helpText(action))
        }
    }

    private var isTickable: Bool { result.includedInUpdateAll(homebrew: model.settings.homebrewHandling) }

    private var ticked: Binding<Bool> {
        Binding(get: { !model.unticked.contains(result.id) },
                set: { on in if on { model.unticked.remove(result.id) } else { model.unticked.insert(result.id) } })
    }

    private func helpText(_ action: UpdateAction) -> String {
        switch action {
        case .install: String(localized: "Download, verify and install \(result.status.candidate?.displayVersion ?? "")")
        case .replaceUnsignedCopy: String(localized: "Your copy isn't signed by its developer. Burnish asks before replacing it.")
        case .openAppStore: String(localized: "Open in the App Store")
        case .openUpdater(let updater) where updater.path == result.app.url.path:
            String(localized: "Open \(updater.name) to install the update; it checks the update's signature itself")
        case .openUpdater(let updater): String(localized: "Open \(updater.name), which keeps this app up to date")
        case .openDownloadPage(_, let reason): reason
        case .brewUpgrade(let token): String(localized: "Run brew upgrade --cask \(token)")
        default: ""
        }
    }
}

/// A thin amber bar. With no fraction to show it stays a third full and breathes.
struct AmberBarStyle: ProgressViewStyle {
    var track = Look.chip

    func makeBody(configuration: Configuration) -> some View {
        Bar(fraction: configuration.fractionCompleted, track: track)
    }

    private struct Bar: View {
        let fraction: Double?
        let track: Color
        @State private var dimmed = false
        @Environment(\.accessibilityReduceMotion) private var reduceMotion

        var body: some View {
            GeometryReader { geometry in
                ZStack(alignment: .leading) {
                    Capsule().fill(track)
                    Capsule().fill(Look.amber)
                        .frame(width: max(6, geometry.size.width * (fraction ?? 0.35)))
                        .opacity(fraction == nil && dimmed ? 0.4 : 1)
                }
            }
            .frame(height: 5)
            .animation(fraction == nil && !reduceMotion ? .easeInOut(duration: 0.8).repeatForever(autoreverses: true) : .default, value: dimmed)
            .onAppear { dimmed = true }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(Text("Progress"))
            .accessibilityValue(Text(verbatim: fraction.map { "\(Int($0 * 100))%" } ?? ""))
        }
    }
}

extension ProgressViewStyle where Self == AmberBarStyle {
    static var amberBar: AmberBarStyle { AmberBarStyle() }
}

/// A system symbol, with Burnish's own bell in place of the system's.
struct Mark: View {
    let symbol: String

    var body: some View {
        if symbol == "bell" {
            // Sits on the text baseline like the symbols beside it.
            BellMark(size: 16).alignmentGuide(.firstTextBaseline) { $0[.bottom] - 4 }
        } else {
            Image(systemName: symbol)
        }
    }
}

/// The service bell from Burnish's icon, as a line drawing.
struct BellMark: View {
    var size: CGFloat = 23

    var body: some View {
        Canvas { context, canvas in
            let unit = canvas.width / 24
            func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x * unit, y: y * unit) }
            var path = Path()
            path.move(to: point(3, 18.5)); path.addLine(to: point(21, 18.5))
            path.move(to: point(5, 15.5))
            path.addArc(center: point(12, 15.5), radius: 7 * unit, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
            path.closeSubpath()
            path.move(to: point(12, 8.5)); path.addLine(to: point(12, 6))
            path.move(to: point(10, 6)); path.addLine(to: point(14, 6))
            context.stroke(path, with: .foreground, style: StrokeStyle(lineWidth: 1.6 * unit, lineCap: .round, lineJoin: .round))
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }
}

extension Date {
    /// "just now", "5 minutes ago", "1 day ago".
    var relativeDescription: String {
        let interval = Date().timeIntervalSince(self)
        if interval < 60 { return String(localized: "just now") }
        return formatted(.relative(presentation: .numeric))
    }
}

extension Bundle {
    /// `CFBundleShortVersionString`, or empty outside a built app.
    var shortVersion: String { object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "" }
    /// `CFBundleVersion`, or empty outside a built app.
    var buildNumber: String { object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "" }
}
