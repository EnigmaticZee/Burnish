import AppKit
import BurnishCore
import SwiftUI
import Testing
@testable import BurnishApp

/// The real main window, laid out off screen while everything about it changes at random. Nothing
/// is fetched or saved outside a temporary folder.
@MainActor
@Suite(.serialized) struct WindowStressTests {
    private func memory() -> Double {
        var info = task_vm_info_data_t()
        var count = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / MemoryLayout<natural_t>.size)
        _ = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &count) }
        }
        return Double(info.phys_footprint) / 1_048_576
    }

    /// The seconds of work this thread did in `body`. Time spent waiting for other tests' turns on a
    /// busy machine doesn't count.
    private func work(_ body: () -> Void) -> Double {
        let started = clock_gettime_nsec_np(CLOCK_THREAD_CPUTIME_ID)
        body()
        return Double(clock_gettime_nsec_np(CLOCK_THREAD_CPUTIME_ID) - started) / 1e9
    }

    @Test(arguments: [false, true]) func theWindowSurvivesRandomUse(many: Bool) async {
        let model = AppModel(engine: PreviewRenderer.sealedEngine())
        model.loadDemo(many ? DemoData.many() : DemoData.results(), history: DemoData.history(), lastCheck: Date())
        let host = NSHostingView(rootView: MainWindow().environment(model))
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 940, height: 620), styleMask: [.titled, .resizable], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.contentView = host
        defer { window.close() }

        var slowest = 0.0, middle = 0.0
        let steps = 400
        for step in 0..<steps {
            let shown = model.results(in: model.selectedTab)
            switch Int.random(in: 0..<12) {
            case 0, 1: model.selectedTab = StatusTab.allCases.randomElement()!
            case 2, 3, 4: model.selectedID = shown.randomElement()?.id
            case 5: model.forgetFinished()
            case 6: if let one = shown.randomElement() { model.reveal(one) }
            case 7: model.search = ["", "a", "sample 1", "nothing matches this", "🙂"].randomElement()!
            case 8: model.search = nil
            case 9: if let one = shown.randomElement() { model.unticked.formSymmetricDifference([one.id]) }
            case 10: model.showDemoRun()
            default:
                model.installStates = [:]
                window.setContentSize(NSSize(width: .random(in: 880...1800), height: .random(in: 540...1100)))
            }
            var took = work { host.layoutSubtreeIfNeeded() }
            await Task.yield()
            took += work { host.layoutSubtreeIfNeeded() }
            if step > 20 { slowest = max(slowest, took) }
            if step == steps / 2 { middle = memory() }
        }
        let grown = memory() - middle
        print("stress many=\(many): slowest \(Int(slowest * 1000)) ms, grew \(Int(grown)) MB in the second half")
        #expect(slowest < 1, "a click should never freeze the window")
        #expect(grown < 60, "memory should level off")
    }
}
