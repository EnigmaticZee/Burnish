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
        /// <summary>An installer from an earlier update, by its checksum, or null. It is checked again like any download.</summary>
        Stream Kept(string checksum);
        /// <summary>Keeps an installer for going back to. Returns where, or null when that didn't work.</summary>
        string Keep(Stream installer, string checksum, string ending);
        /// <summary>A new, empty folder that only this update uses.</summary>
        string NewFolder();
        void Remove(string folder);
        SignatureFacts SignatureOf(string file);
        /// <summary>Who signed the installer Burnish put this very copy in with, or null when that isn't known.</summary>
        string SignerNoted(CheckResult result);
        /// <summary>What Windows' virus scan says about a file, or null when it has no objection.</summary>
        string VirusIn(string file, string address);
        bool IsOpen(InstalledApp app);
        /// <summary>Asks the app to close, as its own cross would, and waits a little. False when it is still open.</summary>
        bool Close(InstalledApp app);
        void OpenAgain(InstalledApp app);
        /// <summary>Starts it, waits until it ends and returns its code. Null when the person said no to Windows' question.</summary>
        int? Run(Command command, string file);
        /// <summary>Notes that an app is away for the moment, in case the PC goes off now. Null when that is over.</summary>
        void Unfinished(string note);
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
        /// <summary>Nothing is wrong with the update itself: the app was open, or the network was away.</summary>
        public bool MayWorkLater;
        /// <summary>For the history, once something has changed: the version that was here, and the one that is now.</summary>
        public PastVersion Before, Now;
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
        /// <summary>Keep each installer, so a later update can be undone.</summary>
        public bool KeepInstallers { get; set; }

        /// <summary>An update nobody asked for just now. It never closes an app or opens a window, and takes every question as a no.</summary>
        public Outcome RunUnasked(CheckResult result, IWatcher watcher) => Do(job =>
        {
            job.IsUnasked = true;
            return Update(job, result, true, new Silent(watcher));
        });

        sealed class Silent : IWatcher
        {
            readonly IWatcher watcher;
            public Silent(IWatcher watcher) => this.watcher = watcher;
            public void Found(string source, string company) => watcher.Found(source, company);
            public void Downloading(long done, long size) => watcher.Downloading(done, size);
            public void Checking() => watcher.Checking();
            public void Installing() => watcher.Installing();
            public bool Ask(string question, string yes) => false;
        }

        sealed class Stop : Exception
        {
            public readonly Ending Ending;
            /// <summary>Nothing is wrong with the update: the same thing can go well tomorrow.</summary>
            public bool MayWorkLater;
            public Stop(string why, Ending ending = Ending.Refused) : base(why) => Ending = ending;
        }

        /// <summary>One update on its way.</summary>
        sealed class Job
        {
            public string Page = "", Note = "", Folder;
            public bool IsUnasked;
            public PastVersion Before, Now;
        }

        /// <param name="quietly">Burnish runs the installer itself; otherwise it opens it for the person.</param>
        public Outcome Run(CheckResult result, bool quietly, IWatcher watcher) => Do(job => Update(job, result, quietly, watcher));

        /// <summary>Puts an earlier version back, after saying what that means and hearing yes.</summary>
        public Outcome GoBack(CheckResult result, PastVersion past, bool quietly, IWatcher watcher) => Do(job => Return(job, result, past, quietly, watcher));

        Outcome Do(Func<Job, Ending> work)
        {
            var job = new Job();
            Outcome Say(Ending ending, string why, bool later = false) => new Outcome { Ending = ending, Why = why, Page = job.Page, MayWorkLater = later };
            try
            {
                var ending = work(job);
                var outcome = Say(ending, job.Note);
                outcome.Before = job.Before;
                outcome.Now = job.Now;
                return outcome;
            }
            catch (Stop stop) { return Say(stop.Ending, stop.Message, stop.MayWorkLater); }
            catch (Exception e) when (IsOutside(e)) { return Say(Ending.Refused, "Something went wrong: " + e.Message, true); }
            finally { if (job.Folder != null) pc.Remove(job.Folder); }
        }

        /// <summary>The network, the disk or Windows didn't do its part.</summary>
        static bool IsOutside(Exception e) => e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is TimeoutException || e is InvalidOperationException;

        Ending Update(Job job, CheckResult result, bool quietly, IWatcher watcher)
        {
            var app = result.App;
            var offer = result.UsesOffer ? result.Offer : null;
            if (result.Status != Status.UpdateAvailable || (offer == null && !result.Match.CanRaiseAlert)) throw new Stop("Burnish isn't sure enough about this app");
            if (job.IsUnasked) LeaveOpenAlone(app);

            // ---- What to download ----
            job.Page = offer?.Details.Page ?? "";
            if (offer?.Kind == OfferKind.UpdatesItself) throw new Stop("This app updates itself, with a check of its maker's key that only it can do. Open it to get the new version");
            if (offer?.Kind == OfferKind.Community) throw new Stop("Burnish knows about this version from its community list, and never installs from there");
            var versions = offer == null ? VersionsOf(result.Match.Package) : null;
            var details = offer != null ? offer.Details : DetailsOf(result.Match.Package, versions, result.NewVersion) ?? throw new Stop($"The catalogue has no details for {result.NewVersion}");
            job.Page = details.Page;
            var installer = InstallerChoice.Choose(app, details, pc.Facts, out string why) ?? throw new Stop(why);
            if (installer.Upgrade == "deny" || installer.Upgrade == "uninstallprevious") throw new Stop("The old version has to be removed before the new one goes in, so this one is left to you");
            string source = SourceOf(installer);
            if (!IsHex(installer.Sha256, 64) && !(offer?.Kind == OfferKind.OwnFeed && IsHex(installer.Sha512, 128))) throw new Stop("There is no checksum for its download, so it can't be checked");
            var command = CommandFor(installer, app, quietly);
            if (job.IsUnasked && command.IsShown) throw new Stop("Its installer has to be clicked through", Ending.LeftOut);

            // ---- What is known about the copy that's here ----
            var old = CopyHere(app);
            string company = CompanyOf(old, result);
            watcher.Found(source, company);
            var doubts = new List<string>();
            if (company == null)
            {
                // Nobody's signature to compare with, so the source has to prove itself.
                if (offer?.Kind != OfferKind.OwnFeed && result.Match.Confidence < Confidence.High) doubts.Add("Burnish knows it by its name and maker only.");
                if (offer != null) doubts.Add("Burnish can't tell who signed your copy, and Microsoft's catalogue doesn't list this version yet.");
                if (offer != null ? !Source.IsSame(installer.Address, offer.KnownAddress) : !CameFromHere(result, versions, installer.Address)) doubts.Add($"This version comes from {source}, and Burnish can't confirm that earlier ones did too.");
            }

            if (old != null && old.State != Signed.No && company == null) doubts.Add("Burnish can't read who signed your copy.");
            // With an offer, that is said above.
            if (old == null && company == null && offer == null) doubts.Add("Burnish can't tell who signed your copy.");
            if (job.IsUnasked && doubts.Count > 0) throw new Stop("It needs an answer first. " + string.Join(" ", doubts), Ending.LeftOut);

            // ---- Download and check ----
            string file = NewFile(job, installer);
            using (var arriving = pc.Download(installer.Address)) Fetch(arriving, file, watcher);
            watcher.Checking();
            using (var held = Checked(installer, file, out var signature))
            {
                if (company != null && signature.State == Signed.No) throw new Stop($"Your copy is signed by {company}, and this one isn't signed at all. The download was thrown away");
                if (company != null && !string.Equals(company, signature.Company, StringComparison.OrdinalIgnoreCase))
                    throw new Stop($"Your copy is signed by {company}, and this one by {signature.Company ?? "somebody unnamed"}. The download was thrown away");
                // A valid signature only says who made the file, so the person hears whose it is.
                if (company == null && old?.State != Signed.No) doubts.Add(signature.State == Signed.No ? "This one isn't signed." : $"This one is signed by {signature.Company ?? "somebody unnamed"}.");
                if (doubts.Count > 0 && !watcher.Ask(string.Join(" ", doubts) + " The file matches its published checksum.", "Install it")) throw new Stop("You left it out", Ending.LeftOut);

                // ---- Install ----
                var again = Again(result, versions, installer.Address);
                if (job.IsUnasked) LeaveOpenAlone(app);
                bool wasOpen = !job.IsUnasked && Closed(app, watcher);
                var before = Unchanged(app, wasOpen && quietly);
                watcher.Installing();
                int? code = pc.Run(command, file);
                if (code == null) throw new Stop("You said no to Windows' question", Ending.LeftOut);
                var ending = After(installer, code.Value, now => IsUpdated(result, before, now), now => IsGone(app, before, now) ? (() => Keep(held, installer)) : (Func<string>)null,
                    app.Name, "The installer finished, but the old version is still here", out job.Note);
                if (KeepInstallers) Keep(held, installer);
                job.Before = Here(app, company);
                job.Before.Again = again;
                job.Now = new PastVersion { Version = result.NewVersion, Company = signature.Company, Page = job.Page, Used = installer };
                if (wasOpen && quietly && !command.IsShown) pc.OpenAgain(app);
                return ending;
            }
        }

        // ---- Going back ----

        Ending Return(Job job, CheckResult result, PastVersion past, bool quietly, IWatcher watcher)
        {
            var app = result.App;
            job.Page = past.Page ?? "";
            var way = past.WayBack(app, checksum => { using (var kept = pc.Kept(checksum)) return kept != null; })
                ?? throw new Stop(app.Setup == SetupKind.Burn ? "This app's installer refuses older versions" : $"Burnish has no installer for {past.Version}");
            string source = SourceOf(way);
            if (!IsHex(way.Sha256, 64) && !IsHex(way.Sha512, 128)) throw new Stop("There is no checksum for its download, so it can't be checked");
            var command = CommandFor(way, app, quietly);
            // Windows Installer never puts an older version over a newer one, so the newer one has to go first.
            bool first = way.IsMsi;
            if (first && !Guid.TryParse(app.ProductCode, out _)) throw new Stop("Burnish can't tell how Windows would remove the version you have");

            var here = CopyHere(app);
            string company = CompanyOf(here, result);
            bool isOwn = result.Offer?.Kind == OfferKind.OwnFeed || result.Offer?.Kind == OfferKind.UpdatesItself;
            if (!watcher.Ask((first ? $"Windows removes {app.Version} first, and then {past.Version} goes in. Your own files and settings usually stay, but Burnish can't promise that, and anything you chose while installing is lost."
                : $"{past.Version} goes in over {app.Version}. Most settings stay, but some apps lose them or refuse to go back.") + " Older versions also miss later security fixes."
                + (isOwn ? " This app updates itself too, so it may move on again by itself." : ""), "Go back")) throw new Stop($"You kept {app.Version}", Ending.LeftOut);

            string file = NewFile(job, way);
            using (var kept = pc.Kept(way.Checksum))
            {
                watcher.Found(kept != null ? "the copy Burnish kept on this PC" : source, company);
                if (kept != null) Fetch(new Arriving { Content = kept, Size = kept.Length, Address = way.Address }, file, watcher);
                else
                    try { using (var arriving = pc.Download(way.Address)) Fetch(arriving, file, watcher); }
                    catch (Exception e) when (IsOutside(e)) { throw new Stop($"{past.Version} couldn't be downloaded again: {e.Message}"); }
            }
            watcher.Checking();
            using (var held = Checked(way, file, out var signature))
            {
                // The maker's name may have changed since, so the one from back then is as good as the one on today's copy.
                if (signature.State == Signed.No && past.Company != null) throw new Stop($"{past.Version} was signed by {past.Company}, and this file isn't signed at all. It was thrown away");
                if (signature.State == Signed.Yes && (company ?? past.Company) != null && !IsBy(signature, company) && !IsBy(signature, past.Company))
                    throw new Stop($"Your copy is signed by {company ?? past.Company}, and this one by {signature.Company ?? "somebody unnamed"}. It was thrown away");
                if (signature.State == Signed.No && company != null && !watcher.Ask($"{past.Version} isn't signed, though the copy you have is, by {company}. The file matches its checksum.", "Install it")) throw new Stop("You left it out", Ending.LeftOut);
                // Nobody's name to compare with, neither today's nor the one from back then. The very file Burnish used then needs no second yes.
                if (company == null && past.Company == null && here?.State != Signed.No && way != past.Used
                    && !watcher.Ask($"Burnish can't tell who signed your copy. {past.Version} {(signature.State == Signed.No ? "isn't signed" : "is signed by " + (signature.Company ?? "somebody unnamed"))}. The file matches its checksum.", "Install it")) throw new Stop("You left it out", Ending.LeftOut);

                bool wasOpen = Closed(app, watcher);
                var before = Unchanged(app, wasOpen && quietly);
                string safe = null, note = "";
                if (first)
                {
                    // Nothing is taken away before what replaces it is checked and safely on this PC.
                    safe = Keep(held, way) ?? throw new Stop("There is no room to keep the installer safe. Nothing was changed");
                    watcher.Installing();
                    pc.Unfinished($"Burnish was putting {past.Version} of {app.Name} back when it was stopped. If {app.Name} isn't on this PC now, run its checked installer: {safe}");
                    int? removed = pc.Run(new Command { Program = "msiexec", Arguments = $"/x {app.ProductCode}" + (command.IsShown ? "" : " /quiet /norestart"), AsAdmin = app.ForEveryone && !command.IsShown, IsShown = command.IsShown }, file);
                    bool restart = removed == 3010 || removed == 1641;
                    if (removed != 0 && !restart) pc.Unfinished(null);
                    if (removed == null || removed == 1602) throw new Stop($"You kept {app.Version}", Ending.LeftOut);
                    if (removed != 0 && !restart) throw new Stop($"Windows couldn't remove {app.Version} (code {removed}). It is still here");
                    if (restart) note = "Restart the PC to finish.";
                }
                else watcher.Installing();

                Ending ending;
                while (true)
                {
                    string why;
                    try
                    {
                        int? code = pc.Run(command, file);
                        if (code == null) throw new Stop("You said no to Windows' question", Ending.LeftOut);
                        ending = After(way, code.Value, now => IsBack(app, past, before, now), now => !first && IsGone(app, before, now) ? (() => Keep(held, way)) : (Func<string>)null,
                            app.Name, $"This app didn't go back to {past.Version}", out job.Note);
                        if (job.Note.Length == 0) job.Note = note;
                        break;
                    }
                    catch (Exception e) when (first) { why = e.Message; }
                    // The app is gone for the moment, so this never just gives up.
                    if (!watcher.Ask($"{app.Version} was removed, but {past.Version} isn't in yet. {why.TrimEnd('.')}.", "Try again"))
                    {
                        pc.Unfinished(null); // this says it
                        throw new Stop($"{app.Name} isn't on this PC now. The checked installer for {past.Version} is kept at {safe}");
                    }
                }
                if (first) pc.Unfinished(null);
                if (KeepInstallers && !first) Keep(held, way);
                job.Before = Here(app, company);
                job.Now = new PastVersion { Version = past.Version, Listed = past.Listed, File = past.File, Company = signature.Company, Page = past.Page, Used = way, Again = past.Again };
                if (wasOpen && quietly && !command.IsShown) pc.OpenAgain(app);
                return ending;
            }
        }

        static bool IsBy(SignatureFacts signature, string company) => company != null && company.Equals(signature.Company, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether the earlier version is really there. Some installers leave newer files alone and only change what
        /// Windows' list says, so the program itself has to have changed as well.
        /// </summary>
        static bool IsBack(InstalledApp was, PastVersion past, List<InstalledApp> before, List<InstalledApp> now)
        {
            bool Is(InstalledApp a) => UpdateComparator.Compare(a.ListedVersion ?? a.FileVersion, past.Listed ?? past.Version) == Verdict.Same
                && (a.FileVersion == null || (past.File != null ? UpdateComparator.Compare(a.FileVersion, past.File) == Verdict.Same : a.FileVersion != was.FileVersion));
            return Same(was, now) is InstalledApp same ? Is(same) : Renamed(was, before, now).Any(Is);
        }

        /// <summary>The catalogue's own installer of the version that is about to be replaced. Not having one never holds up an update.</summary>
        Installer Again(CheckResult result, List<ListedVersion> versions, string newAddress)
        {
            var package = result.Match.Package;
            if (!result.Match.CanRaiseAlert || string.IsNullOrEmpty(package.Hash)) return null;
            try
            {
                versions = versions ?? VersionsOf(package);
                string here = result.App.Version;
                var listed = versions.FirstOrDefault(v => v.Version == here) ?? versions.FirstOrDefault(v => UpdateComparator.Compare(here, v.Version) == Verdict.Same);
                var installer = listed == null ? null : InstallerChoice.Choose(result.App, DetailsOf(package, versions, listed.Version), pc.Facts, out _);
                // An address without a version in it only ever has the newest one.
                return installer == null || installer.Address == newAddress || !Source.IsSecure(installer.Address) || !IsHex(installer.Sha256, 64) ? null : installer;
            }
            catch (Stop) { return null; }
            catch (Exception e) when (IsOutside(e)) { return null; }
        }

        // ---- What both have in common ----

        string SourceOf(Installer installer)
        {
            if (installer.Elevation == "elevationprohibited" && pc.Facts.IsAdmin) throw new Stop("This app can't be installed while Burnish runs as administrator");
            return Source.Of(installer.Address) ?? throw new Stop("Its download isn't on a secure address");
        }

        SignatureFacts CopyHere(InstalledApp app)
        {
            var old = string.IsNullOrEmpty(app.ProgramPath) ? null : pc.SignatureOf(app.ProgramPath);
            // Many apps name no program, but Windows keeps the installer they came with, and that says who made it.
            return old?.State != Signed.Yes && !string.IsNullOrEmpty(app.PackagePath) && pc.SignatureOf(app.PackagePath) is SignatureFacts kept && kept.State == Signed.Yes ? kept : old;
        }

        /// <summary>Who signed the copy here, or null. Only without anything to read does Burnish go by what it noted when it put that copy in.</summary>
        string CompanyOf(SignatureFacts copy, CheckResult result) => copy == null ? pc.SignerNoted(result) : copy.State == Signed.Yes ? copy.Company : null;
        static PastVersion Here(InstalledApp app, string company) => new PastVersion { Version = app.Version, Listed = app.ListedVersion, File = app.FileVersion, Company = company };

        string NewFile(Job job, Installer installer)
        {
            job.Folder = pc.NewFolder();
            return Path.Combine(job.Folder, "installer" + (installer.IsMsi ? ".msi" : ".exe"));
        }

        string Keep(Stream held, Installer installer)
        {
            held.Position = 0;
            return pc.Keep(held, installer.Checksum, installer.IsMsi ? ".msi" : ".exe");
        }

        /// <summary>Checks a file and holds it: until the installer has finished, nobody can change, replace or delete it.</summary>
        FileStream Checked(Installer installer, string file, out SignatureFacts signature)
        {
            if (pc.VirusIn(file, installer.Address) is string found) throw new Stop(found);
            var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (IsHex(installer.Sha256, 64) ? Hash(held, SHA256.Create()) != installer.Sha256 : Hash(held, SHA512.Create()) != installer.Sha512) throw new Stop("The download isn't the file its maker published. It was thrown away");
                signature = pc.SignatureOf(file);
                if (signature.State == Signed.Broken) throw new Stop("Its signature isn't valid. The download was thrown away");
                return held;
            }
            catch
            {
                held.Dispose();
                throw;
            }
        }

        static void Later(string why) => throw new Stop(why, Ending.LeftOut) { MayWorkLater = true };

        void LeaveOpenAlone(InstalledApp app)
        {
            if (string.IsNullOrEmpty(app.ProgramPath) && string.IsNullOrEmpty(app.Folder)) throw new Stop("Burnish can't tell whether it's open", Ending.LeftOut);
            if (pc.IsOpen(app)) Later(app.Name + " is open");
        }

        /// <summary>
        /// What is on the PC just before anything changes. Many apps update themselves, some of them as they close, and an
        /// older installer must never go over that.
        /// </summary>
        List<InstalledApp> Unchanged(InstalledApp app, bool open)
        {
            var now = pc.Apps();
            if (Same(app, now) is InstalledApp same && same.ListedVersion == app.ListedVersion && same.FileVersion == app.FileVersion) return now;
            if (open) pc.OpenAgain(app);
            Later("It has changed since the last check, perhaps by updating itself. Nothing was changed");
            return null;
        }

        /// <summary>Closes the app, with the person's help if it has unsaved work. True when it was open.</summary>
        bool Closed(InstalledApp app, IWatcher watcher)
        {
            bool wasOpen = pc.IsOpen(app);
            while (pc.IsOpen(app) && !pc.Close(app))
                if (!watcher.Ask($"{app.Name} is still open. Save your work and close it, then go on.", "It's closed")) Later("It was still open");
            return wasOpen;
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

        void Fetch(Arriving arriving, string file, IWatcher watcher)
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
            // These three may restart the PC by themselves, also with the quiet options their maker lists.
            if (quiet.Length > 0 && (installer.IsMsi || installer.Type == "burn" || installer.Type == "inno")
                && (quiet + " " + installer.Extra).IndexOf("norestart", StringComparison.OrdinalIgnoreCase) < 0 && (quiet + " " + installer.Extra).IndexOf("REBOOT=", StringComparison.OrdinalIgnoreCase) < 0) quiet += " /norestart";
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
        /// <param name="ifGone">When the app has disappeared: what puts its checked installer in a safe place.</param>
        Ending After(Installer installer, int code, Func<List<InstalledApp>, bool> isThere, Func<List<InstalledApp>, Func<string>> ifGone, string name, string unchanged, out string note)
        {
            string known = installer.KnownCodes.TryGetValue(code, out var response) ? response ?? "" : "";
            bool Is(string what) => known.Equals(what, StringComparison.OrdinalIgnoreCase);
            Stop Later(string why) => new Stop(why) { MayWorkLater = true };
            bool restart = code == 3010 || code == 1641 || Is("rebootRequiredToFinish") || Is("rebootInitiated");
            bool good = code == 0 || restart || installer.GoodCodes.Contains(code);
            note = restart ? "Restart the PC to finish." : "";
            // Some installers hand over to another program and end early, so give those a minute.
            List<InstalledApp> now;
            for (int tries = good && !restart ? 20 : 1; ;)
            {
                if (isThere(now = pc.Apps())) return Ending.Updated;
                if (--tries <= 0) break;
                pc.Wait(TimeSpan.FromSeconds(3));
            }
            if (restart) return Ending.NeedsRestart;
            // Many installers take the old version away first. When one stops after that, the person has to know.
            if (ifGone(now) is Func<string> keep) throw new Stop($"{name} isn't on this PC now: its installer took the old version away and didn't finish (code {code})" + (keep() is string safe ? ". The checked installer is kept at " + safe : ""));
            if (code == 1602 || code == 1223 || Is("cancelledByUser")) throw new Stop("The installer was closed before it finished", Ending.LeftOut);
            if (Is("rebootRequiredForInstall")) throw Later("The PC has to be restarted before this can be installed");
            if (code == 1618 || Is("installInProgress")) throw Later("Another app is being installed right now. Try again in a moment");
            if (code == 112 || Is("diskFull")) throw Later("There isn't enough free space");
            if (Is("packageInUse") || Is("fileInUse")) throw Later("The app was still in use");
            if (code == 1625 || Is("blockedByPolicy")) throw new Stop("This PC's rules don't allow it");
            throw new Stop(good ? unchanged : $"The installer stopped with code {code}");
        }

        static bool IsUpdated(CheckResult result, List<InstalledApp> before, List<InstalledApp> now)
        {
            bool IsNew(InstalledApp a) => Decider.Decide(a, result.Match, result.Offer).Status == Status.UpToDate;
            return Same(result.App, now) is InstalledApp same ? IsNew(same) : Renamed(result.App, before, now).Any(IsNew);
        }

        static bool IsGone(InstalledApp was, List<InstalledApp> before, List<InstalledApp> now) => Same(was, now) == null && !Renamed(was, before, now).Any();

        static InstalledApp Same(InstalledApp was, List<InstalledApp> now) =>
            now.FirstOrDefault(a => a.Kind == was.Kind && a.ProductCode == was.ProductCode && a.ForEveryone == was.ForEveryone && a.Name == was.Name);

        /// <summary>Many installers list every version under a new code or name. What was there before is another copy, such as Python 3.13 beside 3.12.</summary>
        static IEnumerable<InstalledApp> Renamed(InstalledApp was, List<InstalledApp> before, List<InstalledApp> now)
        {
            string name = NameCleaner.Name(was.Name), publisher = NameCleaner.Publisher(was.Publisher);
            return now.Where(a => a.Kind == was.Kind && ((a.ProductCode != null && a.ProductCode == was.ProductCode)
                || (NameCleaner.Name(a.Name) == name && NameCleaner.Publisher(a.Publisher) == publisher))
                && !before.Any(b => b.ProductCode == a.ProductCode && b.Name == a.Name && b.ForEveryone == a.ForEveryone && b.ListedVersion == a.ListedVersion && b.FileVersion == a.FileVersion));
        }
    }
}
