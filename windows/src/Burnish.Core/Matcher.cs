using System;
using System.Collections.Generic;
using System.Linq;

namespace Burnish.Core
{
    public enum Confidence { None, Low, Medium, High }

    public sealed class Match
    {
        public Package Package;
        public Confidence Confidence;
        /// <summary>Why, in plain words, for the details of a row.</summary>
        public string Reason = "";
        /// <summary>When Burnish isn't sure: the packages worth asking about, likeliest first.</summary>
        public IReadOnlyList<Package> Candidates = new Package[0];
        public bool IsFromCommunity;
        public bool CanRaiseAlert => Confidence >= Confidence.Medium;
        public static readonly Match None = new Match { Reason = "Not in WinGet's catalogue" };
    }

    /// <summary>
    /// Finds an installed app in WinGet's catalogue. A code only counts when the name agrees too, and
    /// when several packages fit equally well the match is Low: Burnish asks and never alerts.
    /// </summary>
    public sealed class Matcher
    {
        readonly ICatalogue catalogue;
        readonly bool arm;

        /// <param name="arm">True on a PC with an Arm chip, where some apps have a package of their own.</param>
        public Matcher(ICatalogue catalogue, bool arm = false)
        {
            this.catalogue = catalogue;
            this.arm = arm;
        }

        public Match Find(InstalledApp app)
        {
            string name = NameCleaner.Name(app.Name), publisher = NameCleaner.Publisher(app.Publisher);

            var byCode = new List<Package>();
            void Add(IEnumerable<Package> found) { foreach (var p in found) if (byCode.All(x => x.Row != p.Row)) byCode.Add(p); }
            if (!string.IsNullOrEmpty(app.FamilyName)) Add(catalogue.ByFamilyName(app.FamilyName.ToLowerInvariant()));
            if (!string.IsNullOrEmpty(app.ProductCode)) Add(catalogue.ByProductCode(app.ProductCode.ToLowerInvariant()));
            if (!string.IsNullOrEmpty(app.UpgradeCode)) Add(catalogue.ByUpgradeCode(app.UpgradeCode.ToLowerInvariant()));

            var agreeing = byCode.Where(p => NamesAgree(name, p)).ToList();
            var high = Choose(app, agreeing);
            if (high != null) return new Match { Package = high, Confidence = Confidence.High, Reason = "Same product code and name" };

            var byName = name.Length < 2 ? new List<Package>() : catalogue.ByName(name).ToList();
            var both = byName.Where(p => publisher.Length > 0 && p.Publishers.Contains(publisher)).ToList();
            var medium = Choose(app, both);
            if (medium != null) return new Match { Package = medium, Confidence = Confidence.Medium, Reason = "Same name and publisher" };

            var maybe = agreeing.Concat(both).Concat(byName).Concat(byCode).Where(p => LineFits(p, app))
                .GroupBy(p => p.Row).Select(g => g.First()).Take(4).ToList();
            if (maybe.Count == 0) return Match.None;
            string why = agreeing.Count > 0 || both.Count > 0 ? "Several packages fit equally well"
                : byName.Count > 0 ? "Only the name matches" : "Only the product code matches";
            return new Match { Package = maybe[0], Candidates = maybe, Confidence = Confidence.Low, Reason = why };
        }

        static bool NamesAgree(string name, Package p) => name.Length > 0 && p.Names.Any(n => n.Length > 0 &&
            (n == name || (Math.Min(n.Length, name.Length) >= 4 &&
                (n.StartsWith(name, StringComparison.Ordinal) || name.StartsWith(n, StringComparison.Ordinal)))));

        /// <summary>The one package that fits this copy's channel, version line and language, or null.</summary>
        Package Choose(InstalledApp app, List<Package> found)
        {
            var left = found.Where(p => LineFits(p, app)).ToList();
            var channels = NameCleaner.Channels(app.Name);
            if (channels.Count > 0)
                left = left.Where(p => channels.IsSubsetOf(NameCleaner.Channels(p.Id, p.Name))).ToList();
            else
            {
                // A copy that doesn't say Beta isn't one, but it may well be a long-term release.
                left = left.Where(p => NameCleaner.Channels(p.Id, p.Name).IsSubsetOf(LongTerm)).ToList();
            }
            left = Prefer(left, p => !p.Id.EndsWith(".arm64", StringComparison.OrdinalIgnoreCase) || arm);
            // A package that is behind this copy (an old edition, a long-term release) isn't where it came from.
            var installed = AppVersion.Parse(app.Version);
            // On an Arm PC either chip's version could be the one installed, so both stay in. So does an x86
            // package whose newest version is exactly this copy: that is probably where it came from.
            if (!arm) left = Prefer(left, p => !p.Id.EndsWith(".x86", StringComparison.OrdinalIgnoreCase) || IsNewestOf(p, app));
            if (installed != null)
                left = Prefer(left, p => !(AppVersion.Parse(p.LatestVersion) is AppVersion latest) || !(latest < installed));
            if (left.Count == 0) return null;
            if (AllSameVersion(left)) return Plainest(left);

            // "Python.Python.3.13" fits 3.13.9 better than a package without a version line does.
            var lined = left.Where(p => LineOf(p.Id) != null).ToList();
            if (lined.Count > 0)
            {
                int longest = lined.Max(p => LineOf(p.Id).Parts.Count);
                lined = lined.Where(p => LineOf(p.Id).Parts.Count == longest).ToList();
                return AllSameVersion(lined) ? Plainest(lined) : null;
            }

            // One package per language: "Mozilla.Firefox.de".
            string language = NameCleaner.LanguageOf(app.Name);
            if (language != null)
            {
                var exact = left.Where(p => p.Id.EndsWith("." + language, StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 0 && language.IndexOf('-') is int dash && dash > 0)
                    exact = left.Where(p => p.Id.EndsWith("." + language.Substring(0, dash), StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 0) exact = left.Where(p => p.Name.IndexOf("(" + language + ")", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (exact.Count > 0 && AllSameVersion(exact)) return Plainest(exact);
            }

            // Still several. If this copy is exactly the newest version of just one of them, it is that one.
            // This can only ever answer "up to date", so a wrong guess never raises an alert.
            var newest = left.Where(p => IsNewestOf(p, app)).ToList();
            return newest.Count == 1 ? newest[0] : null;
        }

        /// <summary>Compares like with like: Windows' listed version with the catalogue's listed one, when both exist.</summary>
        static bool IsNewestOf(Package p, InstalledApp app)
        {
            bool listed = !string.IsNullOrWhiteSpace(app.ListedVersion) && !string.IsNullOrEmpty(p.ListedMax);
            var installed = AppVersion.Parse(app.Version);
            return installed != null && installed.Equals(AppVersion.Parse(listed ? p.ListedMax : p.LatestVersion));
        }

        /// <summary>Keeps the packages that pass, unless none do.</summary>
        static List<Package> Prefer(List<Package> found, Func<Package, bool> passes)
        {
            var kept = found.Where(passes).ToList();
            return kept.Count > 0 ? kept : found;
        }

        static readonly HashSet<string> LongTerm = new HashSet<string> { "lts", "esr" };

        static bool AllSameVersion(List<Package> found) =>
            found.All(p => string.Equals(p.LatestVersion, found[0].LatestVersion, StringComparison.OrdinalIgnoreCase));

        static Package Plainest(List<Package> found) => found.OrderBy(p => p.Id.Length).ThenBy(p => p.Id, StringComparer.Ordinal).First();

        /// <summary>The version line a package keeps to, from the end of its ID: 3.13 for Python.Python.3.13.</summary>
        internal static AppVersion LineOf(string id)
        {
            var parts = id.Split('.');
            int start = parts.Length;
            while (start > 1 && parts[start - 1].Length > 0 && parts[start - 1].All(c => c >= '0' && c <= '9')) start--;
            return start == parts.Length ? null : AppVersion.Parse(string.Join(".", parts.Skip(start)));
        }

        static bool LineFits(Package p, InstalledApp app)
        {
            var line = LineOf(p.Id);
            if (line == null) return true;
            // Only a line its own newest version follows is one: "Company.App.360" may just be a name.
            var latest = AppVersion.Parse(p.LatestVersion);
            if (latest == null || !line.IsPrefixOf(latest)) return true;
            var installed = AppVersion.Parse(app.Version);
            return installed != null && line.IsPrefixOf(installed);
        }
    }
}
