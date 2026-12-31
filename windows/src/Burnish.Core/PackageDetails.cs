using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Burnish.Core
{
    /// <summary>One version in a package's version list, with the checksum of its details.</summary>
    public sealed class ListedVersion
    {
        public string Version = "", Path = "", Sha256 = "";

        public static List<ListedVersion> ReadAll(string text)
        {
            var root = Yaml.Read(text);
            if (!(root.TryGetValue("vD", out var found) && found is List<object> list)) throw new InvalidDataException("The version list is empty");
            return list.OfType<Dictionary<string, object>>().Select(m => new ListedVersion
            {
                Version = Field.Text(m, "v"), Path = Field.Text(m, "rP"), Sha256 = Field.Text(m, "s256H").ToLowerInvariant(),
            }).ToList();
        }
    }

    static class Field
    {
        public static string Text(Dictionary<string, object> map, string name) => map != null && map.TryGetValue(name, out var v) && v is string s ? s.Trim() : "";
        public static Dictionary<string, object> Map(Dictionary<string, object> map, string name) => map != null && map.TryGetValue(name, out var v) ? v as Dictionary<string, object> : null;
        public static List<object> List(Dictionary<string, object> map, string name) => map != null && map.TryGetValue(name, out var v) && v is List<object> l ? l : new List<object>();
    }

    /// <summary>One download the catalogue offers for a version.</summary>
    public sealed class Installer
    {
        /// <summary>msi, wix, inno, nullsoft, burn, exe; or one Burnish doesn't install, such as zip or msix.</summary>
        public string Type = "";
        public string Chip = "", Scope = "", Language = "", Address = "", Sha256 = "";
        /// <summary>In apps' own feeds, instead of the other one.</summary>
        public string Sha512 = "";
        /// <summary>The options its maker listed for installing quietly, and any extra ones it always needs.</summary>
        public string Quiet = "", Extra = "";
        public string Elevation = "", Upgrade = "", MinimumWindows = "";
        public List<string> Codes = new List<string>();
        public HashSet<int> GoodCodes = new HashSet<int>();
        public Dictionary<int, string> KnownCodes = new Dictionary<int, string>();
        /// <summary>The same installer of a later version. Windows Installer's codes change with every version.</summary>
        public Installer MovedTo(string address, string sha256)
        {
            var next = (Installer)MemberwiseClone();
            next.Address = address;
            next.Sha256 = sha256;
            next.Codes = Codes.Where(c => !c.StartsWith("{", StringComparison.Ordinal)).ToList();
            return next;
        }
        public string Checksum => Sha256.Length > 0 ? Sha256 : Sha512;
        /// <summary>False when a saved one was changed by hand and has holes in it.</summary>
        internal bool IsWhole => new object[] { Type, Chip, Scope, Language, Address, Sha256, Sha512, Quiet, Extra, Elevation, Upgrade, MinimumWindows, Codes, GoodCodes, KnownCodes }.All(o => o != null);
        public bool IsMsi => Type == "msi" || Type == "wix";
    }

    /// <summary>What the catalogue says about one version of a package.</summary>
    public sealed class PackageDetails
    {
        public string Id = "", Version = "", Page = "", NotesPage = "";
        public DateTime? Released;
        public List<string> Notes = new List<string>();
        public List<Installer> Installers = new List<Installer>();

        public static PackageDetails Read(string text)
        {
            var root = Yaml.Read(text);
            var details = new PackageDetails
            {
                Id = Field.Text(root, "PackageIdentifier"),
                Version = Field.Text(root, "PackageVersion"),
                Page = new[] { "PackageUrl", "PublisherUrl" }.Select(n => Field.Text(root, n)).FirstOrDefault(Source.IsSecure) ?? "",
                NotesPage = Source.IsSecure(Field.Text(root, "ReleaseNotesUrl")) ? Field.Text(root, "ReleaseNotesUrl") : "",
                Notes = NotesIn(Field.Text(root, "ReleaseNotes")),
            };
            foreach (var own in Field.List(root, "Installers").OfType<Dictionary<string, object>>())
            {
                // What an installer doesn't say itself, the top of the file says for all of them.
                string Say(string name) => Field.Text(own, name) is string mine && mine.Length > 0 ? mine : Field.Text(root, name);
                string Switch(string name) => Field.Text(Field.Map(own, "InstallerSwitches"), name) is string mine && mine.Length > 0 ? mine : Field.Text(Field.Map(root, "InstallerSwitches"), name);
                List<object> All(string name) => own.ContainsKey(name) ? Field.List(own, name) : Field.List(root, name);
                var installer = new Installer
                {
                    Type = Say("InstallerType").ToLowerInvariant(), Chip = Say("Architecture").ToLowerInvariant(), Scope = Say("Scope").ToLowerInvariant(),
                    Language = Say("InstallerLocale"), Address = Field.Text(own, "InstallerUrl"), Sha256 = Field.Text(own, "InstallerSha256").ToLowerInvariant(),
                    Quiet = Switch("Silent"), Extra = Switch("Custom"), Elevation = Say("ElevationRequirement").ToLowerInvariant(),
                    Upgrade = Say("UpgradeBehavior").ToLowerInvariant(), MinimumWindows = Say("MinimumOSVersion"),
                };
                installer.Codes.AddRange(new[] { Say("ProductCode") }.Concat(All("AppsAndFeaturesEntries").OfType<Dictionary<string, object>>().Select(e => Field.Text(e, "ProductCode"))).Where(c => c.Length > 0));
                foreach (var code in All("InstallerSuccessCodes").OfType<string>())
                    if (Code(code) is int good) installer.GoodCodes.Add(good);
                foreach (var known in All("ExpectedReturnCodes").OfType<Dictionary<string, object>>())
                    if (Code(Field.Text(known, "InstallerReturnCode")) is int code) installer.KnownCodes[code] = Field.Text(known, "ReturnResponse");
                if (details.Released == null && DateTime.TryParseExact(Say("ReleaseDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var released)) details.Released = released;
                details.Installers.Add(installer);
            }
            return details;
        }

        /// <summary>Some lists write Windows' codes as large positive numbers.</summary>
        static int? Code(string text) => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n) && n >= int.MinValue && n <= uint.MaxValue ? unchecked((int)n) : (int?)null;

        static readonly Regex Bullet = new Regex(@"^\s*(?:[-*+•]|\d+[.)])\s+", RegexOptions.CultureInvariant);

        // "[the words](https://address)" is only its words here, where nobody can click it.
        static readonly Regex Link = new Regex(@"!?\[([^\[\]]*)\]\(https?://[^\s()]*\)", RegexOptions.CultureInvariant);
        static readonly Regex Comment = new Regex("<!--.*?(?:-->|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant),
            Item = new Regex(@"\s*<li[^<>]*>\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Tag = new Regex(@"</?[A-Za-z][^<>]*>", RegexOptions.CultureInvariant);

        /// <summary>The points in a set of release notes, without their dashes. A handful is enough: there is a page with the rest.</summary>
        internal static List<string> NotesIn(string text)
        {
            text = Link.Replace(Tag.Replace(Item.Replace(Comment.Replace(text, ""), "\n- "), ""), "$1").Replace("**", "");
            var lines = text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
            var points = lines.Where(l => Bullet.IsMatch(l)).ToList();
            return (points.Count > 0 ? points : lines).Select(l => Bullet.Replace(l, "").Trim()).Select(l => l.Length > 240 ? l.Substring(0, 239).TrimEnd() + "…" : l)
                .Where(l => l.Length > 1).Take(12).ToList();
        }
    }

    /// <summary>Where a download comes from: the website, and on a site many people share, whose part of it.</summary>
    public static class Source
    {
        // How many parts of the address say whose it is.
        static readonly Dictionary<string, int> Shared = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["github.com"] = 2, ["raw.githubusercontent.com"] = 2, ["gitlab.com"] = 2, ["codeberg.org"] = 2, ["bitbucket.org"] = 2,
            ["sourceforge.net"] = 2, ["downloads.sourceforge.net"] = 2, ["s3.amazonaws.com"] = 1, ["storage.googleapis.com"] = 1,
            // Nothing in these addresses says whose file it is, so two are never the same source.
            ["drive.google.com"] = 99, ["www.dropbox.com"] = 99, ["dl.dropboxusercontent.com"] = 99, ["archive.org"] = 99, ["web.archive.org"] = 99,
        };

        public static bool IsSecure(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;

        /// <summary>"download.example.com", or "github.com/owner/project". Null when the address isn't a secure one.</summary>
        public static string Of(string address)
        {
            if (!IsSecure(address)) return null;
            var uri = new Uri(address);
            string site = uri.Authority.ToLowerInvariant();
            if (!Shared.TryGetValue(site, out int parts)) return site;
            var path = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            return path.Length < parts && parts < 99 ? null : string.Join("/", new[] { site }.Concat(path.Take(parts))).ToLowerInvariant();
        }

        public static bool IsSame(string one, string other) => Of(one) is string source && source == Of(other);
    }
}
