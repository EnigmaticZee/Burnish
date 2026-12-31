import AppKit
import BurnishCore
import CaskIndex
import Foundation
import Installer
import Inventory
import Network
import Observation
import Scheduler
import ServiceManagement
import Store
import UpdateSources
import WidgetKit

/// Per-row install progress (the "Installing" and "Install refused" states).
enum InstallState {
    case running(InstallPhase)
    case done(relaunched: Bool)
    case openedInstaller
    /// The download isn't signed, so it was saved for the person instead of installed.
    case handedOver(URL)
    case refused(InstallRefusal)
    case failed(String)
}

/// Everything the menu bar popover, main window and settings show. Main-actor only.
@MainActor
@Observable
final class AppModel {
    let engine: BurnishEngine
    private let scheduler = CheckScheduler()
    private let pathMonitor = NWPathMonitor()

    private(set) var results: [AppCheckResult] = []
    private(set) var isChecking = false
    private(set) var checkedCount = 0
    private(set) var totalCount = 0
    private(set) var lastCheck: Date?
    private(set) var caskDataDate: Date?
    private(set) var caskDataOffline = false
    /// Why "Open Burnish at login" couldn't be changed, shown under its switch.
    private(set) var loginProblem: String?
    @ObservationIgnored private var loading: Task<Void, Never>?
    private(set) var isOnline = true
    /// Low Data Mode: no automatic downloads.
    private(set) var isConstrained = false
    /// Set when an install failed for want of App Management; shown as the menu bar dot.
    var needsAppManagement = false
    var installStates: [String: InstallState] = [:]
    /// An app whose copy isn't signed by its developer, while Burnish asks whether to replace it.
    var askingToReplace: AppCheckResult?
    var selectedTab: StatusTab = .updates
    /// What's typed in the main window's search field; nil while the field is closed.
    var search: String?
    /// Set after Burnish was updated, for a one-time note in the popover.
    var justUpdatedTo: String?
    var selectedID: String?
    /// Updates the person has unticked in the main window, by app.
    var unticked: Set<String> = []
    /// Apps on a version that was put back, ticked again by the person.
    private var tickedAgain: Set<String> = []
    /// Apps whose result changed while a check was running: that check read them too early.
    @ObservationIgnored private var changedDuringCheck: Set<String> = []
    /// A setting changed during a check, so its answers are already out of date.
    @ObservationIgnored private var checkAgain = false
    /// The run of updates going on now, from Update All or the main window's Update button.
    private(set) var batch: UpdateBatch?
    var settings = Settings() {
        didSet { if settings != oldValue, !isLoading { settingsChanged(from: oldValue) } }
    }
    /// Loading saved settings must not count as the person changing them.
    private var isLoading = false
    private(set) var state = AppState()
    /// What Burnish has done with each app, for the detail pane.
    private(set) var history = UpdateHistory()
    /// Per-app choices: automatic or not, stay on a major version, follow betas.
    private(set) var appRules = AppRules()
    /// Feeds the person added for apps Burnish can't check.
    private(set) var userFeeds = UserFeeds()
    /// Set from a row's menu so the app's details open straight onto Add Update Feed.
    var feedPromptID: String?
    /// Settings the person's organisation enforces; Settings shows them locked.
    private(set) var lockedSettings: Set<ManagedSettings.Key> = []
    private var isUpdatingAutomatically = false
    private var animationTimer: Timer?
    var animationFrame = 0

    init(engine: BurnishEngine = BurnishEngine()) {
        self.engine = engine
    }

    // MARK: Lifecycle

    /// Waits until what was saved is back. A link or a notification can be what opens Burnish, and
    /// acting before then would mean the wrong settings and an empty list.
    func ready() async {
        let task = loading ?? Task { await loadSnapshot() }
        loading = task
        await task.value
    }

    func start() async {
        await ready()
        refreshWidget()

        pathMonitor.pathUpdateHandler = { [weak self] path in
            Task { @MainActor in
                self?.isOnline = path.status == .satisfied
                self?.isConstrained = path.isConstrained
            }
        }
        pathMonitor.start(queue: DispatchQueue(label: "burnish.path"))

        reschedule()
        if settings.hasCompletedOnboarding,
           CheckScheduler.isOverdue(lastCheck: lastCheck, interval: settings.checkFrequency.interval) {
            await check(background: true)
        }
    }

    #if DEBUG
    /// Sample results for README art (see PreviewRenderer).
    func loadDemo(_ demo: [AppCheckResult], history: UpdateHistory, lastCheck: Date) {
        loading = Task {}
        results = demo
        self.history = history
        self.lastCheck = lastCheck
        caskDataDate = lastCheck
        caskDataOffline = false
        isOnline = true
    }

    /// Halfway through a run, with one of each outcome (see PreviewRenderer).
    func showDemoRun() {
        let ready = sections(outdated).first { $0.group == .oneClick }?.results ?? []
        batch = UpdateBatch(ids: ready.map(\.id), finished: 2)
        let states: [InstallState] = [
            .done(relaunched: true),
            .refused(InstallRefusal(.sameDeveloper, "Signature didn't match the installed app", downloadPage: nil, evidence: "demo")),
            .running(.downloading(received: 62, total: 100)),
        ]
        for (result, state) in zip(ready, states) { installStates[result.id] = state }
    }
    #endif

    /// Loads saved state without scheduling or checking (previews).
    func loadSnapshot() async {
        isLoading = true
        let managed = ManagedSettings.apply(to: await engine.store.load(.settings, default: Settings()))
        settings = managed.settings
        lockedSettings = managed.locked
        isLoading = false
        DockIcon.allowed = settings.showInDock
        state = await engine.store.load(.appState, default: AppState())
        if let report = await engine.lastReport() { apply(report) }
        history = await engine.history()
        appRules = await engine.store.load(.appRules, default: AppRules())
        userFeeds = await engine.store.load(.userFeeds, default: UserFeeds())
        lastCheck = state.lastCheck ?? results.first?.checkedAt
    }

    private func reschedule() {
        scheduler.schedule(every: settings.checkFrequency.interval) { [weak self] in
            await self?.check(background: true)
        }
    }

    private func settingsChanged(from old: Settings) {
        let new = settings
        Task { await engine.store.save(new, .settings) }
        if new.checkFrequency != old.checkFrequency { reschedule() }
        DockIcon.allowed = new.showInDock
        if new.launchAtLogin != old.launchAtLogin { applyLaunchAtLogin(new.launchAtLogin) }
        if new.homebrewHandling != old.homebrewHandling || new.scanUserApplications != old.scanUserApplications
            || new.appStoreLookups != old.appStoreLookups || new.communityOverrides != old.communityOverrides {
            if isChecking { checkAgain = true } else { Task { await check() } }
        }
    }

    private func applyLaunchAtLogin(_ on: Bool) {
        // Nothing to do when the switch is only being set back below.
        guard on != (SMAppService.mainApp.status == .enabled) else { return }
        do {
            if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            loginProblem = nil
        } catch {
            loginProblem = String(localized: "macOS didn't allow the change: \(error.localizedDescription)")
            settings.launchAtLogin = SMAppService.mainApp.status == .enabled
        }
    }

    // MARK: Checking

    func check(background: Bool = false) async {
        guard !isChecking else { return }
        isChecking = true
        changedDuringCheck = []
        startAnimation()
        checkedCount = 0
        // A finished install's "Done" shouldn't hide a newer update found by this check.
        installStates = installStates.filter { if case .running = $0.value { true } else { false } }
        let engine = engine
        let settings = settings
        // Reading fifty bundles and pruning old copies is disk work; it stays off the main thread.
        let found = await Task.detached {
            engine.earlierVersions.prune()
            await AppInstaller.prunePackages(in: engine.downloadsDirectory)
            return engine.scan(settings: settings)
        }.value
        let apps = found.apps.filter {
            settings.homebrewHandling != .hide || !$0.isManagedByHomebrew
        }
        totalCount = apps.count

        let report = await engine.check(apps, settings: settings, homebrewPackages: found.caskroom.withoutApps) { [weak self] result in
            await self?.receive(result)
        }.keeping(results, changed: changedDuringCheck)
        apply(report)
        await engine.store.save(report, BurnishEngine.lastReportKey)
        state = await engine.store.update(.appState, default: AppState()) { $0.lastCheck = report.finishedAt }
        lastCheck = report.finishedAt
        history = await engine.history()
        refreshWidget()
        isChecking = false
        stopAnimation()
        await engine.releaseCaches()
        if checkAgain {
            checkAgain = false
            return await check(background: background)
        }
        if background {
            let updated = await runAutomaticUpdates()
            await Notifier.notifyIfNeeded(model: self, autoUpdated: updated)
        }
    }

    private func receive(_ result: AppCheckResult) {
        checkedCount += 1
        guard !changedDuringCheck.contains(result.id) else { return }
        if let index = results.firstIndex(where: { $0.id == result.id }) {
            results[index] = result
        } else {
            results.append(result)
        }
    }

    private func apply(_ report: CheckReport) {
        results = report.results
        caskDataDate = report.caskDataDate
        caskDataOffline = report.isOffline
    }

    private func replace(_ result: AppCheckResult) {
        if isChecking { changedDuringCheck.insert(result.id) }
        if let index = results.firstIndex(where: { $0.id == result.id }) { results[index] = result } else { results.append(result) }
        Task { await persistResults() }
        refreshWidget()
    }

    /// Writes what the desktop widget shows and asks WidgetKit to redraw it. The snapshot is
    /// built here; only the file write leaves the main thread.
    private func refreshWidget() {
        let top = outdated.prefix(3).map {
            WidgetSnapshot.Item(name: $0.app.name, installed: $0.app.version.display,
                                latest: $0.status.candidate?.displayVersion ?? "", appPath: $0.app.url.path)
        }
        let snapshot = WidgetSnapshot(updateCount: outdated.count, top: Array(top), lastCheck: lastCheck)
        // Tests and sample windows keep to a folder of their own, and leave the real widget alone.
        let folder = engine.store.directory
        Task.detached {
            try? snapshot.save(to: folder)
            guard folder == StateStore.defaultDirectory else { return }
            await MainActor.run { WidgetCenter.shared.reloadAllTimelines() }
        }
    }

    private func persistResults() async {
        guard var report = await engine.lastReport() else { return }
        report.results = results
        await engine.store.save(report, BurnishEngine.lastReportKey)
    }

    /// The caches stay loaded: a full check releases them, and one app's recheck is usually
    /// followed by another install or recheck that would otherwise re-read the cask index.
    func recheck(_ result: AppCheckResult) async {
        if let fresh = await engine.recheck(result.app, settings: settings) { replace(fresh) }
    }

    // MARK: Derived lists

    var outdated: [AppCheckResult] { results.filter(\.status.isOutdated) }

    var isAppleSilicon: Bool { Platform.current.isARM }

    /// Apps that run through Rosetta on this Mac.
    var intelOnlyCount: Int { isAppleSilicon ? results.filter(\.app.isIntelOnly).count : 0 }

    func results(in tab: StatusTab) -> [AppCheckResult] { results.filter { $0.status.tab == tab } }

    /// The Updates list: what's waiting, plus what was just updated, so its "Done" stays in view
    /// until you go to another list or check again.
    var updatesShown: [AppCheckResult] { results.filter { $0.status.isOutdated || isDone($0) } }

    func isDone(_ result: AppCheckResult) -> Bool {
        if case .done = installStates[result.id] { return true }
        return false
    }

    func forgetFinished() {
        installStates = installStates.filter { if case .done = $0.value { false } else { true } }
    }

    /// What the main window's Update button installs: everything Burnish can, minus the unticked.
    /// One that was just refused or handed to Installer has its own button instead of a tick.
    var tickedUpdates: [AppCheckResult] {
        outdated.ticked(homebrew: settings.homebrewHandling, unticked: unticked).filter { installStates[$0.id] == nil && isTicked($0) }
    }

    /// Ticked unless the person said otherwise. One they went back from starts unticked, so the next
    /// press of Update doesn't bring it straight back.
    func isTicked(_ result: AppCheckResult) -> Bool {
        !unticked.contains(result.id) && (!wasPutBack(result) || tickedAgain.contains(result.id))
    }

    func setTicked(_ ticked: Bool, _ result: AppCheckResult) {
        if ticked { unticked.remove(result.id); tickedAgain.insert(result.id) } else { unticked.insert(result.id); tickedAgain.remove(result.id) }
    }

    /// Whether the version on offer is the one the person went back from. A newer one is an ordinary update.
    func wasPutBack(_ result: AppCheckResult) -> Bool {
        guard let offered = result.status.candidate?.displayVersion, let last = history.latestPutBack(for: result.app.bundleID) else { return false }
        return StatusDecider.sameVersion(last.over, offered)
    }

    /// Whether any update has a tick to give. Without one, the main window's Update button has nothing to offer.
    var hasTickableUpdates: Bool {
        outdated.ticked(homebrew: settings.homebrewHandling, unticked: []).contains { installStates[$0.id] == nil }
    }

    func count(_ tab: StatusTab) -> Int { results.reduce(0) { $0 + ($1.status.tab == tab ? 1 : 0) } }

    var updateAllCandidates: [AppCheckResult] {
        outdated.filter { $0.includedInUpdateAll(homebrew: settings.homebrewHandling) && !isInstalling($0) && !wasPutBack($0) }
    }

    func action(for result: AppCheckResult) -> UpdateAction { result.action(homebrew: settings.homebrewHandling) }

    /// Updates split by who installs them, one-click installs first, keeping each group's order.
    func sections(_ items: [AppCheckResult]) -> [UpdateSection] {
        Dictionary(grouping: items) { $0.updateGroup(homebrew: settings.homebrewHandling) ?? (isDone($0) ? .oneClick : .download) }
            .map { UpdateSection(group: $0.key, results: $0.value) }
            .sorted { $0.group < $1.group }
    }

    /// Updates Apple installs. Burnish hands them over in one trip rather than one per app.
    var appStoreUpdates: [AppCheckResult] {
        outdated.filter { if case .openAppStore = action(for: $0) { true } else { false } }
    }

    /// Update All has something to do: an install Burnish can run, or App Store updates to hand over.
    var canUpdateAll: Bool { isOnline && batch == nil && (!updateAllCandidates.isEmpty || !appStoreUpdates.isEmpty || !vendorUpdates.isEmpty) }

    /// Something is being installed, or is about to be: Burnish mustn't restart itself now.
    var isBusy: Bool { isChecking || batch != nil || isUpdatingAutomatically || anyInstalling }

    /// An app is being swapped for its new copy, the one moment when quitting could leave it half done.
    /// While it reopens, the way back still has to be written down, so that counts too.
    var isReplacing: Bool {
        installStates.values.contains {
            switch $0 {
            case .running(.replacing), .running(.relaunching): true
            default: false
            }
        }
    }

    func isInstalling(_ result: AppCheckResult) -> Bool {
        if case .running = installStates[result.id] { return true }
        return false
    }

    var anyInstalling: Bool { installStates.values.contains { if case .running = $0 { true } else { false } } }

    /// "Using data from 23 Oct, 09:14" when offline.
    var offlineBanner: String? {
        guard !isOnline || caskDataOffline else { return nil }
        guard let caskDataDate else { return String(localized: "You're offline") }
        return String(localized: "Using data from \(caskDataDate.formatted(.dateTime.day().month(.abbreviated).hour().minute()))")
    }

    // MARK: Updating

    func update(_ result: AppCheckResult) async {
        // A second click can arrive before the button has gone.
        guard !isInstalling(result) else { return }
        switch action(for: result) {
        case .install:
            await install(result)
        case .replaceUnsignedCopy:
            // The main window asks; the pop-up closes itself when it loses the focus.
            reveal(result)
            askingToReplace = result
            WindowOpener.shared.request("main")
            WindowFront.bring(id: "main")
        case .openAppStore(let url):
            if let url { NSWorkspace.shared.open(url) }
        case .openDownloadPage(let url, _):
            if let url { NSWorkspace.shared.open(url) }
        case .openUpdater(let updater):
            NSWorkspace.shared.open(updater.url)
        case .brewUpgrade(let token):
            installStates[result.id] = .running(.replacing)
            do {
                try await engine.brewUpgrade(result, token: token)
                installStates[result.id] = .done(relaunched: false)
                await recheck(result)
            } catch {
                installStates[result.id] = .failed(error.errorDescription ?? String(localized: "brew upgrade failed"))
            }
            history = await engine.history()
        case .managedByHomebrew, .none:
            break
        }
    }

    /// After an update stopped for a reason that may have passed: looks at the app afresh, then
    /// installs only if there's still something newer.
    func tryAgain(_ result: AppCheckResult) async {
        guard !isInstalling(result), batch == nil else { return }
        installStates[result.id] = nil
        await recheck(result)
        guard let fresh = results.first(where: { $0.id == result.id }), fresh.status.isOutdated else { return }
        await update(fresh)
    }

    /// Installs everything Burnish can, then hands the rest to the App Store and to each
    /// developer's own updater, opening each one once.
    func updateAll() async {
        guard batch == nil else { return }
        await run(updateAllCandidates)
        if !appStoreUpdates.isEmpty { openAppStoreUpdates() }
        for updater in vendorUpdates { NSWorkspace.shared.open(updater.url) }
    }

    /// Installs the ticked updates and nothing else.
    func updateTicked() async {
        guard batch == nil, isOnline else { return }
        await run(tickedUpdates)
    }

    /// One app at a time, so only one download and one "didn't quit" question is ever up.
    private func run(_ updates: [AppCheckResult]) async {
        guard !updates.isEmpty else { return }
        batch = UpdateBatch(ids: updates.map(\.id))
        for id in updates.map(\.id) {
            // Asked again when its turn comes: it may have been updated or ignored meanwhile.
            // A check going on meanwhile can also have found a major upgrade, which is never part of a run.
            if let result = results.first(where: { $0.id == id }), !isInstalling(result),
               result.includedInUpdateAll(homebrew: settings.homebrewHandling) {
                await update(result)
            }
            batch?.finished += 1
            // Without the permission every other app would be quit, refused and reopened for nothing.
            if wasRefusedPermission(id) { break }
        }
        batch = nil
    }

    private func wasRefusedPermission(_ id: String) -> Bool {
        if case .refused(let refusal)? = installStates[id] { return refusal.rule == .appManagement }
        return false
    }

    /// In the run going on now, and its turn hasn't come.
    func isWaiting(_ result: AppCheckResult) -> Bool {
        guard let batch, let place = batch.ids.firstIndex(of: result.id) else { return false }
        return place >= batch.finished && !isInstalling(result)
    }

    /// The vendor updaters with something waiting, each once.
    var vendorUpdates: [VendorUpdater] {
        var seen = Set<String>()
        return outdated.compactMap { result -> VendorUpdater? in
            guard case let .openUpdater(updater) = action(for: result), seen.insert(updater.path).inserted else { return nil }
            return updater
        }
    }

    /// One App Store update opens its own page; several open the Updates page, where Apple's Update
    /// All installs them together.
    func openAppStoreUpdates() {
        let pending = appStoreUpdates
        if pending.count == 1, case .openAppStore(let url?) = action(for: pending[0]) {
            NSWorkspace.shared.open(url)
        } else if !pending.isEmpty {
            NSWorkspace.shared.open(AppStoreSource.updatesPage)
        }
    }

    private func install(_ result: AppCheckResult) async {
        guard isOnline else { return }
        let id = result.id
        installStates[id] = .running(.downloading(received: 0, total: nil))
        let outcome = await engine.install(result, progress: progressHandler(id), askToQuit: Self.askToQuitHandler)
        await finish(result, outcome)
    }

    /// The person read the warning and chose to go on. Decided afresh: the list may have changed
    /// while the question was up.
    func replaceUnsignedCopy(_ asked: AppCheckResult) async {
        guard isOnline, let result = results.first(where: { $0.id == asked.id }), !isInstalling(result), !isWaiting(result),
              case .replaceUnsignedCopy(let release) = action(for: result) else { return }
        let id = result.id
        installStates[id] = .running(.downloading(received: 0, total: nil))
        let outcome = await engine.install(result, replacingUnsignedCopy: release, progress: progressHandler(id), askToQuit: Self.askToQuitHandler)
        await finish(result, outcome)
    }

    // MARK: Automatic updates

    /// Whether the app is open right now. Walks every running application, so views ask once
    /// and pass the answer in rather than asking on every render.
    func isRunning(_ result: AppCheckResult) -> Bool {
        let url = result.app.url.standardizedFileURL
        return NSWorkspace.shared.runningApplications.contains { $0.bundleURL?.standardizedFileURL == url }
    }

    func autoUpdateDecision(for result: AppCheckResult, isRunning: Bool? = nil) -> AutoUpdatePolicy.Decision {
        if wasPutBack(result) { return .skip(String(localized: "You put back an earlier version")) }
        // A package inside a disk image only shows itself once it's opened.
        if let version = result.status.candidate?.displayVersion, history.openedInInstaller(version: version, for: result.app.bundleID) {
            return .skip(String(localized: "It opens in Apple's Installer, so it waits for you"))
        }
        return AutoUpdatePolicy.decide(
            result, settings: settings, rule: appRules.rule(for: result.app.bundleID),
            firstSeen: result.status.candidate.flatMap { history.firstSeen(version: $0.displayVersion, for: result.app.bundleID) },
            isRunning: isRunning ?? self.isRunning(result)
        )
    }

    /// Installs what the policy allows, one app at a time, never asking anything: an app that
    /// is open, or was opened meanwhile, simply waits for next time. Returns the names it updated.
    private func runAutomaticUpdates() async -> [String] {
        guard isOnline, !isConstrained, batch == nil else { return [] }
        isUpdatingAutomatically = true
        defer { isUpdatingAutomatically = false }
        var updated: [String] = []
        for id in outdated.map(\.id) {
            // Asked again when its turn comes: the person may have updated or ignored it meanwhile.
            guard let result = results.first(where: { $0.id == id }), result.status.isOutdated,
                  !isInstalling(result), !isWaiting(result), autoUpdateDecision(for: result) == .install else { continue }
            installStates[result.id] = .running(.downloading(received: 0, total: nil))
            let outcome = await engine.install(result, automatic: true, progress: progressHandler(result.id), askToQuit: { _ in .cancel })
            await finish(result, outcome)
            if case .installed = outcome { updated.append(result.app.name) }
            if wasRefusedPermission(id) { break }
        }
        return updated
    }

    /// The version Burnish can put back: the one its latest update of this app replaced, while
    /// that copy is still in the Trash and the app is still on the version Burnish installed.
    func restorableVersion(_ result: AppCheckResult) -> String? {
        guard !isInstalling(result), !isWaiting(result), case let .updated(from, to, copy?, _, _)? = history.latestUpdate(for: result.app.bundleID)?.kind,
              result.app.version.display == to, FileManager.default.fileExists(atPath: copy) else { return nil }
        return from
    }

    func restore(_ result: AppCheckResult, skippingNewer: Bool) async {
        guard !isInstalling(result), !isWaiting(result) else { return }
        let id = result.id
        let tab = selectedTab
        selectedID = id
        installStates[id] = .running(.replacing)
        let outcome = await engine.restore(result, skippingNewer: skippingNewer, progress: progressHandler(id), askToQuit: Self.askToQuitHandler)
        await finish(result, outcome)
        guard case .installed = outcome else { return }
        // A "Done" here would hide the button of the update it's offered again.
        installStates[id] = nil
        tickedAgain.remove(id)
        follow(id, from: tab)
    }

    /// Goes along when the app being looked at moves to another list, so it never seems to vanish.
    /// Someone who picked another app or list meanwhile stays where they are.
    func follow(_ id: String, from tab: StatusTab) {
        guard selectedID == id, selectedTab == tab, let result = results.first(where: { $0.id == id }) else { return }
        selectedTab = result.status.tab
    }

    /// The version that was put back, when that's why the newer one is skipped; nil when the person
    /// skipped it themselves.
    func putBackVersion(_ result: AppCheckResult) -> String? {
        guard case .ignored(.version(let skipped), _) = result.status else { return nil }
        guard let last = history.latestPutBack(for: result.app.bundleID), StatusDecider.sameVersion(last.over, skipped) else { return nil }
        return last.to
    }

    private func progressHandler(_ id: String) -> @Sendable (InstallPhase) -> Void {
        { [weak self] phase in
            Task { @MainActor in
                guard let self, case .running = self.installStates[id] else { return }
                self.installStates[id] = .running(phase)
            }
        }
    }

    private static let askToQuitHandler: @Sendable (String) async -> QuitDecision = { name in
        await MainActor.run { askToQuit(name) }
    }

    private func finish(_ result: AppCheckResult, _ outcome: InstallOutcome) async {
        let id = result.id
        switch outcome {
        case .installed(_, let relaunched):
            installStates[id] = .done(relaunched: relaunched)
            // It replaced an app, so the permission is there.
            needsAppManagement = false
            AppIcons.forget(result.app.url)
            IconTint.forget(result.app.url)
            await recheck(result)
        case .openedInInstaller:
            installStates[id] = .openedInstaller
        case .handedOver(let file):
            installStates[id] = .handedOver(file)
        case .refused(let refusal):
            if refusal.rule == .appManagement { needsAppManagement = true }
            installStates[id] = .refused(refusal)
        case .cancelled:
            installStates[id] = nil
        }
        history = await engine.history()
    }

    /// Rule 6: the app didn't quit within 10 seconds, so the person decides. Never force-quit.
    static func askToQuit(_ name: String) -> QuitDecision {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = String(localized: "\(name) didn't quit")
        alert.informativeText = String(localized: "It may have unsaved work. Save it and quit \(name) yourself, then choose Try Again.")
        alert.addButton(withTitle: String(localized: "Try Again"))
        alert.addButton(withTitle: String(localized: "Cancel Update"))
        return alert.runModal() == .alertFirstButtonReturn ? .tryAgain : .cancel
    }

    // MARK: Ignore rules

    func ignoreVersion(_ result: AppCheckResult) async {
        guard let candidate = result.status.candidate else { return }
        await engine.store.update(.ignoreRules, default: IgnoreRules()) { $0.versions[result.app.bundleID] = candidate.displayVersion }
        var changed = result
        changed.status = .ignored(.version(candidate.displayVersion), candidate)
        forgetOutcome(result)
        replace(changed)
    }

    func ignoreApp(_ result: AppCheckResult) async {
        await engine.store.update(.ignoreRules, default: IgnoreRules()) { $0.apps.insert(result.app.bundleID) }
        var changed = result
        changed.status = .ignored(.app, result.status.candidate)
        forgetOutcome(result)
        replace(changed)
    }

    /// An ignored app has no use for the button or the refusal of its last try.
    private func forgetOutcome(_ result: AppCheckResult) {
        if !isInstalling(result) { installStates[result.id] = nil }
    }

    func stopIgnoring(_ result: AppCheckResult) async {
        await engine.store.update(.ignoreRules, default: IgnoreRules()) {
            $0.apps.remove(result.app.bundleID)
            $0.versions[result.app.bundleID] = nil
        }
        // What the last check found shows at once; looking again can take seconds, and until then
        // the button would seem dead.
        let tab = selectedTab
        if let candidate = result.status.candidate {
            installStates[result.id] = nil
            var changed = result
            changed.status = .outdated(candidate)
            replace(changed)
            follow(result.id, from: tab)
        }
        let now = selectedTab
        await recheck(result)
        follow(result.id, from: now)
    }

    // MARK: Per-app rules

    func setRule(_ rule: AppRule, for result: AppCheckResult) async {
        appRules.set(rule, for: result.app.bundleID)
        let rules = appRules
        await engine.store.save(rules, .appRules)
        await recheck(result)
    }

    // MARK: Match corrections

    func confirmMatch(_ result: AppCheckResult, token: String) async {
        await engine.store.update(.userOverrides, default: MatchOverrides()) {
            $0.chosen[result.app.bundleID] = token
            $0.noCask.remove(result.app.bundleID)
        }
        await recheck(result)
    }

    func rejectMatch(_ result: AppCheckResult) async {
        guard let token = result.match?.token else { return }
        await engine.store.update(.userOverrides, default: MatchOverrides()) {
            $0.rejected[result.app.bundleID, default: []].insert(token)
            if $0.chosen[result.app.bundleID] == token { $0.chosen[result.app.bundleID] = nil }
        }
        await recheck(result)
    }

    func reportWrongMatch(_ result: AppCheckResult) {
        NSWorkspace.shared.open(WrongMatchReport.url(for: result))
    }

    /// A ready-made issue for a download Burnish couldn't open, with the file facts the installer kept.
    func reportInstall(_ result: AppCheckResult, refusal: InstallRefusal) {
        let os = ProcessInfo.processInfo.operatingSystemVersion
        let system = "macOS \(os.majorVersion).\(os.minorVersion).\(os.patchVersion), \(isAppleSilicon ? "Apple silicon" : "Intel")"
        let burnish = "\(Bundle.main.shortVersion) (\(Bundle.main.buildNumber))"
        NSWorkspace.shared.open(InstallReport.url(for: result, refusal: refusal, burnish: burnish, system: system))
    }

    // MARK: Feeds the person adds

    func userFeed(for result: AppCheckResult) -> CommunityFeed? { userFeeds.byApp[result.app.bundleID] }

    func addFeed(_ feed: CommunityFeed, for result: AppCheckResult) async {
        userFeeds.byApp[result.app.bundleID] = feed
        let feeds = userFeeds
        await engine.store.save(feeds, .userFeeds)
        await recheck(result)
    }

    func removeFeed(for result: AppCheckResult) async {
        userFeeds.byApp[result.app.bundleID] = nil
        let feeds = userFeeds
        await engine.store.save(feeds, .userFeeds)
        await recheck(result)
    }

    /// Offers the feed to everyone: a ready-made issue with the line the community file needs.
    func shareFeed(_ result: AppCheckResult) {
        guard let feed = userFeed(for: result) else { return }
        NSWorkspace.shared.open(FeedSuggestion.url(for: result, feed: feed))
    }

    // MARK: Animation for the menu bar icon while checking

    private func startAnimation() {
        animationTimer?.invalidate()
        animationTimer = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.animationFrame += 1 }
        }
    }

    private func stopAnimation() {
        animationTimer?.invalidate()
        animationTimer = nil
        animationFrame = 0
    }

    func markOnboardingDone() {
        settings.hasCompletedOnboarding = true
    }

    // MARK: Showing an app

    /// Points the main window at this app's details; the caller brings the window up. With
    /// `promptForFeed`, the details open straight onto Add Update Feed.
    func reveal(_ result: AppCheckResult, promptForFeed: Bool = false) {
        // A search could be hiding it.
        search = nil
        selectedTab = result.status.tab
        selectedID = result.id
        if promptForFeed { feedPromptID = result.id }
    }
}

/// A run of updates, one after another.
struct UpdateBatch {
    let ids: [String]
    var finished = 0
}

struct UpdateSection: Identifiable {
    let group: UpdateGroup
    let results: [AppCheckResult]
    var id: UpdateGroup { group }
}
