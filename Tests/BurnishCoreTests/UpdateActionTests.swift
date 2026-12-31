import CaskIndex
import Foundation
import Installer
import Inventory
import Store
import Testing
import UpdateSources
import Versions
@testable import BurnishCore

func outdated(_ app: InstalledApp, release: Release, major: Bool = false) -> AppCheckResult {
    AppCheckResult(app: app, status: .outdated(UpdateCandidate(release: release, isMajorUpgrade: major)), decidedBy: release.source)
}

let downloadable = Release(source: .homebrew, version: VersionPair(short: "2.0"), basis: .shortVersion,
                           downloadURL: URL(string: "https://example.com/a.zip"), downloadPage: URL(string: "https://example.com"))

@Suite struct UpdateActionTests {
    @Test func signedDirectDownloadInstalls() {
        let r = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: downloadable)
        #expect(r.action(homebrew: .showOnly) == .install)
        #expect(r.includedInUpdateAll(homebrew: .showOnly))
    }

    @Test func majorUpgradesAreNeverInUpdateAll() {
        let r = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: downloadable, major: true)
        #expect(r.action(homebrew: .showOnly) == .install, "still updatable one at a time")
        #expect(!r.includedInUpdateAll(homebrew: .showOnly))
    }

    @Test func updatesGroupByWhoInstallsThem() {
        let tool = makeApp("Tool", "com.x.tool", "1.0")
        #expect(outdated(tool, release: downloadable).updateGroup(homebrew: .showOnly) == .oneClick)
        #expect(outdated(tool, release: downloadable, major: true).updateGroup(homebrew: .showOnly) == .majorUpgrade)
        let store = Release(source: .appStore, version: VersionPair(short: "2.0"), basis: .shortVersion)
        #expect(outdated(makeApp("Paste", "com.x.paste", "1.0", appStore: true), release: store).updateGroup(homebrew: .showOnly) == .elsewhere)
        var page = downloadable
        page.downloadURL = nil
        #expect(outdated(tool, release: page).updateGroup(homebrew: .showOnly) == .download)
        var brewed = tool
        brewed.caskroomToken = "tool"
        #expect(outdated(brewed, release: downloadable).updateGroup(homebrew: .showOnly) == .elsewhere)
        #expect(outdated(brewed, release: downloadable).updateGroup(homebrew: .upgradeWithBrew) == .oneClick)
        #expect(AppCheckResult(app: tool, status: .upToDate(note: nil), decidedBy: nil).updateGroup(homebrew: .showOnly) == nil)
    }

    @Test func onlyTickedUpdatesGoInAndNeverAMajorUpgrade() {
        let kept = outdated(makeApp("Kept", "com.x.kept", "1.0"), release: downloadable)
        let skipped = outdated(makeApp("Skipped", "com.x.skipped", "1.0"), release: downloadable)
        let major = outdated(makeApp("Major", "com.x.major", "1.0"), release: downloadable, major: true)
        let store = outdated(makeApp("Store", "com.x.store", "1.0", appStore: true), release: downloadable)
        let current = AppCheckResult(app: makeApp("Current", "com.x.current", "2.0"), status: .upToDate(note: nil), decidedBy: nil)
        let all = [kept, skipped, major, store, current]
        #expect(all.ticked(homebrew: .showOnly, unticked: []).map(\.id) == [kept.id, skipped.id])
        #expect(all.ticked(homebrew: .showOnly, unticked: [skipped.id]).map(\.id) == [kept.id])
        #expect(all.ticked(homebrew: .showOnly, unticked: [kept.id, skipped.id]).isEmpty)
    }

    @Test func appStoreOpensTheStore() {
        let store = Release(source: .appStore, version: VersionPair(short: "2.0"), basis: .shortVersion, downloadPage: URL(string: "macappstore://apps.apple.com/app/id1"))
        let r = outdated(makeApp("Paste", "com.x.paste", "1.0", appStore: true), release: store)
        #expect(r.action(homebrew: .showOnly) == .openAppStore(URL(string: "macappstore://apps.apple.com/app/id1")))
        #expect(!r.includedInUpdateAll(homebrew: .showOnly))
    }

    @Test func homebrewManagedAppsFollowTheSetting() {
        var app = makeApp("Code", "com.microsoft.VSCode", "1.0")
        app.caskroomToken = "visual-studio-code"
        let r = outdated(app, release: downloadable)
        #expect(r.action(homebrew: .showOnly) == .managedByHomebrew(token: "visual-studio-code"))
        #expect(!r.includedInUpdateAll(homebrew: .showOnly))
        #expect(r.action(homebrew: .upgradeWithBrew) == .brewUpgrade(token: "visual-studio-code"))
        #expect(r.includedInUpdateAll(homebrew: .upgradeWithBrew))
    }

    @Test func unsignedAppsOnlyGetTheDownloadPage() {
        let app = InstalledApp(bundleID: "local.x", name: "Mine", url: URL(fileURLWithPath: "/Applications/Mine.app"),
                               version: VersionPair(short: "1.0"), signature: CodeSignature(kind: .adHoc))
        let r = outdated(app, release: downloadable)
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("expected download page"); return }
        #expect(!r.includedInUpdateAll(homebrew: .showOnly))
    }

    @Test func informationalAndManualUpdatesOpenThePage() {
        var info = downloadable
        info.isInformational = true
        guard case .openDownloadPage = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: info).action(homebrew: .showOnly) else {
            Issue.record("expected download page"); return
        }
        var manual = downloadable
        manual.downloadURL = nil
        guard case .openDownloadPage = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: manual).action(homebrew: .showOnly) else {
            Issue.record("expected download page"); return
        }
    }

    @Test func noActionWhenNotOutdated() {
        let r = AppCheckResult(app: makeApp("Tool", "com.x.tool", "1.0"), status: .upToDate(note: nil))
        #expect(r.action(homebrew: .showOnly) == .none)
    }

    @Test func wrongMatchReportCarriesOnlyTheAppFacts() throws {
        var r = outdated(makeApp("Tool", "com.x.tool", "1.0", build: "10"), release: downloadable)
        r.match = CaskMatch(token: "tool", confidence: .high, evidence: [.bundleIDQuit])
        let url = WrongMatchReport.url(for: r)
        let components = try #require(URLComponents(url: url, resolvingAgainstBaseURL: false))
        #expect(url.absoluteString.hasPrefix("https://github.com/EnigmaticZee/Burnish/issues/new"))
        let body = try #require(components.queryItems?.first { $0.name == "body" }?.value)
        #expect(body.contains("com.x.tool"))
        #expect(body.contains("`tool`"))
        #expect(!body.contains("/Applications"), "no file paths or other personal data")
    }

    @Test func installReportCarriesTheFileFactsButNotTheDownloadLink() throws {
        var release = downloadable
        release.downloadURL = URL(string: "https://cdn.example.com/private/path/Tool-2.0.dmg?token=abc")
        let r = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: release)
        let refusal = InstallRefusal(.unpack, "The download couldn't be opened (tar)", downloadPage: nil,
                                     evidence: "Tool-2.0.dmg · 12 bytes · starts fd377a58 · read as tarXz")
        let url = InstallReport.url(for: r, refusal: refusal, burnish: "0.4.1-beta (37)", system: "macOS 27.0.1, Apple silicon")
        let components = try #require(URLComponents(url: url, resolvingAgainstBaseURL: false))
        let value = { (name: String) in components.queryItems?.first { $0.name == name }?.value ?? "" }
        #expect(value("labels") == "install")
        #expect(value("title").contains("com.x.tool"))
        let body = value("body")
        #expect(body.contains("starts fd377a58") && body.contains("unpack: The download couldn't be opened (tar)"))
        #expect(body.contains("cdn.example.com") && body.contains("Tool-2.0.dmg") && body.contains("0.4.1-beta (37)"))
        #expect(!body.contains("private/path") && !body.contains("token=abc"), "the download link stays out of a public issue")
    }

    @Test func feedsCanBeAddedForAppsTheCommunityCanHelpWith() throws {
        let r = AppCheckResult(app: makeApp("Tool", "com.x.tool", "1.0", build: "10"), status: .cantCheck(reason: "No update feed found"))
        #expect(r.canAddFeed)
        let feed = CommunityFeed(sparkle: URL(string: "https://example.com/appcast.xml"))
        let components = try #require(URLComponents(url: FeedSuggestion.url(for: r, feed: feed), resolvingAgainstBaseURL: false))
        let body = try #require(components.queryItems?.first { $0.name == "body" }?.value)
        #expect(body.contains("\"com.x.tool\": { \"sparkle\": \"https://example.com/appcast.xml\" }"), "ready to paste into the community file")
        #expect(!body.contains("/Applications"), "no file paths or other personal data")

        let apple = AppCheckResult(app: makeApp("Final Cut Pro", "com.apple.FinalCut", "12.0"), status: .cantCheck(reason: "Updated by Apple"))
        #expect(!apple.canAddFeed, "Apple's apps update through Apple")
        let fine = AppCheckResult(app: makeApp("Tool", "com.x.tool", "1.0"), status: .upToDate(note: nil))
        #expect(!fine.canAddFeed)
    }

    @Test func aFeedThePersonAddedIsReadButNeverInstalledFrom() {
        var release = downloadable
        release.addedByUser = true
        let r = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: release)
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("expected the download page"); return }
        #expect(r.hallmarks(homebrew: .showOnly).first?.title == "A feed you added")
    }
}

@Suite struct ReplacingUnsignedCopiesAction {
    private let checksum = String(repeating: "a", count: 64)

    private func copy(_ signature: CodeSignature = CodeSignature(kind: .other, teamID: nil, authority: "Somebody")) -> InstalledApp {
        InstalledApp(bundleID: "com.x.tool", name: "Tool", url: URL(fileURLWithPath: "/Applications/Tool.app"),
                     version: VersionPair(short: "1.0"), signature: signature)
    }

    private func homebrew(_ version: String = "2.0") -> Release {
        var release = downloadable
        release.version = VersionPair(short: version)
        release.sha256 = checksum
        release.caskToken = "tool"
        return release
    }

    @Test func offeredOnlyWithHomebrewsCheckedDownload() {
        var r = outdated(copy(), release: homebrew())
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("nothing vouches for the download"); return }
        r.replacement = homebrew()
        #expect(r.action(homebrew: .showOnly) == .replaceUnsignedCopy(homebrew()))
        r.replacement?.sha256 = nil
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("no checksum"); return }
        r.replacement = homebrew("1.9")
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("not the version shown"); return }
    }

    /// Only the feed's build number is newer: Homebrew's copy would be refused as the same version.
    @Test func notOfferedWhenHomebrewsCopyIsNoNewer() {
        var release = homebrew("1.0")
        release.source = .sparkle
        release.basis = .bundleVersion
        release.version = VersionPair(short: "1.0", build: "101")
        var r = outdated(copy(), release: release)
        r.replacement = homebrew("1.0")
        guard case .openDownloadPage = r.action(homebrew: .showOnly) else { Issue.record("it would warn, then refuse"); return }
    }

    @Test func alwaysAsksSoItIsNeverPartOfARun() {
        var r = outdated(copy(), release: homebrew())
        r.replacement = homebrew()
        #expect(!r.includedInUpdateAll(homebrew: .showOnly))
        #expect([r].ticked(homebrew: .showOnly, unticked: []).isEmpty)
        #expect(r.updateGroup(homebrew: .showOnly) == .asksFirst)
        var settings = Settings()
        settings.autoUpdate = true
        settings.autoUpdateWait = .none
        guard case .skip = AutoUpdatePolicy.decide(r, settings: settings, rule: AppRule(), firstSeen: nil, isRunning: false) else {
            Issue.record("never on its own"); return
        }
    }

    @Test func aSignedAppIsNeverOfferedIt() {
        var r = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: homebrew())
        r.replacement = homebrew()
        #expect(r.action(homebrew: .showOnly) == .install)
    }

    @Test func theMarksSayWhatIsDifferent() {
        var r = outdated(copy(), release: homebrew())
        r.replacement = homebrew()
        let marks = r.hallmarks(homebrew: .showOnly)
        #expect(marks.first { $0.kind == .sameDeveloper }?.state == .caution)
        #expect(marks.first { $0.kind == .checksum }?.state == .checkedAtInstall)
        #expect(marks.first { $0.kind == .wayBack } == nil, "Put Back can't return a copy nobody vouches for")
    }

    /// A package goes to Apple's Installer, so nothing is claimed about what Burnish checks inside it.
    @Test func aPackagePromisesOnlyWhatHappens() {
        var package = homebrew()
        package.installsPkg = true
        var r = outdated(copy(), release: package)
        r.replacement = package
        for marks in [r.hallmarks(homebrew: .showOnly), outdated(makeApp("Tool", "com.x.tool", "1.0"), release: package).hallmarks(homebrew: .showOnly)] {
            #expect(marks.first { $0.kind == .installedBy }?.state == .handedOff)
            #expect(marks.first { $0.kind == .checksum }?.state == .checkedAtInstall)
            #expect(!marks.contains { [.runsHere, .gatekeeper, .wayBack].contains($0.kind) })
        }
    }

    @Test func theDeciderKeepsHomebrewsDownloadOnlyForUnsignedCopies() {
        for (app, expected) in [(copy(), true), (copy(CodeSignature(kind: .apple)), false), (makeApp("Tool", "com.x.tool", "1.0"), false)] {
            let cask = makeCask("tool", version: "2.0", app: "Tool.app", quit: "com.x.tool", sha256: checksum)
            let result = StatusDecider.decide(app, findings: findings(cask: cask, for: app), options: DecisionOptions(), system: macOS27)
            #expect((result.replacement != nil) == expected)
        }
        // A match by name alone isn't sure enough to put something else in the app's place.
        let cask = makeCask("tool", version: "2.0", app: "Tool.app", sha256: checksum)
        let result = StatusDecider.decide(copy(), findings: findings(cask: cask, for: copy()), options: DecisionOptions(), system: macOS27)
        #expect(result.replacement == nil)
    }
}
