using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.Cli
{
    /// <summary>
    /// The burnish command: the app's own checks and updates, without its window. The installer puts it in a folder of
    /// its own, because "burnish.exe" and "Burnish.exe" are one name to Windows.
    /// </summary>
    static class Program
    {
        const string Help = @"burnish check              what's installed and what's out of date
    --all                  command-line tools and runtimes too
    --csv                  every column, for a spreadsheet
burnish update <app>       update one app, by its name or package, such as 7zip.7zip
burnish update --all       update everything, except major upgrades and what you skipped
burnish back <app>         put back the version it had before its last update
    --show                 open the installer instead of running it quietly
    --yes                  for one app: answer yes when Burnish has a question";

        // For the tests on GitHub's machines, and left out of the help:
        //   newest <package>          work out a package's newest release on GitHub from the version before it, and compare
        //   inspect <file>            what Windows says about a file's signature, and its virus scan
        //   unpack <file> <database>  take the database out of a WinGet catalogue file, if Microsoft signed it
        //   --without-catalogue, --from-github   to try those ways of finding an update

        static string ChoicesFile => Path.Combine(Checker.DataFolder, "choices.json");

        static int Main(string[] args)
        {
            var before = Console.OutputEncoding;
            Console.OutputEncoding = new UTF8Encoding(false);
            using (new System.Threading.Mutex(false, "Burnish.Command")) // Burnish's installer waits for it
            try
            {
                if (args.Length > 0 && args[0] == "check") return Check(args.Contains("--all"), args.Contains("--csv"), !args.Contains("--without-catalogue"));
                if (args.Length == 2 && args[0] == "newest") return Newest(args[1]);
                if (args.Length > 0 && args[0] == "update" && args.Contains("--all"))
                {
                    if (args.Skip(1).All(a => a == "--all" || a == "--show")) return UpdateAll(args.Contains("--show"));
                    Console.WriteLine("--all goes with --show only: each app's questions are yours to answer.");
                    return 2;
                }
                if (args.Length > 1 && args[0] == "update" && !args[1].StartsWith("--")) return Update(args[1], args.Contains("--show"), args.Contains("--yes"), !args.Contains("--without-catalogue"), args.Contains("--from-github"));
                if (args.Length > 1 && args[0] == "back" && !args[1].StartsWith("--")) return Back(args[1], args.Contains("--show"), args.Contains("--yes"));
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
            finally { Console.OutputEncoding = before; } // the terminal's next program may count on it
        }

        static int Check(bool all, bool csv, bool catalogue)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var choices = Choices.Load(ChoicesFile);
            var report = Checker.Run(choices.CommunityFixes, catalogue);
            if (csv) Console.Error.WriteLine($"Checked in {clock.Elapsed.TotalSeconds:0.0} s, {report.Results.Count(r => r.Offer != null)} answers from apps' own places, {report.Late} too late");
            report.Notes.ForEach(Console.Error.WriteLine);
            var results = choices.Apply(report.Results);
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
                    Console.WriteLine($"  {r.App.Name}  {r.App.Version}{(r.NewVersion == null ? "" : " -> " + r.NewVersion)}{(choices.PlaceOf(r) == Place.Skipped ? "  · Skipped" : r.IsMajorUpgrade && r.Status == Status.UpdateAvailable ? "  · Major upgrade, may cost money" : "")}{(r.Reason.Length == 0 ? "" : "  · " + r.Reason)}");
                Console.WriteLine();
            }
            if (!all && results.Count > shown.Count) Console.WriteLine($"{results.Count - shown.Count} command-line tools and runtimes left out (--all shows them)");
            return 0;
        }

        /// <summary>By its package, by the name Windows lists it under, or by a word of that name when only one app has it.</summary>
        static List<CheckResult> Called(string name, IEnumerable<CheckResult> results)
        {
            var found = results.Where(r => name.Equals(r.Match.Package?.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0) found = results.Where(r => name.Equals(r.App.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count > 0) return found;
            found = results.Where(r => (" " + r.App.Name + " ").IndexOf(" " + name + " ", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (found.Count < 2) return found;
            Console.WriteLine("More than one app fits: " + string.Join(", ", found.Select(r => r.App.Name)));
            return new List<CheckResult>();
        }

        static int Update(string name, bool show, bool yes, bool catalogue, bool github)
        {
            var choices = Choices.Load(ChoicesFile);
            var called = Called(name, choices.Apply(Checker.Run(choices.CommunityFixes, catalogue).Results));
            var found = called.Select(r => github && r.Match.CanRaiseAlert ? FromGitHub(r) : r).Where(r => r.Status == Status.UpdateAvailable).ToList();
            if (found.Count == 0)
            {
                Console.WriteLine(called.Count == 0 ? "No app called " + name + ". \"burnish check --all\" lists them." : $"No update for {called[0].App.Name} {called[0].App.Version}. {called[0].Reason}".TrimEnd());
                return 3;
            }
            using (var turn = Turn.Take())
                return turn == null ? Busy() : One(found[0], show, yes, choices) ? 0 : 4;
        }

        static int Busy()
        {
            Console.WriteLine("Burnish is already updating something. Try again when that is done.");
            return 5;
        }

        /// <summary>What the app's own button would take, one after another. Without somebody to answer, a question means no.</summary>
        static int UpdateAll(bool show)
        {
            var choices = Choices.Load(ChoicesFile);
            var report = Checker.Run(choices.CommunityFixes);
            report.Notes.ForEach(Console.Error.WriteLine);
            var updates = choices.Apply(report.Results).Where(r => !r.IsTool && choices.PlaceOf(r) == Place.Update).ToList();
            var chosen = updates.Where(choices.IsInUpdateAll).ToList();
            var others = updates.Except(chosen).ToList();
            var left = new List<string>();
            if (chosen.Count > 0)
                using (var turn = Turn.Take())
                {
                    if (turn == null) return Busy();
                    foreach (var result in chosen)
                    {
                        // Whatever goes wrong with one app must not stop the others.
                        try { if (One(result, show, false, choices)) continue; }
                        catch (Exception e) { Console.WriteLine("Something went wrong: " + e.Message); }
                        left.Add(result.App.Name);
                    }
                }
            else Console.WriteLine(others.Count == 0 ? "Everything is up to date" : "Nothing here for Burnish to install by itself");
            if (others.Count > 0) Console.WriteLine("Left for you:");
            foreach (var r in others) Console.WriteLine($"  {r.App.Name} {r.App.Version} -> {r.NewVersion}  · {(r.IsMajorUpgrade ? "Major upgrade, may cost money" : "Updates itself")}");
            if (left.Count > 0) Console.WriteLine("Not updated: " + string.Join(", ", left));
            return left.Count == 0 ? 0 : 4;
        }

        static bool One(CheckResult result, bool show, bool yes, Choices choices)
        {
            Console.WriteLine($"{result.App.Name} {result.App.Version} -> {result.NewVersion}, from {(result.UsesOffer ? result.Offer.Kind.ToString() : "Catalogue")}");
            return Told(result, new Updater(new Pc()) { KeepInstallers = choices.KeepOldVersions }.Run(result, Quietly(show, choices), new Follow { Yes = yes }));
        }

        /// <summary>Unless the person said in Settings that they want to click through each installer.</summary>
        static bool Quietly(bool show, Choices choices) => !show && choices.RunInstallers != false;

        static bool Told(CheckResult result, Outcome outcome)
        {
            Past.Note(result, outcome);
            Console.WriteLine($"{outcome.Ending}. {outcome.Why}");
            return outcome.Ending == Ending.Updated || outcome.Ending == Ending.NeedsRestart;
        }

        /// <summary>Puts back the version an app had before Burnish last updated it.</summary>
        static int Back(string name, bool show, bool yes)
        {
            var history = Past.Read();
            var choices = Choices.Load(ChoicesFile);
            var found = Called(name, choices.Apply(Checker.Run(choices.CommunityFixes).Results)).Where(r => history.Of(r).Count > 0).ToList();
            foreach (var r in found)
                foreach (var v in history.Of(r)) Console.WriteLine($"{r.App.Name}: {v.Version}, {(v.Since == null ? "from before Burnish" : "since " + v.Since.Value.ToString("yyyy-MM-dd"))}, {(v.Used != null && Past.IsKept(v.Used.Checksum) ? "kept on this PC" : v.Again != null ? "can be downloaded again" : "no installer")}");
            var result = found.FirstOrDefault(r => history.Of(r).Any(v => v.WayBack(r.App, Past.IsKept) != null));
            if (result == null)
            {
                Console.WriteLine("No way back for " + name);
                return 3;
            }
            var past = history.Of(result).First(v => v.WayBack(result.App, Past.IsKept) != null);
            Console.WriteLine($"{result.App.Name} {result.App.Version} -> {past.Version}");
            using (var turn = Turn.Take())
            {
                if (turn == null) return Busy();
                if (!Told(result, new Updater(new Pc()) { KeepInstallers = choices.KeepOldVersions }.GoBack(result, past, Quietly(show, choices), new Follow { Yes = yes }))) return 4;
            }
            // Whoever goes back from a version doesn't want it offered again the next minute. Read again: that took a while.
            choices = Choices.Load(ChoicesFile);
            choices.SkipAfterGoingBack(result);
            choices.Save(ChoicesFile);
            return 0;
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
                if (!Yes && !Console.IsInputRedirected)
                {
                    Console.Write($"Question: {question} {yes}? [y/N] ");
                    string said = Console.ReadLine()?.Trim() ?? "";
                    return said.Equals("y", StringComparison.OrdinalIgnoreCase) || said.Equals("yes", StringComparison.OrdinalIgnoreCase);
                }
                Console.WriteLine($"Question: {question} [{yes}] -> {(Yes && asked < 5 ? "yes" : "no")}");
                return Yes && asked++ < 5; // an app that never closes must not keep this going for ever
            }
        }

        static string Title(Status s) => s == Status.UpdateAvailable ? "Update available" : s == Status.UpToDate ? "Up to date"
            : s == Status.NeedsConfirmation ? "Needs confirmation" : "Can't check";

        static string Cell(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
