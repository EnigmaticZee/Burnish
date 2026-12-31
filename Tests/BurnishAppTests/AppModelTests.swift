import BurnishCore
import Foundation
import Installer
import Inventory
import NetTesting
import Store
import Testing
import UpdateSources
import Versions
@testable import BurnishApp

@MainActor
@Suite struct AppModelTests {
    /// A model on a folder of its own and a network that answers nothing.
    private func makeModel(_ results: [AppCheckResult]) -> AppModel {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-model-\(UUID().uuidString)", isDirectory: true)
        let model = AppModel(engine: BurnishEngine(directory: folder, client: MockHTTPClient()))
        model.loadDemo(results, history: UpdateHistory(), lastCheck: Date())
        return model
    }

    /// Apps in a folder that doesn't exist, so an install is always refused before it starts.
    private func app(_ number: Int, latest: String? = "2.0", major: Bool = false) -> AppCheckResult {
        let app = InstalledApp(bundleID: "com.example.app\(number)", name: "App \(number)", bundleNames: ["App \(number)"],
                               url: URL(fileURLWithPath: "/nowhere/App \(number).app"), version: VersionPair(short: "1.0", build: nil),
                               signature: CodeSignature(kind: .developerID, teamID: "TEAM000001", authority: nil),
                               isAppStore: false, caskroomToken: nil, architectures: ["arm64"], modificationDate: Date())
        guard let latest else { return AppCheckResult(app: app, status: .upToDate(note: nil)) }
        let release = Release(source: .homebrew, version: VersionPair(short: latest), basis: .shortVersion,
                              downloadURL: URL(string: "https://example.com/\(number).zip"))
        return AppCheckResult(app: app, status: .outdated(UpdateCandidate(release: release, isMajorUpgrade: major)), decidedBy: .homebrew)
    }

    @Test func aSecondClickNeverStartsASecondInstall() async {
        let one = app(1)
        let model = makeModel([one])
        model.installStates[one.id] = .running(.verifying)
        await model.update(one)
        await model.restore(one, skippingNewer: false)
        guard case .running(.verifying)? = model.installStates[one.id] else {
            Issue.record("the install already going on was disturbed")
            return
        }
    }

    @Test func theUpdateButtonRunsOnlyTickedAppsOnce() async {
        let all = [app(1), app(2), app(3, major: true), app(4, latest: nil)]
        let model = makeModel(all)
        model.unticked = [all[1].id]
        #expect(model.tickedUpdates.map(\.id) == [all[0].id])
        async let first: Void = model.updateTicked()
        async let second: Void = model.updateTicked()
        _ = await (first, second)
        #expect(Set(model.installStates.keys) == [all[0].id])
        #expect(model.batch == nil)
        #expect(!model.isBusy)
    }

    /// Updates that each need their own button have no tick, which isn't the same as unticking them all.
    @Test func nothingToTickIsNotTheSameAsNothingTicked() {
        let one = app(1)
        let model = makeModel([one, app(2, major: true)])
        #expect(model.hasTickableUpdates)
        model.unticked = [one.id]
        #expect(model.tickedUpdates.isEmpty && model.hasTickableUpdates)
        #expect(!makeModel([app(2, major: true), app(3, latest: nil)]).hasTickableUpdates)
        #expect(!makeModel([DemoData.unsignedCopy()]).hasTickableUpdates)
    }

    private func skipping(_ result: AppCheckResult) -> AppCheckResult {
        var skipped = result
        guard let candidate = result.status.candidate else { return result }
        skipped.status = .ignored(.version(candidate.displayVersion), candidate)
        return skipped
    }

    /// Putting an app back skips the newer version, which moves the app to Ignored. The window goes
    /// along, or the app seems to have vanished.
    @Test func theWindowFollowsAnAppThatWasPutBack() {
        let one = skipping(app(1))
        let model = makeModel([one, app(2, latest: nil)])
        model.selectedTab = .upToDate
        model.selectedID = one.id
        model.follow(one.id, from: .upToDate)
        #expect(model.selectedTab == .ignored && model.selectedID == one.id)
        // Someone who went elsewhere meanwhile stays there.
        model.selectedTab = .updates
        model.follow(one.id, from: .upToDate)
        #expect(model.selectedTab == .updates)
    }

    @Test func stopIgnoringTakesEffectAtOnceAndGoesToTheApp() async {
        let one = skipping(app(1))
        let model = makeModel([one])
        model.selectedTab = .ignored
        model.selectedID = one.id
        model.installStates[one.id] = .done(relaunched: false)
        await model.stopIgnoring(one)
        #expect(model.outdated.map(\.id) == [one.id])
        #expect(model.selectedTab == .updates && model.selectedID == one.id)
        #expect(model.tickedUpdates.map(\.id) == [one.id], "a leftover Done would hide its Update button")
    }

    @Test func aSkipThatPutBackMadeSaysSo() {
        let one = skipping(app(1))
        let model = makeModel([one])
        #expect(model.putBackVersion(one) == nil)
        var history = UpdateHistory()
        history.record(.updated(from: "1.0", to: "2.0", previousCopy: nil), for: one.app.bundleID)
        history.record(.restored(to: "1.0", from: "2.0", replacedCopy: nil), for: one.app.bundleID)
        model.loadDemo([one], history: history, lastCheck: Date())
        #expect(model.putBackVersion(one) == "1.0")
        history.record(.restored(to: "1.0", from: "1.5", replacedCopy: nil), for: one.app.bundleID)
        model.loadDemo([one], history: history, lastCheck: Date())
        #expect(model.putBackVersion(one) == nil, "the person skipped 2.0 themselves")
    }

    /// Going back without skipping leaves the newer version on offer, but only the person brings it back.
    @Test func aVersionSomeoneWentBackFromNeverReturnsByItself() {
        let one = app(1), two = app(2)
        let model = makeModel([one, two])
        model.settings.autoUpdate = true
        model.settings.autoUpdateWait = .none
        #expect(model.autoUpdateDecision(for: one, isRunning: false) == .install)
        var history = UpdateHistory()
        history.record(.restored(to: "1.0", from: "2.0", replacedCopy: nil), for: one.app.bundleID)
        model.loadDemo([one, two], history: history, lastCheck: Date())
        guard case .skip = model.autoUpdateDecision(for: one, isRunning: false) else { Issue.record("it would undo the Put Back"); return }
        #expect(model.updateAllCandidates.map(\.id) == [two.id])
        #expect(model.tickedUpdates.map(\.id) == [two.id] && model.outdated.count == 2, "still on offer, just not ticked")
        model.setTicked(true, one)
        #expect(model.tickedUpdates.count == 2)
        // The next version is an ordinary update again.
        let newer = app(1, latest: "2.1")
        model.loadDemo([newer], history: history, lastCheck: Date())
        #expect(model.autoUpdateDecision(for: newer, isRunning: false) == .install)
        #expect(model.updateAllCandidates.count == 1)
    }

    /// Back from 1.5 to 1.0 while 2.0 was already waiting: 2.0 mustn't arrive by itself either.
    @Test func goingBackCoversAStillNewerVersionThatWasWaiting() {
        let one = app(1)
        let model = makeModel([one])
        var history = UpdateHistory()
        history.record(.restored(to: "1.0", from: "1.5", replacedCopy: nil, offered: "2.0"), for: one.app.bundleID)
        model.loadDemo([one], history: history, lastCheck: Date())
        #expect(model.wasPutBack(one) && model.updateAllCandidates.isEmpty && model.tickedUpdates.isEmpty)
        let ignored = skipping(one)
        model.loadDemo([ignored], history: history, lastCheck: Date())
        #expect(model.putBackVersion(ignored) == "1.0")
    }

    @Test func aWaitingAppCantBePutBackAndUpdatedInOneRun() async {
        let last = app(4)
        let model = makeModel([app(1), app(2), app(3), last])
        model.showDemoRun()
        #expect(model.isWaiting(last))
        await model.restore(last, skippingNewer: false)
        #expect(model.installStates[last.id] == nil && model.selectedID == nil, "nothing happens until the run is over")
    }

    @Test func anIgnoredAppForgetsItsLastTry() async {
        let one = app(1), two = app(2)
        let model = makeModel([one, two])
        for result in [one, two] { model.installStates[result.id] = .failed("no") }
        await model.ignoreVersion(one)
        await model.ignoreApp(two)
        #expect(model.installStates.isEmpty)
    }

    /// A link can be what opens Burnish: the person's settings have to be back before it acts.
    @Test func aLinkWaitsForWhatWasSaved() async {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-model-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let engine = BurnishEngine(directory: folder, client: MockHTTPClient())
        var saved = Settings()
        saved.appStoreLookups = false
        await engine.store.save(saved, .settings)
        let model = AppModel(engine: engine)
        #expect(model.settings.appStoreLookups, "the default, until it's read")
        async let first: Void = model.ready()
        async let second: Void = model.ready()
        _ = await (first, second)
        #expect(!model.settings.appStoreLookups)
    }

    @Test func burnishIsBusyForAWholeRunNotJustEachInstall() async {
        let model = makeModel([app(1), app(2)])
        #expect(!model.isBusy)
        model.showDemoRun()
        model.installStates = [:]
        #expect(model.isBusy, "between two installs of a run Burnish still mustn't restart itself")
    }

    @Test func tryingAgainRunsTheInstallAfresh() async {
        let one = app(1)
        let model = makeModel([one])
        await model.update(one)
        guard case .refused(let refusal)? = model.installStates[one.id] else { Issue.record("expected a refusal"); return }
        #expect(refusal.mayPass)
        #expect(model.tickedUpdates.isEmpty)
        await model.tryAgain(one)
        guard case .refused? = model.installStates[one.id] else { Issue.record("it should have tried and been refused again"); return }
    }

    @Test func onlySwappingAnAppHoldsUpQuitting() {
        let one = app(1)
        let model = makeModel([one])
        model.installStates[one.id] = .running(.downloading(received: 1, total: 2))
        #expect(!model.isReplacing)
        model.installStates[one.id] = .running(.replacing)
        #expect(model.isReplacing)
        model.installStates[one.id] = .running(.relaunching)
        #expect(model.isReplacing, "the way back isn't written down yet")
    }

    @Test func showingAnAppClearsASearchThatCouldHideIt() {
        let model = makeModel([app(1), app(2, latest: nil)])
        model.search = "something else"
        model.reveal(model.results[1])
        #expect(model.search == nil)
        #expect(model.selectedTab == .upToDate)
        #expect(model.selectedID == model.results[1].id)
    }

    @Test func aThousandAppsStayQuick() {
        let model = makeModel((0..<1000).map { app($0, latest: $0 % 3 == 0 ? nil : "2.0", major: $0 % 10 == 1) })
        let started = Date()
        for round in 0..<50 {
            if round % 2 == 0 { model.unticked = Set(model.outdated.prefix(round).map(\.id)) }
            _ = model.sections(model.updatesShown)
            _ = model.tickedUpdates
            _ = StatusTab.allCases.map(model.count)
        }
        // Well under a frame each in a release build; this debug build gets plenty of room.
        #expect(Date().timeIntervalSince(started) / 50 < 0.15)
    }

    /// Thousands of random changes in every order: the lists must always agree with each other.
    @Test func randomUseKeepsTheListsConsistent() async {
        var random = SystemRandomNumberGenerator()
        let model = makeModel((0..<60).map { app($0, latest: $0 % 4 == 0 ? nil : "2.0", major: $0 % 7 == 0) })
        for _ in 0..<3000 {
            let result = model.results.randomElement(using: &random)!
            switch Int.random(in: 0..<9, using: &random) {
            case 0: model.unticked.formSymmetricDifference([result.id])
            case 1: model.selectedTab = StatusTab.allCases.randomElement(using: &random)!
            case 2: model.installStates[result.id] = .running(.downloading(received: 1, total: 3))
            case 3: model.installStates[result.id] = .done(relaunched: false)
            case 4: model.installStates[result.id] = .failed("No")
            case 5: model.installStates[result.id] = nil
            case 6: model.forgetFinished()
            case 7: model.reveal(result)
            default: model.search = Bool.random(using: &random) ? "App 1" : nil
            }
            let ticked = model.tickedUpdates
            #expect(ticked.allSatisfy { $0.status.isOutdated && model.installStates[$0.id] == nil && !model.unticked.contains($0.id) })
            #expect(!ticked.contains { $0.status.candidate?.isMajorUpgrade == true })
            #expect(model.sections(model.updatesShown).reduce(0) { $0 + $1.results.count } == model.updatesShown.count)
            #expect(StatusTab.allCases.reduce(0) { $0 + model.count($1) } == model.results.count)
        }
    }
}
