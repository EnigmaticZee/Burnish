import Foundation

/// Opens a downloaded archive into a staging folder. Disk images are copied out and detached
/// straight away, so nothing stays mounted.
public struct Unpacker: Sendable {
    public enum Failure: Error, Equatable, LocalizedError {
        case unsupported
        case licenseAgreement
        case tool(String)

        public var errorDescription: String? {
            switch self {
            case .unsupported: String(localized: "Burnish can't open this kind of download")
            case .licenseAgreement: String(localized: "This download asks you to accept a licence agreement first")
            case .tool(let detail): String(localized: "The download couldn't be opened (\(detail))")
            }
        }
    }

    /// Runs `hdiutil`; tests stand in for a busy Mac here.
    var hdiutil: @Sendable ([String]) async throws -> Shell.Output = { try await Shell.run("/usr/bin/hdiutil", $0) }

    public init() {}

    /// Opens `file` as `detected`, and when that tool can't read it gives the other openers a turn,
    /// so a misread of the first bytes costs a second rather than the install. Returns the kind
    /// that worked; when none does, the failure is the one for the kind Burnish read.
    public func open(_ file: URL, detected: ArchiveKind, into destination: URL) async throws(Failure) -> ArchiveKind {
        let alternatives: [ArchiveKind] = [.dmg, .zip, .tar].filter { $0.opener != detected.opener }
        var firstFailure: Failure?
        for kind in [detected] + alternatives where kind != .pkg {
            do {
                _ = try await unpack(file, kind: kind, into: destination)
                return kind
            } catch .licenseAgreement {
                throw .licenseAgreement
            } catch {
                if kind == detected { firstFailure = error }
                try? FileManager.default.removeItem(at: destination)
            }
        }
        throw firstFailure ?? .unsupported
    }

    /// Unpacks `file` into `destination` and returns it.
    func unpack(_ file: URL, kind: ArchiveKind, into destination: URL) async throws(Failure) -> URL {
        do {
            try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
        } catch {
            throw .tool(error.localizedDescription)
        }
        switch kind {
        case .zip:
            try await run("/usr/bin/ditto", ["-x", "-k", file.path, destination.path])
        case .tarGzip, .tarBzip2, .tarXz, .tar:
            try await run("/usr/bin/tar", ["-xf", file.path, "-C", destination.path])
        case .dmg:
            try await copyOutOfDiskImage(file, into: destination)
        case .pkg, .unknown:
            throw .unsupported
        }
        return destination
    }

    private func copyOutOfDiskImage(_ download: URL, into destination: URL) async throws(Failure) {
        // A licence agreement must be accepted by the person, never by Burnish.
        let info = await imageInfo(download)
        if let properties = info?["Properties"] as? [String: Any], properties["Software License Agreement"] as? Bool == true {
            throw .licenseAgreement
        }
        let uncompressed = info.flatMap { Self.isSlowToRead($0["Format"] as? String) } == true ? await uncompress(download, beside: destination) : nil
        if let uncompressed {
            defer { try? FileManager.default.removeItem(at: uncompressed) }
            do { return try await copy(outOf: uncompressed, into: destination) } catch {}
            // The extra copy may have filled the disk. Without it there can be room enough.
            try? FileManager.default.removeItem(at: uncompressed)
            do {
                try? FileManager.default.removeItem(at: destination)
                try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
            } catch {
                throw .tool(error.localizedDescription)
            }
        }
        try await copy(outOf: download, into: destination)
    }

    static let mountPrefix = "mount-"

    private func copy(outOf image: URL, into destination: URL) async throws(Failure) {
        let mountPoint = destination.deletingLastPathComponent().appendingPathComponent(Self.mountPrefix + UUID().uuidString)
        let attach = try await attach(image, at: mountPoint)
        guard attach.succeeded else {
            if attach.errorText.lowercased().contains("license") { throw .licenseAgreement }
            throw .tool("hdiutil attach: \(lastLine(attach.errorText))")
        }
        do {
            // Skip the usual "Applications" shortcut and any other symlink.
            let items = try FileManager.default.contentsOfDirectory(at: mountPoint, includingPropertiesForKeys: [.isSymbolicLinkKey, .isDirectoryKey])
                .filter { !$0.lastPathComponent.hasPrefix(".") && (try? $0.resourceValues(forKeys: [.isSymbolicLinkKey]))?.isSymbolicLink != true }
            let installable = items.filter { ["app", "pkg", "mpkg"].contains($0.pathExtension.lowercased()) }
            // Some images keep the app inside a folder; then the folders come out instead.
            let wanted = installable.isEmpty
                ? items.filter { (try? $0.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory == true }
                : installable
            for item in wanted {
                try await run("/usr/bin/ditto", [item.path, destination.appendingPathComponent(item.lastPathComponent).path])
            }
        } catch let failure as Failure {
            await Self.detach(mountPoint)
            throw failure
        } catch {
            await Self.detach(mountPoint)
            throw .tool(error.localizedDescription)
        }
        await Self.detach(mountPoint)
    }

    private func imageInfo(_ image: URL) async -> [String: Any]? {
        guard let info = try? await Shell.run("/usr/bin/hdiutil", ["imageinfo", "-plist", image.path]), info.succeeded else { return nil }
        return try? PropertyListSerialization.propertyList(from: info.stdout, format: nil) as? [String: Any]
    }

    /// lzma and bzip2 images. Copying out of one uncompresses it on a single core.
    static func isSlowToRead(_ format: String?) -> Bool { ["ULMO", "UDBZ"].contains(format) }

    /// `hdiutil convert` uncompresses on every core, so a big app comes out several times sooner
    /// than by copying from the compressed image. Nil when it can't (a full disk, say); then the
    /// image is read the slow way.
    private func uncompress(_ image: URL, beside destination: URL) async -> URL? {
        let target = destination.deletingLastPathComponent().appendingPathComponent("uncompressed-\(UUID().uuidString).dmg")
        if let output = try? await Shell.run("/usr/bin/hdiutil", ["convert", image.path, "-format", "UDRO", "-o", target.path]), output.succeeded {
            return target
        }
        try? FileManager.default.removeItem(at: target)
        return nil
    }

    /// `hdiutil attach` answers "Resource temporarily unavailable" while macOS is busy with other
    /// images, and since macOS 27.2 a refused APFS image stays attached with nothing mounted, which
    /// makes every further try fail the same way. So each one starts clean, letting go of whatever
    /// the last left behind; after that a short wait and another go is all it needs.
    /// On a very busy Mac a good image can also be answered with "no mountable file systems"; that one
    /// gets two more goes and no more, since an image with nothing on it says the same. And "attached"
    /// only counts while the image is really there: it can be gone again by the time it's read.
    private func attach(_ image: URL, at mountPoint: URL) async throws(Failure) -> Shell.Output {
        var output: Shell.Output?
        for delay in [0.0, 0.5, 1, 2, 3] {
            if delay > 0 {
                await detachLeftovers(of: image)
                try? await Task.sleep(for: .seconds(delay))
            }
            do {
                output = try await hdiutil([
                    // macOS's own look over the image is skipped: it takes seconds, and only finds damage.
                    // The app inside still has its whole signature checked, file by file.
                    "attach", "-noverify", "-nobrowse", "-readonly", "-noautoopen", "-plist", "-mountpoint", mountPoint.path, image.path,
                ])
            } catch {
                throw .tool(error.localizedDescription)
            }
            guard let output else { continue }
            if output.succeeded ? Self.isMounted(mountPoint) : !Self.isWorthAnotherGo(output.errorText, after: delay) { return output }
        }
        await detachLeftovers(of: image)
        guard let output else { throw .tool("hdiutil attach: no answer") }
        return output
    }

    private static func isMounted(_ mountPoint: URL) -> Bool {
        (try? URL(fileURLWithPath: mountPoint.path).resourceValues(forKeys: [.isVolumeKey]))?.isVolume == true
    }

    static func isWorthAnotherGo(_ refusal: String, after delay: Double) -> Bool {
        refusal.contains("temporarily unavailable") || (refusal.contains("no mountable file systems") && delay < 1)
    }

    /// Lets go of `image` when a refused attach left it attached without a mount point. Only the
    /// file Burnish itself downloaded is ever named here, so nothing else's image is touched.
    /// macOS gives a freed disk number to the next image, so whose it is gets looked up before every go.
    func detachLeftovers(of image: URL) async {
        for delay in [0.0, 0.5, 1.5] {
            if delay > 0 { try? await Task.sleep(for: .seconds(delay)) }
            let disks = await disks(of: image)
            if disks.isEmpty { return }
            // An APFS image has two, and letting go of one can free the other.
            for disk in disks {
                if disk != disks[0], await !self.disks(of: image).contains(disk) { continue }
                _ = try? await hdiutil(["detach", disk, "-quiet"])
            }
        }
    }

    /// The whole disks ("/dev/disk7", not "/dev/disk7s1") `image` is attached as right now.
    /// Detaching one takes its slices along.
    private func disks(of image: URL) async -> [String] {
        guard let info = try? await hdiutil(["info", "-plist"]), info.succeeded,
              let plist = try? PropertyListSerialization.propertyList(from: info.stdout, format: nil) as? [String: Any],
              let images = plist["images"] as? [[String: Any]] else { return [] }
        let wanted = image.resolvingSymlinksInPath().path
        return images.filter { entry in
            (entry["image-path"] as? String).map { URL(fileURLWithPath: $0).resolvingSymlinksInPath().path } == wanted
        }
        .flatMap { ($0["system-entities"] as? [[String: Any]] ?? []).compactMap { $0["dev-entry"] as? String } }
        .filter { $0.dropFirst("/dev/disk".count).allSatisfy(\.isNumber) }
    }

    /// Spotlight or a virus scanner can hold on to an image for a moment, so a refusal gets another go.
    static func detach(_ mountPoint: URL) async {
        for delay in [0.0, 0.5, 1.5] {
            if delay > 0 { try? await Task.sleep(for: .seconds(delay)) }
            if let output = try? await Shell.run("/usr/bin/hdiutil", ["detach", mountPoint.path, "-quiet"]), output.succeeded { return }
        }
    }

    private func run(_ tool: String, _ args: [String]) async throws(Failure) {
        let output: Shell.Output
        do {
            output = try await Shell.run(tool, args)
        } catch {
            throw .tool(error.localizedDescription)
        }
        // ditto answers "done" even when a file in the middle didn't fit.
        if let full = output.errorText.split(separator: "\n").last(where: { $0.hasSuffix("No space left on device") }) {
            throw .tool("\((tool as NSString).lastPathComponent): \(full.suffix(23))")
        }
        guard output.succeeded else { throw .tool("\((tool as NSString).lastPathComponent): \(lastLine(output.errorText))") }
    }

    /// The tool's verdict, without the warnings it printed on the way (hdiutil's deprecation note
    /// comes before every answer on newer systems).
    private func lastLine(_ text: String) -> String {
        text.split(separator: "\n").last.map { String($0).trimmingCharacters(in: .whitespaces) } ?? text
    }
}
