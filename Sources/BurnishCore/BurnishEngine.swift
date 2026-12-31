import CaskIndex
import Foundation
import Installer
import Inventory
import Net
import Store
import UpdateSources

/// Burnish's moving parts wired together. The app and the CLI each make one.
public final class BurnishEngine: Sendable {
    public static let bundleID = "io.github.enigmaticzee.Burnish"
    public static let lastReportKey = StoreKey<CheckReport>("last-report.json")

    public let client: HTTPClient
    public let store: StateStore
    public let caskStore: CaskDataStore
    public let checker: UpdateChecker
    public let community: CommunityOverrides

    public init(directory: URL = StateStore.defaultDirectory, client: HTTPClient = URLSessionHTTPClient(), system: SystemVersion = .current) {
        self.client = client
        store = StateStore(directory: directory)
        caskStore = CaskDataStore(directory: directory.appendingPathComponent("Homebrew", isDirectory: true), client: client)
        checker = UpdateChecker(client: client, caskStore: caskStore, system: system)
        community = CommunityOverrides(client: client, store: store)
    }

    public var downloadsDirectory: URL { store.directory.appendingPathComponent("Downloads", isDirectory: true) }
    /// The person's settings with anything their organisation enforces applied on top.
    public func settings() async -> Settings {
        ManagedSettings.apply(to: await store.load(.settings, default: Settings())).settings
    }

    public var earlierVersions: EarlierVersions {
        EarlierVersions(directory: store.directory.appendingPathComponent("Earlier Versions", isDirectory: true))
    }

    private func roots(for settings: Settings) -> [URL] {
        var roots = [AppInventory.systemApplications]
        if settings.scanUserApplications { roots.append(AppInventory.userApplications) }
        return roots
    }

    /// Reads apps the way a check does. Burnish updates itself with Sparkle, so it leaves itself out.
    private var inventory: AppInventory { AppInventory(excludedBundleIDs: [Self.bundleID]) }

    /// Scans the app folders.
    public func scan(settings: Settings) -> InventoryResult {
        inventory.scan(roots: roots(for: settings))
    }

    /// Scan, check every app, remember the report: the CLI's one-shot check. The app runs the same
    /// steps itself in `AppModel.check`, with the scan off the main thread and progress shown in
    /// between, so a step added here wants adding there too.
    public func runCheck(onResult: @escaping @Sendable (AppCheckResult) async -> Void = { _ in }) async -> CheckReport {
        earlierVersions.prune()
        await AppInstaller.prunePackages(in: downloadsDirectory)
        let settings = await settings()
        let found = scan(settings: settings)
        var apps = found.apps
        if settings.homebrewHandling == .hide { apps.removeAll(where: \.isManagedByHomebrew) }
        let report = await check(apps, settings: settings, homebrewPackages: found.caskroom.withoutApps, onResult: onResult)
        await store.save(report, Self.lastReportKey)
        await store.update(.appState, default: AppState()) { $0.lastCheck = report.finishedAt }
        return report
    }

    public func check(_ apps: [InstalledApp], settings: Settings, homebrewPackages: Set<String> = [],
                      onResult: @escaping @Sendable (AppCheckResult) async -> Void = { _ in }) async -> CheckReport {
        // The rule files and the community file don't depend on each other, so they're read together.
        async let ignoreRules = store.load(.ignoreRules, default: IgnoreRules())
        async let userOverrides = store.load(.userOverrides, default: MatchOverrides())
        async let appRules = store.load(.appRules, default: AppRules())
        async let userFeeds = store.load(.userFeeds, default: UserFeeds())
        async let contributed = communityContents(settings: settings)
        let options = CheckOptions(
            appStoreLookups: settings.appStoreLookups,
            ignoreRules: await ignoreRules,
            userOverrides: await userOverrides,
            communityOverrides: await contributed.overrides,
            appRules: await appRules,
            communityFeeds: Self.feeds(community: await contributed.feeds, user: await userFeeds),
            homebrewPackages: homebrewPackages,
            hidesHomebrewApps: settings.homebrewHandling == .hide
        )
        let report = await checker.check(apps, options: options, onResult: onResult)
        let found = report.results.filter(\.status.isOutdated).compactMap { result in
            result.status.candidate.map { (result.app.bundleID, $0) }
        }
        if !found.isEmpty {
            await store.update(.history, default: UpdateHistory()) { history in
                for (bundleID, candidate) in found {
                    history.noteFound(version: candidate.displayVersion, source: candidate.source.rawValue, for: bundleID)
                }
            }
        }
        return report
    }

    /// What the community file contributes, read once per check; nothing when the setting is off.
    private func communityContents(settings: Settings) async -> CommunityOverrides.Contents {
        settings.communityOverrides ? await community.contents() : .empty
    }

    /// Community feeds, with the person's own feeds on top: theirs win for the same app.
    static func feeds(community: [String: CommunityFeed], user: UserFeeds) -> [String: CommunityFeed] {
        var feeds = community
        for (bundleID, var feed) in user.byApp {
            feed.addedByUser = true
            feeds[bundleID] = feed
        }
        return feeds
    }

    public func lastReport() async -> CheckReport? {
        await store.load(Self.lastReportKey)
    }

    /// Re-checks one app after an install, an ignore change or a match correction.
    public func recheck(_ app: InstalledApp, settings: Settings) async -> AppCheckResult? {
        let fresh = inventory.readApp(at: app.url).map { found -> InstalledApp in
            var copy = found
            copy.caskroomToken = app.caskroomToken
            return copy
        }
        guard let fresh else { return nil }
        return await check([fresh], settings: settings).results.first
    }

    /// The cask list for the "pick a different cask" sheet.
    public func catalog() async -> CaskCatalog? {
        if let catalog = await checker.catalog { return catalog }
        return try? await caskStore.load().catalog
    }

    /// Lets go of the parsed cask list between checks to keep idle memory low.
    public func releaseCaches() async {
        await caskStore.releaseMemory()
        await checker.releaseCatalog()
    }

    // MARK: Installing

    public func install(
        _ result: AppCheckResult,
        automatic: Bool = false,
        replacingUnsignedCopy replacement: Release? = nil,
        progress: @escaping @Sendable (InstallPhase) -> Void,
        askToQuit: @escaping @Sendable (String) async -> QuitDecision
    ) async -> InstallOutcome {
        guard let candidate = result.status.candidate else {
            return .refused(InstallRefusal(.manualOnly, String(localized: "There's no update to install"), downloadPage: result.downloadPage))
        }
        var release = replacement ?? candidate.release
        if release.downloadPage == nil { release.downloadPage = result.downloadPage }
        // The names Homebrew installs the app under, remembered with the result so no catalogue is reloaded here.
        let expected = result.cask?.appNames ?? []
        let installer = AppInstaller(environment: .live(client: client, workDirectory: downloadsDirectory))
        var outcome = await installer.install(
            InstallRequest(app: result.app, release: release, expectedAppNames: expected, replacesUnsignedCopy: replacement != nil,
                           leavesOpenAppAlone: automatic),
            progress: progress, askToQuit: askToQuit
        )
        let version = candidate.displayVersion
        switch outcome {
        case .installed(var oldCopy, let relaunched):
            if replacement != nil {
                // The old copy stays in the Trash. Put Back can't return it: nobody vouches for it.
                await record(.updated(from: result.app.version.display, to: version, previousCopy: nil, automatic: false,
                                      checks: [Hallmark.Kind.source, .checksum, .gatekeeper, .runsHere].map(\.rawValue)), for: result)
                break
            }
            // Out of the Trash and into Burnish's folder, when the person wants a longer way back.
            if let copy = oldCopy, await settings().keepEarlierVersions {
                oldCopy = (try? earlierVersions.keep(copy, bundleID: result.app.bundleID)) ?? copy
                outcome = .installed(oldCopy: oldCopy, relaunched: relaunched)
            }
            await record(.updated(from: result.app.version.display, to: version, previousCopy: oldCopy?.path,
                                  automatic: automatic, checks: result.installChecks(release).map(\.rawValue)), for: result)
        case .openedInInstaller:
            await record(.handedOff(version: version, to: "installer"), for: result)
        case .handedOver:
            await record(.handedOff(version: version, to: "downloads"), for: result)
        case .refused(let refusal):
            await record(.refused(version: version, reason: refusal.message), for: result)
        case .cancelled:
            break
        }
        return outcome
    }

    /// Puts back the version Burnish replaced in its latest update of this app.
    /// `skippingNewer` is the person's answer to whether the newest version should be skipped: the one
    /// on offer, or the one they leave when nothing newer is out.
    public func restore(
        _ result: AppCheckResult,
        skippingNewer: Bool,
        progress: @escaping @Sendable (InstallPhase) -> Void,
        askToQuit: @escaping @Sendable (String) async -> QuitDecision
    ) async -> InstallOutcome {
        let history = await store.load(.history, default: UpdateHistory())
        guard case let .updated(from, to, previousCopy?, _, _)? = history.latestUpdate(for: result.app.bundleID)?.kind else {
            return .refused(InstallRefusal(.previousCopy, String(localized: "There's no earlier version to put back"), downloadPage: nil))
        }
        let installer = AppInstaller(environment: .live(client: client, workDirectory: downloadsDirectory))
        let outcome = await installer.restore(RestoreRequest(app: result.app, previousCopy: URL(fileURLWithPath: previousCopy)),
                                              progress: progress, askToQuit: askToQuit)
        if case .installed(let newerCopy, _) = outcome {
            await record(.restored(to: from, from: to, replacedCopy: newerCopy?.path, offered: result.status.candidate?.displayVersion), for: result)
            let newest = result.status.candidate?.displayVersion ?? to
            if skippingNewer { await store.update(.ignoreRules, default: IgnoreRules()) { $0.versions[result.app.bundleID] = newest } }
        }
        return outcome
    }

    public func brewUpgrade(_ result: AppCheckResult, token: String) async throws(BrewUpgrader.Failure) {
        try await BrewUpgrader().upgrade(token: token)
        if let version = result.status.candidate?.displayVersion {
            await record(.handedOff(version: version, to: "homebrew"), for: result)
        }
    }

    public func history() async -> UpdateHistory {
        await store.load(.history, default: UpdateHistory())
    }

    private func record(_ kind: HistoryEvent.Kind, for result: AppCheckResult) async {
        await store.update(.history, default: UpdateHistory()) { $0.record(kind, for: result.app.bundleID) }
    }

    /// Fetches a Sparkle `releaseNotesLink` (the app's own feed host) and sanitises it.
    public func releaseNotes(at url: URL) async -> ReleaseNotesDocument? {
        guard url.scheme == "https", let response = try? await client.get(url, headers: [:], timeout: 10), response.isSuccess,
              response.body.count < 1_000_000 else { return nil }
        let text = String(decoding: response.body, as: UTF8.self)
        let type = response.header("Content-Type")?.lowercased() ?? ""
        let doc = type.contains("text/plain") ? ReleaseNotesDocument.plainText(text) : ReleaseNotesDocument.html(text)
        return doc.isEmpty ? nil : doc
    }
}
