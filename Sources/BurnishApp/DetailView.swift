import AppKit
import BurnishCore
import CaskIndex
import Installer
import Store
import SwiftUI
import UpdateSources
import Versions

enum DetailTab: String, CaseIterable, Identifiable {
    case overview, hallmarks, details, history
    var id: String { rawValue }

    var title: String {
        switch self {
        case .overview: String(localized: "Overview")
        case .hallmarks: String(localized: "Hallmarks")
        case .details: String(localized: "Details")
        case .history: String(localized: "History")
        }
    }
}

/// Everything about one app, on a box tinted by its icon: what's waiting first, and the marks,
/// the facts and the history a tab away. The actions stay at the bottom of every tab.
struct DetailView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openSettings) private var openSettings
    let result: AppCheckResult
    @State var tab = DetailTab.overview
    /// Each sheet holds the app it was opened for: the list can change underneath it, and the
    /// answer must never land on the app that took its place.
    @State private var picking: AppCheckResult?
    @State private var addingFeed: AppCheckResult?
    @State private var puttingBack: Earlier?
    /// Whether the app is open, asked once per app rather than on every render.
    @State private var isRunning = false

    var body: some View {
        // Asked once per render: it looks on disk for the earlier copy.
        let restorable = model.restorableVersion(result)
        let marks = result.hallmarks(homebrew: model.settings.homebrewHandling).inOrder
        let tabs = tabs(marks: marks)
        let shown = tabs.contains(tab) ? tab : .overview
        VStack(alignment: .leading, spacing: 0) {
            tabBar(tabs, shown: shown)
            if shown == .overview { bigHeader } else { smallHeader }
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    switch shown {
                    case .overview: overview(restorable: restorable)
                    case .hallmarks: HallmarksTab(marks: marks)
                    case .details: details
                    case .history: HistoryTab(result: result, restorable: restorable) { puttingBack = restorable.map { Earlier(result: result, version: $0) } }
                    }
                }
                .padding(.bottom, 13)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .scrollBounceBehavior(.basedOnSize)
            .id([result.id, shown.rawValue])
            if shown == .overview, !marks.isEmpty, model.installStates[result.id]?.stopped != true {
                TopHallmarks(marks: marks) { tab = .hallmarks }.padding(.top, 10)
            }
            actions(restorable: restorable).padding(.top, 16)
        }
        .padding(.top, 18)
        .padding(.leading, 33)
        .padding(.trailing, 26)
        .padding(.bottom, 21)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background(alignment: .topTrailing) {
            if shown == .overview { AppIconView(url: result.app.url, size: 124).padding(.top, 15).padding(.trailing, 20) }
        }
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(IconTint.box(for: result.app.url)))
        .sheet(item: $puttingBack) { PutBackSheet(result: $0.result, version: $0.version) }
        .sheet(item: $picking) { app in
            CaskPicker(result: app) { token in
                picking = nil
                if let token { Task { await model.confirmMatch(app, token: token) } }
            }
        }
        .sheet(item: $addingFeed) { AddFeedSheet(result: $0) }
        .onAppear { openFeedPromptIfAsked() }
        .onChange(of: model.feedPromptID) { _, _ in openFeedPromptIfAsked() }
        .onChange(of: result.id) { _, _ in openFeedPromptIfAsked() }
        .task(id: result.id) { isRunning = model.isRunning(result) }
    }

    private func openFeedPromptIfAsked() {
        guard model.feedPromptID == result.id else { return }
        model.feedPromptID = nil
        addingFeed = result
    }

    /// An app and the version that can come back.
    private struct Earlier: Identifiable {
        let result: AppCheckResult
        let version: String
        var id: String { result.id }
    }

    /// A tab shows only when it has something to say.
    private func tabs(marks: [Hallmark]) -> [DetailTab] {
        DetailTab.allCases.filter {
            switch $0 {
            case .overview, .details: true
            case .hallmarks: !marks.isEmpty
            case .history: result.status.isOutdated || !model.history.events(for: result.app.bundleID).isEmpty
            }
        }
    }

    private func tabBar(_ tabs: [DetailTab], shown: DetailTab) -> some View {
        HStack(spacing: 2) {
            ForEach(tabs) { item in
                Button { tab = item } label: {
                    Text(verbatim: item.title)
                        .font(Look.font(13, .semibold))
                        .foregroundStyle(item == shown ? Look.ink : Look.quiet)
                        .fixedSize()
                        .padding(.horizontal, 10)
                        .frame(height: 30)
                        .background { if item == shown { Capsule().fill(Look.chip) } }
                        .contentShape(Capsule())
                        .contentShape(.focusEffect, Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(item == shown ? .isSelected : [])
            }
        }
        .padding(.leading, -10)
    }

    // MARK: Headers

    private var bigHeader: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(verbatim: result.app.name)
                .font(Look.font(30, .bold)).tracking(-0.7)
                .lineLimit(1).minimumScaleFactor(0.45)
                .accessibilityAddTraits(.isHeader)
                .frame(height: 36)
            Group {
                if let candidate = result.status.candidate, result.status.isOutdated {
                    HStack(spacing: 8) {
                        Text(verbatim: result.app.version.display).foregroundStyle(Look.quiet)
                        Image(systemName: "arrow.right").font(Look.font(11, .semibold))
                        Text(verbatim: candidate.displayVersion)
                    }
                    .accessibilityElement(children: .combine)
                } else if case .upToDate = result.status {
                    HStack(spacing: 7) {
                        Image(systemName: "checkmark.seal.fill").foregroundStyle(Look.mark)
                        Text("Up to date")
                    }
                } else {
                    Text(verbatim: result.app.version.display)
                }
            }
            .font(Look.font(15, .semibold)).monospacedDigit().lineLimit(1)
            .padding(.top, 10)
            Text(verbatim: underline).foregroundStyle(Look.quiet).lineLimit(2).fixedSize(horizontal: false, vertical: true).padding(.top, 4)
            if let candidate = result.status.candidate, result.status.isOutdated {
                if candidate.isMajorUpgrade {
                    Text("Major upgrade, may be paid").fontWeight(.semibold).foregroundStyle(Look.mark).padding(.top, 6)
                }
                if candidate.release.isCritical {
                    Label("Security update", systemImage: "exclamationmark.shield").fontWeight(.semibold).foregroundStyle(Look.mark).padding(.top, 6)
                }
            }
        }
        .padding(.top, 16)
        // Clear of the icon.
        .padding(.trailing, 134)
        .padding(.bottom, 21)
        .frame(minHeight: 112, alignment: .top)
    }

    private var smallHeader: some View {
        HStack(spacing: 10) {
            AppIconView(url: result.app.url, size: 52)
            VStack(alignment: .leading, spacing: 2) {
                Text(verbatim: result.app.name).font(Look.font(20, .bold)).tracking(-0.5).lineLimit(1)
                    .accessibilityAddTraits(.isHeader)
                Text(verbatim: versions).font(Look.font(12)).monospacedDigit().foregroundStyle(Look.quiet)
            }
        }
        .padding(.leading, -4)
        .padding(.top, 11)
        .padding(.bottom, 15)
    }

    private var versions: String {
        guard result.status.isOutdated, let candidate = result.status.candidate else { return result.app.version.display }
        return "\(result.app.version.display) → \(candidate.displayVersion)"
    }

    /// The quiet line under the version: "Released 30 December · Developer feed".
    private var underline: String {
        let source = (result.status.candidate?.source ?? result.decidedBy)?.label
        switch result.status {
        case .outdated(let candidate):
            let released = candidate.release.date.map { String(localized: "Released \($0.formatted(.dateTime.day().month(.wide)))") }
            return [released, source].compactMap { $0 }.joined(separator: " · ")
        case .upToDate:
            return [result.app.version.display, source].compactMap { $0 }.joined(separator: " · ")
        default:
            return statusText
        }
    }

    // MARK: Overview

    @ViewBuilder
    private func overview(restorable: String?) -> some View {
        VStack(alignment: .leading, spacing: 15) {
            StoppedCard(result: result)
            confirmation
            ignored
            feedOffer
            managedByHomebrew
            if result.status.isOutdated {
                if model.installStates[result.id]?.stopped != true { ReleaseNotesSection(result: result) }
            } else if let event = model.history.latestUpdate(for: result.app.bundleID) {
                VStack(alignment: .leading, spacing: 5) {
                    Heading("Last update")
                    Text(verbatim: HistoryTab.text(event.kind)).fixedSize(horizontal: false, vertical: true)
                    Fine(verbatim: HistoryTab.day(event.date))
                    if let restorable {
                        Button("Put Back \(restorable)…") { puttingBack = Earlier(result: result, version: restorable) }
                            .buttonStyle(PillButton(height: 30)).padding(.top, 8)
                    }
                }
            }
            notes
        }
        .frame(maxWidth: 525, alignment: .leading)
    }

    @ViewBuilder
    private var confirmation: some View {
        if case let .needsConfirmation(match) = result.status {
            Card {
                Text(match.channelUnsure
                     ? "Several Homebrew entries fit \(result.app.name). Which one is installed?"
                     : "Is \(result.app.name) the app Homebrew calls “\(result.cask?.name ?? match.token)” (\(match.token))?")
                    .font(Look.font(14, .semibold))
                    .fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 8) {
                    Button("Yes, That's It") { Task { await model.confirmMatch(result, token: match.token) } }
                        .buttonStyle(PillButton(kind: .soft))
                    Button("No") { Task { await model.rejectMatch(result) } }.buttonStyle(PillButton())
                    if !match.alternatives.isEmpty {
                        Menu("Other…") {
                            ForEach(match.alternatives.prefix(8), id: \.self) { token in
                                Button(token) { Task { await model.confirmMatch(result, token: token) } }
                            }
                            Divider()
                            Button("Search Homebrew…") { picking = result }
                        }
                        .menuStyle(.button).menuIndicator(.hidden).buttonStyle(PillButton()).fixedSize()
                    }
                }
                .padding(.vertical, 13)
                Fine("Burnish only alerts you about updates once it's sure which app this is.")
            }
        }
    }

    @ViewBuilder
    private var ignored: some View {
        if case .ignored(let what, _) = result.status {
            Card {
                if case .version(let version) = what, let earlier = model.putBackVersion(result) {
                    Text("You put back \(earlier) and chose to skip \(version).").font(Look.font(14, .semibold))
                        .fixedSize(horizontal: false, vertical: true)
                    Text("Burnish will tell you when a newer one comes out.").padding(.top, 4)
                        .fixedSize(horizontal: false, vertical: true)
                } else if case .version(let version) = what {
                    Text("You asked Burnish to skip version \(version).").font(Look.font(14, .semibold))
                    Text("It'll tell you when a newer one comes out.").padding(.top, 4)
                } else {
                    Text("You asked Burnish to ignore this app.").font(Look.font(14, .semibold))
                    Text("It won't tell you about updates until you bring it back.").padding(.top, 4)
                }
                Button("Stop Ignoring") {
                    model.selectedID = result.id
                    Task { await model.stopIgnoring(result) }
                }
                    .buttonStyle(PillButton(kind: .soft)).padding(.top, 13)
            }
        }
    }

    /// For an app Burnish can't check: the person can point it at the feed themselves.
    @ViewBuilder
    private var feedOffer: some View {
        if result.canAddFeed, model.userFeed(for: result) == nil {
            Card {
                Text("Know where \(result.app.name) announces its updates?").font(Look.font(14, .semibold))
                    .fixedSize(horizontal: false, vertical: true)
                Text("Add its feed and Burnish will watch it for you.").padding(.top, 4)
                Button("Add Update Feed…") { addingFeed = result }
                    .buttonStyle(PillButton(kind: .soft)).padding(.vertical, 13)
                Fine("A Sparkle appcast address or a GitHub repository. Burnish reads it to spot updates and leaves the install to you.")
            }
        }
    }

    @ViewBuilder
    private var managedByHomebrew: some View {
        if let token = result.app.caskroomToken, model.settings.homebrewHandling != .upgradeWithBrew {
            Card(symbol: "shippingbox") {
                Text("Managed by Homebrew").font(Look.font(14, .semibold))
                Text("Burnish leaves updates to `brew upgrade --cask \(token)` unless you turn that on in Settings.")
                    .fixedSize(horizontal: false, vertical: true).padding(.top, 4)
                Button("Open Settings") {
                    UserDefaults.standard.set(SettingsTab.updates.rawValue, forKey: SettingsTab.storageKey)
                    openSettings()
                    WindowFront.bringSettings()
                }
                .buttonStyle(TextLink()).padding(.top, 10)
            }
        }
    }

    @ViewBuilder
    private var notes: some View {
        ForEach(result.notes, id: \.self) { line in
            HStack(alignment: .firstTextBaseline, spacing: 7) {
                Image(systemName: "info.circle").foregroundStyle(Look.quiet)
                Fine(verbatim: line)
            }
        }
    }

    // MARK: Details

    private struct Fact: Identifiable {
        let name: LocalizedStringKey
        let value: String
        var help = ""
        let id: String
    }

    private var details: some View {
        VStack(alignment: .leading, spacing: 0) {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 16, alignment: .topLeading), count: 3), alignment: .leading, spacing: 13) {
                ForEach(facts) { fact in
                    VStack(alignment: .leading, spacing: 1) {
                        Text(fact.name).font(Look.font(11)).foregroundStyle(Look.quiet)
                        Text(verbatim: fact.value).fontWeight(.semibold).monospacedDigit()
                            .fixedSize(horizontal: false, vertical: true).textSelection(.enabled)
                    }
                    .help(fact.help)
                    .accessibilityElement(children: .combine)
                }
            }
            Fine("Bundle ID: \(result.app.bundleID)").textSelection(.enabled).padding(.top, 13)
            UserFeedSection(result: result).padding(.top, 16)
            RulesSection(result: result).padding(.top, 20)
        }
    }

    private var facts: [Fact] {
        var facts = [Fact(name: "Installed", value: versionText(result.app.version.short, result.app.version.build), id: "installed")]
        if let candidate = result.status.candidate {
            facts.append(Fact(name: "Latest", value: versionText(candidate.version.short, candidate.version.build), id: "latest"))
            if let date = candidate.release.date {
                facts.append(Fact(name: "Released", value: date.formatted(date: .long, time: .omitted), id: "released"))
            }
        }
        facts.append(Fact(name: "Status", value: statusText, id: "status"))
        if let source = result.status.candidate?.source ?? result.decidedBy {
            facts.append(Fact(name: "Source", value: source.label, id: "source"))
        }
        if let runsOn { facts.append(Fact(name: "Runs on", value: runsOn, id: "runs")) }
        facts.append(Fact(name: "Signed by", value: signatureText, id: "signed"))
        facts.append(Fact(name: "Location", value: result.app.url.deletingLastPathComponent().path, id: "location"))
        if let match = result.match {
            facts.append(Fact(name: "Homebrew match", value: "\(match.token) · \(confidenceText(match))", help: evidenceText(match), id: "match"))
        }
        if let automaticText { facts.append(Fact(name: "Automatic", value: automaticText, id: "automatic")) }
        return facts
    }

    // MARK: Actions

    private func actions(restorable: String?) -> some View {
        HStack(spacing: 8) {
            if result.status.isOutdated || model.installStates[result.id] != nil {
                UpdateControl(result: result, place: .details)
            }
            if result.status.isOutdated {
                Button("Ignore This Version") { once { await model.ignoreVersion(result) } }
                    .disabled(model.isInstalling(result))
            } else {
                Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([result.app.url]) }
                if case .ignored = result.status {} else {
                    Button("Ignore App") { once { await model.ignoreApp(result) } }
                }
            }
            Spacer(minLength: 0)
            moreMenu(restorable: restorable)
        }
        .buttonStyle(PillButton())
        .frame(height: 36)
    }

    /// After the first click of a double click another app is shown here, and the second isn't meant for it.
    private func once(_ action: @escaping @MainActor () async -> Void) {
        if let event = NSApp.currentEvent, event.type == .leftMouseUp, event.clickCount > 1 { return }
        Task { await action() }
    }

    private func moreMenu(restorable: String?) -> some View {
        Menu {
            IgnoreActions(result: result)
            if let version = restorable {
                Button("Put Back \(version)…") { puttingBack = Earlier(result: result, version: version) }
            }
            Divider()
            Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([result.app.url]) }
            if let updater = result.vendorUpdater {
                Button("Open \(updater.name)") { NSWorkspace.shared.open(updater.url) }
            }
            if let homepage = result.homepage {
                Button("Open Developer's Site") { NSWorkspace.shared.open(homepage) }
            }
            if result.canAddFeed || model.userFeed(for: result) != nil {
                Divider()
                Button(model.userFeed(for: result) == nil ? "Add Update Feed…" : "Change Update Feed…") { addingFeed = result }
            }
            if !result.app.isAppStore {
                Divider()
                Menu("Wrong Match?") {
                    Button("Choose a Different Homebrew App…") { picking = result }
                    if result.match != nil {
                        Button("Not This App") { Task { await model.rejectMatch(result) } }
                    }
                    Divider()
                    Button("Report a Wrong Match on GitHub…") { model.reportWrongMatch(result) }
                }
            }
        } label: {
            Label("More", systemImage: "ellipsis")
        }
        .menuStyle(.button)
        .menuIndicator(.hidden)
        .buttonStyle(RoundButton(size: 36, outlined: true))
        .fixedSize()
    }

    private func versionText(_ short: String?, _ build: String?) -> String {
        switch (short, build) {
        case let (s?, b?) where s != b: "\(s) (\(b))"
        case let (s?, _): s
        case let (nil, b?): b
        default: "–"
        }
    }

    private var runsOn: String? {
        guard let archs = result.app.architectures, !archs.isEmpty else { return nil }
        let arm = archs.contains("arm64"), intel = archs.contains("x86_64")
        switch (arm, intel) {
        case (true, true): return String(localized: "Apple silicon and Intel")
        case (true, false): return String(localized: "Apple silicon")
        case (false, true): return model.isAppleSilicon ? String(localized: "Intel only, through Rosetta") : String(localized: "Intel")
        default: return nil
        }
    }

    /// When this update installs on its own, or why it won't; nothing when automatic updates are off for it.
    private var automaticText: String? {
        let rule = model.appRules.rule(for: result.app.bundleID)
        guard result.status.isOutdated, rule.updates == .automatic || (rule.updates == .followSettings && model.settings.autoUpdate)
        else { return nil }
        switch model.autoUpdateDecision(for: result, isRunning: isRunning) {
        case .install: return String(localized: "Installs on its own after the next check")
        case .wait(let until): return String(localized: "Installs on its own from \(until.formatted(date: .abbreviated, time: .omitted))")
        case .skip(let why): return String(localized: "Waits for you: \(why.lowercasedFirst)")
        }
    }

    private var statusText: String {
        switch result.status {
        case .outdated: String(localized: "Update available")
        case .upToDate(let note): note.map { String(localized: "Up to date. \($0)") } ?? String(localized: "Up to date")
        case .needsConfirmation: String(localized: "Needs confirmation")
        case .cantCheck(let reason): String(localized: "Can't check: \(reason)")
        case .ignored(.app, _): String(localized: "Ignored")
        case .ignored(.version(let v), _): String(localized: "Ignoring version \(v)")
        }
    }

    private func confidenceText(_ match: CaskMatch) -> String {
        switch match.confidence {
        case .confirmed: String(localized: "confirmed")
        case .high: String(localized: "high confidence")
        case .medium: String(localized: "medium confidence")
        case .low: String(localized: "low confidence")
        }
    }

    private func evidenceText(_ match: CaskMatch) -> String {
        let parts = match.evidence.map { e -> String in
            switch e {
            case .bundleIDQuit, .bundleIDHint: String(localized: "bundle ID")
            case .fileName: String(localized: "file name")
            case .displayName: String(localized: "name")
            case .userChoice: String(localized: "your choice")
            case .communityChoice: String(localized: "community fix")
            case .caskroom: String(localized: "installed by Homebrew")
            }
        }
        let list = ListFormatter.localizedString(byJoining: Array(NSOrderedSet(array: parts)) as? [String] ?? parts)
        return String(localized: "Matched by \(list)")
    }

    private var signatureText: String {
        let s = result.app.signature
        switch s.kind {
        case .developerID:
            return s.authority?.replacingOccurrences(of: "Developer ID Application: ", with: "")
                ?? String(localized: "Developer ID \(s.teamID ?? "")")
        case .appStore: return String(localized: "Mac App Store")
        case .apple: return String(localized: "Apple")
        case .development: return String(localized: "Development certificate (not distributed)")
        case .adHoc: return String(localized: "Not signed by a developer")
        case .unsigned: return String(localized: "Unsigned")
        case .other:
            if let team = s.teamID { return String(localized: "Team \(team)") }
            let who = s.authority ?? String(localized: "Unknown")
            return String(localized: "\(who), not a developer Apple knows")
        }
    }
}

extension InstallState {
    /// The update didn't go in, so the reason matters more than the release notes.
    var stopped: Bool {
        switch self {
        case .refused, .failed, .handedOver: true
        default: false
        }
    }
}

/// A section title inside an app's box.
struct Heading: View {
    let text: LocalizedStringKey
    init(_ text: LocalizedStringKey) { self.text = text }

    var body: some View {
        Text(text).font(Look.font(15, .bold)).tracking(-0.2).accessibilityAddTraits(.isHeader)
    }
}

/// Why an update didn't go in, in plain words.
struct StoppedCard: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult

    var body: some View {
        switch model.installStates[result.id] {
        case .refused(let refusal)?:
            Card(symbol: "exclamationmark.shield") {
                title(refusal.message)
                if refusal.cameFirst {
                    Text("Burnish stopped before touching your copy.").foregroundStyle(Look.quiet).padding(.top, 4)
                }
                if refusal.rule == .appManagement {
                    Button("Open Settings", action: Permissions.openAppManagement).buttonStyle(TextLink()).padding(.top, 10)
                }
                if refusal.mayPass {
                    Button("Try Again") { Task { await model.tryAgain(result) } }.buttonStyle(TextLink()).padding(.top, 10)
                }
                if refusal.evidence != nil {
                    Button("Report This on GitHub…") { model.reportInstall(result, refusal: refusal) }
                        .buttonStyle(TextLink()).padding(.top, 10)
                        .help("Opens a ready-made issue with the file's details and nothing about you or your other apps")
                }
            }
        case .failed(let message)?:
            Card(symbol: "exclamationmark.shield") { title(message) }
        case .handedOver(let file)?:
            Card(symbol: "exclamationmark.shield") {
                title(String(localized: "Downloaded, but not installed: the new version isn't signed by a developer"))
                Text("It's in your Downloads folder as \(file.lastPathComponent). Nobody can tell who made it, so install it only if you trust where it comes from. macOS may warn you or refuse to open it.")
                    .fixedSize(horizontal: false, vertical: true).padding(.top, 4)
            }
        default:
            EmptyView()
        }
    }

    private func title(_ text: String) -> some View {
        Text(verbatim: text).font(Look.font(14, .semibold)).fixedSize(horizontal: false, vertical: true).textSelection(.enabled)
    }
}

extension InstallRefusal {
    /// Nothing wrong with the update itself: the connection dropped, the permission was off, or the
    /// app changed after the check.
    var mayPass: Bool {
        switch rule {
        case .download, .changedSinceCheck, .appManagement: true
        default: false
        }
    }

    /// Refused by a check, all of which run before the installed app is touched. Replacing it is
    /// the only step that comes after.
    var cameFirst: Bool {
        switch rule {
        case .replace, .permission: false
        default: true
        }
    }
}

/// Asks before the earlier version comes back.
struct PutBackSheet: View {
    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    let result: AppCheckResult
    let version: String
    /// Asked every time, never assumed: skipping moves the app to Ignored.
    @State var skips = false

    /// What the question is about: the newest version out, which can be newer than the one being left.
    private var newest: String { result.status.candidate?.displayVersion ?? result.app.version.display }

    var body: some View {
        HStack(alignment: .top, spacing: 0) {
            AppIconView(url: result.app.url, size: 49).padding(.leading, 21).padding(.top, 21)
            SheetFrame(title: String(localized: "Put back \(result.app.name) \(version)?"), width: 328) {
                Text("\(result.app.version.display) goes to the Trash.").fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 10) {
                    Text("Ignore \(newest) from now on?").font(Look.font(13, .semibold))
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: 0)
                    Toggle("Ignore \(newest) from now on?", isOn: $skips).toggleStyle(SwitchStyle())
                }
                .padding(.top, 6)
                Group {
                    if skips {
                        Text("\(result.app.name) moves to Ignored until a newer version comes out.")
                    } else {
                        Text("It stays under Updates, and Burnish installs it only if you choose to.")
                    }
                }
                .foregroundStyle(Look.quiet)
                // Room for the longer of the two, so the sheet doesn't jump.
                .frame(maxWidth: .infinity, minHeight: 34, alignment: .topLeading)
                .fixedSize(horizontal: false, vertical: true)
            } buttons: {
                Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction).buttonStyle(PillButton())
                Button("Put Back") {
                    dismiss()
                    Task { await model.restore(result, skippingNewer: skips) }
                }
                .keyboardShortcut(.defaultAction).buttonStyle(PillButton(kind: .main))
            }
            // The two paddings side by side would leave a gap.
            .padding(.leading, -10)
            .zIndex(-1)
        }
        .background(Look.sheet)
    }
}

/// The warning before a copy its developer didn't sign is replaced.
struct ReplaceUnsignedSheet: View {
    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    let result: AppCheckResult

    private var isPackage: Bool { result.replacement?.installsPkg == true }

    var body: some View {
        HStack(alignment: .top, spacing: 0) {
            AppIconView(url: result.app.url, size: 49).padding(.leading, 21).padding(.top, 21)
            SheetFrame(title: String(localized: "Your copy of \(result.app.name) isn't signed by its developer"), width: 400) {
                VStack(alignment: .leading, spacing: 9) {
                    Text("Burnish can download \(result.status.candidate?.displayVersion ?? "") from the address Homebrew lists and put it in place of yours. You may need to enter your licence again.")
                    if isPackage {
                        Text("It's an installer package, so it opens in Apple's Installer and you take it from there. If no developer signed it, Burnish won't open it.")
                            .foregroundStyle(Look.quiet)
                    } else {
                        Text("Your copy goes to the Trash. Put Back can't return it, so keep it there until you're happy.")
                        Text("If the new version isn't signed either, Burnish still downloads it for you, but leaves installing it to you.")
                            .foregroundStyle(Look.quiet)
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
            } buttons: {
                Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction).buttonStyle(PillButton())
                Button(isPackage ? "Download and Open" : "Download and Replace") {
                    dismiss()
                    Task { await model.replaceUnsignedCopy(result) }
                }
                .disabled(!model.isOnline)
                .buttonStyle(PillButton(kind: .main))
            }
            .padding(.leading, -10)
            .zIndex(-1)
        }
        .background(Look.sheet)
    }
}

/// What changed, from the source: the short of it first, the developer's full notes one click
/// away. Plain SwiftUI text, never a web page.
struct ReleaseNotesSection: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult
    /// Parsed once per app and version, not on every render.
    @State private var document: ReleaseNotesDocument?
    @State private var digest: ReleaseDigest?
    @State private var loading = false
    /// Whether the notes have been looked for; until then nothing is said about them.
    @State private var settled = false
    @State private var showFull = false
    @State private var showMissed = false

    var body: some View {
        if let release = result.status.candidate?.release {
            VStack(alignment: .leading, spacing: 7) {
                Heading("What's New")
                if let document {
                    if let digest, !showFull {
                        Highlights(digest: digest)
                    } else {
                        ReleaseNotesView(document: document)
                    }
                } else if loading {
                    ProgressView().controlSize(.small)
                } else if !settled {
                    Text(verbatim: " ").font(Look.font(14))
                } else if release.source == .homebrew {
                    Text("Homebrew doesn't carry release notes.").font(Look.font(14)).foregroundStyle(Look.quiet)
                } else {
                    Text("The developer didn't publish notes for this version.").font(Look.font(14)).foregroundStyle(Look.quiet)
                }
                HStack(spacing: 16) {
                    if digest != nil {
                        Button(showFull ? "Quick read" : "Full release notes") { showFull.toggle() }
                    }
                    if let missed = release.missed, !missed.isEmpty {
                        Button("You also skipped \(missed.count) versions") { showMissed.toggle() }
                    }
                    if let link = release.releaseNotes?.link ?? release.downloadPage, ["http", "https"].contains(link.scheme ?? "") {
                        Button(release.source == .homebrew ? "Open the developer's site" : "Open in browser") { NSWorkspace.shared.open(link) }
                    }
                }
                .buttonStyle(TextLink())
                .padding(.top, 4)
                if showMissed, let missed = release.missed { MissedVersions(missed: missed).padding(.top, 8) }
            }
            // Keyed on the app as well as the version: two apps both on "2.0" must not share notes.
            .task(id: [result.id, release.version.display]) { await load(release) }
        }
    }

    /// Parses the notes the source carried, or fetches the notes a Sparkle feed only linked to.
    private func load(_ release: Release) async {
        document = nil
        digest = nil
        showFull = false
        showMissed = false
        settled = false
        var parsed = release.releaseNotes.flatMap(ReleaseNotesDocument.from)
        if parsed == nil, release.source == .sparkle, release.releaseNotes?.text == nil, let link = release.releaseNotes?.link {
            loading = true
            parsed = await model.engine.releaseNotes(at: link)
            loading = false
            // The person moved on to another app while the notes were on their way.
            if Task.isCancelled { return }
        }
        settled = true
        guard let parsed, !parsed.isEmpty else { return }
        document = parsed
        digest = ReleaseDigest.make(parsed)
    }
}

/// The first line of each kind of change, picked out of the developer's notes by Burnish.
struct Highlights: View {
    let digest: ReleaseDigest

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            ForEach(digest.highlights, id: \.self) { line in
                HStack(alignment: .firstTextBaseline, spacing: 9) {
                    Image(systemName: Self.symbol(line.kind)).font(Look.font(12)).foregroundStyle(Look.quiet).frame(width: 15)
                    Text(verbatim: line.text).fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .font(Look.font(14))
        .help("Picked from the developer's notes by Burnish")
    }

    static func symbol(_ kind: ReleaseDigest.Kind) -> String {
        switch kind {
        case .security: "lock.shield"
        case .new: "plus.circle"
        case .fix: "ladybug"
        case .improvement: "arrow.up.circle"
        }
    }
}

/// "What you missed": every version between the installed one and the newest, with its notes.
struct MissedVersions: View {
    let missed: [MissedRelease]
    /// Each version's notes, parsed once for the list rather than on every render.
    @State private var documents: [String: ReleaseNotesDocument] = [:]

    var body: some View {
        VStack(alignment: .leading, spacing: 11) {
            ForEach(missed) { release in
                VStack(alignment: .leading, spacing: 4) {
                    HStack(alignment: .firstTextBaseline) {
                        Text("Version \(release.version)").fontWeight(.semibold)
                        if let date = release.date { Fine(verbatim: date.formatted(date: .abbreviated, time: .omitted)) }
                    }
                    if let doc = documents[release.id] {
                        ReleaseNotesView(document: doc)
                    } else if let link = release.notes?.link {
                        Button("Read the notes") { NSWorkspace.shared.open(link) }.buttonStyle(TextLink())
                    } else {
                        Text("No notes for this version.").foregroundStyle(Look.quiet)
                    }
                }
            }
        }
        .task(id: missed) {
            var parsed: [String: ReleaseNotesDocument] = [:]
            for release in missed {
                if let doc = release.notes.flatMap(ReleaseNotesDocument.from), !doc.isEmpty { parsed[release.id] = doc }
            }
            documents = parsed
        }
    }
}

struct ReleaseNotesView: View {
    let document: ReleaseNotesDocument

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            ForEach(Array(document.blocks.enumerated()), id: \.offset) { _, block in
                switch block {
                case let .heading(level, runs):
                    Text(attributed(runs)).font(Look.font(level <= 2 ? 16 : 15, .semibold)).padding(.top, 4)
                case let .paragraph(runs):
                    Text(attributed(runs)).fixedSize(horizontal: false, vertical: true)
                case let .listItem(ordered, depth, runs):
                    HStack(alignment: .firstTextBaseline, spacing: 5) {
                        Text(verbatim: ordered.map { "\($0)." } ?? "•").foregroundStyle(Look.quiet)
                        Text(attributed(runs)).fixedSize(horizontal: false, vertical: true)
                    }
                    .padding(.leading, CGFloat(depth) * 14)
                case let .code(text):
                    Text(text).font(.system(size: 12, design: .monospaced)).padding(7)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(RoundedRectangle(cornerRadius: 5).fill(Look.chip))
                case .rule:
                    Divider()
                }
            }
        }
        .font(Look.font(13))
        .textSelection(.enabled)
    }

    private func attributed(_ runs: [ReleaseNotesDocument.Inline]) -> AttributedString {
        var out = AttributedString()
        for run in runs {
            var piece = AttributedString(run.text)
            var intent: InlinePresentationIntent = []
            if run.bold { intent.insert(.stronglyEmphasized) }
            if run.italic { intent.insert(.emphasized) }
            if run.code { intent.insert(.code) }
            if !intent.isEmpty { piece.inlinePresentationIntent = intent }
            if let link = run.link { piece.link = link }
            out += piece
        }
        return out
    }
}

/// Search Homebrew's list and pick the right cask for an app.
struct CaskPicker: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult
    let done: (String?) -> Void
    @State private var query = ""
    @State private var catalog: CaskCatalog?
    @State private var selection: String?

    var body: some View {
        SheetFrame(title: String(localized: "Which Homebrew app is \(result.app.name)?")) {
            TextField("Search by name or token", text: $query).modifier(FieldBox())
            ScrollView {
                LazyVStack(spacing: 2) {
                    ForEach(matches, id: \.token) { cask in
                        let picked = cask.token == selection
                        Button { selection = cask.token } label: {
                            VStack(alignment: .leading, spacing: 1) {
                                Text(verbatim: cask.names.first ?? cask.token).fontWeight(.semibold)
                                (cask.disabled ? Text("\(cask.token) · \(cask.version) · no longer maintained") : Text("\(cask.token) · \(cask.version)"))
                                    .font(Look.font(11)).foregroundStyle(Look.quiet)
                            }
                            .lineLimit(1)
                            .padding(.horizontal, 11)
                            .frame(maxWidth: .infinity, minHeight: 41, alignment: .leading)
                            .background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(picked ? Look.chip : .clear))
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityAddTraits(picked ? .isSelected : [])
                    }
                }
            }
            .frame(height: 213)
        } buttons: {
            Button("Cancel") { done(nil) }.keyboardShortcut(.cancelAction).buttonStyle(PillButton())
            Button("Use This App") { done(selection) }.keyboardShortcut(.defaultAction).disabled(selection == nil)
                .buttonStyle(PillButton(kind: .main))
        }
        .task {
            query = result.app.name
            catalog = await model.engine.catalog()
        }
    }

    private var matches: [Cask] { catalog?.search(query) ?? [] }
}

/// What Burnish has done with this app, newest first. Kept on this Mac.
struct HistoryTab: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult
    /// The version the latest update replaced, while it can still be put back; nil otherwise.
    let restorable: String?
    let putBack: () -> Void

    var body: some View {
        let events = model.history.events(for: result.app.bundleID)
        VStack(alignment: .leading, spacing: 13) {
            if events.isEmpty { Text("Nothing here yet").foregroundStyle(Look.quiet) }
            ForEach(events.prefix(12)) { event in
                HStack(alignment: .firstTextBaseline, spacing: 10) {
                    Mark(symbol: Self.symbol(event.kind)).foregroundStyle(Look.quiet).frame(width: 16)
                    Text(verbatim: Self.text(event.kind)).fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: 8)
                    Text(verbatim: Self.day(event.date)).font(Look.font(11)).foregroundStyle(Look.quiet).monospacedDigit().fixedSize()
                }
            }
            if let restorable {
                Button("Put Back \(restorable)…", action: putBack).buttonStyle(PillButton(height: 30)).padding(.top, 5)
            }
        }
    }

    static func day(_ date: Date) -> String { date.formatted(.dateTime.day().month(.abbreviated).hour().minute()) }

    static func text(_ kind: HistoryEvent.Kind) -> String {
        switch kind {
        case let .found(version, source):
            String(localized: "Found \(version) (\(SourceKind(rawValue: source)?.label ?? source))")
        case let .updated(from, to, _, automatic, checks):
            updatedText(from: from, to: to, automatic: automatic == true, checks: checks ?? [])
        case let .restored(to, from, _, _):
            String(localized: "Put back \(to). \(from) went to the Trash.")
        case let .handedOff(version, "homebrew"):
            String(localized: "Updated to \(version) with Homebrew")
        case let .handedOff(version, "downloads"):
            String(localized: "Saved \(version) to your Downloads folder: it isn't signed by a developer")
        case let .handedOff(version, _):
            String(localized: "Opened the \(version) installer package in Installer")
        case let .refused(version, reason):
            String(localized: "Didn't install \(version): \(reason)")
        }
    }

    static func updatedText(from: String, to: String, automatic: Bool, checks: [String]) -> String {
        let names = checks.compactMap { Hallmark.Kind(rawValue: $0)?.checkName }
        let verified = names.isEmpty ? "" : " " + String(localized: "Checked: \(ListFormatter.localizedString(byJoining: names)).")
        return (automatic
            ? String(localized: "Updated \(from) → \(to) automatically.")
            : String(localized: "Updated \(from) → \(to).")) + verified
    }

    static func symbol(_ kind: HistoryEvent.Kind) -> String {
        switch kind {
        case .found: "bell"
        case .updated: "arrow.down.circle"
        case .restored: "arrow.uturn.backward.circle"
        case .handedOff: "shippingbox"
        case .refused: "exclamationmark.shield"
        }
    }
}

/// One mark: its seal, its title, and the explanation underneath or on hover.
private struct MarkRow: View {
    let mark: Hallmark
    let showsDetail: Bool

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 9) {
            Image(systemName: symbol).font(Look.font(14)).foregroundStyle(tint).frame(width: 18)
            VStack(alignment: .leading, spacing: 1) {
                Text(verbatim: title).font(Look.font(12, .semibold))
                    .lineLimit(showsDetail ? nil : 1)
                    .fixedSize(horizontal: false, vertical: true)
                if showsDetail, !mark.detail.isEmpty { Fine(verbatim: mark.detail) }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
        .accessibilityValue(Self.stateText(mark.state))
        // The tooltip goes on the combined element, so VoiceOver hears the explanation once
        // rather than once per line.
        .help([mark.title, mark.detail].filter { !$0.isEmpty }.joined(separator: "\n"))
    }

    /// The Overview already shows both versions, so the short row leaves them out.
    private var title: String {
        guard !showsDetail, mark.kind == .version, let end = mark.title.firstIndex(of: ":") else { return mark.title }
        return String(mark.title[..<end])
    }

    private var symbol: String {
        if mark.kind == .wayBack { return "arrow.uturn.backward" }
        return switch mark.state {
        case .confirmed: "checkmark.seal.fill"
        case .checkedAtInstall: "checkmark.seal"
        case .handedOff: "arrow.right.circle"
        case .notAvailable: "minus.circle"
        case .caution: "exclamationmark.triangle"
        }
    }

    private var tint: Color {
        if mark.kind == .wayBack { return Look.quiet }
        return switch mark.state {
        case .confirmed, .checkedAtInstall, .caution: Look.mark
        case .handedOff, .notAvailable: Look.quiet
        }
    }

    static func stateText(_ state: Hallmark.State) -> String {
        switch state {
        case .confirmed: String(localized: "Confirmed")
        case .checkedAtInstall: String(localized: "Checked during the install")
        case .handedOff: String(localized: "Checked by whoever installs it")
        case .notAvailable: String(localized: "Not offered by this source")
        case .caution: String(localized: "Worth knowing")
        }
    }
}

/// The four most telling marks, on the Overview.
struct TopHallmarks: View {
    let marks: [Hallmark]
    let seeAll: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .firstTextBaseline, spacing: 11) {
                Heading("Hallmarks")
                Button("See all \(marks.count)", action: seeAll).buttonStyle(TextLink())
            }
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 16, alignment: .topLeading), count: 2), alignment: .leading, spacing: 8) {
                ForEach(marks.leading(4)) { MarkRow(mark: $0, showsDetail: false) }
            }
        }
    }
}

/// What Burnish vouches for about this update, before and during the install: what's known on
/// the left, what the install checks on the right.
struct HallmarksTab: View {
    let marks: [Hallmark]

    var body: some View {
        HStack(alignment: .top, spacing: 20) {
            column([.worthKnowing, .confirmed, .notOffered, .afterwards])
            column([.checkedAtInstall, .handedOff])
        }
    }

    private func column(_ groups: [Hallmark.Group]) -> some View {
        VStack(alignment: .leading, spacing: 13) {
            ForEach(groups, id: \.self) { group in
                let inGroup = marks.filter { $0.group == group }
                if !inGroup.isEmpty {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(verbatim: group.title).font(Look.font(11, .semibold)).foregroundStyle(Look.quiet)
                            .accessibilityAddTraits(.isHeader)
                        ForEach(inGroup) { MarkRow(mark: $0, showsDetail: true) }
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// Choices for this app alone: install automatically or just tell me, stay on a major version,
/// follow betas. Nothing to choose for App Store apps or Apple's own.
struct RulesSection: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult

    var body: some View {
        if !result.app.isAppStore, !result.app.isApple {
            let rule = model.appRules.rule(for: result.app.bundleID)
            VStack(alignment: .leading, spacing: 10) {
                Heading("Rules for this app")
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 20) { choices(rule) }
                    VStack(alignment: .leading, spacing: 10) { choices(rule) }
                }
            }
        }
    }

    @ViewBuilder
    private func choices(_ rule: AppRule) -> some View {
        let installedMajor = (result.app.version.short ?? result.app.version.build).flatMap(Version.init)?.major
        PillPicker(title: "Updates", options: Array(AppRule.Updates.allCases), selection: binding(rule, \.updates),
                   label: { $0.label }, prefix: String(localized: "Updates"))
        // Rapid-release apps (Firefox 158, Chrome 156) have no major worth staying on.
        if let major = rule.stayOnMajor ?? installedMajor, (1..<50).contains(major) {
            choice("Stay on \(major).x", Binding(
                get: { rule.stayOnMajor != nil },
                set: { on in update(rule) { $0.stayOnMajor = on ? major : nil } }))
        }
        choice("Include beta releases", binding(rule, \.followBeta))
    }

    private func choice(_ title: LocalizedStringKey, _ isOn: Binding<Bool>) -> some View {
        HStack(spacing: 7) {
            Toggle(title, isOn: isOn).toggleStyle(SwitchStyle())
            Text(title).font(Look.font(12)).fixedSize().accessibilityHidden(true)
        }
    }

    private func binding<Value>(_ rule: AppRule, _ path: WritableKeyPath<AppRule, Value>) -> Binding<Value> {
        Binding(get: { rule[keyPath: path] }, set: { value in update(rule) { $0[keyPath: path] = value } })
    }

    private func update(_ rule: AppRule, _ change: (inout AppRule) -> Void) {
        var changed = rule
        change(&changed)
        Task { await model.setRule(changed, for: result) }
    }
}

extension String {
    /// "The app is open" → "the app is open", for joining after a colon.
    var lowercasedFirst: String { prefix(1).lowercased() + dropFirst() }
}
