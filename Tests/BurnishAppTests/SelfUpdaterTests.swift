import Foundation
import Testing
@testable import BurnishApp

@MainActor
@Suite struct SelfUpdaterTests {
    /// Burnish never installs its own new version unasked, whatever an older copy saved.
    @Test func burnishNeverUpdatesItselfUnasked() throws {
        let plist = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../App/Info.plist")
        let info = try #require(try PropertyListSerialization.propertyList(from: Data(contentsOf: plist), format: nil) as? [String: Any])
        #expect(info["SUAutomaticallyUpdate"] as? Bool == false)
        #expect(info["SUAllowsAutomaticUpdates"] as? Bool == false)
        #expect(info["SUEnableAutomaticChecks"] as? Bool == true, "it still looks, so it can tell people")
        #expect(AskFirst().supportsGentleScheduledUpdateReminders)
    }

    @Test func eachNewVersionIsAnnouncedOnceAndStaysUntilAnswered() {
        let updater = SelfUpdater.shared
        var said: [String] = []
        updater.announce = { said.append($0) }
        defer { updater.found(nil); updater.announce = { _ in } }
        updater.found("9.1")
        updater.found("9.1")
        #expect(said == ["9.1"] && updater.available == "9.1")
        updater.found("9.2")
        #expect(said == ["9.1", "9.2"])
        updater.found(nil)
        #expect(updater.available == nil)
    }
}
