using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Burnish.Core
{
    public enum OfferKind
    {
        /// <summary>The feed the app itself updates from.</summary>
        OwnFeed,
        /// <summary>A newer release at the place on GitHub where the catalogue's download is.</summary>
        GitHub,
        /// <summary>The app's own feed too, but only the app can check its maker's key, so it updates itself.</summary>
        UpdatesItself,
        /// <summary>A feed from the community file: read, and never installed from.</summary>
        Community,
    }

    /// <summary>A newest version somebody other than the catalogue told Burnish about.</summary>
    public sealed class Offer
    {
        public OfferKind Kind;
        public PackageDetails Details;
        /// <summary>An address known before: the feed inside the app, or the catalogue's download. New files have to come from the same place.</summary>
        public string KnownAddress = "";
        public bool CanInstall => Kind == OfferKind.OwnFeed || Kind == OfferKind.GitHub;
    }

    static class Json
    {
        public static T Read<T>(byte[] bytes) where T : class
        {
            try
            {
                using (var stream = new MemoryStream(bytes))
                    return (T)new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(stream) ?? throw new InvalidDataException("The answer is empty");
            }
            catch (Exception e) when (e is SerializationException || e is FormatException || e is InvalidCastException || e is OverflowException) { throw new InvalidDataException("The answer can't be read", e); }
        }

        public static DateTime? Day(string text) =>
            DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when) ? when.UtcDateTime.Date : (DateTime?)null;
    }

    /// <summary>
    /// Apps made with electron-builder carry the address of their update feed in a small file, and the feed
    /// lists the newest version with its files and their SHA-512 checksums.
    /// </summary>
    public static class ElectronFeed
    {
        /// <summary>The feed's address from the app's app-update.yml, or null when it is of a kind Burnish can't read.</summary>
        public static string AddressIn(string config)
        {
            var c = Yaml.Read(config);
            string Say(string name) => Field.Text(c, name);
            string channel = Say("channel").Length > 0 ? Say("channel") : "latest", folder = Say("path").Trim('/');
            if (!Plain.IsMatch(channel)) return null;
            string address;
            switch (Say("provider"))
            {
                case "": case "generic": address = Say("url").TrimEnd('/'); break;
                case "github":
                    if (!Plain.IsMatch(Say("owner")) || !Plain.IsMatch(Say("repo")) || (Say("host").Length > 0 && Say("host") != "github.com")) return null;
                    address = $"https://github.com/{Say("owner")}/{Say("repo")}/releases/latest/download";
                    break;
                case "s3":
                    if (!Plain.IsMatch(Say("bucket")) || (Say("region").Length > 0 && !Plain.IsMatch(Say("region")))) return null;
                    address = $"https://{Say("bucket")}.s3.{(Say("region").Length > 0 ? Say("region") + "." : "")}amazonaws.com" + (folder.Length > 0 ? "/" + folder : "");
                    break;
                case "spaces":
                    if (!Plain.IsMatch(Say("name")) || !Plain.IsMatch(Say("region"))) return null;
                    address = $"https://{Say("name")}.{Say("region")}.digitaloceanspaces.com" + (folder.Length > 0 ? "/" + folder : "");
                    break;
                default: return null;
            }
            return Source.IsSecure(address) && address.IndexOfAny(new[] { '$', '?', '#' }) < 0 ? address + "/" + channel + ".yml" : null;
        }

        static readonly Regex Plain = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant);

        public static PackageDetails Read(string text, string address)
        {
            var root = Yaml.Read(text);
            var from = new Uri(address);
            var details = new PackageDetails
            {
                Version = Field.Text(root, "version"), Released = Json.Day(Field.Text(root, "releaseDate")), Notes = PackageDetails.NotesIn(Field.Text(root, "releaseNotes")),
                Page = GitHub.ProjectIn(address) is string project ? $"https://github.com/{project}/releases" : "",
            };
            details.NotesPage = details.Page;
            var files = Field.List(root, "files").OfType<Dictionary<string, object>>().ToList();
            if (files.Count == 0) files.Add(new Dictionary<string, object> { ["url"] = Field.Text(root, "path"), ["sha512"] = Field.Text(root, "sha512") });
            string least = Field.Text(root, "minimumSystemVersion");
            foreach (var file in files)
            {
                string name = Field.Text(file, "url");
                if (!Uri.TryCreate(from, name, out var to) || !to.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.IndexOf("portable", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                details.Installers.Add(new Installer
                {
                    // What electron-builder's own updater does.
                    Type = "nullsoft", Quiet = "--updated /S", Chip = ChipIn(name), Address = to.AbsoluteUri, Sha512 = HexOf(Field.Text(file, "sha512")),
                    Elevation = Field.Text(file, "isAdminRightsRequired") == "true" ? "elevationrequired" : "", MinimumWindows = Version.TryParse(least, out _) ? least : "",
                });
            }
            return details;
        }

        static readonly Regex Arm = new Regex("arm64|aarch64", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), X64 = new Regex("x64|amd64|x86[_-]64|win64", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            X86 = new Regex("ia32|x86|win32", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string ChipIn(string name) => Arm.IsMatch(name) ? "arm64" : X64.IsMatch(name) ? "x64" : X86.IsMatch(name) ? "x86" : "neutral";

        static string HexOf(string base64)
        {
            try { return Convert.FromBase64String(base64) is byte[] bytes && bytes.Length == 64 ? BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant() : ""; }
            catch (FormatException) { return ""; }
        }
    }

    /// <summary>
    /// Apps made with Tauri have the address of their feed inside the program. Burnish only reads the version:
    /// the app installs the update itself, checking a key that only it knows.
    /// </summary>
    public static class TauriFeed
    {
        /// <summary>The feed addresses inside a program, or none when it isn't made with Tauri.</summary>
        public static List<string> AddressesIn(byte[] program)
        {
            var found = new List<string>();
            if (IndexOf(program, "tauri", 0) < 0) return found;
            for (int at = 0; (at = IndexOf(program, "https://", at)) >= 0; at += 8)
            {
                int end = at;
                while (end < program.Length && end - at < 400 && program[end] > 32 && program[end] < 127) end++;
                // Texts in a program stand right behind each other, so an address ends where a feed's address would.
                var address = Feed.Match(Encoding.ASCII.GetString(program, at, end - at));
                if (address.Success && !found.Contains(address.Value)) found.Add(address.Value);
            }
            return found;
        }

        static readonly Regex Feed = new Regex(@"^https://[A-Za-z0-9.-]+(?::\d+)?/(?:(?!https?:)[A-Za-z0-9._~/?&=%{}+-])*?latest\.json|^https://[A-Za-z0-9.-]+(?::\d+)?/(?:(?!https?:)[A-Za-z0-9._~/?&=%{}+-])*\{\{(?:target|arch|current_version|bundle_type)\}\}", RegexOptions.CultureInvariant);

        static int IndexOf(byte[] program, string text, int from)
        {
            for (int i = from; (i = Array.IndexOf(program, (byte)text[0], i)) >= 0 && i <= program.Length - text.Length; i++)
            {
                int n = 1;
                while (n < text.Length && program[i + n] == text[n]) n++;
                if (n == text.Length) return i;
            }
            return -1;
        }

        static string Arch(string chip) => chip == "arm64" ? "aarch64" : chip == "x86" ? "i686" : "x86_64";

        /// <summary>The address the app itself would ask, or null when it has a blank Burnish can't fill in.</summary>
        public static string Fill(string address, string version, string chip)
        {
            string filled = address.Replace("{{target}}", "windows").Replace("{{arch}}", Arch(chip)).Replace("{{current_version}}", Uri.EscapeDataString(version ?? "")).Replace("{{bundle_type}}", "nsis");
            return Source.IsSecure(filled) && !filled.Contains("{") ? filled : null;
        }

        [DataContract] sealed class Answer
        {
            [DataMember(Name = "version")] public string Version = null;
            [DataMember(Name = "notes")] public string Notes = null;
            [DataMember(Name = "pub_date")] public string Date = null;
            [DataMember(Name = "platforms")] public Dictionary<string, Platform> Platforms = null;
        }
        [DataContract] sealed class Platform { }

        /// <summary>Null when the newest version isn't there for this kind of PC.</summary>
        public static PackageDetails Read(byte[] json, string address, string chip)
        {
            var answer = Json.Read<Answer>(json);
            if (answer.Platforms != null && !answer.Platforms.Keys.Any(k => k == "windows-" + Arch(chip) || k.StartsWith("windows-" + Arch(chip) + "-", StringComparison.Ordinal))) return null;
            string page = GitHub.ProjectIn(address) is string project ? $"https://github.com/{project}/releases" : "";
            return new PackageDetails { Version = Unprefixed(answer.Version), Released = Json.Day(answer.Date), Notes = PackageDetails.NotesIn(answer.Notes ?? ""), Page = page, NotesPage = page };
        }

        static string Unprefixed(string version) => (version ?? "").TrimStart('v', 'V');
    }

    /// <summary>Releases on GitHub: which is newest, and which of its files replaces the one the catalogue knows.</summary>
    public static class GitHub
    {
        static string[] Parts(string address) => Source.IsSecure(address) && new Uri(address) is Uri uri && uri.Authority == "github.com"
            ? uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray() : new string[0];

        /// <summary>"owner/project", or null when the address isn't on GitHub.</summary>
        public static string ProjectIn(string address) => Parts(address) is string[] p && p.Length >= 2 ? p[0] + "/" + p[1] : null;

        /// <summary>The release a download belongs to: "v2.0.4" in /releases/download/v2.0.4/setup.exe or /releases/tag/v2.0.4.</summary>
        public static string TagIn(string address)
        {
            var p = Parts(address);
            return p.Length >= 5 && p[2] == "releases" && (p[3] == "tag" || (p[3] == "download" && p.Length >= 6))
                ? string.Join("/", p.Skip(4).Take(p[3] == "tag" ? p.Length - 4 : p.Length - 5)) : null;
        }

        static readonly Regex TagShape = new Regex(@"^([A-Za-z_./-]*)(\d.*)$", RegexOptions.CultureInvariant);

        /// <summary>The version in a tag, "2.0.4" in "v2.0.4", or null when there isn't one.</summary>
        public static string VersionIn(string tag) => TagShape.Match(tag ?? "") is var m && m.Success && AppVersion.Parse(m.Groups[2].Value) != null ? m.Groups[2].Value : null;
        static string PrefixOf(string tag) => TagShape.Match(tag ?? "").Groups[1].Value.ToLowerInvariant();

        [DataContract] public sealed class Release
        {
            [DataMember(Name = "tag_name")] public string Tag = "";
            [DataMember(Name = "body")] public string Body = "";
            [DataMember(Name = "html_url")] public string Page = "";
            [DataMember(Name = "published_at")] public string Published = "";
            [DataMember(Name = "draft")] public bool IsDraft = false;
            [DataMember(Name = "prerelease")] public bool IsEarly = false;
            [DataMember(Name = "assets")] public List<Asset> Assets = null;
        }
        [DataContract] public sealed class Asset
        {
            [DataMember(Name = "name")] public string Name = "";
            [DataMember(Name = "browser_download_url")] public string Address = "";
            [DataMember(Name = "digest")] public string Digest = "";
        }

        public static Release Read(byte[] json) => Json.Read<Release>(json);

        /// <summary>
        /// Whether a tag is a later release of the same thing. One project can publish several ("cli-v3.0" beside
        /// "v1.2"), and the catalogue has to write versions the way the tags do, or comparing them means nothing.
        /// </summary>
        public static bool IsLater(string tag, PackageDetails known)
        {
            string old = known.Installers.Select(i => TagIn(i.Address)).FirstOrDefault(t => t != null), version = VersionIn(tag);
            if (old == null || version == null || PrefixOf(old) != PrefixOf(tag)) return false;
            if (!(AppVersion.Parse(VersionIn(old)) is AppVersion was) || !was.Equals(AppVersion.Parse(known.Version))) return false;
            return !AppVersion.Parse(version).IsEarly && UpdateComparator.IsNewer(UpdateComparator.Compare(known.Version, version));
        }

        /// <summary>
        /// The catalogue's details moved on to a later release: the same files under their new names, with the
        /// checksums GitHub worked out. Null when the release has none of them, such as one for the Mac only.
        /// </summary>
        public static PackageDetails Next(PackageDetails known, Release release)
        {
            if (release.IsDraft || release.IsEarly || !IsLater(release.Tag, known)) return null;
            string version = VersionIn(release.Tag);
            var details = new PackageDetails
            {
                Id = known.Id, Version = version, Released = Json.Day(release.Published), Notes = PackageDetails.NotesIn(release.Body ?? ""),
                Page = known.Page, NotesPage = Source.IsSecure(release.Page) ? release.Page : "",
            };
            foreach (var installer in known.Installers)
            {
                string tag = TagIn(installer.Address);
                if (VersionIn(tag) == null) continue;
                string name = Renamed(Parts(installer.Address).Last(), VersionIn(tag), version);
                var asset = (release.Assets ?? new List<Asset>()).FirstOrDefault(a => a?.Name == name);
                if (asset == null || TagIn(asset.Address) != release.Tag || !Source.IsSame(asset.Address, installer.Address)) continue;
                if (asset.Digest == null || !asset.Digest.StartsWith("sha256:", StringComparison.Ordinal)) continue;
                details.Installers.Add(installer.MovedTo(asset.Address, asset.Digest.Substring(7).ToLowerInvariant()));
            }
            return details.Installers.Count > 0 ? details : null;
        }

        /// <summary>"App-1.2.0.exe" becomes "App-1.3.0.exe", and "7z2607.exe" becomes "7z2608.exe". Other names stay as they are.</summary>
        static string Renamed(string name, string old, string next)
        {
            if (name.Contains(old)) return name.Replace(old, next);
            string plain = old.Replace(".", "");
            return plain.Length >= 3 && plain != old && name.Contains(plain) ? name.Replace(plain, next.Replace(".", "")) : name;
        }
    }

    /// <summary>
    /// Corrections anyone can send in: which package an app is, or where its releases are. Fetched, so a fix
    /// reaches everybody without a new Burnish. It can never make Burnish install from a new place.
    /// </summary>
    public sealed class Community
    {
        [DataContract] sealed class Everything
        {
            [DataMember(Name = "schema")] public int Schema = 0;
            [DataMember(Name = "matches")] public List<Entry> Matches = null;
            [DataMember(Name = "feeds")] public List<Entry> Feeds = null;
        }
        [DataContract] sealed class Entry
        {
            [DataMember(Name = "name")] public string Name = "";
            [DataMember(Name = "publisher")] public string Publisher = "";
            [DataMember(Name = "package")] public string Package = null;
            [DataMember(Name = "github")] public string GitHub = null;
        }

        readonly Dictionary<string, string> matches = new Dictionary<string, string>(), feeds = new Dictionary<string, string>();
        public static readonly Community None = new Community();

        static readonly Regex Project = new Regex(@"^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant);

        public static Community Read(byte[] json)
        {
            var all = Json.Read<Everything>(json);
            if (all.Schema != 1) throw new InvalidDataException("The community file is of a kind this Burnish doesn't know");
            var community = new Community();
            foreach (var e in (all.Matches ?? new List<Entry>()).Where(IsNamed)) community.matches[Key(e.Name, e.Publisher)] = e.Package ?? "";
            foreach (var e in (all.Feeds ?? new List<Entry>()).Where(IsNamed)) if (e.GitHub != null && Project.IsMatch(e.GitHub)) community.feeds[Key(e.Name, e.Publisher)] = e.GitHub;
            return community;
        }

        // A name alone could be anybody's.
        static bool IsNamed(Entry e) => e != null && NameCleaner.Name(e.Name ?? "").Length > 0 && NameCleaner.Publisher(e.Publisher ?? "").Length > 0;
        static string Key(string name, string publisher) => NameCleaner.Name(name) + "|" + NameCleaner.Publisher(publisher);

        /// <summary>The project whose releases are this app's, or null.</summary>
        public string ProjectOf(InstalledApp app) => feeds.TryGetValue(Key(app.Name, app.Publisher), out var project) ? project : null;

        /// <summary>Settles a match Burnish wasn't sure about. A sure one stays, and so does the person's own answer.</summary>
        public Match Fix(InstalledApp app, Match match, ICatalogue catalogue)
        {
            if (match.CanRaiseAlert || !matches.TryGetValue(Key(app.Name, app.Publisher), out var id)) return match;
            if (id.Length == 0) return new Match { Reason = "Not in WinGet's catalogue", Candidates = match.Candidates, IsFromCommunity = true };
            var package = catalogue.ById(id);
            return package == null ? match : new Match { Package = package, Candidates = match.Candidates, Confidence = Confidence.High, Reason = "Burnish's community list says so", IsFromCommunity = true };
        }
    }

    /// <summary>What finding offers needs from the PC and the network.</summary>
    public interface IAsk
    {
        /// <summary>A small file over HTTPS; empty when the server says there is nothing new.</summary>
        byte[] Read(string address);
        /// <summary>Where a server sends this address on to, or null.</summary>
        string Forward(string address);
        /// <summary>The app's own update settings, when it was made with electron-builder.</summary>
        string ElectronConfig(InstalledApp app);
        /// <summary>The program itself, when it could be a Tauri one.</summary>
        byte[] Program(InstalledApp app);
        /// <summary>What the catalogue says about its newest version of a package.</summary>
        PackageDetails Newest(Package package);
    }

    /// <summary>
    /// Asks an app's own places what the newest version is. Each is found from the app or the catalogue, so there
    /// is no list to keep. No answer is never an error: the catalogue's verdict simply stands.
    /// </summary>
    public sealed class OfferFinder
    {
        readonly IAsk ask;
        readonly Community community;
        readonly string chip;
        public OfferFinder(IAsk ask, Community community, string chip)
        {
            this.ask = ask;
            this.community = community;
            this.chip = chip;
        }

        /// <param name="trouble">Set when the app has a feed of its own and it couldn't be read.</param>
        public Offer Find(CheckResult result, out string trouble)
        {
            trouble = null;
            var app = result.App;
            if (app.Kind != InstallKind.Desktop || result.IsTool) return null;
            string problem = null;
            Offer Try(Func<Offer> find)
            {
                try { return find() is Offer offer && AppVersion.Parse(offer.Details.Version) != null ? offer : null; }
                // Whatever a server sends, or doesn't, must never end a check.
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is InvalidOperationException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException)
                {
                    problem = problem ?? "Its update feed didn't answer";
                    return null;
                }
            }
            var own = Try(() => Electron(app)) ?? Try(() => Tauri(app));
            trouble = own == null ? problem : null;
            return own ?? Try(() => Listed(result)) ?? Try(() => Hub(result));
        }

        Offer Electron(InstalledApp app)
        {
            string config = ask.ElectronConfig(app), address = config == null ? null : ElectronFeed.AddressIn(config);
            if (address == null) return null;
            var details = ElectronFeed.Read(Text(ask.Read(address)), address);
            // For everyone means Windows has to ask first, and a quiet installer can't.
            if (app.ForEveryone) details.Installers.ForEach(i => i.Elevation = "elevationrequired");
            return new Offer { Kind = OfferKind.OwnFeed, Details = details, KnownAddress = address };
        }

        Offer Tauri(InstalledApp app)
        {
            var program = ask.Program(app);
            if (program == null) return null;
            foreach (var template in TauriFeed.AddressesIn(program).Take(3))
            {
                string address = TauriFeed.Fill(template, app.Version, app.Chip ?? chip);
                if (address == null) continue;
                var bytes = ask.Read(address);
                var details = bytes.Length == 0 ? new PackageDetails { Version = app.Version } : TauriFeed.Read(bytes, address, app.Chip ?? chip);
                if (details != null) return new Offer { Kind = OfferKind.UpdatesItself, Details = details, KnownAddress = address };
            }
            return null;
        }

        Offer Listed(CheckResult result)
        {
            if (result.Match.CanRaiseAlert || !(community.ProjectOf(result.App) is string project) || !(NewestTag(project) is string tag)) return null;
            string page = $"https://github.com/{project}/releases";
            return new Offer { Kind = OfferKind.Community, Details = new PackageDetails { Version = GitHub.VersionIn(tag) ?? "", Page = page, NotesPage = page }, KnownAddress = page };
        }

        Offer Hub(CheckResult result)
        {
            // Without the same kind of version on both sides there is nothing to compare.
            if (!result.Match.CanRaiseAlert || !(result.Match.Package is var p && (string.IsNullOrEmpty(p.ListedMax) || p.ListedMax == p.LatestVersion))) return null;
            // "Latest" on GitHub is the main line, never a long-term one.
            if (NameCleaner.Channels(p.Id, p.Name).Count > 0) return null;
            var known = ask.Newest(p);
            string address = known?.Installers.Select(i => i.Address).FirstOrDefault(a => GitHub.TagIn(a) != null), project = address == null ? null : GitHub.ProjectIn(address);
            if (project == null || !(NewestTag(project) is string tag) || !GitHub.IsLater(tag, known)) return null;
            // A package that keeps to one version line, such as Ruby 3.3, is never offered another.
            if (Matcher.LineOf(p.Id) is AppVersion line && line.IsPrefixOf(AppVersion.Parse(known.Version)) && !line.IsPrefixOf(AppVersion.Parse(GitHub.VersionIn(tag)))) return null;
            // GitHub answers this only 60 times an hour, so it is asked only when there is something newer.
            var release = GitHub.Read(ask.Read($"https://api.github.com/repos/{project}/releases/tags/{Uri.EscapeDataString(tag)}"));
            return release.Tag == tag && GitHub.Next(known, release) is PackageDetails details ? new Offer { Kind = OfferKind.GitHub, Details = details, KnownAddress = address } : null;
        }

        /// <summary>GitHub's "latest release" page sends on to the newest one that isn't a pre-release.</summary>
        string NewestTag(string project)
        {
            string address = $"https://github.com/{project}/releases/latest";
            for (int hops = 0; hops < 3 && address != null; hops++)
            {
                address = ask.Forward(address);
                if (address != null && GitHub.TagIn(address) is string tag) return tag;
            }
            return null;
        }

        static string Text(byte[] bytes) => new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
    }
}
