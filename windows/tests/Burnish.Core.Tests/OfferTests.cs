using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>The apps' own places: real feeds, and ones that are damaged, stale or up to no good.</summary>
    [TestClass]
    public class OfferTests
    {
        static string Feed(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "feeds", name), Encoding.UTF8);
        static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
        static readonly string Sha = new string('a', 64);

        // ---- Electron ----

        [DataTestMethod]
        [DataRow("provider: github\nowner: jgraph\nrepo: drawio-desktop", "https://github.com/jgraph/drawio-desktop/releases/latest/download/latest.yml")]
        [DataRow("provider: generic\nurl: https://dl.example.com/app/\nupdaterCacheDirName: app-updater", "https://dl.example.com/app/latest.yml")]
        [DataRow("provider: generic\nurl: https://dl.example.com/app\nchannel: stable", "https://dl.example.com/app/stable.yml")]
        [DataRow("provider: s3\nbucket: my-app\nregion: eu-west-1\npath: /win/", "https://my-app.s3.eu-west-1.amazonaws.com/win/latest.yml")]
        [DataRow("provider: spaces\nname: my-app\nregion: ams3", "https://my-app.ams3.digitaloceanspaces.com/latest.yml")]
        [DataRow("provider: generic\nurl: http://dl.example.com/app", null)]
        [DataRow("provider: generic\nurl: file:///c:/x", null)]
        [DataRow("provider: github\nowner: a/b\nrepo: c", null)]
        [DataRow("provider: s3\nbucket: evil.test/x?", null)]
        [DataRow("provider: generic\nurl: https://dl.example.com\nchannel: ../../x", null)]
        [DataRow("provider: keygen\naccount: x", null)]
        public void The_feed_address_an_app_carries(string config, string address) => Assert.AreEqual(address, ElectronFeed.AddressIn(config));

        [TestMethod]
        public void Real_electron_feeds()
        {
            var drawio = ElectronFeed.Read(Feed("jgraph_drawio-desktop.latest.yml"), "https://github.com/jgraph/drawio-desktop/releases/latest/download/latest.yml");
            Assert.AreEqual("33.0.9", drawio.Version);
            Assert.AreEqual(new DateTime(2026, 12, 24), drawio.Released);
            var file = drawio.Installers.Single();
            Assert.AreEqual("https://github.com/jgraph/drawio-desktop/releases/latest/download/draw.io-33.0.9-windows-installer.exe", file.Address);
            Assert.AreEqual(128, file.Sha512.Length);
            Assert.IsTrue(file.Sha512.StartsWith("5647535bd213d3fb"));

            var affine = ElectronFeed.Read(Feed("toeverything_AFFiNE.latest.yml"), "https://github.com/toeverything/AFFiNE/releases/latest/download/latest.yml");
            Assert.IsTrue(affine.Installers.Count > 0 && affine.Installers.All(i => i.Address.EndsWith(".exe")), "nothing for a Mac or Linux");
            CollectionAssert.AreEqual(new[] { "neutral", "arm64" }, ElectronFeed.Read(Feed("beekeeper-studio_beekeeper-studio.latest.yml"), "https://x.test/latest.yml").Installers.Select(i => i.Chip).ToArray());
            CollectionAssert.AreEqual(new[] { "arm64", "x64" }, ElectronFeed.Read(Feed("marktext_marktext.latest.yml"), "https://x.test/latest.yml").Installers.Select(i => i.Chip).ToArray());
        }

        // ---- Tauri ----

        [TestMethod]
        public void The_addresses_in_a_tauri_program()
        {
            byte[] Program(string text) => Bytes("MZ\0\0" + text + "\0rest");
            CollectionAssert.AreEqual(new[] { "https://github.com/a/b/releases/latest/download/latest.json" },
                TauriFeed.AddressesIn(Program("tauri\0xhttps://github.com/a/b/releases/latest/download/latest.jsonhttps://docs.example.com/helpmore words")));
            CollectionAssert.AreEqual(new[] { "https://up.example.com/check/{{target}}/{{arch}}/{{current_version}}" },
                TauriFeed.AddressesIn(Program("https://tauri.app/helphttps://up.example.com/check/{{target}}/{{arch}}/{{current_version}}\"],\"pubkey\"")));
            Assert.AreEqual(0, TauriFeed.AddressesIn(Program("https://github.com/a/b/latest.json")).Count, "not made with Tauri");
            Assert.AreEqual(0, TauriFeed.AddressesIn(Program("tauri http://a.test/latest.json https://a.test/other")).Count);
            Assert.AreEqual("https://u.test/windows/x86_64/1.0", TauriFeed.Fill("https://u.test/{{target}}/{{arch}}/{{current_version}}", "1.0", "x64"));
            Assert.IsNull(TauriFeed.Fill("https://u.test/{{secret}}", "1.0", "x64"));
        }

        [TestMethod]
        public void Real_tauri_feed()
        {
            var yaak = TauriFeed.Read(Bytes(Feed("mountain-loop_yaak.latest.json")), "https://u.test/latest.json", "x64");
            Assert.AreEqual("2026.9.1", yaak.Version);
            Assert.AreEqual(0, yaak.Notes.Count, "a hidden comment is no news");
            Assert.IsNull(TauriFeed.Read(Bytes("{\"version\":\"2.0\",\"platforms\":{\"darwin-aarch64\":{}}}"), "https://u.test/latest.json", "x64"), "only for the Mac");
        }

        [TestMethod]
        public void Notes_are_plain_words() => CollectionAssert.AreEqual(new[] { "Fixed a hole (feedback)", "Faster [beta]" },
            ElectronFeed.Read("version: 1.0\nreleaseNotes: |-\n  <ul><li>Fixed a **hole** ([feedback](https://a.test/x))</li><li>Faster [beta]</li></ul>", "https://a.test/latest.yml").Notes);

        // ---- GitHub ----

        static PackageDetails Known(string version = "1.2.0", string address = "https://github.com/kite/paper/releases/download/v1.2.0/Paper-1.2.0-x64.exe") => new PackageDetails
        {
            Id = "Kite.Paper", Version = version, Installers = { new Installer { Type = "nullsoft", Chip = "x64", Address = address, Sha256 = Sha, Quiet = "/quiet", Codes = { "{A}", "Paper" } } },
        };

        static GitHub.Release Release(string tag, string file, string digest = null, string address = null) => new GitHub.Release
        {
            Tag = tag, Body = "- One\n- Two", Page = "https://github.com/kite/paper/releases/tag/" + tag,
            Assets = new List<GitHub.Asset> { new GitHub.Asset { Name = file, Address = address ?? $"https://github.com/kite/paper/releases/download/{tag}/{file}", Digest = digest ?? "sha256:" + new string('b', 64) } },
        };

        [TestMethod]
        public void The_same_file_of_a_later_release()
        {
            var next = GitHub.Next(Known(), Release("v1.3.0", "Paper-1.3.0-x64.exe"));
            Assert.AreEqual("1.3.0", next.Version);
            Assert.AreEqual(new string('b', 64), next.Installers[0].Sha256);
            Assert.AreEqual("/quiet", next.Installers[0].Quiet);
            CollectionAssert.AreEqual(new[] { "Paper" }, next.Installers[0].Codes);
            CollectionAssert.AreEqual(new[] { "One", "Two" }, next.Notes);
            Assert.IsNotNull(GitHub.Next(Known("26.07", "https://github.com/ip7z/7zip/releases/download/26.07/7z2607-x64.exe"), Release("26.08", "7z2608-x64.exe", null, "https://github.com/ip7z/7zip/releases/download/26.08/7z2608-x64.exe")));
        }

        [TestMethod]
        public void What_a_release_must_not_be()
        {
            Assert.IsNull(GitHub.Next(Known(), Release("v1.2.0", "Paper-1.2.0-x64.exe")), "the same one");
            Assert.IsNull(GitHub.Next(Known(), Release("v1.1.0", "Paper-1.1.0-x64.exe")), "an older one");
            Assert.IsNull(GitHub.Next(Known(), Release("cli-v3.0", "Paper-3.0-x64.exe")), "another product");
            Assert.IsNull(GitHub.Next(Known(), Release("v1.3.0-beta.1", "Paper-1.3.0-beta.1-x64.exe")), "an early one");
            Assert.IsNull(GitHub.Next(Known(), Release("v1.3.0", "Paper-1.3.0-mac.dmg")), "nothing for Windows");
            Assert.IsNull(GitHub.Next(Known(), Release("v1.3.0", "Paper-1.3.0-x64.exe", "")), "no checksum");
            Assert.IsNull(GitHub.Next(Known(), Release("v1.3.0", "Paper-1.3.0-x64.exe", null, "https://github.com/evil/paper/releases/download/v1.3.0/Paper-1.3.0-x64.exe")), "another project");
            Assert.IsNull(GitHub.Next(Known(), Release("nightly", "Paper-x64.exe")), "no version");
            Assert.IsNull(GitHub.Next(Known("1.2.0.45"), Release("v1.3.0", "Paper-1.3.0-x64.exe")), "the catalogue counts differently");
            var early = Release("v1.3.0", "Paper-1.3.0-x64.exe"); early.IsEarly = true;
            Assert.IsNull(GitHub.Next(Known(), early));
        }

        [TestMethod]
        public void Tags()
        {
            Assert.AreEqual("v2.0", GitHub.TagIn("https://github.com/a/b/releases/tag/v2.0"));
            Assert.AreEqual("app/v2.0", GitHub.TagIn("https://github.com/a/b/releases/download/app%2Fv2.0/x.exe"));
            Assert.IsNull(GitHub.TagIn("https://github.com.evil.test/a/b/releases/tag/v2.0"));
            Assert.IsNull(GitHub.TagIn("https://github.com/a/b/releases"));
        }

        // ---- The community file ----

        [TestMethod]
        public void Community_fixes_settle_what_is_unsure_and_nothing_else()
        {
            var app = new InstalledApp { Name = "Seven Zip 26.06", Publisher = "Somebody" };
            var fixes = Community.Read(Bytes("{\"schema\":1,\"matches\":[{\"name\":\"Seven Zip\",\"publisher\":\"Somebody\",\"package\":\"7zip.7zip\"},{\"name\":\"Seven Zip\",\"package\":\"X.Y\"}],\"feeds\":[{\"name\":\"Seven Zip\",\"publisher\":\"Somebody\",\"github\":\"ip7z/7zip\"},{\"name\":\"Bad\",\"publisher\":\"Bad\",\"github\":\"../x/y\"}]}"));
            var unsure = new Match { Package = new Package { Id = "Other" }, Confidence = Confidence.Low, Candidates = new[] { new Package { Id = "Other" } } };
            var settled = fixes.Fix(app, unsure, SampleCatalogue.Shared);
            Assert.AreEqual("7zip.7zip", settled.Package.Id);
            var sure = new Match { Package = new Package { Id = "Sure" }, Confidence = Confidence.Medium };
            Assert.AreSame(sure, fixes.Fix(app, sure, SampleCatalogue.Shared));
            Assert.AreEqual("ip7z/7zip", fixes.ProjectOf(app));
            Assert.IsNull(fixes.ProjectOf(new InstalledApp { Name = "Bad", Publisher = "Bad" }));
            Assert.IsNull(fixes.ProjectOf(new InstalledApp { Name = "Seven Zip", Publisher = "Somebody Else" }));

            // The person's own answer beats everybody's.
            var choices = new Choices();
            choices.Confirm(app, unsure.Candidates[0]);
            Assert.AreEqual("Other", choices.Answer(app, settled).Package.Id);
            choices.LeaveAlone(app);
            Assert.IsNull(choices.Answer(app, settled).Package);
        }

        [DataTestMethod]
        [DataRow("{\"schema\":2}")]
        [DataRow("[]")]
        [DataRow("not json")]
        [DataRow("{\"schema\":1,\"matches\":[{\"name\":")]
        public void A_community_file_it_cannot_read(string json) => Assert.ThrowsException<InvalidDataException>(() => Community.Read(Bytes(json)));

        [TestMethod]
        public void The_community_file_in_this_project_can_be_read() => Community.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "community-overrides.json")));

        // ---- Finding ----

        sealed class Web : IAsk
        {
            public string Config;
            public byte[] App;
            public PackageDetails Known;
            public readonly Dictionary<string, string> Pages = new Dictionary<string, string>(), Forwards = new Dictionary<string, string>();
            public readonly List<string> Asked = new List<string>();
            public byte[] Read(string address) { Asked.Add(address); return Pages.TryGetValue(address, out var page) ? Bytes(page) : throw new IOException("404"); }
            public string Forward(string address) { Asked.Add(address); return Forwards.TryGetValue(address, out var to) ? to : null; }
            public string ElectronConfig(InstalledApp app) => Config;
            public byte[] Program(InstalledApp app) => App;
            public PackageDetails Newest(Package package) => Known;
        }

        static InstalledApp Kite(string version = "1.0.0", string file = null) => new InstalledApp { Name = "Paper", Publisher = "Kite", ListedVersion = version, FileVersion = file, Chip = "x64" };
        static Match Sure(string latest) => new Match { Package = new Package { Id = "Kite.Paper", Name = "Paper", LatestVersion = latest }, Confidence = Confidence.High };
        static CheckResult Check(Web web, InstalledApp app, Match match, Community community = null) =>
            Decider.Decide(app, match, new OfferFinder(web, community ?? Community.None, "x64").Find(Decider.Decide(app, match), out _));

        static Web Electron(string feed)
        {
            var web = new Web { Config = "provider: generic\nurl: https://up.test" };
            web.Pages["https://up.test/latest.yml"] = feed;
            return web;
        }

        static string Yml(string version) => $"version: {version}\nfiles:\n  - url: Paper-{version}.exe\n    sha512: {Convert.ToBase64String(new byte[64])}";

        [TestMethod]
        public void An_app_the_catalogue_does_not_have_is_checked_by_its_own_feed()
        {
            var found = Check(Electron(Yml("1.1.0")), Kite(), Match.None);
            Assert.AreEqual(Status.UpdateAvailable, found.Status);
            Assert.AreEqual("1.1.0", found.NewVersion);
            Assert.AreEqual(Status.UpToDate, Check(Electron(Yml("1.0.0")), Kite(), Match.None).Status);
        }

        [TestMethod]
        public void The_newer_of_feed_and_catalogue_counts()
        {
            Assert.IsTrue(Check(Electron(Yml("1.2.0")), Kite(), Sure("1.1.0")).UsesOffer);
            var stale = Check(Electron(Yml("0.9.0")), Kite(), Sure("1.1.0"));
            Assert.AreEqual("1.1.0", stale.NewVersion);
            Assert.IsFalse(stale.UsesOffer);
            Assert.IsFalse(Check(Electron(Yml("1.1.0")), Kite(), Sure("1.1.0")).UsesOffer, "the catalogue's own chain of checksums is the better one");
        }

        [DataTestMethod]
        [DataRow("1.1.0-beta.1")]
        [DataRow("0.9.0")]
        [DataRow("20261231")]
        [DataRow("latest")]
        public void Versions_that_are_no_update(string version) => Assert.AreNotEqual(Status.UpdateAvailable, Check(Electron(Yml(version)), Kite(), Match.None).Status);

        [TestMethod]
        public void Both_versions_on_the_PC_have_to_be_older() => Assert.AreEqual(Status.UpToDate, Check(Electron(Yml("1.1.0")), Kite("1.0.0", "1.1.0"), Match.None).Status);

        [TestMethod]
        public void A_feed_that_fails_leaves_the_catalogues_verdict()
        {
            foreach (var bad in new[] { "", "<html>", "version: [", "files:\n- url: x" })
            {
                Assert.AreEqual("1.1.0", Check(Electron(bad), Kite(), Sure("1.1.0")).NewVersion);
                Assert.AreEqual(Status.CantCheck, Check(Electron(bad), Kite(), Match.None).Status);
            }
            var web = new Web { Config = "provider: generic\nurl: https://up.test" };
            Assert.IsNull(new OfferFinder(web, Community.None, "x64").Find(Decider.Decide(Kite(), Match.None), out string trouble));
            Assert.AreEqual("Its update feed didn't answer", trouble);
        }

        static Web OnGitHub(string tag)
        {
            var web = new Web { Known = Known() };
            web.Forwards["https://github.com/kite/paper/releases/latest"] = "https://github.com/kite/paper/releases/tag/" + tag;
            web.Pages["https://api.github.com/repos/kite/paper/releases/tags/" + tag] = "{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"Paper-" + tag.TrimStart('v') + "-x64.exe\",\"browser_download_url\":\"https://github.com/kite/paper/releases/download/" + tag + "/Paper-" + tag.TrimStart('v') + "-x64.exe\",\"digest\":\"sha256:" + Sha + "\"}]}";
            return web;
        }

        [TestMethod]
        public void GitHub_is_asked_for_files_only_when_it_has_something_newer()
        {
            var web = OnGitHub("v1.3.0");
            var found = Check(web, Kite("1.2.0"), Sure("1.2.0"));
            Assert.AreEqual("1.3.0", found.NewVersion);
            Assert.AreEqual(OfferKind.GitHub, found.Offer.Kind);
            web = OnGitHub("v1.2.0");
            Assert.AreEqual(Status.UpToDate, Check(web, Kite("1.2.0"), Sure("1.2.0")).Status);
            Assert.AreEqual(1, web.Asked.Count);
        }

        [TestMethod]
        public void GitHub_never_moves_a_package_off_its_version_line()
        {
            // Ruby 3.3 and 4.1 are released side by side in one project, and "latest" there is 4.1.
            Match Of(string id) => new Match { Package = new Package { Id = id, Name = "Paper", LatestVersion = "1.2.0" }, Confidence = Confidence.High };
            Assert.AreEqual(Status.UpToDate, Check(OnGitHub("v1.3.0"), Kite("1.2.0"), Of("Kite.Paper.1.2")).Status);
            Assert.AreEqual("1.2.1", Check(OnGitHub("v1.2.1"), Kite("1.2.0"), Of("Kite.Paper.1.2")).NewVersion);
            Assert.AreEqual("1.3.0", Check(OnGitHub("v1.3.0"), Kite("1.2.0"), Of("Kite.Paper.365")).NewVersion, "365 is only a name");
            Assert.AreEqual(Status.UpToDate, Check(OnGitHub("v1.3.0"), Kite("1.2.0"), Of("Kite.Paper.LTS")).Status);
        }

        [TestMethod]
        public void An_unsure_match_never_leads_to_GitHub()
        {
            var web = OnGitHub("v1.3.0");
            Assert.AreEqual(Status.NeedsConfirmation, Check(web, Kite("1.2.0"), new Match { Package = new Package { Id = "Kite.Paper", LatestVersion = "1.2.0" }, Confidence = Confidence.Low }).Status);
            Assert.AreEqual(0, web.Asked.Count);
        }

        [TestMethod]
        public void A_community_feed_tells_and_never_installs()
        {
            var list = Community.Read(Bytes("{\"schema\":1,\"feeds\":[{\"name\":\"Paper\",\"publisher\":\"Kite\",\"github\":\"kite/paper\"}]}"));
            var found = Check(OnGitHub("v1.3.0"), Kite(), Match.None, list);
            Assert.AreEqual(Status.UpdateAvailable, found.Status);
            Assert.IsFalse(found.Offer.CanInstall);
        }

        [TestMethod]
        public void A_tauri_app_updates_itself()
        {
            var web = new Web { App = Bytes("tauri https://up.test/{{target}}/{{current_version}}") };
            web.Pages["https://up.test/windows/1.0.0"] = "{\"version\":\"v1.1.0\",\"notes\":\"New\"}";
            var found = Check(web, Kite(), Match.None);
            Assert.AreEqual("1.1.0", found.NewVersion);
            Assert.AreEqual(OfferKind.UpdatesItself, found.Offer.Kind);
            web.Pages["https://up.test/windows/1.0.0"] = ""; // the server's "nothing new"
            Assert.AreEqual(Status.UpToDate, Check(web, Kite(), Match.None).Status);
        }
    }
}
