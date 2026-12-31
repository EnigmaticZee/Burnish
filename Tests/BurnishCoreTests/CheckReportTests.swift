import Foundation
import Testing
import UpdateSources
import Versions
@testable import BurnishCore

/// A check takes seconds, and the person can update or ignore an app before it ends.
@Suite struct CheckReportTests {
    private func report(_ results: [AppCheckResult]) -> CheckReport {
        CheckReport(results: results, startedAt: Date(), finishedAt: Date(), caskDataDate: nil, isOffline: false, problems: [])
    }

    @Test func anAppUpdatedDuringTheCheckIsntOfferedTheSameUpdateAgain() {
        let old = outdated(makeApp("Tool", "com.x.tool", "1.0"), release: downloadable)
        let other = outdated(makeApp("Other", "com.x.other", "1.0"), release: downloadable)
        let fresh = AppCheckResult(app: makeApp("Tool", "com.x.tool", "2.0"), status: .upToDate(note: nil))
        let merged = report([old, other]).keeping([fresh, other], changed: [fresh.id])
        #expect(merged.results.map(\.status.isOutdated) == [false, true])
        #expect(merged.results.first?.app.version.short == "2.0")
    }

    @Test func anAppBeingSwappedDuringTheScanStaysInTheList() {
        let fresh = AppCheckResult(app: makeApp("Tool", "com.x.tool", "2.0"), status: .upToDate(note: nil))
        #expect(report([]).keeping([fresh], changed: [fresh.id]).results == [fresh])
    }

    @Test func anAppThatIsGoneIsNotKept() {
        let gone = AppCheckResult(app: makeApp("Tool", "com.x.tool", "2.0"), status: .upToDate(note: nil))
        #expect(report([]).keeping([gone], changed: []).results.isEmpty)
    }
}
