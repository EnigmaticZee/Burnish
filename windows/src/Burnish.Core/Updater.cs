using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Burnish.Core
{
    /// <summary>What a file's signature says. Broken means there is one, but it doesn't fit the file or isn't trusted.</summary>
    public enum Signed { No, Yes, Broken }

    public sealed class SignatureFacts
    {
        public Signed State;
        /// <summary>The company or person it was given to.</summary>
        public string Company;
    }

    /// <summary>A download on its way: how large the server says it is (0 when it doesn't), and where it ended up.</summary>
    public sealed class Arriving : IDisposable
    {
        public Stream Content;
        public long Size;
        public string Address = "";
        public void Dispose() => Content?.Dispose();
    }

    /// <summary>How to start an installer. Without a program, the download itself is started.</summary>
    public sealed class Command
    {
        public string Program, Arguments = "";
        public bool AsAdmin;
        /// <summary>The person clicks through it.</summary>
        public bool IsShown;
    }

    /// <summary>Everything an update needs from Windows and the network. The tests put bad files in here.</summary>
    public interface IPc
    {
        PcFacts Facts { get; }
        /// <summary>A small file over HTTPS, and never more than this many bytes.</summary>
        byte[] Read(string address, int most);
        byte[] Unpack(byte[] versionList);
        /// <summary>A file kept from before, by its checksum, or null. It is checked again after reading.</summary>
        byte[] Saved(string sha256);
        void Save(string sha256, byte[] bytes);
        Arriving Download(string address);
        /// <summary>A new, empty folder that only this update uses.</summary>
        string NewFolder();
        void Remove(string folder);
        SignatureFacts SignatureOf(string file);
        /// <summary>What Windows' virus scan says about a file, or null when it has no objection.</summary>
        string VirusIn(string file, string address);
        bool IsOpen(InstalledApp app);
        /// <summary>Asks the app to close, as its own cross would, and waits a little. False when it is still open.</summary>
        bool Close(InstalledApp app);
        void OpenAgain(InstalledApp app);
        /// <summary>Starts it, waits until it ends and returns its code. Null when the person said no to Windows' question.</summary>
        int? Run(Command command, string file);
        List<InstalledApp> Apps();
        void Wait(TimeSpan time);
    }

    /// <summary>Follows an update and answers its questions.</summary>
    public interface IWatcher
    {
        /// <param name="company">Who the installed copy is signed by, or null.</param>
        void Found(string source, string company);
        void Downloading(long done, long size);
        void Checking();
        void Installing();
        /// <summary>A question only the person can answer. True means go on.</summary>
        bool Ask(string question, string yes);
    }

    public enum Ending { Updated, NeedsRestart, Refused, LeftOut }

    public sealed class Outcome
    {
        public Ending Ending;
        /// <summary>Why, in plain words. Empty when there is nothing to say.</summary>
        public string Why = "";
        /// <summary>The app's own page, for doing it by hand.</summary>
        public string Page = "";
    }

    /// <summary>
    /// Updates one app. Every check comes before anything is started, and any doubt ends in a question or a no:
    /// see "Installing" in ARCHITECTURE.md. The tests feed each check a bad file.
    /// </summary>
    public sealed class Updater
    {
        const long MaxSize = 8L * 1024 * 1024 * 1024;

        readonly IPc pc;
        public Updater(IPc pc) => this.pc = pc;

        sealed class Stop : Exception
        {
            public readonly Ending Ending;
            public Stop(string why, Ending ending = Ending.Refused) : base(why) => Ending = ending;
        }

        /// <param name="quietly">Burnish runs the installer itself; otherwise it opens it for the person.</param>
        public Outcome Run(CheckResult result, bool quietly, IWatcher watcher)
        {
            string page = "", folder = null;
            try
            {
                return new Outcome { Ending = Try(result, quietly, watcher, ref page, ref folder, out string note), Why = note, Page = page };
            }
            catch (Stop stop) { return new Outcome { Ending = stop.Ending, Why = stop.Message, Page = page }; }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is TimeoutException || e is InvalidOperationException)
            {
                return new Outcome { Ending = Ending.Refused, Why = "Something went wrong: " + e.Message, Page = page };
            }
            finally { if (folder != null) pc.Remove(folder); }
        }

        Ending Try(CheckResult result, bool quietly, IWatcher watcher, ref string page, ref string folder, out string note)
        {
            note = "";
            var app = result.App;
            var offer = result.UsesOffer ? result.Offer : null;
            if (result.Status != Status.UpdateAvailable || (offer == null && !result.Match.CanRaiseAlert)) throw new Stop("Burnish isn't sure enough about this app");

            // ---- What to download ----
            page = offer?.Details.Page ?? "";
            if (offer?.Kind == OfferKind.UpdatesItself) throw new Stop("This app updates itself, with a check of its maker's key that only it can do. Open it to get the new version");
            if (offer?.Kind == OfferKind.Community) throw new Stop("Burnish knows about this version from its community list, and never installs from there");
            var versions = offer == null ? VersionsOf(result.Match.Package) : null;
            var details = offer != null ? offer.Details : DetailsOf(result.Match.Package, versions, result.NewVersion) ?? throw new Stop($"The catalogue has no details for {result.NewVersion}");
            page = details.Page;
            var installer = InstallerChoice.Choose(app, details, pc.Facts, out string why) ?? throw new Stop(why);
            if (installer.Upgrade == "deny" || installer.Upgrade == "uninstallprevious") throw new Stop("The old version has to be removed before the new one goes in, so this one is left to you");
            if (installer.Elevation == "elevationprohibited" && pc.Facts.IsAdmin) throw new Stop("This app can't be installed while Burnish runs as administrator");
            string source = Source.Of(installer.Address) ?? throw new Stop("Its download isn't on a secure address");
            if (!IsHex(installer.Sha256, 64) && !(offer?.Kind == OfferKind.OwnFeed && IsHex(installer.Sha512, 128))) throw new Stop("There is no checksum for its download, so it can't be checked");
            var command = CommandFor(installer, app, quietly);

            // ---- What is known about the copy that's here ----
            var old = string.IsNullOrEmpty(app.ProgramPath) ? null : pc.SignatureOf(app.ProgramPath);
            // Many apps name no program, but Windows keeps the installer they came with, and that says who made it.
            if (old?.State != Signed.Yes && !string.IsNullOrEmpty(app.PackagePath) && pc.SignatureOf(app.PackagePath) is SignatureFacts kept && kept.State == Signed.Yes) old = kept;
            string company = old?.State == Signed.Yes ? old.Company : null;
            watcher.Found(source, company);
            var doubts = new List<string>();
            if (company == null)
            {
                // Nobody's signature to compare with, so the source has to prove itself.
                if (offer?.Kind != OfferKind.OwnFeed && result.Match.Confidence < Confidence.High) doubts.Add("Burnish knows it by its name and maker only.");
                if (offer != null) doubts.Add("Burnish can't tell who signed your copy, and Microsoft's catalogue doesn't list this version yet.");
                if (offer != null ? !Source.IsSame(installer.Address, offer.KnownAddress) : !CameFromHere(result, versions, installer.Address)) doubts.Add($"This version comes from {source}, and Burnish can't confirm that earlier ones did too.");
            }

            // ---- Download and check ----
            folder = pc.NewFolder();
            string file = Path.Combine(folder, "installer" + (installer.IsMsi ? ".msi" : ".exe"));
            Fetch(installer, file, watcher);
            watcher.Checking();
            if (pc.VirusIn(file, installer.Address) is string found) throw new Stop(found);
            // From here until the installer has finished, nobody can change, replace or delete the file.
            using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (IsHex(installer.Sha256, 64) ? Hash(held, SHA256.Create()) != installer.Sha256 : Hash(held, SHA512.Create()) != installer.Sha512) throw new Stop("The download isn't the file its maker published. It was thrown away");
                var signature = pc.SignatureOf(file);
                if (signature.State == Signed.Broken) throw new Stop("Its signature isn't valid. The download was thrown away");
                if (company != null && signature.State == Signed.No) throw new Stop($"Your copy is signed by {company}, and this one isn't signed at all. The download was thrown away");
                if (company != null && !string.Equals(company, signature.Company, StringComparison.OrdinalIgnoreCase))
                    throw new Stop($"Your copy is signed by {company}, and this one by {signature.Company ?? "somebody unnamed"}. The download was thrown away");
                if (old?.State != Signed.No && company == null && signature.State == Signed.No) doubts.Add("It isn't signed, and Burnish can't tell whether your copy is.");
                if (doubts.Count > 0 && !watcher.Ask(string.Join(" ", doubts) + " The file matches its published checksum.", "Install it")) throw new Stop("You left it out", Ending.LeftOut);

                // ---- Install ----
                bool wasOpen = pc.IsOpen(app);
                while (pc.IsOpen(app) && !pc.Close(app))
                    if (!watcher.Ask($"{app.Name} is still open. Save your work and close it, then go on.", "It's closed")) throw new Stop("It was still open", Ending.LeftOut);
                watcher.Installing();
                int? code = pc.Run(command, file);
                if (code == null) throw new Stop("You said no to Windows' question", Ending.LeftOut);
                var ending = After(result, installer, code.Value, out note);
                if (wasOpen && quietly && !command.IsShown) pc.OpenAgain(app);
                return ending;
            }
        }

        // ---- The catalogue: each file has the checksum of the next ----

        public List<ListedVersion> VersionsOf(Package package)
        {
            if (!IsSha256(package.Hash)) throw new Stop("The catalogue has no checksum for this app's versions");
            return ListedVersion.ReadAll(Encoding.UTF8.GetString(pc.Unpack(Checked($"packages/{package.Id}/{package.Hash.Substring(0, 8)}/versionData.mszyml", package.Hash))));
        }

        public PackageDetails DetailsOf(Package package, List<ListedVersion> versions, string version)
        {
            var listed = versions.FirstOrDefault(v => v.Version == version);
            if (listed == null) return null;
            if (!IsSha256(listed.Sha256) || !listed.Path.StartsWith("manifests/", StringComparison.Ordinal) || listed.Path.Contains("..")) throw new InvalidDataException("The version list makes no sense");
            var details = PackageDetails.Read(Encoding.UTF8.GetString(Checked(listed.Path, listed.Sha256)));
            if (!details.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase) || details.Version != version) throw new InvalidDataException("The catalogue's details are for another app");
            return details;
        }

        /// <summary>For the window: the notes and date of an update, or null when the catalogue has none.</summary>
        public PackageDetails DetailsOf(CheckResult result)
        {
            if (result.UsesOffer) return result.Offer.Details;
            return DetailsOf(result.Match.Package, result.NewVersion);
        }

        public PackageDetails DetailsOf(Package package, string version)
        {
            try { return DetailsOf(package, VersionsOf(package), version); }
            catch (Stop) { return null; }
        }

        byte[] Checked(string path, string sha256)
        {
            using (var sha = SHA256.Create())
            {
                var saved = pc.Saved(sha256);
                if (saved != null && Hex(sha.ComputeHash(saved)) == sha256) return saved;
                var bytes = pc.Read("https://cdn.winget.microsoft.com/cache/" + path, 8 * 1024 * 1024);
                if (Hex(sha.ComputeHash(bytes)) != sha256) throw new InvalidDataException("The catalogue's details were changed on the way");
                pc.Save(sha256, bytes);
                return bytes;
            }
        }

        /// <summary>
        /// Whether the version before came from the same website, or the same project on a shared one. The
        /// version on this PC if it's listed, and otherwise the newest one before the update.
        /// </summary>
        bool CameFromHere(CheckResult result, List<ListedVersion> versions, string address)
        {
            var next = AppVersion.Parse(result.NewVersion);
            var before = versions.FirstOrDefault(v => v.Version == result.App.Version && v.Version != result.NewVersion)
                ?? versions.Select(v => (Listed: v, Parsed: AppVersion.Parse(v.Version))).Where(v => v.Parsed != null && next != null && v.Parsed < next)
                    .OrderByDescending(v => v.Parsed).Select(v => v.Listed).FirstOrDefault();
            var details = before == null ? null : DetailsOf(result.Match.Package, versions, before.Version);
            return details != null && details.Installers.Any(i => Source.IsSame(i.Address, address));
        }

        // ---- The download ----

        void Fetch(Installer installer, string file, IWatcher watcher)
        {
            using (var arriving = pc.Download(installer.Address))
            {
                if (!Source.IsSecure(arriving.Address)) throw new Stop("Its download was sent on to an address that isn't secure");
                if (arriving.Size > MaxSize) throw new Stop("Its download is far larger than an app should be");
                using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[128 * 1024];
                    long done = 0;
                    watcher.Downloading(0, arriving.Size);
                    for (int read; (read = arriving.Content.Read(buffer, 0, buffer.Length)) > 0;)
                    {
                        to.Write(buffer, 0, read);
                        done += read;
                        if (done > MaxSize) throw new Stop("Its download is far larger than an app should be");
                        watcher.Downloading(done, arriving.Size);
                    }
                    if (arriving.Size > 0 && done < arriving.Size) throw new IOException("the download stopped half way");
                }
            }
        }

        static bool IsSha256(string text) => IsHex(text, 64);
        static bool IsHex(string text, int length) => text.Length == length && text.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
        static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        static string Hash(Stream file, HashAlgorithm sha)
        {
            using (sha) return Hex(sha.ComputeHash(file));
        }

        // ---- The installer ----

        /// <summary>Only the options its maker listed, or the ones every installer of that kind has.</summary>
        public static Command CommandFor(Installer installer, InstalledApp app, bool quietly)
        {
            string quiet = installer.Quiet;
            if (quiet.Length == 0)
                quiet = installer.IsMsi || installer.Type == "burn" ? "/quiet /norestart" : installer.Type == "inno" ? "/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART"
                    : installer.Type == "nullsoft" ? "/S" : "";
            // Without known options an installer can only be opened. The same goes for options with gaps to fill in.
            bool shown = !quietly || quiet.Length == 0 || (quiet + installer.Extra).Contains("<");
            string options = shown ? "" : (quiet + " " + installer.Extra).Trim();
            return new Command
            {
                Program = installer.IsMsi ? "msiexec" : null,
                Arguments = installer.IsMsi ? ("/i \"{file}\" " + options).Trim() : options,
                AsAdmin = installer.Elevation == "elevationrequired" || (installer.IsMsi && app.ForEveryone && !shown),
                IsShown = shown,
            };
        }

        /// <summary>Looks at what is on the PC now. Only that decides whether Burnish says "updated".</summary>
        Ending After(CheckResult result, Installer installer, int code, out string note)
        {
            string known = installer.KnownCodes.TryGetValue(code, out var response) ? response : "";
            bool restart = code == 3010 || code == 1641 || known.StartsWith("rebootRequired", StringComparison.OrdinalIgnoreCase) || known.Equals("rebootInitiated", StringComparison.OrdinalIgnoreCase);
            bool good = code == 0 || restart || installer.GoodCodes.Contains(code);
            note = restart ? "Restart the PC to finish." : "";
            // Some installers hand over to another program and end early, so give those a minute.
            for (int tries = good && !restart ? 20 : 1; ;)
            {
                if (IsUpdated(result, pc.Apps())) return Ending.Updated;
                if (--tries <= 0) break;
                pc.Wait(TimeSpan.FromSeconds(3));
            }
            if (restart) return Ending.NeedsRestart;
            if (code == 1602 || code == 1223 || known.Equals("cancelledByUser", StringComparison.OrdinalIgnoreCase)) throw new Stop("The installer was closed before it finished", Ending.LeftOut);
            if (code == 1618 || known.Equals("installInProgress", StringComparison.OrdinalIgnoreCase)) throw new Stop("Another app is being installed right now. Try again in a moment");
            if (known.Equals("diskFull", StringComparison.OrdinalIgnoreCase) || code == 112) throw new Stop("There isn't enough free space");
            if (known.Equals("packageInUse", StringComparison.OrdinalIgnoreCase) || known.Equals("fileInUse", StringComparison.OrdinalIgnoreCase)) throw new Stop("The app was still in use");
            if (known.Equals("blockedByPolicy", StringComparison.OrdinalIgnoreCase) || code == 1625) throw new Stop("This PC's rules don't allow it");
            throw new Stop(good ? "The installer finished, but the old version is still here" : $"The installer stopped with code {code}");
        }

        static bool IsUpdated(CheckResult result, List<InstalledApp> now)
        {
            var was = result.App;
            bool IsNew(InstalledApp a) => Decider.Decide(a, result.Match, result.Offer).Status == Status.UpToDate;
            var same = now.FirstOrDefault(a => a.Kind == was.Kind && a.ProductCode == was.ProductCode && a.ForEveryone == was.ForEveryone && a.Name == was.Name);
            if (same != null) return IsNew(same);
            // Many installers list every version under a new code or name. The old entry has to be gone, though.
            string name = NameCleaner.Name(was.Name), publisher = NameCleaner.Publisher(was.Publisher);
            return now.Any(a => a.Kind == was.Kind && IsNew(a) && ((a.ProductCode != null && a.ProductCode == was.ProductCode)
                || (NameCleaner.Name(a.Name) == name && NameCleaner.Publisher(a.Publisher) == publisher)));
        }
    }
}
