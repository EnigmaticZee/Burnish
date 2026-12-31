import CryptoKit
import Foundation
import Inventory
import Net
import NetTesting
import Testing
import UpdateSources
import Versions
@testable import Installer

// MARK: Stand-ins. Nothing here touches /Applications, the real Trash or running apps.

/// Reads a pretend Team ID from `Contents/Resources/fake-team` inside the bundle.
struct FakeSignatures: SignatureReading {
    func signature(of bundle: URL) -> CodeSignature {
        let marker = bundle.appendingPathComponent("Contents/Resources/fake-team")
        guard let team = try? String(contentsOf: marker, encoding: .utf8), team != "UNSIGNED" else { return .unsigned }
        return CodeSignature(kind: .developerID, teamID: team)
    }
}

/// Plays the code requirement check: valid only when the marker names the expected team.
struct FakeValidator: SignatureValidating {
    func validate(_ app: URL, teamID: String) throws {
        let marker = app.appendingPathComponent("Contents/Resources/fake-team")
        guard let team = try? String(contentsOf: marker, encoding: .utf8), team != "UNSIGNED" else {
            throw SignatureValidator.Failure.unsigned
        }
        if team == "BROKEN" { throw SignatureValidator.Failure.invalid("a sealed resource is missing or invalid") }
        if team != teamID { throw SignatureValidator.Failure.invalid("not signed by the same developer") }
    }
}

/// Real Security-framework reads for downloaded copies, the fake marker for the installed one
/// (a test can't sign with a real Team ID).
struct SplitSignatures: SignatureReading {
    let installedFolder: URL
    func signature(of bundle: URL) -> CodeSignature {
        bundle.path.hasPrefix(installedFolder.path + "/") ? FakeSignatures().signature(of: bundle) : SecuritySignatureReader().signature(of: bundle)
    }
}

final class FakeGatekeeper: GatekeeperAssessing, @unchecked Sendable {
    var accept = true
    func assess(_ app: URL) async -> Bool { accept }
}

final class FakePackageSignatures: PackageSignatureReading, @unchecked Sendable {
    var team: String?
    func teamID(ofPackage url: URL) async -> String? { team }
}

final class FakeApps: RunningAppControlling, @unchecked Sendable {
    let lock = NSLock()
    var runningPIDs: Set<pid_t> = []
    var quitsWhenAsked = true
    var quitRequests = 0
    var relaunched: [URL] = []

    func running(_ app: URL) async -> [pid_t] { lock.withLock { Array(runningPIDs) } }
    func requestQuit(_ pid: pid_t) async {
        lock.withLock {
            quitRequests += 1
            if quitsWhenAsked { runningPIDs.remove(pid) }
        }
    }
    func isRunning(_ pid: pid_t) async -> Bool { lock.withLock { runningPIDs.contains(pid) } }
    func relaunch(_ app: URL) async { lock.withLock { relaunched.append(app) } }
}

/// A folder that plays the Trash.
struct FolderTrash: Trashing {
    let folder: URL
    var fail: Error?
    func trash(_ url: URL) throws -> URL? {
        if let fail { throw fail }
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        // Like the real Trash, a name that's taken gets a number.
        var target = folder.appendingPathComponent(url.lastPathComponent)
        var n = 2
        while FileManager.default.fileExists(atPath: target.path) {
            target = folder.appendingPathComponent("\(url.deletingPathExtension().lastPathComponent) \(n).\(url.pathExtension)")
            n += 1
        }
        try FileManager.default.moveItem(at: url, to: target)
        return target
    }
}

final class FakeFiles: FileOperating, @unchecked Sendable {
    var writable = true
    var unwritable: Set<String> = []
    var failMovesInto: URL?
    var privilegedCalls = 0
    var lastRequirement: String?
    func isWritable(_ directory: URL) -> Bool { writable && !unwritable.contains(directory.path) }
    func move(_ source: URL, to destination: URL) throws {
        if destination == failMovesInto { failMovesInto = nil; throw CocoaError(.fileWriteUnknown) }
        try FileManager.default.moveItem(at: source, to: destination)
    }
    func privilegedReplace(old: URL, new: URL, trashTarget: URL, requirement: String, appName: String) async throws {
        privilegedCalls += 1
        lastRequirement = requirement
        try FileManager.default.createDirectory(at: trashTarget.deletingLastPathComponent(), withIntermediateDirectories: true)
        try FileManager.default.moveItem(at: old, to: trashTarget)
        try FileManager.default.moveItem(at: new, to: old)
    }
}

final class FakeOpener: PackageOpening, @unchecked Sendable {
    var opened: [URL] = []
    func open(_ package: URL) async { opened.append(package) }
}

// MARK: Fixture apps

let teamA = "AAAAAAAAAA"
let teamB = "BBBBBBBBBB"
let bundleID = "com.example.fixture"

@discardableResult
func makeBundle(in dir: URL, name: String = "Fixture", id: String = bundleID, short: String, build: String,
                team: String? = teamA, edKey: String? = nil, minimumOS: String? = nil) throws -> URL {
    let app = dir.appendingPathComponent("\(name).app")
    let contents = app.appendingPathComponent("Contents")
    try FileManager.default.createDirectory(at: contents.appendingPathComponent("MacOS"), withIntermediateDirectories: true)
    try FileManager.default.createDirectory(at: contents.appendingPathComponent("Resources"), withIntermediateDirectories: true)
    var plist: [String: Any] = [
        "CFBundleIdentifier": id, "CFBundleShortVersionString": short, "CFBundleVersion": build,
        "CFBundleExecutable": name, "CFBundlePackageType": "APPL",
    ]
    if let edKey { plist["SUPublicEDKey"] = edKey }
    if let minimumOS { plist["LSMinimumSystemVersion"] = minimumOS }
    try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0).write(to: contents.appendingPathComponent("Info.plist"))
    try FileManager.default.copyItem(atPath: "/usr/bin/true", toPath: contents.appendingPathComponent("MacOS/\(name)").path)
    if let team { try team.write(to: contents.appendingPathComponent("Resources/fake-team"), atomically: true, encoding: .utf8) }
    return app
}

/// Swaps an app's executable for a bare Mach-O header for one chip, or an empty file for nil.
func setArchitecture(of app: URL, to arch: String?) throws {
    let executable = app.appendingPathComponent("Contents/MacOS/Fixture")
    var bytes: [UInt8] = []
    if let arch {
        let cpu: UInt32 = arch == "arm64" ? 0x0100_000C : 0x0100_0007
        for value in [UInt32(0xFEED_FACF), cpu] { withUnsafeBytes(of: value.littleEndian) { bytes += $0 } }
        bytes += [UInt8](repeating: 0, count: 24)
    }
    try FileManager.default.removeItem(at: executable)
    try Data(bytes).write(to: executable)
}

/// Runs a command-line tool quietly and insists it succeeded.
func tool(_ path: String, _ args: [String]) throws {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: path)
    p.arguments = args
    p.standardOutput = FileHandle.nullDevice
    p.standardError = FileHandle.nullDevice
    try p.run()
    p.waitUntilExit()
    try #require(p.terminationStatus == 0, "\(path) \(args.joined(separator: " "))")
}

private let diskImageTurns = DispatchSemaphore(value: 3)

/// Makes a disk image for a test, three at a time at most: macOS refuses some when a dozen are asked for at
/// once, which says nothing about Burnish. A refusal gets two more goes, then fails the test.
func createImage(_ args: [String]) throws {
    diskImageTurns.wait()
    defer { diskImageTurns.signal() }
    for pause in [0.5, 2] {
        do { return try run() } catch { Thread.sleep(forTimeInterval: pause) }
    }
    try tool("/usr/bin/hdiutil", ["create", "-quiet", "-ov"] + args)

    func run() throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/hdiutil")
        p.arguments = ["create", "-quiet", "-ov"] + args
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        try p.run()
        p.waitUntilExit()
        if p.terminationStatus != 0 { throw CocoaError(.fileWriteUnknown) }
    }
}

func zip(_ app: URL, to zipURL: URL) throws {
    try tool("/usr/bin/ditto", ["-c", "-k", "--keepParent", app.path, zipURL.path])
}

func dmg(of folder: URL, to dmgURL: URL) throws {
    try createImage(["-fs", "HFS+", "-format", "UDZO", "-volname", "Fixture", "-srcfolder", folder.path, dmgURL.path])
}

/// CFBundleShortVersionString of a bundle on disk, or nil when there's no readable Info.plist.
func shortVersion(of bundle: URL) -> String? {
    let plist = bundle.appendingPathComponent("Contents/Info.plist")
    guard let data = try? Data(contentsOf: plist) else { return nil }
    return (try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any])?["CFBundleShortVersionString"] as? String
}

func codesignAdHoc(_ app: URL) throws {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/usr/bin/codesign")
    p.arguments = ["--force", "--sign", "-", app.path]
    p.standardError = FileHandle.nullDevice
    try p.run()
    p.waitUntilExit()
}

/// One install scenario in its own temporary folder.
final class Harness {
    let root: URL
    let applications: URL
    let trashFolder: URL
    let build: URL
    let client = MockHTTPClient()
    let apps = FakeApps()
    let files = FakeFiles()
    let gatekeeper = FakeGatekeeper()
    let packages = FakePackageSignatures()
    let opener = FakeOpener()
    var trashFailure: Error?
    var appleSilicon = true
    var signatures: SignatureReading = FakeSignatures()
    var validator: SignatureValidating = FakeValidator()
    let key = Curve25519.Signing.PrivateKey()
    let downloadURL = "https://example.com/Fixture-1.1.zip"
    let page = URL(string: "https://example.com/download")!

    init() throws {
        root = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-install-\(UUID().uuidString)")
        applications = root.appendingPathComponent("Applications")
        trashFolder = root.appendingPathComponent("Trash")
        build = root.appendingPathComponent("build")
        for dir in [applications, build] { try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true) }
    }

    deinit { try? FileManager.default.removeItem(at: root) }

    var publicKey: String { key.publicKey.rawRepresentation.base64EncodedString() }

    /// The installed copy: version 1.0 (100), signed by team A, pinning the EdDSA key.
    func installed(team: String? = teamA, edKey: Bool = true, signature: CodeSignature? = nil, appStore: Bool = false, caskroom: String? = nil) throws -> InstalledApp {
        let url = try makeBundle(in: applications, short: "1.0", build: "100", team: team, edKey: edKey ? publicKey : nil)
        let base = AppInventory(signatureReader: signatures, caskrooms: []).readApp(at: url)!
        return InstalledApp(
            bundleID: base.bundleID, name: base.name, url: url, version: base.version,
            signature: signature ?? (team.map { CodeSignature(kind: .developerID, teamID: $0) } ?? .unsigned),
            isAppStore: appStore, sparklePublicEDKey: base.sparklePublicEDKey, caskroomToken: caskroom
        )
    }

    /// Builds the new version, zips it and serves it. Returns the archive bytes.
    @discardableResult
    func serveZip(id: String = bundleID, short: String = "1.1", build buildNumber: String = "110", team: String? = teamA,
                  minimumOS: String? = nil, prepare: (URL) throws -> Void = { _ in }) throws -> Data {
        let folder = build.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let app = try makeBundle(in: folder, id: id, short: short, build: buildNumber, team: team, minimumOS: minimumOS)
        try prepare(app)
        let archive = folder.appendingPathComponent("Fixture.zip")
        try zip(app, to: archive)
        let data = try Data(contentsOf: archive)
        client.serveDownload(downloadURL, data: data)
        return data
    }

    func sparkleRelease(signing data: Data?, with signer: Curve25519.Signing.PrivateKey? = nil, url: String? = nil) throws -> Release {
        let signature = try data.map { try (signer ?? key).signature(for: $0).base64EncodedString() }
        return Release(
            source: .sparkle, version: VersionPair(short: "1.1", build: "110"), basis: .bundleVersion,
            downloadURL: URL(string: url ?? downloadURL), downloadPage: page, edSignature: signature
        )
    }

    func caskRelease(sha256: String?, url: String? = nil) -> Release {
        Release(source: .homebrew, version: VersionPair(short: "1.1"), basis: .shortVersion,
                downloadURL: URL(string: url ?? downloadURL), downloadPage: page, sha256: sha256, caskToken: "fixture")
    }

    func installer() -> AppInstaller {
        var env = InstallerEnvironment(
            client: client, workDirectory: root.appendingPathComponent("work"), signatures: signatures,
            validator: validator, gatekeeper: gatekeeper, packageSignatures: packages, apps: apps,
            trash: FolderTrash(folder: trashFolder, fail: trashFailure), files: files, packageOpener: opener,
            system: SystemVersion("27.0")
        )
        env.quitTimeout = 0.3
        env.pollInterval = 0.05
        env.appleSilicon = appleSilicon
        env.userTrash = trashFolder
        env.handOverFolder = root.appendingPathComponent("Handed over")
        return AppInstaller(environment: env)
    }

    func install(_ app: InstalledApp, _ release: Release, askToQuit: @escaping @Sendable (String) async -> QuitDecision = { _ in .cancel }) async -> InstallOutcome {
        await installer().install(InstallRequest(app: app, release: release), askToQuit: askToQuit)
    }

    func installedVersion() -> String? { shortVersion(of: applications.appendingPathComponent("Fixture.app")) }

    var trashIsEmpty: Bool {
        ((try? FileManager.default.contentsOfDirectory(atPath: trashFolder.path)) ?? []).isEmpty
    }

    /// What happens after the person agreed to have a copy its developer didn't sign replaced.
    func replaceUnsigned(_ app: InstalledApp, _ release: Release) async -> InstallOutcome {
        await installer().install(InstallRequest(app: app, release: release, replacesUnsignedCopy: true))
    }

    func sha(_ data: Data) -> String { SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined() }

    /// A refused install always leaves the old app untouched and offers the download page.
    func expectRefused(_ outcome: InstallOutcome, _ rule: InstallRefusal.Rule, sourceLocation: SourceLocation = #_sourceLocation) {
        guard case let .refused(refusal) = outcome else {
            Issue.record("expected refusal (\(rule)), got \(outcome)", sourceLocation: sourceLocation)
            return
        }
        #expect(refusal.rule == rule, "rule", sourceLocation: sourceLocation)
        #expect(refusal.downloadPage == page, "download page offered", sourceLocation: sourceLocation)
        #expect(installedVersion() == "1.0", "old app untouched", sourceLocation: sourceLocation)
        #expect(trashIsEmpty, "nothing moved to the Trash", sourceLocation: sourceLocation)
        #expect(opener.opened.isEmpty, "no installer opened", sourceLocation: sourceLocation)
    }
}

// MARK: The happy path

@Suite struct InstallSucceeds {
    @Test func sparkleZipReplacesAndKeepsOldInTrash() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case let .installed(oldCopy, relaunched) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.installedVersion() == "1.1")
        #expect(!relaunched)
        let trashed = try #require(oldCopy)
        #expect(trashed.deletingLastPathComponent().path == h.trashFolder.path, "old version is in the Trash")
        let oldPlist = try PropertyListSerialization.propertyList(from: Data(contentsOf: trashed.appendingPathComponent("Contents/Info.plist")), format: nil) as? [String: Any]
        #expect(oldPlist?["CFBundleShortVersionString"] as? String == "1.0")
        #expect(!FileManager.default.fileExists(atPath: h.root.appendingPathComponent("work").appendingPathComponent("download").path))
    }

    @Test func caskZipWithMatchingChecksum() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        let data = try h.serveZip()
        let sha = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        let outcome = await h.install(app, h.caskRelease(sha256: sha))
        guard case .installed = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.installedVersion() == "1.1")
    }

    @Test func quitsPolitelyAndRelaunchesOnlyIfRunning() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.apps.runningPIDs = [4242]
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case .installed(_, let relaunched) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(relaunched)
        #expect(h.apps.quitRequests == 1)
        #expect(h.apps.relaunched == [app.url])
    }

    @Test func anAutomaticUpdateLeavesAnAppThatWasOpenedMeanwhileAlone() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.apps.runningPIDs = [4242]
        let request = InstallRequest(app: app, release: try h.sparkleRelease(signing: data), leavesOpenAppAlone: true)
        let outcome = await h.installer().install(request, askToQuit: { _ in Issue.record("nobody is asked"); return .cancel })
        guard case .cancelled = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.apps.quitRequests == 0, "it was opened during the download, so it's in use")
        #expect(h.apps.runningPIDs == [4242])
        #expect(shortVersion(of: app.url) == "1.0")

        h.apps.runningPIDs = []
        guard case .installed = await h.installer().install(request) else { Issue.record("a closed app is updated"); return }
        #expect(shortVersion(of: app.url) == "1.1")
    }

    @Test func diskImage() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        let folder = h.build.appendingPathComponent("dmg-src")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try makeBundle(in: folder, short: "1.1", build: "110")
        try FileManager.default.createSymbolicLink(at: folder.appendingPathComponent("Applications"), withDestinationURL: URL(fileURLWithPath: "/Applications"))
        let image = h.build.appendingPathComponent("Fixture.dmg")
        try dmg(of: folder, to: image)
        h.client.serveDownload(h.downloadURL, data: try Data(contentsOf: image))
        #expect(ArchiveKind.detect(image) == .dmg)

        let outcome = await h.install(app, h.caskRelease(sha256: nil))
        guard case .installed = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.installedVersion() == "1.1")
    }

    @Test func adminPromptWhenFolderIsNotWritable() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.files.writable = false
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case .installed(let oldCopy?, _) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.files.privilegedCalls == 1)
        #expect(oldCopy.deletingLastPathComponent().path == h.trashFolder.path)
        #expect(oldCopy.lastPathComponent.hasPrefix("Fixture 1.0 (replaced "))
        #expect(h.files.lastRequirement == "anchor apple generic and certificate leaf[subject.OU] = \"\(teamA)\"")
        #expect(h.installedVersion() == "1.1")
    }
}

// MARK: Every install rule refuses a bad file (the README's eight promises)

@Suite struct InstallRefuses {
    @Test func wrongTeamID() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(team: teamB)
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
    }

    @Test func badEdDSASignature() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        let impostor = Curve25519.Signing.PrivateKey()
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data, with: impostor)), .publisherSignature)
    }

    @Test func tamperedFileFailsEdDSA() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        var tampered = data
        tampered[tampered.count / 2] ^= 0xFF
        h.client.serveDownload(h.downloadURL, data: tampered)
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .publisherSignature)
    }

    @Test func missingEdDSASignatureWhenAppPinsAKey() async throws {
        let h = try Harness()
        let app = try h.installed()
        try h.serveZip()
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: nil)), .publisherSignature)
        #expect(h.client.requests.isEmpty, "refused before downloading")
    }

    @Test func wrongChecksum() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        try h.serveZip()
        h.expectRefused(await h.install(app, h.caskRelease(sha256: String(repeating: "0", count: 64))), .checksum)
    }

    @Test func wrongSHA512() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        try h.serveZip()
        let release = Release(source: .electron, version: VersionPair(short: "1.1"), basis: .shortVersion,
                              downloadURL: URL(string: h.downloadURL), downloadPage: h.page, sha512: Data(repeating: 1, count: 64).base64EncodedString())
        h.expectRefused(await h.install(app, release), .checksum)
    }

    @Test func unsignedNewApp() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(team: "UNSIGNED")
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
    }

    @Test func brokenSignature() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(team: "BROKEN")
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
    }

    @Test func realUnsignedAndAdHocCopiesAreRefused() async throws {
        // Real Security-framework checks: a bundle with no signature, then an ad-hoc one (no Team ID).
        for adHoc in [false, true] {
            let h = try Harness()
            h.signatures = SplitSignatures(installedFolder: h.applications)
            h.validator = SecuritySignatureValidator()
            let app = try h.installed(signature: CodeSignature(kind: .developerID, teamID: teamA))
            let data = try h.serveZip(team: nil) { bundle in if adHoc { try codesignAdHoc(bundle) } }
            h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
        }
    }

    @Test func packageIsOpenedInInstallerNeverRun() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        h.packages.team = teamA
        var pkg = Data("xar!".utf8)
        pkg.append(Data(repeating: 0, count: 600))
        h.client.serveDownload(h.downloadURL, data: pkg)
        let outcome = await h.install(app, h.caskRelease(sha256: nil))
        guard case let .openedInInstaller(kept) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.opener.opened == [kept])
        #expect(FileManager.default.fileExists(atPath: kept.path))
        #expect(h.installedVersion() == "1.0", "Burnish doesn't replace anything for a .pkg")
        #expect(h.trashIsEmpty)
    }

    @Test func packageFromAnotherDeveloper() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        h.packages.team = teamB
        var pkg = Data("xar!".utf8)
        pkg.append(Data(repeating: 0, count: 600))
        h.client.serveDownload(h.downloadURL, data: pkg)
        h.expectRefused(await h.install(app, h.caskRelease(sha256: nil)), .package)
    }

    @Test func differentBundleID() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(id: "com.attacker.fixture")
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
    }

    @Test func unsignedInstalledAppIsNeverAutoUpdated() async throws {
        let h = try Harness()
        let app = try h.installed(team: nil, edKey: false)
        try h.serveZip(team: nil)
        h.expectRefused(await h.install(app, h.caskRelease(sha256: nil)), .unsignedInstalledApp)
        #expect(h.client.requests.isEmpty, "refused before downloading")
    }

    @Test func plainHTTPOrigin() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        h.expectRefused(await h.install(app, h.caskRelease(sha256: nil, url: "http://example.com/Fixture-1.1.zip")), .trustedOrigin)
    }

    @Test func gatekeeperRejection() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.gatekeeper.accept = false
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .sameDeveloper)
    }

    @Test func downloadNotNewer() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(short: "1.0", build: "100")
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .notNewer)
    }

    @Test func needsNewerMacOS() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip(minimumOS: "99.0")
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .notNewer)
    }

    @Test func refusesAnUpdateBuiltOnlyForTheOtherChip() async throws {
        let h = try Harness()
        h.appleSilicon = false
        let app = try h.installed()
        let data = try h.serveZip { try setArchitecture(of: $0, to: "arm64") }
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .wrongChip)
    }

    @Test func refusesTradingAppleSiliconForRosetta() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip { try setArchitecture(of: $0, to: "x86_64") }
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .wrongChip)
    }

    @Test func refusesAnUpdateWhoseChipsCantBeRead() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip { try setArchitecture(of: $0, to: nil) }
        h.expectRefused(await h.install(app, try h.sparkleRelease(signing: data)), .wrongChip)
    }

    @Test func anIntelOnlyAppCanStayIntelOnly() async throws {
        let h = try Harness()
        let app = try h.installed()
        try setArchitecture(of: app.url, to: "x86_64")
        let data = try h.serveZip { try setArchitecture(of: $0, to: "x86_64") }
        guard case .installed = await h.install(app, try h.sparkleRelease(signing: data)) else {
            Issue.record("an Intel-only app already runs through Rosetta here, so an Intel-only update is no worse")
            return
        }
        #expect(h.installedVersion() == "1.1")
    }

    @Test func chipRules() {
        #expect(AppInstaller.chipProblem(new: ["arm64", "x86_64"], installed: ["arm64"], appleSilicon: true) == nil)
        #expect(AppInstaller.chipProblem(new: ["x86_64"], installed: ["x86_64"], appleSilicon: false) == nil)
        #expect(AppInstaller.chipProblem(new: ["x86_64"], installed: nil, appleSilicon: true) == nil, "unknown before, Intel after: Rosetta was in use")
        #expect(AppInstaller.chipProblem(new: ["x86_64"], installed: ["arm64", "x86_64"], appleSilicon: true) != nil)
        #expect(AppInstaller.chipProblem(new: ["arm64"], installed: ["x86_64"], appleSilicon: false) != nil)
        #expect(AppInstaller.chipProblem(new: [], installed: ["arm64"], appleSilicon: true) != nil)
    }

    @Test func appStoreAndHomebrewAppsAreNotTouched() async throws {
        let h = try Harness()
        let mas = try h.installed(edKey: false, appStore: true)
        h.expectRefused(await h.install(mas, h.caskRelease(sha256: nil)), .manualOnly)
        try FileManager.default.removeItem(at: mas.url)
        let brew = try h.installed(edKey: false, caskroom: "fixture")
        h.expectRefused(await h.install(brew, h.caskRelease(sha256: nil)), .manualOnly)
        #expect(h.client.requests.isEmpty)
    }

    @Test func informationalUpdate() async throws {
        let h = try Harness()
        let app = try h.installed()
        var release = try h.sparkleRelease(signing: Data())
        release.isInformational = true
        h.expectRefused(await h.install(app, release), .manualOnly)
    }

    @Test func appThatWontQuitIsNeverForced() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.apps.runningPIDs = [99]
        h.apps.quitsWhenAsked = false
        let asked = Counter()
        let outcome = await h.install(app, try h.sparkleRelease(signing: data)) { _ in
            await asked.increment()
            return await asked.value < 2 ? .tryAgain : .cancel
        }
        #expect(outcome == .cancelled)
        #expect(await asked.value == 2, "the user was asked, twice")
        #expect(h.apps.quitRequests == 2, "only polite quit requests")
        #expect(h.installedVersion() == "1.0")
        #expect(h.trashIsEmpty)
    }

    @Test func failedMovePutsOldAppBack() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.files.failMovesInto = app.url
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case let .refused(refusal) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(refusal.rule == .replace)
        #expect(h.installedVersion() == "1.0", "the old version is back where it was")
    }

    @Test func missingAppManagementPermission() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.trashFailure = NSError(domain: NSCocoaErrorDomain, code: NSFileWriteNoPermissionError)
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case let .refused(refusal) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(refusal.rule == .appManagement)
        #expect(refusal.message.contains("App Management"))
        #expect(h.installedVersion() == "1.0")
    }
}

// MARK: Putting an earlier version back

@Suite struct RestorePutsBackTheEarlierVersion {
    /// Updates 1.0 to 1.1 the normal way, so the Trash holds 1.0 just as it would for real.
    func updated(_ h: Harness) async throws -> (current: InstalledApp, previous: URL) {
        let app = try h.installed()
        let data = try h.serveZip()
        guard case let .installed(oldCopy?, _) = await h.install(app, try h.sparkleRelease(signing: data)) else {
            throw CocoaError(.featureUnsupported)
        }
        let current = try #require(AppInventory(signatureReader: h.signatures, caskrooms: []).readApp(at: app.url))
        return (current, oldCopy)
    }

    func expectRefused(_ outcome: InstallOutcome, _ rule: InstallRefusal.Rule, _ h: Harness, previous: URL,
                       sourceLocation: SourceLocation = #_sourceLocation) {
        guard case let .refused(refusal) = outcome else {
            Issue.record("expected refusal (\(rule)), got \(outcome)", sourceLocation: sourceLocation)
            return
        }
        #expect(refusal.rule == rule, sourceLocation: sourceLocation)
        #expect(h.installedVersion() == "1.1", "the current version stays", sourceLocation: sourceLocation)
    }

    @Test func swapsBackAndKeepsTheNewerCopyInTheTrash() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        let outcome = await h.installer().restore(RestoreRequest(app: current, previousCopy: previous))
        guard case let .installed(newerCopy?, relaunched) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.installedVersion() == "1.0")
        #expect(!relaunched)
        #expect(!FileManager.default.fileExists(atPath: previous.path), "the earlier copy came out of the Trash")
        #expect(shortVersion(of: newerCopy) == "1.1", "and 1.1 went in, so there's still a way back")
    }

    @Test func quitsPolitelyAndRelaunches() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        h.apps.runningPIDs = [42]
        let outcome = await h.installer().restore(RestoreRequest(app: current, previousCopy: previous))
        guard case .installed(_, let relaunched) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(relaunched)
        #expect(h.installedVersion() == "1.0")
    }

    @Test func refusesWhenTheCopyIsGone() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        try FileManager.default.removeItem(at: previous)
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: previous)), .previousCopy, h, previous: previous)
    }

    @Test func refusesADifferentApp() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        let impostor = try makeBundle(in: h.build, name: "Impostor", id: "com.example.other", short: "1.0", build: "100")
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: impostor)), .previousCopy, h, previous: previous)
    }

    @Test func refusesTheSameVersion() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        let twin = try makeBundle(in: h.build, short: "1.1", build: "110")
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: twin)), .previousCopy, h, previous: previous)
    }

    @Test func refusesAnotherDevelopersCopy() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        try teamB.write(to: previous.appendingPathComponent("Contents/Resources/fake-team"), atomically: true, encoding: .utf8)
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: previous)), .sameDeveloper, h, previous: previous)
    }

    @Test func refusesATamperedCopy() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        try "BROKEN".write(to: previous.appendingPathComponent("Contents/Resources/fake-team"), atomically: true, encoding: .utf8)
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: previous)), .sameDeveloper, h, previous: previous)
    }

    @Test func refusesWhenGatekeeperSaysNo() async throws {
        let h = try Harness()
        let (current, previous) = try await updated(h)
        h.gatekeeper.accept = false
        expectRefused(await h.installer().restore(RestoreRequest(app: current, previousCopy: previous)), .sameDeveloper, h, previous: previous)
    }
}

@Suite struct InstallRechecksTheDisk {
    @Test func appThatUpdatedItselfIsNeverDowngraded() async throws {
        let h = try Harness()
        let checked = try h.installed()
        // After the check, the app updated itself to 1.2 (120).
        try FileManager.default.removeItem(at: checked.url)
        try makeBundle(in: h.applications, short: "1.2", build: "120", edKey: h.publicKey)
        let data = try h.serveZip()
        let outcome = await h.install(checked, try h.sparkleRelease(signing: data))
        guard case let .refused(refusal) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(refusal.rule == .notNewer)
        #expect(h.installedVersion() == "1.2")
        #expect(h.client.requests.isEmpty, "decided before downloading")
    }

    @Test func differentAppAtTheSamePath() async throws {
        let h = try Harness()
        let checked = try h.installed()
        try FileManager.default.removeItem(at: checked.url)
        try makeBundle(in: h.applications, id: "com.other.app", short: "1.0", build: "100")
        try h.serveZip()
        let outcome = await h.install(checked, try h.sparkleRelease(signing: Data()))
        guard case let .refused(refusal) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(refusal.rule == .changedSinceCheck)
    }

    @Test func signatureChangedSinceCheck() async throws {
        let h = try Harness()
        let checked = try h.installed()
        try teamB.write(to: checked.url.appendingPathComponent("Contents/Resources/fake-team"), atomically: true, encoding: .utf8)
        let outcome = await h.install(checked, try h.sparkleRelease(signing: try h.serveZip()))
        guard case let .refused(refusal) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(refusal.rule == .changedSinceCheck)
    }

    @Test func belowSparkleMinimumAutoupdateVersion() async throws {
        let h = try Harness()
        let app = try h.installed()
        var release = try h.sparkleRelease(signing: try h.serveZip())
        release.minimumAutoupdateVersion = "105"
        h.expectRefused(await h.install(app, release), .manualOnly)
    }

    @Test func rootOwnedAppFolderUsesTheAdminPrompt() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        h.files.unwritable = [app.url.path]
        let outcome = await h.install(app, try h.sparkleRelease(signing: data))
        guard case .installed = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.files.privilegedCalls == 1)
    }

    @Test func packageNameCannotEscapeThePackagesFolder() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        h.packages.team = teamA
        var pkg = Data("xar!".utf8)
        pkg.append(Data(repeating: 0, count: 600))
        let evil = "https://example.com/..%2F..%2F..%2Fevil.pkg"
        h.client.serveDownload(evil, data: pkg)
        let outcome = await h.install(app, h.caskRelease(sha256: nil, url: evil))
        guard case let .openedInInstaller(kept) = outcome else { Issue.record("got \(outcome)"); return }
        let packages = h.root.appendingPathComponent("work/Packages").standardizedFileURL.path
        #expect(kept.standardizedFileURL.deletingLastPathComponent().path == packages)
        #expect(!kept.lastPathComponent.contains("/"))
    }

    @Test(arguments: ["dotdot", "absolute", "symlink"])
    func maliciousZipsStayInsideStaging(_ kind: String) async throws {
        let h = try Harness()
        let outside = h.root.appendingPathComponent("outside")
        try FileManager.default.createDirectory(at: outside, withIntermediateDirectories: true)
        let zipURL = h.build.appendingPathComponent("\(kind).zip")
        try ZipWriter.write(kind: kind, outside: outside, to: zipURL)
        let staging = h.root.appendingPathComponent("work/job/staging")
        _ = try? await Unpacker().unpack(zipURL, kind: .zip, into: staging)
        let escaped = (FileManager.default.enumerator(atPath: h.root.path)?.allObjects as? [String] ?? [])
            .filter { $0.contains("escaped") && !$0.hasPrefix("work/job/staging/") }
        #expect(escaped.isEmpty, "\(escaped)")
        #expect(!FileManager.default.fileExists(atPath: "/tmp/escaped-burnish-\(kind).txt"))
    }
}

/// The admin script itself, run without admin rights in a temporary folder.
@Suite struct PrivilegedReplaceScript {
    func run(old: URL, new: URL, target: URL, partial: URL, requirement: String) throws -> Int32 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", SystemFileOperations.replaceScript, "burnish", old.path, new.path, target.path, partial.path, requirement]
        p.standardError = FileHandle.nullDevice
        try p.run()
        p.waitUntilExit()
        return p.terminationStatus
    }

    @Test func replacesAndKeepsTheOldCopy() throws {
        let h = try Harness()
        let old = try makeBundle(in: h.applications, short: "1.0", build: "100")
        let newFolder = h.build.appendingPathComponent("new")
        try FileManager.default.createDirectory(at: newFolder, withIntermediateDirectories: true)
        let new = try makeBundle(in: newFolder, short: "1.1", build: "110")
        try codesignAdHoc(new)
        try FileManager.default.createDirectory(at: h.trashFolder, withIntermediateDirectories: true)
        let target = h.trashFolder.appendingPathComponent("Fixture 1.0.app")
        let status = try run(old: old, new: new, target: target, partial: h.trashFolder.appendingPathComponent("partial.app"),
                             requirement: "identifier \"\(bundleID)\"")
        #expect(status == 0)
        #expect(shortVersion(of: old) == "1.1")
        #expect(shortVersion(of: target) == "1.0")
    }

    @Test func failedVerificationPutsTheOldVersionBack() throws {
        let h = try Harness()
        let old = try makeBundle(in: h.applications, short: "1.0", build: "100")
        let newFolder = h.build.appendingPathComponent("new")
        try FileManager.default.createDirectory(at: newFolder, withIntermediateDirectories: true)
        let new = try makeBundle(in: newFolder, short: "1.1", build: "110")
        try codesignAdHoc(new)
        try FileManager.default.createDirectory(at: h.trashFolder, withIntermediateDirectories: true)
        let target = h.trashFolder.appendingPathComponent("Fixture 1.0.app")
        let partial = h.trashFolder.appendingPathComponent("partial.app")
        // An ad-hoc copy can never satisfy an Apple-anchored Team ID requirement.
        let status = try run(old: old, new: new, target: target, partial: partial, requirement: AppInstaller.requirement(teamID: teamA))
        #expect(status == 5)
        #expect(shortVersion(of: old) == "1.0", "old version is back")
        #expect(shortVersion(of: partial) == "1.1", "the rejected copy is parked in the Trash, not deleted")
    }

    @Test func refusesWhenTheTrashNameIsTaken() throws {
        let h = try Harness()
        let old = try makeBundle(in: h.applications, short: "1.0", build: "100")
        try FileManager.default.createDirectory(at: h.trashFolder, withIntermediateDirectories: true)
        let target = try makeBundle(in: h.trashFolder, short: "0.9", build: "90")
        let status = try run(old: old, new: old, target: target, partial: h.trashFolder.appendingPathComponent("p.app"), requirement: "anchor apple")
        #expect(status == 3)
        #expect(shortVersion(of: old) == "1.0")
        #expect(shortVersion(of: target) == "0.9", "nothing moved into the existing item")
    }
}

/// Writes zips with path tricks, the way an attacker's archive would.
enum ZipWriter {
    static func write(kind: String, outside: URL, to url: URL) throws {
        let script = """
        import zipfile, stat, sys
        kind, outside, out = sys.argv[1], sys.argv[2], sys.argv[3]
        with zipfile.ZipFile(out, 'w') as z:
            z.writestr('Fixture.app/Contents/Info.plist', 'x')
            if kind == 'dotdot':
                z.writestr('../../../escaped-dotdot.txt', 'x')
            elif kind == 'absolute':
                z.writestr('/tmp/escaped-burnish-absolute.txt', 'x')
            else:
                info = zipfile.ZipInfo('link'); info.create_system = 3; info.external_attr = (stat.S_IFLNK | 0o777) << 16
                z.writestr(info, outside)
                z.writestr('link/escaped-symlink.txt', 'x')
        """
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        p.arguments = ["-I", "-c", script, kind, outside.path, url.path]
        try p.run()
        p.waitUntilExit()
    }
}

actor Counter {
    var value = 0
    func increment() { value += 1 }
}

// MARK: Every archive format, through the real tools

/// The formats Mac apps ship in, each built by the system tool that makes it and opened by the real
/// unpacker. An lzma-compressed image starts with xz's magic number and a bzip2 one with bzip2's;
/// a misread shows up here rather than on someone's Mac. Each case has its own folder, so they run
/// side by side; hdiutil is the slow part.
@Suite struct ArchiveFormats {
    /// A folder holding Fixture.app 1.1 and the Applications shortcut disk images carry, or the app
    /// inside a folder of its own.
    static func source(in h: Harness, nested: Bool = false) throws -> URL {
        let folder = h.build.appendingPathComponent("src-\(UUID().uuidString)")
        let appFolder = nested ? folder.appendingPathComponent("Fixture 1.1") : folder
        try FileManager.default.createDirectory(at: appFolder, withIntermediateDirectories: true)
        try makeBundle(in: appFolder, short: "1.1", build: "110")
        try FileManager.default.createSymbolicLink(at: folder.appendingPathComponent("Applications"), withDestinationURL: URL(fileURLWithPath: "/Applications"))
        return folder
    }

    static func diskImage(of folder: URL, format: String, fileSystem: String = "HFS+", in h: Harness) throws -> URL {
        let image = h.build.appendingPathComponent("\(UUID().uuidString)-\(format).dmg")
        try createImage(["-fs", fileSystem, "-format", format, "-volname", "Fixture", "-srcfolder", folder.path, image.path])
        return image
    }

    /// Opens an archive the way the installer does: detect, then open with the other tools in reserve.
    static func open(_ archive: URL, in h: Harness, readAs detected: ArchiveKind? = nil) async throws -> (kind: ArchiveKind, staging: URL) {
        let staging = h.build.appendingPathComponent("staging-\(UUID().uuidString)")
        let kind = try await Unpacker().open(archive, detected: detected ?? ArchiveKind.detect(archive, name: archive.lastPathComponent), into: staging)
        return (kind, staging)
    }

    static func contains(_ staging: URL, _ name: String) -> Bool {
        guard let items = FileManager.default.enumerator(at: staging, includingPropertiesForKeys: nil) else { return false }
        return items.contains { ($0 as? URL)?.lastPathComponent == name }
    }

    @Test(arguments: ["UDZO", "UDBZ", "ULFO", "ULMO", "UDRO", "UDCO"])
    func diskImageInEveryCompression(_ format: String) async throws {
        let h = try Harness()
        let image = try Self.diskImage(of: try Self.source(in: h), format: format, in: h)
        #expect(ArchiveKind.detect(image) == .dmg, "\(format) is a disk image")
        let opened = try await Self.open(image, in: h)
        #expect(opened.kind == .dmg)
        #expect(Self.contains(opened.staging, "Fixture.app"), "\(format) opened")
    }

    /// On a busy Mac an image can be gone again right after macOS said it was attached.
    @Test func anImageThatIsGoneAgainIsTriedAgain() async throws {
        let h = try Harness()
        let image = try Self.diskImage(of: try Self.source(in: h), format: "UDZO", in: h)
        let attaches = Counter()
        var unpacker = Unpacker()
        unpacker.hdiutil = { arguments in
            let output = try await Shell.run("/usr/bin/hdiutil", arguments)
            if arguments.first == "attach" { await attaches.increment() }
            if arguments.first == "attach", await attaches.value == 1, let place = arguments.firstIndex(of: "-mountpoint") {
                _ = try await Shell.run("/usr/bin/hdiutil", ["detach", arguments[place + 1], "-quiet", "-force"])
            }
            return output
        }
        let staging = h.build.appendingPathComponent("staging")
        #expect(try await unpacker.open(image, detected: .dmg, into: staging) == .dmg)
        #expect(await attaches.value == 2)
        #expect(Self.contains(staging, "Fixture.app"))
        #expect(try !Self.isAttached(image), "nothing stays attached")
    }

    /// macOS hands a freed disk number to the next image. A second go at letting one go must never
    /// eject whatever has the number by then: it could be something the person has open.
    @Test func aReusedDiskNumberIsLeftAlone() async throws {
        let ours = URL(fileURLWithPath: "/tmp/ours.dmg")
        let detaches = Counter()
        var unpacker = Unpacker()
        unpacker.hdiutil = { arguments in
            if arguments.first == "detach" {
                await detaches.increment()
                return Shell.Output(status: 1, stdout: Data(), stderr: Data("hdiutil: detach: timeout".utf8))
            }
            let owner = await detaches.value == 0 ? ours.path : "/tmp/someone-elses.dmg"
            let plist = ["images": [["image-path": owner, "system-entities": [["dev-entry": "/dev/disk7"], ["dev-entry": "/dev/disk7s1"]]]]]
            return Shell.Output(status: 0, stdout: try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0), stderr: Data())
        }
        await unpacker.detachLeftovers(of: ours)
        #expect(await detaches.value == 1)
    }

    @Test func apfsImageAndAnImageWithTheAppInAFolder() async throws {
        let h = try Harness()
        let apfs = try Self.diskImage(of: try Self.source(in: h), format: "UDZO", fileSystem: "APFS", in: h)
        #expect(Self.contains(try await Self.open(apfs, in: h).staging, "Fixture.app"))
        let nested = try Self.diskImage(of: try Self.source(in: h, nested: true), format: "UDZO", in: h)
        #expect(Self.contains(try await Self.open(nested, in: h).staging, "Fixture.app"), "an app inside a folder on the image comes out too")
    }

    /// Whether macOS has `image` attached right now, mounted or not.
    static func isAttached(_ image: URL) throws -> Bool {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/hdiutil")
        p.arguments = ["info", "-plist"]
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = FileHandle.nullDevice
        try p.run()
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        let plist = try PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any]
        let wanted = image.resolvingSymlinksInPath().path
        return (plist?["images"] as? [[String: Any]] ?? []).contains { entry in
            (entry["image-path"] as? String).map { URL(fileURLWithPath: $0).resolvingSymlinksInPath().path } == wanted
        }
    }

    /// A busy Mac can refuse a good image for a moment; a damaged one is refused for good.
    @Test func onlyAPassingRefusalGetsAnotherGo() {
        let nothing = "hdiutil: attach failed - no mountable file systems"
        #expect(Unpacker.isWorthAnotherGo(nothing, after: 0) && Unpacker.isWorthAnotherGo(nothing, after: 0.5))
        #expect(!Unpacker.isWorthAnotherGo(nothing, after: 1), "an image with nothing on it isn't tried forever")
        #expect(Unpacker.isWorthAnotherGo("hdiutil: attach failed - Resource temporarily unavailable", after: 2))
        #expect(!Unpacker.isWorthAnotherGo("hdiutil: attach failed - image not recognized", after: 0))
    }

    /// The slow formats are uncompressed into a second image first, which mustn't stay behind.
    @Test func lzmaAndBzip2ImagesOpenAndLeaveNothingBehind() async throws {
        for format in ["ULMO", "UDBZ"] {
            #expect(Unpacker.isSlowToRead(format))
            let h = try Harness()
            let image = try Self.diskImage(of: try Self.source(in: h), format: format, in: h)
            let staging = try await Self.open(image, in: h).staging
            #expect(Self.contains(staging, "Fixture.app"))
            let left = try FileManager.default.contentsOfDirectory(atPath: staging.deletingLastPathComponent().path)
            #expect(!left.contains { $0.hasPrefix("uncompressed-") })
        }
        #expect(!Unpacker.isSlowToRead("UDZO") && !Unpacker.isSlowToRead(nil))
    }

    /// Uncompressing first needs room for a second copy. On a disk with room for only one, the app
    /// still comes out, the slow way.
    @Test func aNearlyFullDiskStillFitsTheApp() async throws {
        let h = try Harness()
        let source = try Self.source(in: h)
        // Zeros: next to nothing in the compressed image, all of it once uncompressed.
        let big = source.appendingPathComponent("Fixture.app/Contents/Resources")
        try FileManager.default.createDirectory(at: big, withIntermediateDirectories: true)
        try Data(count: 24_000_000).write(to: big.appendingPathComponent("big"))
        let image = try Self.diskImage(of: source, format: "ULMO", in: h)

        let disk = h.build.appendingPathComponent("small.dmg"), mount = h.build.appendingPathComponent("small")
        try createImage(["-size", "40m", "-fs", "HFS+", "-volname", "Small", disk.path])
        try tool("/usr/bin/hdiutil", ["attach", "-quiet", "-nobrowse", "-mountpoint", mount.path, disk.path])
        do {
            let staging = mount.appendingPathComponent("job/staging")
            _ = try await Unpacker().unpack(image, kind: .dmg, into: staging)
            let size = try FileManager.default.attributesOfItem(atPath: staging.appendingPathComponent("Fixture.app/Contents/Resources/big").path)[.size] as? Int
            #expect(size == 24_000_000)
        } catch {
            Issue.record("it should have fitted: \(error)")
        }
        await Unpacker.detach(mount)
    }

    @Test func anImageLeftAttachedWithNothingMountedIsLetGo() async throws {
        // What a refused attach leaves behind since macOS 27.2: the image attached, nothing mounted,
        // and every further try refused until it's let go.
        let h = try Harness()
        let image = try Self.diskImage(of: try Self.source(in: h), format: "UDZO", fileSystem: "APFS", in: h)
        // hdiutil's own answer doesn't matter here, only where it leaves the image: a refusal that
        // leaves it attached is the very state this test is about.
        for _ in 0..<20 where try !Self.isAttached(image) {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/hdiutil")
            p.arguments = ["attach", "-nomount", "-nobrowse", "-readonly", image.path]
            p.standardOutput = FileHandle.nullDevice
            p.standardError = FileHandle.nullDevice
            try p.run()
            p.waitUntilExit()
            // macOS refuses while the other tests keep it busy with images of their own.
            if try !Self.isAttached(image) { try await Task.sleep(for: .seconds(1)) }
        }
        try #require(try Self.isAttached(image), "the image is attached with nothing mounted")

        await Unpacker().detachLeftovers(of: image)
        #expect(try !Self.isAttached(image), "the next try starts clean")
        #expect(Self.contains(try await Self.open(image, in: h).staging, "Fixture.app"), "and the image opens afterwards")
        #expect(try !Self.isAttached(image), "nothing stays attached once it has been read")
    }

    @Test func zipsAndTarballs() async throws {
        let h = try Harness()
        let flat = try Self.source(in: h), nested = try Self.source(in: h, nested: true)
        var archives: [(URL, ArchiveKind)] = []
        func zip(_ item: URL, _ name: String) throws {
            let out = h.build.appendingPathComponent(name)
            try tool("/usr/bin/ditto", ["-c", "-k", "--keepParent", item.path, out.path])
            archives.append((out, .zip))
        }
        func tar(_ flag: String, _ name: String, _ kind: ArchiveKind) throws {
            let out = h.build.appendingPathComponent(name)
            try tool("/usr/bin/tar", ["-c\(flag)f", out.path, "-C", flat.path, "Fixture.app"])
            archives.append((out, kind))
        }
        try zip(flat.appendingPathComponent("Fixture.app"), "Fixture.zip")
        try zip(nested.appendingPathComponent("Fixture 1.1"), "Fixture-in-a-folder.zip")
        try tar("z", "Fixture.tar.gz", .tarGzip)
        try tar("j", "Fixture.tbz", .tarBzip2)
        try tar("J", "Fixture.tar.xz", .tarXz)
        try tar("", "Fixture.tar", .tar)
        for (archive, kind) in archives {
            #expect(ArchiveKind.detect(archive) == kind, "\(archive.lastPathComponent)")
            let opened = try await Self.open(archive, in: h)
            #expect(opened.kind == kind, "\(archive.lastPathComponent)")
            #expect(Self.contains(opened.staging, "Fixture.app"), "\(archive.lastPathComponent) opened")
        }
    }

    @Test func installerPackagesAloneOrOnAnImage() async throws {
        let h = try Harness()
        let src = try Self.source(in: h)
        let pkg = h.build.appendingPathComponent("Fixture.pkg")
        try tool("/usr/bin/pkgbuild", ["--quiet", "--root", src.appendingPathComponent("Fixture.app").path, "--identifier", bundleID,
                                            "--version", "1.1", "--install-location", "/Applications/Fixture.app", pkg.path])
        #expect(ArchiveKind.detect(pkg) == .pkg)
        let folder = h.build.appendingPathComponent("pkg-src")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try FileManager.default.copyItem(at: pkg, to: folder.appendingPathComponent("Fixture.pkg"))
        let image = try Self.diskImage(of: folder, format: "UDZO", in: h)
        #expect(Self.contains(try await Self.open(image, in: h).staging, "Fixture.pkg"), "a package on an image comes out for Installer")
    }

    /// A disk image read as a zip: ditto can't open it, so the other openers get a turn.
    @Test func aMisreadArchiveStillOpens() async throws {
        let h = try Harness()
        let image = try Self.diskImage(of: try Self.source(in: h), format: "UDZO", in: h)
        let opened = try await Self.open(image, in: h, readAs: .zip)
        #expect(opened.kind == .dmg, "the other openers get a turn")
        #expect(Self.contains(opened.staging, "Fixture.app"))
    }

    /// hdiutil prints a deprecation warning before every answer on newer systems; the person sees
    /// the answer, not the warning.
    @Test func aToolsWarningsStayOutOfTheReason() async throws {
        let h = try Harness()
        let file = h.build.appendingPathComponent("not-an-image.dmg")
        try Data(repeating: 0x41, count: 4096).write(to: file)
        let failure = await #expect(throws: Unpacker.Failure.self) {
            try await Unpacker().unpack(file, kind: .dmg, into: h.build.appendingPathComponent("staging-warn"))
        }
        let reason = failure?.errorDescription ?? ""
        #expect(reason.contains("hdiutil attach:") && !reason.lowercased().contains("deprecated"), "\(reason)")
        #expect(!reason.contains("\n"))
    }

    @Test func theNameBreaksATieWhenTheBytesSayNothing() throws {
        let h = try Harness()
        let file = h.build.appendingPathComponent("download")
        try Data(repeating: 0x41, count: 700).write(to: file)
        #expect(ArchiveKind.detect(file, name: "Foo.dmg") == .dmg)
        #expect(ArchiveKind.detect(file, name: "Foo.tar.bz2") == .tarBzip2)
        #expect(ArchiveKind.detect(file, name: "Foo.bin") == .unknown)
        #expect(ArchiveKind.detect(file) == .unknown)
    }

    @Test func anUnopenableDownloadIsRefusedWithTheFileFacts() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        h.client.serveDownload(h.downloadURL, data: Data("<html>not an archive</html>".utf8) + Data(repeating: 0, count: 600))
        let outcome = await h.install(app, h.caskRelease(sha256: nil))
        h.expectRefused(outcome, .unpack)
        guard case let .refused(refusal) = outcome else { return }
        let evidence = try #require(refusal.evidence)
        #expect(evidence.contains("Fixture-1.1.zip") && evidence.contains("starts 3c68746d") && evidence.contains("read as zip"))
    }
}

@Suite struct InstallerHelpers {
    @Test func archiveKinds() throws {
        let h = try Harness()
        func write(_ bytes: [UInt8], _ name: String) throws -> URL {
            let url = h.build.appendingPathComponent(name)
            var data = Data(bytes)
            data.append(Data(repeating: 0, count: 600))
            try data.write(to: url)
            return url
        }
        #expect(ArchiveKind.detect(try write([0x50, 0x4B, 0x03, 0x04], "a.bin")) == .zip)
        #expect(ArchiveKind.detect(try write(Array("xar!".utf8), "b.bin")) == .pkg)
        #expect(ArchiveKind.detect(try write([0x1F, 0x8B], "c.bin")) == .tarGzip)
        #expect(ArchiveKind.detect(try write([0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00], "d.bin")) == .tarXz)
        #expect(ArchiveKind.detect(try write(Array("<html>".utf8), "e.bin")) == .unknown)
    }

    /// Brave ships an lzma-compressed image (ULMO) and iStripper a bzip2 one (UDBZ): both open with
    /// the compressor's magic, so only the "koly" trailer says they're disk images, not tarballs.
    @Test func compressedDiskImagesAreImagesNotTarballs() throws {
        let h = try Harness()
        func image(startingWith magic: [UInt8], _ name: String) throws -> URL {
            let url = h.build.appendingPathComponent(name)
            var data = Data(magic)
            data.append(Data(repeating: 0, count: 2000))
            var trailer = Data("koly".utf8)
            trailer.append(Data(repeating: 0, count: 508))
            data.append(trailer)
            try data.write(to: url)
            return url
        }
        #expect(ArchiveKind.detect(try image(startingWith: [0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00], "lzma.dmg")) == .dmg)
        #expect(ArchiveKind.detect(try image(startingWith: Array("BZh9".utf8), "bzip2.dmg")) == .dmg)
        #expect(ArchiveKind.detect(try image(startingWith: [0x78, 0xDA], "zlib.dmg")) == .dmg)
    }

    @Test func pkgutilOutput() {
        let text = """
        Package "AdGuard.pkg":
           Status: signed by a developer certificate issued by Apple for distribution
           Notarization: trusted by the Apple notary service
           Certificate Chain:
            1. Developer ID Installer: Adguard Software Limited (TC3Q7MAJXF)
               Expires: 2027-02-01 00:00:00 +0000
            2. Developer ID Certification Authority
        """
        #expect(PkgutilSignatureReader.teamID(fromCheckSignature: text) == "TC3Q7MAJXF")
        #expect(PkgutilSignatureReader.teamID(fromCheckSignature: "Status: no signature") == nil)
    }

    @Test func sha256Streaming() throws {
        let h = try Harness()
        let url = h.build.appendingPathComponent("x")
        try Data("hello".utf8).write(to: url)
        #expect(try DownloadVerifier.sha256Hex(of: url) == "2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824")
    }
}

@Suite struct CommunityFeedInstalls {
    @Test func aReleaseFromACommunityListedFeedIsNeverInstalled() async throws {
        let h = try Harness()
        let app = try h.installed()
        let data = try h.serveZip()
        var release = try h.sparkleRelease(signing: data)
        release.listedByCommunity = true
        h.expectRefused(await h.install(app, release), .trustedOrigin)
    }
}

@Suite struct KeepingEarlierVersions {
    func setUp() throws -> (root: URL, kept: EarlierVersions, trash: URL) {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-earlier-\(UUID().uuidString)")
        let trash = root.appendingPathComponent("Trash")
        return (root, EarlierVersions(directory: root.appendingPathComponent("Earlier Versions"), trash: FolderTrash(folder: trash)), trash)
    }

    @Test func keepsOneVersionPerAppAndTrashesTheOneBefore() throws {
        let (root, kept, trash) = try setUp()
        defer { try? FileManager.default.removeItem(at: root) }
        let v1 = try makeBundle(in: root.appendingPathComponent("a"), name: "Fixture 1.0", short: "1.0", build: "100")
        let first = try kept.keep(v1, bundleID: bundleID)
        #expect(FileManager.default.fileExists(atPath: first.path))
        let v2 = try makeBundle(in: root.appendingPathComponent("b"), name: "Fixture 1.1", short: "1.1", build: "110")
        let second = try kept.keep(v2, bundleID: bundleID)
        #expect(FileManager.default.fileExists(atPath: second.path))
        #expect(!FileManager.default.fileExists(atPath: first.path), "only the latest earlier version stays")
        #expect((try? FileManager.default.contentsOfDirectory(atPath: trash.path))?.contains("Fixture 1.0.app") == true, "and the older one went to the Trash, not away")
    }

    @Test func afterThirtyDaysItGoesToTheTrash() throws {
        let (root, kept, trash) = try setUp()
        defer { try? FileManager.default.removeItem(at: root) }
        let old = try makeBundle(in: root.appendingPathComponent("a"), name: "Fixture 0.9", short: "0.9", build: "90")
        let now = Date()
        let kept1 = try kept.keep(old, bundleID: bundleID, now: now.addingTimeInterval(-31 * 86400))
        #expect(kept.prune(now: now).map(\.lastPathComponent) == [kept1.lastPathComponent])
        #expect(!FileManager.default.fileExists(atPath: kept1.path))
        #expect((try? FileManager.default.contentsOfDirectory(atPath: trash.path))?.isEmpty == false)
        let fresh = try makeBundle(in: root.appendingPathComponent("b"), name: "Fixture 1.0", short: "1.0", build: "100")
        _ = try kept.keep(fresh, bundleID: bundleID, now: now)
        #expect(kept.prune(now: now).isEmpty, "a fresh copy stays")
    }
}

@Suite struct PackageHandoffs {
    @Test func packagesHandedToInstallerArePrunedAfterADay() async throws {
        let work = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-packages-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: work) }
        let packages = work.appendingPathComponent("Packages")
        try FileManager.default.createDirectory(at: packages, withIntermediateDirectories: true)
        let old = packages.appendingPathComponent("Old.pkg")
        let fresh = packages.appendingPathComponent("Fresh.pkg")
        try Data("old".utf8).write(to: old)
        try Data("fresh".utf8).write(to: fresh)
        try FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-2 * 24 * 3600)], ofItemAtPath: old.path)

        await AppInstaller.prunePackages(in: work)
        #expect(!FileManager.default.fileExists(atPath: old.path), "a package Installer was given two days ago is gone")
        #expect(FileManager.default.fileExists(atPath: fresh.path), "today's stays until Installer is done with it")
        await AppInstaller.prunePackages(in: work.appendingPathComponent("never-made"))
    }

    /// Quitting halfway can leave a disk image attached inside the folder, which then can't be deleted.
    @Test func anImageLeftAttachedByAQuitIsLetGoAndPruned() async throws {
        let h = try Harness()
        let image = try ArchiveFormats.diskImage(of: try ArchiveFormats.source(in: h), format: "UDZO", in: h)
        let work = h.root.appendingPathComponent("work"), job = work.appendingPathComponent(UUID().uuidString)
        let mount = job.appendingPathComponent(Unpacker.mountPrefix + "x")
        try FileManager.default.createDirectory(at: mount, withIntermediateDirectories: true)
        try tool("/usr/bin/hdiutil", ["attach", "-quiet", "-nobrowse", "-readonly", "-mountpoint", mount.path, image.path])
        #expect(try ArchiveFormats.isAttached(image))
        await AppInstaller.prunePackages(in: work, olderThan: -1)
        #expect(!FileManager.default.fileExists(atPath: job.path))
        #expect(try !ArchiveFormats.isAttached(image))
    }

    @Test func downloadsLeftBehindByAQuitArePrunedAfterADay() async throws {
        let work = FileManager.default.temporaryDirectory.appendingPathComponent("burnish-jobs-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: work) }
        let old = work.appendingPathComponent(UUID().uuidString), running = work.appendingPathComponent(UUID().uuidString)
        let other = work.appendingPathComponent("Not a download")
        for folder in [old, running, other] { try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true) }
        for folder in [old, other] {
            try FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-2 * 24 * 3600)], ofItemAtPath: folder.path)
        }
        await AppInstaller.prunePackages(in: work)
        #expect(!FileManager.default.fileExists(atPath: old.path))
        #expect(FileManager.default.fileExists(atPath: running.path), "a download going on now is left alone")
        #expect(FileManager.default.fileExists(atPath: other.path), "only Burnish's own job folders go")
    }
}

// MARK: Copies their developer didn't sign, replaced only when the person says so

@Suite struct ReplacingUnsignedCopies {
    /// What a re-signed copy looks like: a certificate, but no Team ID.
    private let resigned = CodeSignature(kind: .other, teamID: nil, authority: "Somebody")

    @Test func theDevelopersSignedCopyTakesItsPlace() async throws {
        for signature in [resigned, .unsigned, CodeSignature(kind: .adHoc)] {
            let h = try Harness()
            let app = try h.installed(team: "UNSIGNED", edKey: false, signature: signature)
            let data = try h.serveZip(team: teamB)
            let outcome = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data)))
            guard case let .installed(oldCopy?, _) = outcome else { Issue.record("got \(outcome)"); return }
            #expect(h.installedVersion() == "1.1")
            #expect(shortVersion(of: oldCopy) == "1.0", "the old copy is in the Trash")
        }
    }

    @Test func neverWithoutBeingAsked() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: resigned)
        let data = try h.serveZip(team: teamB)
        h.expectRefused(await h.install(app, h.caskRelease(sha256: h.sha(data))), .unsignedInstalledApp)
        #expect(h.client.requests.isEmpty, "refused before downloading")
    }

    /// Whoever re-signed the copy could have changed the feed or the key inside it.
    @Test func neverFromTheCopysOwnFeed() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: true, signature: resigned)
        let data = try h.serveZip(team: teamB)
        var release = try h.sparkleRelease(signing: data)
        release.sha256 = h.sha(data)
        h.expectRefused(await h.replaceUnsigned(app, release), .trustedOrigin)
        #expect(h.client.requests.isEmpty)
    }

    @Test func neverWithoutAMatchingChecksum() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: resigned)
        try h.serveZip(team: teamB)
        h.expectRefused(await h.replaceUnsigned(app, h.caskRelease(sha256: nil)), .checksum)
        #expect(h.client.requests.isEmpty, "no checksum, no download")
        h.expectRefused(await h.replaceUnsigned(app, h.caskRelease(sha256: String(repeating: "0", count: 64))), .checksum)
    }

    @Test func aBadNewCopyIsRefusedNotHandedOver() async throws {
        // A signature that's broken, one Gatekeeper turns down, and a different app altogether.
        for (team, id, gatekeeper) in [("BROKEN", bundleID, true), (teamB, bundleID, false), (teamB, "com.attacker.fixture", true), ("UNSIGNED", "com.attacker.fixture", true)] {
            let h = try Harness()
            h.gatekeeper.accept = gatekeeper
            let app = try h.installed(team: "UNSIGNED", edKey: false, signature: resigned)
            let data = try h.serveZip(id: id, team: team)
            h.expectRefused(await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data))), .sameDeveloper)
            #expect(!FileManager.default.fileExists(atPath: h.root.appendingPathComponent("Handed over").path))
        }
    }

    @Test func anUnsignedDownloadIsHandedOverNeverInstalled() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: .unsigned)
        h.apps.runningPIDs = [42]
        let data = try h.serveZip(team: "UNSIGNED")
        let outcome = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data)))
        guard case let .handedOver(file) = outcome else { Issue.record("got \(outcome)"); return }
        #expect(try Data(contentsOf: file) == data, "the download, just as it came")
        #expect(file.lastPathComponent == "Fixture-1.1.zip")
        #expect(h.installedVersion() == "1.0", "old app untouched")
        #expect(h.apps.quitRequests == 0, "and left running")
        #expect(h.trashIsEmpty)
        // macOS only warns about files that carry this mark.
        let mark = try file.resourceValues(forKeys: [.quarantinePropertiesKey]).quarantineProperties
        #expect(mark?.isEmpty == false, "marked as downloaded")
        // Asked again, the first file stays as it is.
        guard case let .handedOver(second) = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data))) else { Issue.record("no second file"); return }
        #expect(second != file && FileManager.default.fileExists(atPath: file.path))
    }

    /// An address like ".../download" says nothing about the type, and Finder needs one to open it.
    @Test func aHandedOverFileAlwaysHasAFileType() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: .unsigned)
        let data = try h.serveZip(team: "UNSIGNED"), address = "https://example.com/latest/download"
        h.client.serveDownload(address, data: data)
        guard case let .handedOver(file) = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data), url: address)) else {
            Issue.record("not handed over"); return
        }
        #expect(file.lastPathComponent == "download.zip")
        #expect(AppInstaller.downloadName("Tool-1.1.dmg", kind: .dmg) == "Tool-1.1.dmg")
        #expect(AppInstaller.downloadName("Tool 1.1", kind: .dmg) == "Tool 1.1.dmg")
    }

    /// The same with macOS's own signature checks instead of stand-ins.
    @Test func aRealAdHocDownloadIsHandedOver() async throws {
        let h = try Harness()
        h.signatures = SplitSignatures(installedFolder: h.applications)
        h.validator = SecuritySignatureValidator()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: .unsigned)
        let data = try h.serveZip(team: nil) { try codesignAdHoc($0) }
        let outcome = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data)))
        guard case .handedOver = outcome else { Issue.record("got \(outcome)"); return }
        #expect(h.installedVersion() == "1.0")
    }

    @Test func anUnsignedDownloadThatIsNotNewerIsRefused() async throws {
        let h = try Harness()
        let app = try h.installed(team: "UNSIGNED", edKey: false, signature: .unsigned)
        let data = try h.serveZip(short: "1.0", build: "100", team: "UNSIGNED")
        h.expectRefused(await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data))), .notNewer)
    }

    /// A signed app whose update lost its signature is a warning sign, so the file isn't offered.
    @Test func aSignedAppNeverGetsAnUnsignedDownload() async throws {
        let h = try Harness()
        let app = try h.installed(edKey: false)
        let data = try h.serveZip(team: "UNSIGNED")
        h.expectRefused(await h.install(app, h.caskRelease(sha256: h.sha(data))), .sameDeveloper)
        h.expectRefused(await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(data))), .changedSinceCheck)
    }

    @Test func applesAndPeoplesOwnBuildsAreLeftAlone() async throws {
        for kind in [CodeSignature.Kind.apple, .development] {
            let signature = CodeSignature(kind: kind, teamID: nil)
            #expect(!signature.canBeReplacedWhenAsked)
        }
        #expect(!CodeSignature(kind: .developerID, teamID: teamA).canBeReplacedWhenAsked)
        #expect(resigned.canBeReplacedWhenAsked)
    }

    @Test func aPackageOnlyOpensWhenItsSigned() async throws {
        for team in [teamB, nil] {
            let h = try Harness()
            let app = try h.installed(team: "UNSIGNED", edKey: false, signature: .unsigned)
            h.packages.team = team
            var pkg = Data("xar!".utf8)
            pkg.append(Data(repeating: 0, count: 600))
            h.client.serveDownload(h.downloadURL, data: pkg)
            let outcome = await h.replaceUnsigned(app, h.caskRelease(sha256: h.sha(pkg)))
            if team == nil { h.expectRefused(outcome, .package) } else {
                guard case .openedInInstaller = outcome else { Issue.record("got \(outcome)"); return }
            }
        }
    }
}
