using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.Cli
{
    /// <summary>The checker without a window, for testing. Only "update" and "back" change anything.</summary>
    static class Program
    {
        const string Help = @"burnish-cli check [--all] [--csv] [--without-catalogue]   list installed apps and what's out of date
    --all   include command-line tools and runtimes
    --csv   every column, for a spreadsheet
    --without-catalogue   only the apps' own feeds and the community file, to try those
burnish-cli update <package> [--show] [--yes]   check, then update one app, such as 7zip.7zip, or by its name when the catalogue doesn't have it
    --show  open the installer instead of running it quietly
    --yes   go on when Burnish has a question
    --without-catalogue, --from-github   to try those ways of finding it
burnish-cli back <package> [--show] [--yes]   put back the version it had before Burnish last updated it
burnish-cli newest <package>   work out a package's newest release on GitHub from the version before it, and compare
burnish-cli inspect <file>   what Windows says about a file's signature, and its virus scan
burnish-cli unpack <file> <database>   take the database out of a WinGet catalogue file, if Microsoft signed it";

        static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length > 0 && args[0] == "check") return Check(args.Contains("--all"), args.Contains("--csv"), !args.Contains("--without-catalogue"));
                if (args.Length == 2 && args[0] == "newest") return Newest(args[1]);
                if (args.Length > 1 && args[0] == "update") return Update(args[1], !args.Contains("--show"), args.Contains("--yes"), !args.Contains("--without-catalogue"), args.Contains("--from-github"));
                if (args.Length > 1 && args[0] == "back") return Back(args[1], !args.Contains("--show"), args.Contains("--yes"));
                if (args.Length == 2 && args[0] == "inspect")
                {
                    var pc = new Pc();
                    string file = Path.GetFullPath(args[1]);
                    var signature = pc.SignatureOf(file);
                    Console.WriteLine($"Signed: {signature.State} {signature.Company}");
                    Console.WriteLine("Scan: " + (pc.VirusIn(file, "https://example.com/" + Path.GetFileName(file)) ?? "nothing found"));
                    return 0;
                }
                if (args.Length == 3 && args[0] == "unpack")
                {
                    WinGetCatalogue.Unpack(args[1], args[2]);
                    Console.WriteLine("Signed by Microsoft");
                    return 0;
                }
                Console.WriteLine(Help);
                return 2;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("Burnish couldn't finish: " + e.Message);
                return 1;
            }
        }

        static int Check(bool all, bool csv, bool catalogue)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var report = Checker.Run(true, catalogue);
            Console.Error.WriteLine($"Checked in {clock.Elapsed.TotalSeconds:0.0} s, {report.Results.Count(r => r.Offer != null)} answers from apps' own places, {report.Late} too late");
            report.Notes.ForEach(Console.Error.WriteLine);
            var results = report.Results;
            var shown = results.Where(r => all || !r.IsTool).ToList();
            if (csv)
            {
                Console.WriteLine("status,name,listed,file,new,major,confidence,package,why,reason,publisher,code,source,offered");
                foreach (var r in shown)
                    Console.WriteLine(string.Join(",", new[]
                    {
                        r.Status.ToString(), r.App.Name, r.App.ListedVersion, r.App.FileVersion, r.NewVersion, r.IsMajorUpgrade ? "major" : "",
                        r.Match.Confidence.ToString(), r.Match.Package?.Id, r.Match.Reason, r.Reason, r.App.Publisher, r.App.ProductCode ?? r.App.FamilyName,
                        r.UsesOffer ? r.Offer.Kind.ToString() : r.NewVersion != null ? "Catalogue" : "", r.Offer == null ? "" : r.Offer.Kind + " " + r.Offer.Details.Version,
                    }.Select(Cell)));
                return 0;
            }
            foreach (var group in shown.GroupBy(r => r.Status).OrderBy(g => g.Key))
            {
                Console.WriteLine($"{Title(group.Key)} ({group.Count()})");
                foreach (var r in group)
                    Console.WriteLine($"  {r.App.Name}  {r.App.Version}{(r.NewVersion == null ? "" : " -> " + r.NewVersion)}{(r.Reason.Length == 0 ? "" : "  · " + r.Reason)}");
                Console.WriteLine();
            }
            if (!all && results.Count > shown.Count) Console.WriteLine($"{results.Count - shown.Count} command-line tools and runtimes left out (--all shows them)");
            return 0;
        }

        static int Update(string id, bool quietly, bool yes, bool catalogue, bool github)
        {
            var found = Checker.Run(true, catalogue).Results.Select(r => github && r.Match.CanRaiseAlert && r.Match.Package.Id.Equals(id, StringComparison.OrdinalIgnoreCase) ? FromGitHub(r) : r).Where(r => r.Status == Status.UpdateAvailable
                && (r.Match.Package?.Id ?? r.App.Name).Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0)
            {
                Console.WriteLine("No update for " + id);
                return 3;
            }
            Console.WriteLine($"{found[0].App.Name} {found[0].App.Version} -> {found[0].NewVersion}, from {(found[0].UsesOffer ? found[0].Offer.Kind.ToString() : "Catalogue")}");
            var outcome = new Updater(new Pc()) { KeepInstallers = true }.Run(found[0], quietly, new Follow { Yes = yes });
            Past.Note(found[0], outcome);
            Console.WriteLine($"{outcome.Ending}. {outcome.Why}");
            return outcome.Ending == Ending.Updated || outcome.Ending == Ending.NeedsRestart ? 0 : 4;
        }

        /// <summary>Puts back the version an app had before Burnish last updated it.</summary>
        static int Back(string id, bool quietly, bool yes)
        {
            var history = Past.Read();
            var found = Checker.Run().Results.Where(r => (r.Match.Package?.Id ?? r.App.Name).Equals(id, StringComparison.OrdinalIgnoreCase) && history.Of(r).Count > 0).ToList();
            foreach (var r in found)
                foreach (var v in history.Of(r)) Console.WriteLine($"{r.App.Name}: {v.Version}, {(v.Since == null ? "from before Burnish" : "since " + v.Since.Value.ToString("yyyy-MM-dd"))}, {(v.Used != null && Past.IsKept(v.Used.Checksum) ? "kept on this PC" : v.Again != null ? "can be downloaded again" : "no installer")}");
            var result = found.FirstOrDefault(r => history.Of(r).Any(v => v.WayBack(r.App, Past.IsKept) != null));
            if (result == null)
            {
                Console.WriteLine("No way back for " + id);
                return 3;
            }
            var past = history.Of(result).First(v => v.WayBack(result.App, Past.IsKept) != null);
            Console.WriteLine($"{result.App.Name} {result.App.Version} -> {past.Version}");
            var outcome = new Updater(new Pc()) { KeepInstallers = true }.GoBack(result, past, quietly, new Follow { Yes = yes });
            Past.Note(result, outcome);
            Console.WriteLine($"{outcome.Ending}. {outcome.Why}");
            return outcome.Ending == Ending.Updated || outcome.Ending == Ending.NeedsRestart ? 0 : 4;
        }

        /// <summary>The app's verdict if the catalogue still had the version before its newest, so the update has to come from GitHub.</summary>
        static CheckResult FromGitHub(CheckResult result)
        {
            if (result.UsesOffer && result.Offer.Kind == OfferKind.GitHub) return result; // the catalogue really is behind
            var (_, _, known) = Before(result.Match.Package);
            var match = new Match { Package = Older(result.Match.Package, known), Confidence = result.Match.Confidence, Reason = result.Match.Reason };
            return Decider.Decide(result.App, match, new OfferFinder(new Pretend { Known = known }, Community.None, new Pc().Facts.Chip).Find(Decider.Decide(result.App, match), out _));
        }

        static Package Older(Package package, PackageDetails known) => new Package { Id = package.Id, Name = package.Name, LatestVersion = known.Version };

        static (Updater Updater, List<ListedVersion> Versions, PackageDetails Known) Before(Package package)
        {
            var updater = new Updater(new Pc());
            var versions = updater.VersionsOf(package);
            var before = versions.Select(v => v.Version).Where(v => AppVersion.Parse(v) != null && v != package.LatestVersion).OrderByDescending(AppVersion.Parse).FirstOrDefault() ?? throw new InvalidDataException("Only one version is listed");
            return (updater, versions, updater.DetailsOf(package, versions, before));
        }

        /// <summary>
        /// The catalogue is usually hours behind GitHub, never when it suits a test. So this pretends it still
        /// has the version before, and sees whether GitHub leads to the same files with the same checksums.
        /// </summary>
        static int Newest(string id)
        {
            Package package;
            using (var catalogue = WinGetCatalogue.Open(Checker.DataFolder, new Report())) package = catalogue.ById(id) ?? throw new InvalidDataException("No such package");
            var (updater, versions, known) = Before(package);
            string before = known.Version;
            var ask = new Pretend { Known = known };
            var app = new InstalledApp { Name = package.Name, ListedVersion = before };
            var older = Older(package, known);
            var result = new OfferFinder(ask, Community.None, "x64").Find(Decider.Decide(app, new Match { Package = older, Confidence = Confidence.High }), out _);
            if (result == null) { Console.WriteLine($"{before}: GitHub has nothing newer for it"); return 3; }
            Console.WriteLine($"{before} -> {result.Details.Version} on GitHub, {result.Details.Installers.Count} of {known.Installers.Count} files. The catalogue has {package.LatestVersion}");
            if (result.Details.Version != package.LatestVersion) return 5;
            var listed = updater.DetailsOf(package, versions, package.LatestVersion).Installers.ToLookup(i => i.Address, i => i.Sha256);
            int same = result.Details.Installers.Count(i => listed[i.Address].Contains(i.Sha256)), wrong = result.Details.Installers.Count(i => listed.Contains(i.Address) && !listed[i.Address].Contains(i.Sha256));
            Console.WriteLine($"{same} with the catalogue's checksum, {wrong} with another");
            return same > 0 && wrong == 0 ? 0 : 4;
        }

        sealed class Pretend : IAsk
        {
            public PackageDetails Known;
            public byte[] Read(string address) => new Pc().Read(address, 8 * 1024 * 1024);
            public string Forward(string address) => Pc.Forward(address);
            public string ElectronConfig(InstalledApp app) => null;
            public byte[] Program(InstalledApp app) => null;
            public PackageDetails Newest(Package package) => Known;
        }

        sealed class Follow : IWatcher
        {
            public bool Yes;
            int asked;
            public void Found(string source, string company) => Console.WriteLine($"From {source}. The copy here is {(company == null ? "not signed, as far as Burnish can tell" : "signed by " + company)}");
            public void Downloading(long done, long size) { if (done > 0 && done == size) Console.WriteLine($"Downloaded {size / 1024} KB"); }
            public void Checking() => Console.WriteLine("Checking");
            public void Installing() => Console.WriteLine("Installing");
            public bool Ask(string question, string yes)
            {
                Console.WriteLine($"Question: {question} [{yes}] -> {(Yes && asked < 5 ? "yes" : "no")}");
                return Yes && asked++ < 5; // an app that never closes must not keep this going for ever
            }
        }

        static string Title(Status s) => s == Status.UpdateAvailable ? "Update available" : s == Status.UpToDate ? "Up to date"
            : s == Status.NeedsConfirmation ? "Needs confirmation" : "Can't check";

        static string Cell(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
