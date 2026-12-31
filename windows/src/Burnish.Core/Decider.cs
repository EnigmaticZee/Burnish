using System;
using System.Collections.Generic;
using System.Linq;

namespace Burnish.Core
{
    public enum Status { UpdateAvailable, UpToDate, NeedsConfirmation, CantCheck }

    public sealed class CheckResult
    {
        public InstalledApp App;
        public Status Status;
        public Match Match = Match.None;
        public string NewVersion;
        public bool IsMajorUpgrade;
        public string Reason = "";
        /// <summary>What the app's own feed, GitHub or the community file said, if anything.</summary>
        public Offer Offer;
        /// <summary>The new version is the offer's, not the catalogue's.</summary>
        public bool UsesOffer;
        /// <summary>Command-line tools, code packages and runtimes: left out of the list.</summary>
        public bool IsTool;
    }

    /// <summary>
    /// Decides what to say about one app. Every path ends in an honest state, and an update needs
    /// both versions Windows shows for the app, its list entry and its program file, to be older.
    /// </summary>
    public static class Decider
    {
        /// <summary>
        /// An offer only ever adds to what the catalogue says: a version newer than the catalogue's, or an
        /// answer for an app the catalogue doesn't have. A feed nobody keeps up any more changes nothing.
        /// </summary>
        public static CheckResult Decide(InstalledApp app, Match match, Offer offer = null)
        {
            var result = FromCatalogue(app, match);
            result.Offer = offer;
            if (offer == null || app.Kind != InstallKind.Desktop) return result;
            string version = offer.Details.Version;
            if (AppVersion.Parse(version)?.IsEarly != false && AppVersion.Parse(app.Version)?.IsEarly != true) return result;
            if (result.Status == Status.UpdateAvailable && !UpdateComparator.IsNewer(UpdateComparator.Compare(result.NewVersion, version))) return result;

            Verdict listed = UpdateComparator.Compare(app.ListedVersion, version), file = UpdateComparator.Compare(app.FileVersion, version);
            bool isNew = (UpdateComparator.IsNewer(listed) || UpdateComparator.IsNewer(file))
                && (UpdateComparator.IsNewer(listed) || listed == Verdict.CantCompare) && (UpdateComparator.IsNewer(file) || file == Verdict.CantCompare);
            if (isNew)
            {
                result.NewVersion = version;
                result.UsesOffer = true;
                result.IsMajorUpgrade = listed == Verdict.NewerMajor || file == Verdict.NewerMajor;
                return Say(result, Status.UpdateAvailable, result.IsMajorUpgrade ? "A major upgrade, which may be paid" : "");
            }
            bool isSame = listed == Verdict.Same || file == Verdict.Same;
            return isSame && (result.Status == Status.CantCheck || result.Status == Status.NeedsConfirmation) ? Say(result, Status.UpToDate, "") : result;
        }

        static CheckResult FromCatalogue(InstalledApp app, Match match)
        {
            var result = new CheckResult { App = app, Match = match };
            if (app.Kind == InstallKind.StoreApp)
                return Say(result, Status.CantCheck, "Updated by the Microsoft Store");
            if (match.Package == null)
                return Say(result, Status.CantCheck, match.Reason);

            var p = match.Package;
            result.IsTool = IsTool(p);
            if (!match.CanRaiseAlert)
                return Say(result, Status.NeedsConfirmation, match.Reason + ": " + p.Name);

            // The catalogue sometimes says what Windows lists for the newest version: compare like with like.
            Verdict listed = !string.IsNullOrEmpty(p.ListedMax)
                ? WithinListed(app.ListedVersion, p) : UpdateComparator.Compare(app.ListedVersion, p.LatestVersion);
            Verdict file = UpdateComparator.Compare(app.FileVersion, p.LatestVersion);

            if (listed == Verdict.CantCompare && file == Verdict.CantCompare)
                return Say(result, Status.CantCheck, $"Can't compare \"{app.Version}\" with \"{p.LatestVersion}\"");
            if (listed == Verdict.Same || file == Verdict.Same)
                return Say(result, Status.UpToDate, "");
            if (listed == Verdict.Older || file == Verdict.Older)
                return Say(result, Status.UpToDate, $"Newer than the catalogue's {p.LatestVersion}");

            result.NewVersion = p.LatestVersion;
            result.IsMajorUpgrade = listed == Verdict.NewerMajor || file == Verdict.NewerMajor;
            return Say(result, Status.UpdateAvailable, result.IsMajorUpgrade ? "A major upgrade, which may be paid" : "");
        }

        /// <summary>
        /// Some apps, Edge for one, are listed as a program and again as an app package. Keeps the program
        /// when both are the same version of the same catalogue entry.
        /// </summary>
        public static List<CheckResult> WithoutTwins(List<CheckResult> results)
        {
            var programs = new HashSet<(long, string)>(results.Where(r => r.App.Kind == InstallKind.Desktop && r.Match.CanRaiseAlert)
                .Select(r => (r.Match.Package.Row, r.App.Version)));
            return results.Where(r => r.App.Kind == InstallKind.Desktop || !r.Match.CanRaiseAlert
                || !programs.Contains((r.Match.Package.Row, r.App.Version))).ToList();
        }

        static Verdict WithinListed(string installed, Package p)
        {
            var max = UpdateComparator.Compare(installed, p.ListedMax);
            if (!UpdateComparator.IsNewer(max)) return max;
            var min = UpdateComparator.Compare(installed, string.IsNullOrEmpty(p.ListedMin) ? p.ListedMax : p.ListedMin);
            return UpdateComparator.IsNewer(min) ? max : Verdict.Same;
        }

        static readonly string[] ToolTags = { "cli", "command-line", "sdk", "library", "runtime", "tui" };
        static readonly string[] SystemParts =
            { "Microsoft.VCRedist", "Microsoft.DotNet", "Microsoft.WindowsAppRuntime", "Microsoft.EdgeWebView2Runtime", "Microsoft.AppInstaller", "Microsoft.UI.Xaml", "Microsoft.VCLibs" };

        static bool IsTool(Package p) => p.Tags.Any(t => ToolTags.Contains(t)) ||
            SystemParts.Any(s => p.Id.StartsWith(s, StringComparison.OrdinalIgnoreCase));

        static CheckResult Say(CheckResult r, Status status, string reason)
        {
            r.Status = status;
            r.Reason = reason;
            return r;
        }
    }
}
