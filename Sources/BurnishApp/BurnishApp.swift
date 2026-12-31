import AppKit
import BurnishCore
import SwiftUI
import UserNotifications

@main
struct BurnishApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate

    var body: some Scene {
        MenuBarExtra {
            PopoverView()
                .environment(delegate.model)
                .tint(Look.mark)
        } label: {
            MenuBarLabel()
                .environment(delegate.model)
        }
        .menuBarExtraStyle(.window)

        Window("Burnish", id: "main") {
            MainWindow()
                .environment(delegate.model)
                .tint(Look.mark)
        }
        .defaultSize(width: 940, height: 620)
        .windowToolbarStyle(.unified(showsTitle: false))
        .commands {
            CommandGroup(after: .appInfo) {
                Button("What's New in Burnish") { WhatsNew.open() }
                Button("Check for Burnish Updates…") { SelfUpdater.shared.checkForUpdates() }
            }
            CommandMenu("Apps") {
                Button("Check Now") { Task { await delegate.model.check() } }
                    .keyboardShortcut("r")
                Button("Update All") { Task { await delegate.model.updateAll() } }
                    .keyboardShortcut("u", modifiers: [.command, .shift])
                    .disabled(!delegate.model.canUpdateAll)
            }
        }

        Window("What's New in Burnish", id: WhatsNew.windowID) {
            WhatsNewView()
                .tint(Look.mark)
        }
        .windowResizability(.contentSize)

        Window("Welcome to Burnish", id: "onboarding") {
            OnboardingView()
                .environment(delegate.model)
                .tint(Look.mark)
        }
        .windowResizability(.contentSize)
        .windowStyle(.hiddenTitleBar)

        Settings {
            SettingsView()
                .environment(delegate.model)
                .tint(Look.mark)
        }
        .windowToolbarStyle(.unified(showsTitle: false))
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    #if DEBUG
    let model = PreviewRenderer.wantsDemoWindow ? AppModel(engine: PreviewRenderer.sealedEngine()) : AppModel()
    #else
    let model = AppModel()
    #endif

    func applicationDidFinishLaunching(_ notification: Notification) {
        DockIcon.start()
        #if DEBUG
        if PreviewRenderer.runIfRequested(model: model) || PreviewRenderer.openDemoIfRequested(model: model, open: openWindow) { return }
        #endif
        if Notifier.available {
            UNUserNotificationCenter.current().delegate = self
            Notifier.registerActions()
        }
        // Starts Burnish's own update checks; the restart waits while Burnish is busy with another app.
        let model = model
        SelfUpdater.shared.isBusy = { model.isBusy }
        SelfUpdater.shared.announce = { version in Task { await Notifier.notifyAboutBurnish(version, model: model) } }
        model.justUpdatedTo = SelfUpdater.versionJustUpdatedTo()
        Task {
            await model.start()
            if !model.settings.hasCompletedOnboarding { openWindow(id: "onboarding") }
        }
    }

    /// The notification's Update All button updates everything Burnish can; clicking the
    /// notification itself opens the main window on the Updates tab.
    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        let action = response.actionIdentifier
        let isAboutBurnish = response.notification.request.identifier == Notifier.burnishUpdate
        await MainActor.run {
            if isAboutBurnish {
                SelfUpdater.shared.checkForUpdates()
            } else if action == Notifier.updateAllAction {
                Task { await model.ready(); await model.updateAll() }
            } else {
                model.selectedTab = .updates
                openWindow(id: "main")
            }
        }
    }

    /// A click on the Dock icon, or opening Burnish again from Finder, brings its main window up.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        let isWelcoming = sender.windows.contains { $0.isVisible && $0.identifier?.rawValue == "onboarding" }
        openWindow(id: isWelcoming ? "onboarding" : "main")
        return false
    }

    /// Quitting waits for an app that's being swapped at this moment, so none is ever left half
    /// replaced. A download is simply dropped; the installed copy hasn't been touched.
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard model.isReplacing else { return .terminateNow }
        let model = model
        Task { @MainActor in
            let deadline = Date().addingTimeInterval(30)
            while model.isReplacing, Date() < deadline { try? await Task.sleep(nanoseconds: 200_000_000) }
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification) async -> UNNotificationPresentationOptions {
        [.banner]
    }

    /// burnish://check, burnish://update-all and burnish://open, for Shortcuts and the widget.
    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls where url.scheme == "burnish" {
            switch url.host {
            case "check": Task { await model.ready(); await model.check() }
            case "update-all": Task { await model.ready(); await model.updateAll() }
            default:
                model.selectedTab = .updates
                openWindow(id: "main")
            }
        }
    }

    /// Opens a SwiftUI `Window` scene from AppKit code.
    private func openWindow(id: String) {
        NSApp.activate(ignoringOtherApps: true)
        if let window = NSApp.windows.first(where: { $0.identifier?.rawValue == id }) {
            if window.isMiniaturized { window.deminiaturize(nil) }
            window.makeKeyAndOrderFront(nil)
            return
        }
        WindowOpener.shared.request(id)
    }
}

/// Burnish's own release notes, in a window of their own.
@MainActor
enum WhatsNew {
    static let windowID = "whats-new"

    static func open() {
        WindowOpener.shared.request(windowID)
        WindowFront.bring(id: windowID)
    }
}

/// Holds SwiftUI's `openWindow` action so AppKit callbacks can use it.
@MainActor
final class WindowOpener {
    static let shared = WindowOpener()
    private var pending: [String] = []
    var open: ((String) -> Void)? {
        didSet {
            guard let open else { return }
            pending.forEach(open)
            pending = []
        }
    }

    /// Opens now if SwiftUI is ready, or as soon as it is.
    func request(_ id: String) {
        if let open { open(id) } else { pending.append(id) }
    }
}

/// Captures `openWindow` from the menu bar label, which SwiftUI creates at launch.
struct WindowOpenerBridge: ViewModifier {
    @Environment(\.openWindow) private var openWindow
    @Environment(\.openSettings) private var openSettings

    func body(content: Content) -> some View {
        content.onAppear {
            WindowOpener.shared.open = { id in if id == "settings" { openSettings() } else { openWindow(id: id) } }
        }
    }
}
