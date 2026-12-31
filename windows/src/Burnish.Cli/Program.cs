using System;
using System.IO;
using System.Linq;
using System.Text;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.Cli
{
    /// <summary>The checker without a window, for testing. Only "update" changes anything.</summary>
    static class Program
    {
        const string Help = @"burnish-cli check [--all] [--csv]   list installed apps and what's out of date
    --all   include command-line tools and runtimes
    --csv   every column, for a spreadsheet
burnish-cli update <package> [--show] [--yes]   check, then update one app, such as 7zip.7zip
    --show  open the installer instead of running it quietly
    --yes   go on when Burnish has a question
burnish-cli inspect <file>   what Windows says about a file's signature, and its virus scan
burnish-cli unpack <file> <database>   take the database out of a WinGet catalogue file, if Microsoft signed it";

        static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length > 0 && args[0] == "check") return Check(args.Contains("--all"), args.Contains("--csv"));
                if (args.Length > 1 && args[0] == "update") return Update(args[1], !args.Contains("--show"), args.Contains("--yes"));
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

        static int Check(bool all, bool csv)
        {
            var report = Checker.Run();
            report.Notes.ForEach(Console.Error.WriteLine);
            var results = report.Results;
            var shown = results.Where(r => all || !r.IsTool).ToList();
            if (csv)
            {
                Console.WriteLine("status,name,listed,file,new,major,confidence,package,why,reason,publisher,code");
                foreach (var r in shown)
                    Console.WriteLine(string.Join(",", new[]
                    {
                        r.Status.ToString(), r.App.Name, r.App.ListedVersion, r.App.FileVersion, r.NewVersion, r.IsMajorUpgrade ? "major" : "",
                        r.Match.Confidence.ToString(), r.Match.Package?.Id, r.Match.Reason, r.Reason, r.App.Publisher, r.App.ProductCode ?? r.App.FamilyName,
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

        static int Update(string id, bool quietly, bool yes)
        {
            var found = Checker.Run().Results.Where(r => r.Status == Status.UpdateAvailable && r.Match.Package.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0)
            {
                Console.WriteLine("No update for " + id);
                return 3;
            }
            Console.WriteLine($"{found[0].App.Name} {found[0].App.Version} -> {found[0].NewVersion}");
            var outcome = new Updater(new Pc()).Run(found[0], quietly, new Follow { Yes = yes });
            Console.WriteLine($"{outcome.Ending}. {outcome.Why}");
            return outcome.Ending == Ending.Updated || outcome.Ending == Ending.NeedsRestart ? 0 : 4;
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
