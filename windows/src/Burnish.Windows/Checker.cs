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
        /// <summary>How many apps' own places didn't answer in time.</summary>
        public int Late;
    }

    /// <summary>One whole check: list the apps, open the catalogue, ask the apps' own places, decide. Changes nothing on the PC.</summary>
    public static class Checker
    {
        public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Burnish");

        /// <param name="community">Use the corrections people sent in.</param>
        /// <param name="catalogue">False leaves the catalogue out, to try the other sources by themselves.</param>
        public static Report Run(bool community = true, bool catalogue = true)
        {
            var report = new Report();
            var apps = Inventory.Read(report.Notes);
            var fixes = community ? Asker.CommunityFile(DataFolder) : Community.None;
            if (!catalogue) report.Results = apps.Select(a => Decider.Decide(a, Match.None)).ToList();
            else Catalogued(report, apps, fixes);
            report.Results = Asker.Ask(report.Results, fixes, report);
            return report;
        }

        static void Catalogued(Report report, List<InstalledApp> apps, Community fixes)
        {
            try { Decide(report, apps, fixes); }
            // A damaged catalogue would spoil every check until tomorrow, so fetch it again, once.
            catch (InvalidDataException)
            {
                if (!WinGetCatalogue.Forget(DataFolder)) throw;
                Decide(report, apps, fixes);
            }
        }

        static void Decide(Report report, List<InstalledApp> apps, Community fixes)
        {
            using (var catalogue = WinGetCatalogue.Open(DataFolder, report))
            {
                var matcher = new Matcher(catalogue, Pc.NativeChip() == "arm64");
                report.Results = Decider.WithoutTwins(apps.Select(a => Decider.Decide(a, a.Kind == InstallKind.StoreApp ? Match.None : fixes.Fix(a, matcher.Find(a), catalogue))).ToList());
            }
        }
    }
}
