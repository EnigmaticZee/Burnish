using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>What one check found.</summary>
    public sealed class Report
    {
        public List<CheckResult> Results;
        /// <summary>Anything that couldn't be read, in plain words.</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>Today's catalogue couldn't be fetched, so an older one was used.</summary>
        public bool IsOld;
    }

    /// <summary>One whole check: list the apps, open the catalogue, decide. Changes nothing on the PC.</summary>
    public static class Checker
    {
        public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Burnish");

        public static Report Run()
        {
            var report = new Report();
            var apps = Inventory.Read(report.Notes);
            try { Decide(report, apps); }
            // A damaged catalogue would spoil every check until tomorrow, so fetch it again, once.
            catch (InvalidDataException)
            {
                if (!WinGetCatalogue.Forget(DataFolder)) throw;
                Decide(report, apps);
            }
            return report;
        }

        static void Decide(Report report, List<InstalledApp> apps)
        {
            using (var catalogue = WinGetCatalogue.Open(DataFolder, report))
            {
                var matcher = new Matcher(catalogue, Pc.NativeChip() == "arm64");
                report.Results = Decider.WithoutTwins(apps.Select(a => Decider.Decide(a, a.Kind == InstallKind.StoreApp ? Match.None : matcher.Find(a))).ToList());
            }
        }
    }
}
