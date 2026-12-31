import AppKit
import Observation
import os
import Sparkle

/// Burnish's own updates, via Sparkle. Looks at the appcast attached to the latest GitHub release
/// shortly after launch and about once a day after that (if the person leaves that on), and says so
/// when there's a new version. Nothing is downloaded or installed until the person chooses to, and
/// then only if it's signed with Burnish's key.
@MainActor
@Observable
final class SelfUpdater {
    static let shared = SelfUpdater()

    @ObservationIgnored private let controller: SPUStandardUpdaterController
    @ObservationIgnored private let asker = AskFirst()

    /// The new version of Burnish that's waiting for an answer.
    private(set) var available: String?

    /// Called once for each new version found in the background.
    @ObservationIgnored var announce: (String) -> Void = { _ in }
    /// Kept between launches, so "Remind Me Later" isn't followed by a notification at every launch.
    @ObservationIgnored private var announced: String? {
        get { UserDefaults.standard.string(forKey: "announcedBurnishVersion") }
        set { UserDefaults.standard.set(newValue, forKey: "announcedBurnishVersion") }
    }

    var automaticallyChecks: Bool {
        didSet { controller.updater.automaticallyChecksForUpdates = automaticallyChecks }
    }

    private init() {
        // Up to 1.0.0 Burnish installed its own updates unasked, and saved that as a preference.
        UserDefaults.standard.removeObject(forKey: "SUAutomaticallyUpdate")
        // Tests, off-screen renders and sample windows must not start a real updater.
        let start = Notifier.available && !CommandLine.arguments.contains("--render-previews") && !CommandLine.arguments.contains("--demo-window")
        controller = SPUStandardUpdaterController(startingUpdater: start, updaterDelegate: asker, userDriverDelegate: asker)
        automaticallyChecks = controller.updater.automaticallyChecksForUpdates
        asker.found = { [weak self] in self?.found($0, asked: $1) }
        if start && automaticallyChecks {
            // Sparkle skips the very first launch and then waits a day between checks; also check
            // shortly after every launch so word of a new version arrives promptly.
            DispatchQueue.main.asyncAfter(deadline: .now() + 10) { [controller] in
                // The daily check may have just found something; that one is still waiting for its answer.
                if !controller.updater.sessionInProgress { controller.updater.checkForUpdatesInBackground() }
            }
        }
    }

    /// `asked` when the person is looking for it themselves: Sparkle's window tells them.
    func found(_ version: String?, asked: Bool = false) {
        available = version
        guard let version, version != announced else { return }
        announced = version
        Logger(subsystem: "io.github.enigmaticzee.Burnish", category: "self-update").log("Burnish \(version, privacy: .public) is out; waiting for an answer")
        if !asked { announce(version) }
    }

    /// Set by the app so an update never restarts Burnish in the middle of installing someone else's.
    var isBusy: () -> Bool {
        get { asker.isBusy }
        set { asker.isBusy = newValue }
    }

    /// Shows what's new, with Install, Remind Me Later and Skip; or says Burnish is up to date.
    func checkForUpdates() {
        NSApp.activate(ignoringOtherApps: true)
        controller.checkForUpdates(nil)
    }

    /// "Burnish is now version 0.2.0" once, after Sparkle has replaced the app.
    static func versionJustUpdatedTo() -> String? {
        let current = Bundle.main.shortVersion
        let defaults = UserDefaults.standard
        let previous = defaults.string(forKey: "lastRunVersion")
        defaults.set(current, forKey: "lastRunVersion")
        guard let previous, previous != current, !current.isEmpty else { return nil }
        return current
    }
}

/// A version found in the background is announced quietly instead of opening Sparkle's window over
/// whatever the person is doing; that window opens when they ask to see it. Once they choose to
/// install, the restart waits while Burnish is checking or installing another app's update.
@MainActor
final class AskFirst: NSObject, SPUUpdaterDelegate, SPUStandardUserDriverDelegate {
    var isBusy: () -> Bool = { false }
    var found: (_ version: String?, _ asked: Bool) -> Void = { _, _ in }
    private var waiting: Task<Void, Never>?

    nonisolated var supportsGentleScheduledUpdateReminders: Bool { true }

    nonisolated func standardUserDriverShouldHandleShowingScheduledUpdate(_ update: SUAppcastItem, andInImmediateFocus immediateFocus: Bool) -> Bool { false }

    nonisolated func standardUserDriverWillHandleShowingUpdate(_ handleShowingUpdate: Bool, forUpdate update: SUAppcastItem, state: SPUUserUpdateState) {
        let version = update.displayVersionString, asked = state.userInitiated
        // Sparkle calls its delegates on the main thread.
        MainActor.assumeIsolated { found(version, asked) }
    }

    func updater(_ updater: SPUUpdater, userDidMake choice: SPUUserUpdateChoice, forUpdate updateItem: SUAppcastItem, state: SPUUserUpdateState) {
        // "Remind Me Later" keeps the note in the menu bar; Skip takes it away.
        if choice == .skip { found(nil, true) }
    }

    func updaterDidNotFindUpdate(_ updater: SPUUpdater) {
        found(nil, true)
    }

    func updater(_ updater: SPUUpdater, shouldPostponeRelaunchForUpdate item: SUAppcastItem, untilInvokingBlock install: @escaping () -> Void) -> Bool {
        guard isBusy() else { return false }
        // Sparkle calls this on the main thread and wants the block run there too.
        nonisolated(unsafe) let install = install
        waiting?.cancel()
        waiting = Task { @MainActor [weak self] in
            while let self, self.isBusy() {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                if Task.isCancelled { return }
            }
            install()
        }
        return true
    }
}
