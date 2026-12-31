import AppKit
import BurnishCore
import Store
import SwiftUI

enum SettingsTab: String, CaseIterable, Identifiable {
    case general, updates, sources, privacy

    static let storageKey = "settingsTab"

    var id: String { rawValue }

    var title: String {
        switch self {
        case .general: String(localized: "General")
        case .updates: String(localized: "Updates")
        case .sources: String(localized: "Sources")
        case .privacy: String(localized: "Privacy")
        }
    }

    /// Settings in this tab an organisation can enforce.
    var managedKeys: Set<ManagedSettings.Key> {
        switch self {
        case .general: [.checkFrequency, .notificationsEnabled]
        case .updates: [.autoUpdate, .autoUpdateWait, .homebrewHandling, .keepEarlierVersions]
        case .sources: [.scanUserApplications, .appStoreLookups, .communityOverrides]
        case .privacy: []
        }
    }
}

/// Settings, with a tab for each kind of choice: when Burnish checks, how it updates, where it
/// looks, and what leaves the Mac.
struct SettingsView: View {
    @AppStorage(SettingsTab.storageKey) private var tab: SettingsTab = .general

    var body: some View {
        SettingsPane(tab: tab)
            .toolbar {
                ToolbarItem(placement: .principal) {
                    PillTabs(tabs: SettingsTab.allCases, selection: $tab, title: \.title)
                }
                .withoutGlass()
            }
            .toolbarBackground(.hidden, for: .windowToolbar)
            .background(UnifiedToolbar())
    }
}

/// Settings that belong together, in one box with lines between them.
private struct SettingsGroup<Content: View>: View {
    var title: LocalizedStringKey?
    @ViewBuilder let content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let title {
                Text(title).font(Look.font(12, .semibold)).foregroundStyle(Look.quiet).padding(.leading, 16)
                    .accessibilityAddTraits(.isHeader)
            }
            VStack(alignment: .leading, spacing: 0) { content }
                .padding(.horizontal, 18)
                .padding(.vertical, 2)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(Look.neutral))
        }
    }
}

private struct SettingsRow<Control: View>: View {
    let title: LocalizedStringKey
    var detail: LocalizedStringKey?
    @ViewBuilder let control: Control

    var body: some View {
        HStack(spacing: 20) {
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(Look.font(14, .semibold))
                if let detail { Fine(detail) }
            }
            Spacer(minLength: 0)
            control.fixedSize()
        }
        .padding(.vertical, 12)
    }
}

private struct SettingsSwitch: View {
    let title: LocalizedStringKey
    var detail: LocalizedStringKey?
    @Binding var isOn: Bool

    var body: some View {
        SettingsRow(title: title, detail: detail) { Toggle(title, isOn: $isOn).toggleStyle(SwitchStyle()) }
    }
}

private struct Hairline: View {
    var body: some View { Rectangle().fill(Look.hair).frame(height: 1) }
}

struct SettingsPane: View {
    @Environment(AppModel.self) private var model
    let tab: SettingsTab

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            switch tab {
            case .general: general
            case .updates: updates
            case .sources: sources
            case .privacy: privacy
            }
            if !model.lockedSettings.isDisjoint(with: tab.managedKeys) {
                Label("Some of these are set by your organisation.", systemImage: "building.2")
                    .font(Look.font(12)).foregroundStyle(Look.quiet).padding(.leading, 16)
            }
        }
        .padding(.horizontal, 20)
        .padding(.top, 13)
        .padding(.bottom, 21)
        .frame(width: 558)
        .fixedSize()
        .font(Look.font(13))
        .foregroundStyle(Look.ink)
        .background(Look.window.ignoresSafeArea())
    }

    @ViewBuilder
    private var general: some View {
        @Bindable var model = model
        SettingsGroup {
            SettingsRow(title: "Check for updates") {
                PillPicker(title: "Check for updates", options: Array(CheckFrequency.allCases), selection: $model.settings.checkFrequency, label: \.label)
            }
            .disabled(locked(.checkFrequency))
            Hairline()
            SettingsSwitch(title: "Notify me when updates are found", detail: "At most one notification a day about your apps.", isOn: $model.settings.notificationsEnabled)
                .disabled(locked(.notificationsEnabled))
        }
        SettingsGroup {
            SettingsSwitch(title: "Open Burnish at login", isOn: $model.settings.launchAtLogin)
            if let problem = model.loginProblem { Fine(verbatim: problem).padding(.bottom, 12) }
            Hairline()
            SettingsSwitch(title: "Show Burnish in the Dock", detail: "While a window is open. Burnish stays in the menu bar either way.", isOn: $model.settings.showInDock)
            Hairline()
            SettingsSwitch(title: "Tell me about new versions of Burnish", detail: "Burnish checks once a day. You choose whether to install.", isOn: Bindable(SelfUpdater.shared).automaticallyChecks)
        }
        HStack(spacing: 11) {
            Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 43, height: 43).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text("Burnish \(Self.version)").fontWeight(.semibold)
                Fine("Made by Polite Owl, part of Observant Systems")
            }
            Spacer(minLength: 0)
            Button("What's New") { WhatsNew.open() }.buttonStyle(PillButton(height: 30))
            Button("Check for Updates…") { SelfUpdater.shared.checkForUpdates() }.buttonStyle(PillButton(height: 30))
        }
        .padding(.leading, 11)
        .padding(.trailing, 7)
    }

    @ViewBuilder
    private var updates: some View {
        @Bindable var model = model
        SettingsGroup(title: "Automatic updates") {
            SettingsSwitch(title: "Install app updates automatically",
                           detail: "Only apps that aren't open, never major upgrades, and with every check. Security updates skip the wait, and each app can choose for itself in its rules.",
                           isOn: $model.settings.autoUpdate)
                .disabled(locked(.autoUpdate))
            Hairline()
            SettingsRow(title: "Wait after a release") {
                PillPicker(title: "Wait after a release", options: Array(AutoUpdateWait.allCases), selection: $model.settings.autoUpdateWait, label: \.label)
            }
            .disabled(!model.settings.autoUpdate || locked(.autoUpdateWait))
        }
        SettingsGroup(title: "Homebrew") {
            SettingsRow(title: "Apps installed with Homebrew",
                        detail: "By default Burnish shows their status and leaves updating to `brew upgrade --cask`, so the two never fight.") {
                PillPicker(title: "Apps installed with Homebrew", options: Array(HomebrewHandling.allCases), selection: $model.settings.homebrewHandling, label: \.label)
            }
            .disabled(locked(.homebrewHandling))
        }
        SettingsGroup(title: "A way back") {
            SettingsSwitch(title: "Keep replaced versions for 30 days",
                           detail: "Each app's previous version waits in Burnish's own folder, so emptying the Trash doesn't take away Put Back. It uses disk space; after 30 days the copy goes to the Trash.",
                           isOn: $model.settings.keepEarlierVersions)
                .disabled(locked(.keepEarlierVersions))
        }
    }

    @ViewBuilder
    private var sources: some View {
        @Bindable var model = model
        SettingsGroup(title: "Apps") {
            SettingsSwitch(title: "Also check apps in ~/Applications", detail: "Burnish always checks /Applications.", isOn: $model.settings.scanUserApplications)
                .disabled(locked(.scanUserApplications))
        }
        SettingsGroup(title: "Where Burnish asks") {
            SettingsSwitch(title: "Look up App Store apps with Apple",
                           detail: "Sends the bundle IDs of your App Store apps to Apple's public lookup.", isOn: $model.settings.appStoreLookups)
                .disabled(locked(.appStoreLookups))
            Hairline()
            SettingsSwitch(title: "Use community fixes and feeds",
                           detail: "Downloads match corrections and update feeds from Burnish's GitHub repository once a day.", isOn: $model.settings.communityOverrides)
                .disabled(locked(.communityOverrides))
        }
    }

    @ViewBuilder
    private var privacy: some View {
        VStack(alignment: .leading, spacing: 8) {
            SettingsGroup(title: "What leaves this Mac") { PrivacyRequests(tint: Look.quiet).padding(.vertical, 13) }
            Fine("No account, no analytics, no crash reports. Logs stay on this Mac.").padding(.leading, 16)
        }
        SettingsGroup {
            SettingsRow(title: "App Management",
                        detail: model.needsAppManagement ? "macOS stopped Burnish replacing an app. Turn it on to install updates." : "macOS asks before one app replaces another. Finding updates works without it.") {
                Button("Open System Settings…", action: Permissions.openAppManagement)
            }
            Hairline()
            SettingsRow(title: "Burnish's data", detail: "Settings, results and history, in Application Support on this Mac.") {
                Button("Show in Finder") { NSWorkspace.shared.open(model.engine.store.directory) }
            }
            Hairline()
            SettingsRow(title: "Diagnostics",
                        detail: "A text file with your app list, the last check and Burnish's recent log lines, for bug reports. Nothing is sent anywhere; you choose where it goes.") {
                Button("Save Diagnostics…") { Task { await DiagnosticsSaver.save(model: model) } }
            }
        }
        .buttonStyle(PillButton(height: 30))
    }

    private func locked(_ key: ManagedSettings.Key) -> Bool { model.lockedSettings.contains(key) }

    private static let version = Bundle.main.shortVersion
}

/// What leaves this Mac, one line per request: the same list in Settings and on first run.
struct PrivacyRequests: View {
    var tint = Look.mark

    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            request("Homebrew's app list, once a day", "shippingbox")
            request("Apple's App Store lookup, with your App Store apps' bundle IDs", "bag")
            request("Each app's own update feed, its release notes, and the download itself", "arrow.down.circle")
            request("GitHub, for apps whose downloads live there, and for community fixes and feeds", "chevron.left.forwardslash.chevron.right")
            request("Burnish's own update feed, about once a day", "bell")
        }
        .font(Look.font(12))
    }

    private func request(_ text: LocalizedStringKey, _ symbol: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Mark(symbol: symbol).foregroundStyle(tint).frame(width: 18)
            Text(text).fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// First run: what Burnish scans and sends, the App Management permission, then the first scan.
struct OnboardingView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.dismissWindow) private var dismissWindow
    @State var step = 0

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            switch step {
            case 0: privacy
            case 1: permission
            default: firstScan
            }
            Spacer(minLength: 16)
            HStack(spacing: 8) {
                HStack(spacing: 5) {
                    ForEach(0..<3, id: \.self) { dot in
                        Capsule().fill(dot == step ? Look.ink : Look.ring).frame(width: dot == step ? 18 : 7, height: 7)
                    }
                }
                .accessibilityElement()
                .accessibilityLabel(Text("Step \(step + 1) of 3"))
                Spacer()
                buttons
            }
        }
        .padding(.horizontal, 33)
        .padding(.top, 13)
        .padding(.bottom, 26)
        .frame(width: 492, height: 508, alignment: .topLeading)
        .font(Look.font(14))
        .lineSpacing(3)
        .foregroundStyle(Look.ink)
        .background(Look.window.ignoresSafeArea())
    }

    @ViewBuilder
    private var buttons: some View {
        switch step {
        case 0:
            Button("Continue") { step = 1 }.keyboardShortcut(.defaultAction).buttonStyle(PillButton(kind: .main))
        case 1:
            Button("Open System Settings", action: Permissions.openAppManagement).buttonStyle(PillButton())
            Button("Continue") {
                step = 2
                Task { await model.check() }
            }
            .keyboardShortcut(.defaultAction).buttonStyle(PillButton(kind: .main))
        default:
            Button("Done") {
                model.markOnboardingDone()
                dismissWindow(id: "onboarding")
            }
            .keyboardShortcut(.defaultAction).buttonStyle(PillButton(kind: .main))
            .disabled(model.isChecking)
        }
    }

    private func title(_ text: LocalizedStringKey) -> some View {
        Text(text).font(Look.font(22, .bold)).tracking(-0.5).padding(.top, 15).padding(.bottom, 8)
            .fixedSize(horizontal: false, vertical: true).accessibilityAddTraits(.isHeader)
    }

    private func badge<Mark: View>(@ViewBuilder _ mark: () -> Mark) -> some View {
        mark().foregroundStyle(Look.mark).frame(width: 62, height: 62)
            .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Look.pill))
            .accessibilityHidden(true)
    }

    private var privacy: some View {
        VStack(alignment: .leading, spacing: 0) {
            Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 62, height: 62).accessibilityHidden(true)
            title("Burnish keeps your apps up to date")
            Text("It checks the apps in /Applications and ~/Applications against each app's own update feed, the App Store and Homebrew's public app list.")
                .fixedSize(horizontal: false, vertical: true)
            Text("No account, no analytics, nothing about your apps leaves this Mac except what it takes to ask for updates:")
                .fixedSize(horizontal: false, vertical: true)
                .padding(.vertical, 8)
            PrivacyRequests()
                .padding(15)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(Look.neutral))
        }
    }

    private var permission: some View {
        VStack(alignment: .leading, spacing: 0) {
            badge { Image(systemName: "lock").font(Look.font(24, .medium)) }
            title("Allow Burnish to update apps")
            Text("macOS asks before one app replaces another. To install updates, turn on Burnish in System Settings → Privacy & Security → App Management.")
                .fixedSize(horizontal: false, vertical: true)
            Text("Burnish can find updates without it. It never force-quits an app, always keeps the old version in the Trash, and only installs updates signed by the same developer as the copy you have.")
                .foregroundStyle(Look.quiet)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.top, 8)
        }
    }

    private var firstScan: some View {
        VStack(alignment: .leading, spacing: 0) {
            if model.isChecking {
                badge { Image(systemName: "magnifyingglass").font(Look.font(23, .medium)) }
                title("Checking your apps")
                ProgressView(value: Double(model.checkedCount), total: Double(max(model.totalCount, 1)))
                    .progressViewStyle(.amberBar)
                    .padding(.vertical, 10)
                Text("Checked \(model.checkedCount) of \(model.totalCount) apps").foregroundStyle(Look.quiet).monospacedDigit()
            } else {
                let outdated = model.outdated
                badge { BellMark(size: 34) }
                title("All set")
                Text(outdated.isEmpty ? "Everything's up to date." : "\(outdated.count) apps have updates.")
                Text("Burnish lives in the menu bar and checks once a day.").foregroundStyle(Look.quiet).padding(.top, 2)
                HStack(spacing: 7) {
                    ForEach(outdated.prefix(7)) { AppIconView(url: $0.app.url, size: 54) }
                }
                .padding(.leading, -4)
                .padding(.top, 18)
            }
        }
    }
}

/// Writes the diagnostics report where the person chooses.
@MainActor
enum DiagnosticsSaver {
    static func save(model: AppModel) async {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "Burnish Diagnostics.txt"
        panel.title = String(localized: "Save Diagnostics")
        panel.message = String(localized: "The file names the apps on this Mac. Attach it to a bug report if you like.")
        NSApp.activate(ignoringOtherApps: true)
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let text = await Diagnostics.report(engine: model.engine, appVersion: Bundle.main.shortVersion, build: Bundle.main.buildNumber)
        do {
            try text.write(to: url, atomically: true, encoding: .utf8)
        } catch {
            let alert = NSAlert()
            alert.messageText = String(localized: "Couldn't save the diagnostics file")
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
    }
}
