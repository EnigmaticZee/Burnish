using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.Cli
{
    /// <summary>The checker without a window, for testing. It only reads; it never installs anything.</summary>
    static class Program
    {
        const string Help = @"burnish-cli check [--all] [--csv]   list installed apps and what's out of date
    --all   include command-line tools and runtimes
    --csv   every column, for a spreadsheet
burnish-cli unpack <file> <database>   take the database out of a WinGet catalogue file, if Microsoft signed it";

        static async Task<int> Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length > 0 && args[0] == "check") return await Check(args.Contains("--all"), args.Contains("--csv"));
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

        static async Task<int> Check(bool all, bool csv)
        {
            var results = await Checker.RunAsync(Console.Error.WriteLine);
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

        static string Title(Status s) => s == Status.UpdateAvailable ? "Update available" : s == Status.UpToDate ? "Up to date"
            : s == Status.NeedsConfirmation ? "Needs confirmation" : "Can't check";

        static string Cell(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
