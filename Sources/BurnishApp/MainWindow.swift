import AppKit
import BurnishCore
import SwiftUI

enum SortOrder: String, CaseIterable, Identifiable {
    case name, date
    var id: String { rawValue }
    var label: String { self == .name ? String(localized: "Name") : String(localized: "Date") }
}

/// Five lists across the top, the picked list on the left, and the picked app beside it.
struct MainWindow: View {
    @Environment(AppModel.self) private var model
    @AppStorage("sortOrder") private var sort: SortOrder = .name

    var body: some View {
        @Bindable var model = model
        let items = items
        let picked = items.first { $0.id == model.selectedID } ?? items.first
        Group {
            if items.isEmpty, model.search == nil {
                VStack(spacing: 10) {
                    Notices(items: [])
                    EmptyBox(tab: model.selectedTab)
                }
            } else {
                HStack(spacing: 15) {
                    VStack(spacing: 10) {
                        Notices(items: items)
                        if model.search != nil { SearchField(text: $model.search.or("")) { model.search = nil } }
                        ResultList(items: items, pickedID: picked?.id)
                            // Each list starts at its own picked app, not where the last one was scrolled to.
                            .id(model.selectedTab)
                        if model.selectedTab == .updates { UpdateBar() } else { CheckBar() }
                    }
                    .frame(width: 305)
                    if let picked {
                        DetailView(result: picked)
                    } else {
                        ContentUnavailableView.search(text: model.search ?? "")
                            .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Look.neutral))
                    }
                }
            }
        }
        .padding(.horizontal, 15)
        .padding(.top, 5)
        .padding(.bottom, 15)
        .frame(minWidth: 880, maxWidth: .infinity, minHeight: 540, maxHeight: .infinity)
        .font(Look.font(13))
        .foregroundStyle(Look.ink)
        .background(Look.window.ignoresSafeArea())
        .sheet(item: $model.askingToReplace) { ReplaceUnsignedSheet(result: $0) }
        .onChange(of: items.map(\.id)) { old, new in
            // The picked app left the list, so its neighbour takes over instead of the top one.
            guard let gone = model.selectedID, !new.contains(gone), let place = old.firstIndex(of: gone) else { return }
            let left = Set(new)
            if let next = old[place...].first(where: left.contains) ?? old[..<place].last(where: left.contains) { model.selectedID = next }
        }
        .onChange(of: model.selectedTab) { _, _ in
            model.forgetFinished()
            model.search = nil
        }
        .toolbar {
            ToolbarItem(placement: .principal) {
                // Ignored apps aren't waiting for anything, so that list shows no count.
                PillTabs(tabs: StatusTab.allCases, selection: $model.selectedTab, title: \.title) { $0 == .ignored ? 0 : model.count($0) }
            }
            .withoutGlass()
            PushRight()
            ToolbarItem(placement: .primaryAction) { buttons }.withoutGlass()
        }
        .toolbarBackground(.hidden, for: .windowToolbar)
    }

    private var buttons: some View {
        HStack(spacing: 7) {
            Button { model.search = model.search == nil ? "" : nil } label: {
                Label("Search apps", systemImage: "magnifyingglass")
            }
            .keyboardShortcut("f")
            .help("Search apps")
            Menu {
                Picker("Sort", selection: $sort) {
                    ForEach(SortOrder.allCases) { Text(verbatim: $0.label).tag($0) }
                }
                .pickerStyle(.inline)
            } label: {
                Label("Sort by name or by date", systemImage: "arrow.up.arrow.down")
            }
            .menuStyle(.button)
            .menuIndicator(.hidden)
            .help("Sort by name or by date")
            Button { Task { await model.check() } } label: {
                Label("Check Now", systemImage: "arrow.clockwise")
            }
            .disabled(model.isChecking)
            .help("Check Now")
            SettingsLink { Label("Settings", systemImage: "slider.horizontal.3") }
                .help("Settings")
        }
        .buttonStyle(RoundButton())
        .fixedSize()
    }

    /// The list as shown, group by group, so its first app is also the first one picked.
    private var items: [AppCheckResult] {
        var items = model.selectedTab == .updates ? model.updatesShown : model.results(in: model.selectedTab)
        if let search = model.search, !search.isEmpty {
            items = items.filter {
                $0.app.name.localizedCaseInsensitiveContains(search) || $0.app.bundleID.localizedCaseInsensitiveContains(search)
            }
        }
        switch sort {
        case .name:
            items.sort { $0.app.name.localizedCaseInsensitiveCompare($1.app.name) == .orderedAscending }
        case .date:
            func date(_ r: AppCheckResult) -> Date { r.status.candidate?.release.date ?? r.app.modificationDate ?? .distantPast }
            items.sort { date($0) > date($1) }
        }
        return model.selectedTab == .updates ? model.sections(items).flatMap(\.results) : items
    }
}

extension Binding where Value: Sendable {
    /// A binding to what's inside an optional, reading `empty` while there's nothing.
    func or<Wrapped: Sendable>(_ empty: Wrapped) -> Binding<Wrapped> where Value == Wrapped? {
        Binding<Wrapped>(get: { wrappedValue ?? empty }, set: { wrappedValue = $0 })
    }
}

private struct SearchField: View {
    @Binding var text: String
    let close: () -> Void
    @FocusState private var focused: Bool

    var body: some View {
        HStack(spacing: 7) {
            Image(systemName: "magnifyingglass").foregroundStyle(Look.quiet)
            TextField("Search apps", text: $text).textFieldStyle(.plain).focused($focused)
            Button(action: close) { Label("Close", systemImage: "xmark.circle.fill").labelStyle(.iconOnly) }
                .buttonStyle(.plain)
                .foregroundStyle(Look.quiet)
        }
        .padding(.horizontal, 11)
        .frame(height: 33)
        .background(Capsule().fill(Look.pill))
        .onAppear { focused = true }
        .onExitCommand(perform: close)
    }
}

/// The apps in one list, under headings when they're updates.
struct ResultList: View {
    @Environment(AppModel.self) private var model
    let items: [AppCheckResult]
    let pickedID: String?

    var body: some View {
        ScrollViewReader { scroller in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if model.selectedTab == .updates {
                        ForEach(model.sections(items)) { section in
                            UpdateGroupHeader(group: section.group, count: section.results.count)
                            rows(section.results)
                        }
                    } else {
                        rows(items)
                    }
                }
            }
            // A mouse makes macOS draw a permanent track, which would push the ticks out of line.
            .scrollIndicators(.never)
            .focusable()
            .focusEffectDisabled()
            .onMoveCommand { direction in
                guard let place = items.firstIndex(where: { $0.id == pickedID }) else { return }
                let next = direction == .down ? place + 1 : direction == .up ? place - 1 : place
                guard items.indices.contains(next), next != place else { return }
                model.selectedID = items[next].id
                scroller.scrollTo(items[next].id)
            }
            .onAppear { if let pickedID { scroller.scrollTo(pickedID) } }
            .onChange(of: model.selectedID) { _, id in if let id { scroller.scrollTo(id) } }
        }
    }

    private func rows(_ results: [AppCheckResult]) -> some View {
        ForEach(results) { result in
            ResultRow(result: result, picked: result.id == pickedID)
                .id(result.id)
                .contextMenu { RowActions(result: result) }
        }
    }
}

/// "Ready to install 4".
struct UpdateGroupHeader: View {
    let group: UpdateGroup
    let count: Int
    var size: CGFloat = 12

    var body: some View {
        HStack(spacing: 6) {
            Text(verbatim: group.title).fontWeight(.semibold)
            Text(count, format: .number).fontWeight(.medium).foregroundStyle(Look.quiet)
        }
        .font(Look.font(size))
        .padding(.horizontal, 11)
        .frame(height: 25)
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
    }
}

struct ResultRow: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult
    let picked: Bool

    var body: some View {
        HStack(spacing: 8) {
            Button { model.selectedID = result.id } label: {
                HStack(spacing: 11) {
                    AppIconView(url: result.app.url, size: 48)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(verbatim: result.app.name).font(Look.font(14, .semibold)).lineLimit(1)
                        RowLine(result: result).font(Look.font(12))
                    }
                    Spacer(minLength: 0)
                }
                .padding(.leading, 7)
                .frame(height: 59)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityAddTraits(picked ? .isSelected : [])
            if model.selectedTab == .updates { UpdateControl(result: result, place: .list).layoutPriority(1) }
        }
        .padding(.trailing, 11)
        .background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(picked ? Look.pickedRow : .clear))
    }
}

/// The dark bar under the Updates list: how many are ticked, and the one big button.
struct UpdateBar: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        HStack(spacing: 11) {
            VStack(alignment: .leading, spacing: 1) {
                Text(verbatim: title).font(Look.font(14, .semibold))
                Text(verbatim: subtitle).font(Look.font(11)).foregroundStyle(Look.barQuiet).monospacedDigit()
            }
            .lineLimit(1)
            Spacer(minLength: 0)
            if let batch = model.batch {
                ProgressView(value: Double(batch.finished), total: Double(batch.ids.count))
                    .progressViewStyle(AmberBarStyle(track: Look.barTrack))
                    .frame(width: 98)
                    .padding(.trailing, 20)
            } else if model.hasTickableUpdates {
                let count = model.tickedUpdates.count
                Button { Task { await model.updateTicked() } } label: {
                    if count == 0 { Text("Update") } else { Text("Update \(count)") }
                }
                .buttonStyle(PillButton(kind: .main, height: 43))
                .disabled(count == 0 || !model.isOnline)
                .help("Installs the ticked apps, one after another, with every check")
            }
        }
        .padding(.leading, 23)
        .padding(.trailing, 7)
        .frame(height: 57)
        .foregroundStyle(Look.barInk)
        .background(Capsule().fill(Look.bar))
    }

    private var title: String {
        if model.batch != nil { return String(localized: "Updating your apps") }
        // Every update left needs its own button, so "Nothing selected" would read as a missed step.
        guard model.hasTickableUpdates else { return String(localized: "Nothing to update together") }
        let count = model.tickedUpdates.count
        return count == 0 ? String(localized: "Nothing selected") : String(localized: "\(count) selected")
    }

    private var subtitle: String {
        if let batch = model.batch { return String(localized: "\(batch.finished) of \(batch.ids.count) done") }
        return model.checkedLine
    }
}

/// The quiet bar under the other lists.
struct CheckBar: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        HStack {
            Text(verbatim: model.checkedLine).font(Look.font(12)).foregroundStyle(Look.quiet).monospacedDigit().lineLimit(1)
            Spacer(minLength: 8)
            Button("Check Now") { Task { await model.check() } }
                .buttonStyle(PillButton(height: 30))
                .disabled(model.isChecking)
        }
        .padding(.leading, 20)
        .padding(.trailing, 8)
        .frame(height: 46)
        .background(Capsule().fill(Look.pill))
    }
}

extension AppModel {
    /// "Checked 7 minutes ago", or how far a check has got.
    var checkedLine: String {
        if isChecking { return String(localized: "Checked \(checkedCount) of \(totalCount) apps") }
        guard let lastCheck else { return String(localized: "Not checked yet") }
        return String(localized: "Checked \(lastCheck.relativeDescription)")
    }
}

/// A list with nothing in it.
struct EmptyBox: View {
    @Environment(AppModel.self) private var model
    let tab: StatusTab

    var body: some View {
        VStack(spacing: 7) {
            BellMark(size: 69).foregroundStyle(Look.mark)
            Text(verbatim: title).font(Look.font(24, .bold)).tracking(-0.5).multilineTextAlignment(.center)
                .accessibilityAddTraits(.isHeader)
            Text(verbatim: detail).font(Look.font(14)).foregroundStyle(Look.quiet).multilineTextAlignment(.center)
            Button("Check Now") { Task { await model.check() } }
                .buttonStyle(PillButton())
                .disabled(model.isChecking)
                .padding(.top, 13)
        }
        .padding(33)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Look.neutral))
    }

    private var title: String {
        switch tab {
        case .updates where model.isChecking: String(localized: "Looking for updates")
        case .updates: String(localized: "Everything's up to date")
        case .upToDate: String(localized: "Nothing here yet")
        case .needsConfirmation: String(localized: "Nothing to confirm")
        case .cantCheck: String(localized: "Every app has a source")
        case .ignored: String(localized: "Nothing ignored")
        }
    }

    private var detail: String {
        switch tab {
        case .updates where model.isChecking: model.checkedLine
        case .updates: model.lastCheck.map { String(localized: "Checked \($0.relativeDescription).") } ?? String(localized: "Burnish hasn't checked yet.")
        case .upToDate: String(localized: "Apps with no update waiting show here.")
        case .needsConfirmation: String(localized: "When Burnish isn't sure which Homebrew entry is an app, it asks here.")
        case .cantCheck: String(localized: "Apps Burnish can't find an update source for show here, with the reason.")
        case .ignored: String(localized: "Apps and versions you ignore show here.")
        }
    }
}

/// The same actions wherever an app's row appears: update, details, ignore, Finder.
struct RowActions: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openWindow) private var openWindow
    let result: AppCheckResult

    var body: some View {
        if model.action(for: result).isActionable {
            Button(model.action(for: result).buttonTitle) { Task { await model.update(result) } }
                .disabled(model.isInstalling(result) || model.isWaiting(result) || (model.action(for: result).needsNetwork && !model.isOnline))
            Divider()
        }
        Button("Show Details") {
            NSApp.activate(ignoringOtherApps: true)
            model.reveal(result)
            openWindow(id: "main")
        }
        IgnoreActions(result: result)
        Divider()
        Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([result.app.url]) }
        if result.canAddFeed {
            Button("Add Update Feed…") {
                NSApp.activate(ignoringOtherApps: true)
                model.reveal(result, promptForFeed: true)
                openWindow(id: "main")
            }
        }
    }
}

/// Stop Ignoring, or Ignore This Version and Ignore App.
struct IgnoreActions: View {
    @Environment(AppModel.self) private var model
    let result: AppCheckResult

    var body: some View {
        if case .ignored = result.status {
            Button("Stop Ignoring") { Task { await model.stopIgnoring(result) } }
        } else {
            if result.status.candidate != nil {
                Button("Ignore This Version") { Task { await model.ignoreVersion(result) } }.disabled(model.isInstalling(result))
            }
            Button("Ignore App") { Task { await model.ignoreApp(result) } }.disabled(model.isInstalling(result))
        }
    }
}

extension UpdateAction {
    /// Burnish downloads it itself, so there's nothing to do offline.
    var needsNetwork: Bool {
        switch self {
        case .install, .replaceUnsignedCopy: true
        default: false
        }
    }

    /// There's something to click: Homebrew's own apps are only shown.
    var isActionable: Bool {
        switch self {
        case .none, .managedByHomebrew: false
        default: true
        }
    }
}
