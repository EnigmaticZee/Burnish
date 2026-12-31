using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>Every install promise gets a bad file here, and nothing may have been started.</summary>
    [TestClass]
    public class UpdaterTests
    {
        const string Site = "https://dl.example.com/";

        /// <summary>A pretend PC and catalogue on which one update goes well, until a test spoils something.</summary>
        sealed class Pretend : IPc, IWatcher
        {
            // The app and its update
            public InstalledApp App = new InstalledApp { Name = "Paper Kite", Publisher = "Kite Ltd", ListedVersion = "1.0", ProductCode = "PaperKite", ProgramPath = @"C:\Kite\kite.exe", ForEveryone = true, Chip = "x64" };
            public Confidence Confidence = Confidence.High;
            public string NewAddress = Site + "2.0/kite.exe", OldAddress = Site + "1.0/kite.exe", FinalAddress, Extra = "", IdInDetails = "Kite.PaperKite", Type = "nullsoft";
            public byte[] Published = Encoding.ASCII.GetBytes("the real installer"), Sent;
            public string Checksum;
            public long? Size;
            public bool SpoilDetails, SpoilList, OldIsListed = true;
            // What Windows says
            public SignatureFacts FromPackage, Here = Signed("Kite Ltd"), Arrived = Signed("Kite Ltd");
            public string Virus;
            public int OpenFor; // how many times the app refuses to close
            public int? Code = 0;
            public bool Installs = true, WorksAfterWait, Answer;
            // What happened
            public readonly List<Command> Started = new List<Command>();
            public readonly List<string> Asked = new List<string>();
            public bool Reopened, WasLocked;
            public string Folder;
            bool open, waited, installed;

            public static SignatureFacts Signed(string company) => new SignatureFacts { State = Core.Signed.Yes, Company = company };
            public static SignatureFacts Not => new SignatureFacts { State = Core.Signed.No };
            public static SignatureFacts Broken => new SignatureFacts { State = Core.Signed.Broken };

            static string Sha(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

            byte[] DetailsFor(string version, string address, string checksum) => Encoding.UTF8.GetBytes(
                $"PackageIdentifier: {IdInDetails}\nPackageVersion: '{version}'\nPackageUrl: https://example.com/kite\nInstallers:\n- Architecture: x64\n  InstallerType: {Type}\n"
                + $"  InstallerUrl: {address}\n" + (checksum.Length > 0 ? $"  InstallerSha256: {checksum.ToUpperInvariant()}\n" : "") + Extra);
            byte[] New => DetailsFor("2.0", NewAddress, Checksum ?? Sha(Published));
            byte[] Old => DetailsFor("1.0", OldAddress, Sha(new byte[] { 1 }));
            byte[] VersionList => Encoding.UTF8.GetBytes("sV: 1.0\nvD:\n- v: '2.0'\n  rP: manifests/new\n  s256H: " + Sha(New) + "\n" + (OldIsListed ? "- v: '1.0'\n  rP: manifests/old\n  s256H: " + Sha(Old) + "\n" : ""));

            public bool Unasked, OpensLate;
            public Outcome Run(bool quietly = true)
            {
                open = OpenFor > 0;
                var match = new Match { Package = new Package { Id = "Kite.PaperKite", Name = "Paper Kite", LatestVersion = "2.0", Hash = Sha(VersionList) }, Confidence = Confidence, Reason = "Test" };
                var updater = new Updater(this) { KeepInstallers = KeepThem };
                var result = Offered == null ? Decider.Decide(App, match) : Decider.Decide(App, InCatalogue ? Older(match) : Match.None, Offered);
                return Unasked ? updater.RunUnasked(result, this) : updater.Run(result, quietly, this);
            }

            public Offer Offered;
            public bool KeepThem;
            public bool InCatalogue;
            static Match Older(Match match) { match.Package.LatestVersion = "1.0"; return match; }

            /// <summary>The same good update, but told by somebody other than the catalogue.</summary>
            public Pretend By(OfferKind kind, string sha512 = null, string sha256 = "", string known = Site + "latest.yml")
            {
                InCatalogue = kind == OfferKind.GitHub;
                using (var sha = SHA512.Create()) sha512 = sha512 ?? BitConverter.ToString(sha.ComputeHash(Published)).Replace("-", "").ToLowerInvariant();
                var installer = new Installer { Type = "nullsoft", Chip = "x64", Address = NewAddress, Sha256 = sha256, Sha512 = sha512 };
                Offered = new Offer { Kind = kind, KnownAddress = known, Details = new PackageDetails { Version = "2.0", Page = "https://example.com/kite", Installers = { installer } } };
                return this;
            }
            public string PublishedSha256 => Sha(Published);

            public PcFacts Facts { get; } = new PcFacts();
            public byte[] Read(string address, int most)
            {
                var bytes = address.EndsWith("/new") ? New : address.EndsWith("/old") ? Old : VersionList;
                if (address.EndsWith("/new") ? SpoilDetails : address.EndsWith("mszyml") && SpoilList) bytes[bytes.Length - 1] ^= 1;
                return bytes;
            }
            public byte[] Unpack(byte[] versionList) => versionList;
            public byte[] SavedBytes;
            public byte[] Saved(string sha256) => SavedBytes;
            public void Save(string sha256, byte[] bytes) { }
            public Arriving Download(string address)
            {
                if (OpensLate) { open = true; OpenFor = 1; }
                var bytes = Sent ?? Published;
                return new Arriving { Content = new MemoryStream(bytes), Size = Size ?? bytes.Length, Address = FinalAddress ?? address };
            }
            public readonly List<string> KeptFiles = new List<string>();
            public Stream Kept(string checksum) => null;
            public string Keep(Stream installer, string checksum, string ending) { KeptFiles.Add(checksum + ending); return "kept"; }
            public string NewFolder()
            {
                Folder = Path.Combine(Path.GetTempPath(), "burnish-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Folder);
                return Folder;
            }
            public void Remove(string folder) => Directory.Delete(folder, true);
            public string Noted;
            public string SignerNoted(CheckResult result) => Noted;
            public SignatureFacts SignatureOf(string file) => file == App.ProgramPath ? Here : file == App.PackagePath ? FromPackage : Arrived;
            public string VirusIn(string file, string address) => Virus;
            public bool IsOpen(InstalledApp app) => open;
            public bool Close(InstalledApp app) { if (OpenFor-- <= 1) open = false; return !open; }
            public void OpenAgain(InstalledApp app) => Reopened = true;
            public int? Run(Command command, string file)
            {
                Started.Add(command);
                try { using (File.OpenWrite(file)) { } }
                catch (IOException) { WasLocked = true; }
                installed = Installs && Code != null;
                return Code;
            }
            public bool TakesAway, MovedOn;
            public readonly List<InstalledApp> Others = new List<InstalledApp>();
            public List<InstalledApp> Apps() => Others.Concat(TakesAway && Started.Count > 0 ? new InstalledApp[0] : new[]
            {
                new InstalledApp { Name = App.Name, Publisher = App.Publisher, ProductCode = App.ProductCode, ForEveryone = App.ForEveryone, ListedVersion = installed && (!WorksAfterWait || waited) ? "2.0" : MovedOn ? "2.1" : "1.0" },
            }).ToList();
            public string Note;
            public void Unfinished(string note) => Note = note;
            public void Wait(TimeSpan time) => waited = true;

            public void Found(string source, string company) { }
            public void Downloading(long done, long size) { }
            public void Checking() { }
            public void Installing() { }
            public bool Ask(string question, string yes) { Asked.Add(question); return Answer; }
        }

        static void Refused(Pretend pc, string why, Ending ending = Ending.Refused)
        {
            var outcome = pc.Run();
            Assert.AreEqual(ending, outcome.Ending, outcome.Why);
            StringAssert.Contains(outcome.Why, why);
            Assert.AreEqual(0, pc.Started.Count, "nothing may be started");
            Assert.IsFalse(pc.Folder != null && Directory.Exists(pc.Folder), "the download is thrown away");
        }

        static Pretend Went(Pretend pc)
        {
            var outcome = pc.Run();
            Assert.AreEqual(Ending.Updated, outcome.Ending, outcome.Why);
            Assert.AreEqual(1, pc.Started.Count);
            Assert.IsFalse(Directory.Exists(pc.Folder), "the installer is thrown away afterwards");
            return pc;
        }

        [TestMethod]
        public void A_good_update_goes_in_without_a_question()
        {
            var pc = Went(new Pretend());
            Assert.AreEqual(0, pc.Asked.Count);
            Assert.AreEqual("/S", pc.Started[0].Arguments);
            Assert.IsFalse(pc.Reopened, "it wasn't open before");
        }

        // ---- For going back ----
        [TestMethod]
        public void An_update_notes_what_it_replaced_and_how_to_get_it_back()
        {
            var pc = new Pretend { KeepThem = true };
            var outcome = pc.Run();
            Assert.AreEqual("1.0", outcome.Before.Version);
            Assert.AreEqual("Kite Ltd", outcome.Before.Company);
            Assert.AreEqual(pc.OldAddress, outcome.Before.Again.Address);
            Assert.AreEqual("2.0", outcome.Now.Version);
            CollectionAssert.AreEqual(new[] { outcome.Now.Used.Checksum + ".exe" }, pc.KeptFiles);
            pc = new Pretend();
            pc.OldAddress = pc.NewAddress;
            Assert.IsNull(pc.Run().Before.Again, "that address has the new version now");
            Assert.AreEqual(0, pc.KeptFiles.Count, "the person switched it off");
            Assert.IsNull(new Pretend { OldIsListed = false }.Run().Before.Again);
            Assert.IsNull(new Pretend { Installs = false }.Run().Now);
        }

        // ---- 1. A trusted source over HTTPS ----
        [TestMethod] public void Not_a_secure_address() => Refused(new Pretend { NewAddress = "http://dl.example.com/kite.exe" }, "secure address");
        [TestMethod] public void Sent_on_to_an_address_that_is_not_secure() => Refused(new Pretend { FinalAddress = "http://dl.example.com/kite.exe" }, "isn't secure");
        [TestMethod] public void Changed_details() => Refused(new Pretend { SpoilDetails = true }, "changed on the way");
        [TestMethod] public void A_changed_version_list() => Refused(new Pretend { SpoilList = true }, "changed on the way");
        [TestMethod] public void Details_of_another_app() => Refused(new Pretend { IdInDetails = "Other.App" }, "another app");
        [TestMethod] public void An_app_Burnish_is_not_sure_about() => Refused(new Pretend { Confidence = Confidence.Low }, "isn't sure enough");

        // ---- 3. The published checksum ----
        [TestMethod] public void Another_file_than_the_published_one() => Refused(new Pretend { Sent = Encoding.ASCII.GetBytes("the evil installer") }, "isn't the file its maker published");
        [TestMethod] public void No_checksum() => Refused(new Pretend { Checksum = "" }, "no checksum");
        [TestMethod] public void A_checksum_that_is_not_one() => Refused(new Pretend { Checksum = "1234" }, "no checksum");
        [TestMethod] public void Half_a_download() => Refused(new Pretend { Size = 1000 }, "stopped half way");
        [TestMethod] public void A_download_without_an_end() => Refused(new Pretend { Size = long.MaxValue }, "far larger");

        // ---- 4. The same maker, chip and Windows ----
        [TestMethod] public void A_broken_signature() => Refused(new Pretend { Arrived = Pretend.Broken }, "signature isn't valid");
        [TestMethod] public void A_broken_signature_on_an_unsigned_app() => Refused(new Pretend { Here = Pretend.Not, Arrived = Pretend.Broken }, "signature isn't valid");
        [TestMethod] public void Signed_by_somebody_else() => Refused(new Pretend { Arrived = Pretend.Signed("Evil Ltd") }, "signed by Kite Ltd, and this one by Evil Ltd");
        [TestMethod] public void Signed_by_nobody_with_a_name() => Refused(new Pretend { Arrived = Pretend.Signed(null) }, "somebody unnamed");
        [TestMethod] public void The_signature_was_lost() => Refused(new Pretend { Arrived = Pretend.Not }, "isn't signed at all");
        [TestMethod] public void Another_kind_of_installer() => Refused(new Pretend { Type = "wix" }, "different kind of installer");
        [TestMethod] public void Only_for_one_person() => Refused(new Pretend { Extra = "  Scope: user\n" }, "only installs for one person");
        [TestMethod] public void A_newer_Windows() => Refused(new Pretend { Extra = "  MinimumOSVersion: 10.0.99999.0\n" }, "newer Windows");
        [TestMethod] public void The_old_one_has_to_go_first() => Refused(new Pretend { Extra = "  UpgradeBehavior: uninstallPrevious\n" }, "has to be removed");

        [TestMethod]
        public void Another_chip()
        {
            var pc = new Pretend();
            pc.Facts.Chip = "x86";
            Refused(pc, "chip");
        }

        // ---- Unsigned apps ----
        [TestMethod]
        public void An_unsigned_app_from_the_same_source_goes_in() => Assert.AreEqual(0, Went(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not }).Asked.Count);

        [TestMethod]
        public void An_unsigned_app_that_moved_needs_a_yes()
        {
            Refused(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not, OldAddress = "https://elsewhere.example.net/kite.exe" }, "left it out", Ending.LeftOut);
            Assert.AreEqual(1, Went(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not, OldAddress = "https://elsewhere.example.net/kite.exe", Answer = true }).Asked.Count);
        }

        [TestMethod] public void An_unsigned_app_with_no_earlier_version_needs_a_yes() => Refused(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not, OldIsListed = false }, "left it out", Ending.LeftOut);
        [TestMethod] public void An_unsigned_app_known_by_name_needs_a_yes() => Refused(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not, Confidence = Confidence.Medium }, "left it out", Ending.LeftOut);
        [TestMethod] public void A_copy_whose_signature_is_unknown_needs_a_yes() => Refused(new Pretend { Here = Pretend.Broken, Arrived = Pretend.Not }, "left it out", Ending.LeftOut);

        [TestMethod]
        public void A_copy_without_a_known_program_needs_a_yes()
        {
            var pc = new Pretend { Arrived = Pretend.Not };
            pc.App.ProgramPath = null;
            Refused(pc, "left it out", Ending.LeftOut);
        }

        /// <summary>Windows says where the app is, but not which program it is, so there is no signature to read.</summary>
        static Pretend Unknown(string arrived)
        {
            var pc = new Pretend { Arrived = Pretend.Signed(arrived) };
            pc.App.ProgramPath = null;
            pc.App.Folder = @"C:\Kite";
            return pc;
        }

        [TestMethod]
        public void A_signed_update_of_a_copy_without_a_known_program_names_its_signer_and_needs_a_yes()
        {
            // The match is certain and the address is the same place as before: only the signer is in doubt.
            var pc = Unknown("Evil Ltd");
            Refused(pc, "left it out", Ending.LeftOut);
            StringAssert.Contains(pc.Asked.Single(), "can't tell who signed your copy. This one is signed by Evil Ltd.");
            pc = Unknown(null);
            Refused(pc, "left it out", Ending.LeftOut);
            StringAssert.Contains(pc.Asked.Single(), "signed by somebody unnamed");
            pc = Unknown("Kite Ltd");
            pc.Answer = true;
            Assert.AreEqual(1, Went(pc).Asked.Count);
        }

        [TestMethod]
        public void Unasked_leaves_a_copy_without_a_known_program_for_an_answer()
        {
            foreach (string company in new[] { "Evil Ltd", "Kite Ltd" })
            {
                var pc = Unknown(company);
                pc.Unasked = pc.Answer = true;
                Refused(pc, "needs an answer first. Burnish can't tell who signed your copy", Ending.LeftOut);
                Assert.AreEqual(0, pc.Asked.Count);
                Assert.IsNull(pc.Folder, "nothing was downloaded");
            }
        }

        [TestMethod]
        public void The_signer_noted_at_an_earlier_update_spares_the_question()
        {
            foreach (bool unasked in new[] { false, true })
            {
                var pc = Unknown("Kite Ltd");
                pc.Noted = "Kite Ltd";
                pc.Unasked = unasked;
                Assert.AreEqual(0, Went(pc).Asked.Count);
                pc = Unknown("Evil Ltd");
                pc.Noted = "Kite Ltd";
                pc.Unasked = unasked;
                pc.Answer = true;
                Refused(pc, "signed by Kite Ltd, and this one by Evil Ltd");
                pc = Unknown("Kite Ltd");
                pc.Noted = "Kite Ltd";
                pc.Unasked = unasked;
                pc.Arrived = Pretend.Not;
                Refused(pc, "isn't signed at all");
            }
        }

        [TestMethod]
        public void A_note_never_stands_in_for_a_signature_that_is_there()
        {
            var broken = new Pretend { Here = Pretend.Broken, Noted = "Kite Ltd" };
            Refused(broken, "left it out", Ending.LeftOut);
            StringAssert.Contains(broken.Asked.Single(), "This one is signed by Kite Ltd.");
            Refused(new Pretend { Noted = "Evil Ltd", Arrived = Pretend.Signed("Evil Ltd") }, "signed by Kite Ltd, and this one by Evil Ltd");
        }

        static Pretend WithoutProgram(SignatureFacts kept, SignatureFacts arrived)
        {
            var pc = new Pretend { FromPackage = kept, Arrived = arrived, OldIsListed = false };
            pc.App.ProgramPath = null;
            pc.App.PackagePath = @"C:\Windows\Installer\1a2b.msi";
            return pc;
        }

        [TestMethod]
        public void The_installer_Windows_kept_says_who_made_the_copy_here()
        {
            Assert.AreEqual(0, Went(WithoutProgram(Pretend.Signed("Kite Ltd"), Pretend.Signed("Kite Ltd"))).Asked.Count);
            Refused(WithoutProgram(Pretend.Signed("Kite Ltd"), Pretend.Signed("Evil Ltd")), "this one by Evil Ltd");
            Refused(WithoutProgram(Pretend.Signed("Kite Ltd"), Pretend.Not), "isn't signed at all");
            Refused(WithoutProgram(Pretend.Not, Pretend.Not), "left it out", Ending.LeftOut);
            Refused(WithoutProgram(Pretend.Broken, Pretend.Not), "left it out", Ending.LeftOut);
        }

        [TestMethod] public void A_yes_never_overrules_a_check() => Refused(new Pretend { Here = Pretend.Not, Arrived = Pretend.Not, Confidence = Confidence.Medium, Answer = true, Sent = new byte[] { 1, 2 } }, "isn't the file");
        [TestMethod] public void A_virus() => Refused(new Pretend { Virus = "Windows found something harmful in it" }, "harmful");

        // ---- Versions the catalogue doesn't have yet ----
        [TestMethod] public void The_apps_own_feed_goes_in() => Assert.AreEqual(0, Went(new Pretend().By(OfferKind.OwnFeed)).Asked.Count);

        [TestMethod]
        public void A_release_on_GitHub_goes_in()
        {
            var pc = new Pretend();
            Assert.AreEqual(0, Went(pc.By(OfferKind.GitHub, "", pc.PublishedSha256)).Asked.Count);
        }

        [TestMethod] public void A_feeds_file_that_was_changed() => Refused(new Pretend { Sent = new byte[] { 6, 6, 6 } }.By(OfferKind.OwnFeed), "isn't the file its maker published");
        [TestMethod] public void A_feed_without_a_checksum() => Refused(new Pretend().By(OfferKind.OwnFeed, ""), "no checksum");
        [TestMethod] public void GitHub_needs_its_own_kind_of_checksum() => Refused(new Pretend().By(OfferKind.GitHub), "no checksum");
        [TestMethod] public void A_feed_with_a_file_by_somebody_else() => Refused(new Pretend { Arrived = Pretend.Signed("Evil Ltd") }.By(OfferKind.OwnFeed), "this one by Evil Ltd");
        [TestMethod] public void A_feed_that_lost_the_signature() => Refused(new Pretend { Arrived = Pretend.Not }.By(OfferKind.OwnFeed), "isn't signed at all");
        [TestMethod] public void A_feed_that_points_to_an_open_address() => Refused(new Pretend { NewAddress = "http://dl.example.com/kite.exe" }.By(OfferKind.OwnFeed), "secure address");
        [TestMethod] public void An_app_that_updates_itself_is_left_to_it() => Refused(new Pretend().By(OfferKind.UpdatesItself), "updates itself");
        [TestMethod] public void The_community_list_never_installs() => Refused(new Pretend().By(OfferKind.Community), "never installs from there");

        [TestMethod]
        public void An_unsigned_app_newer_than_the_catalogue_always_needs_a_yes()
        {
            var pc = new Pretend { Here = Pretend.Not, Arrived = Pretend.Not }.By(OfferKind.OwnFeed);
            Refused(pc, "left it out", Ending.LeftOut);
            StringAssert.Contains(pc.Asked[0], "doesn't list this version yet");
            var moved = new Pretend { Here = Pretend.Not, Arrived = Pretend.Not }.By(OfferKind.OwnFeed, known: "https://elsewhere.test/latest.yml");
            Refused(moved, "left it out", Ending.LeftOut);
            StringAssert.Contains(moved.Asked[0], "can't confirm");
        }

        [TestMethod] public void Saved_details_that_were_changed_are_not_used() => Went(new Pretend { SavedBytes = Encoding.ASCII.GetBytes("evil") });

        // ---- 5. The person chooses who runs it ----
        [TestMethod]
        public void Show_me_each_installer_opens_it_without_options()
        {
            var pc = new Pretend();
            Assert.AreEqual(Ending.Updated, pc.Run(false).Ending);
            Assert.IsTrue(pc.Started[0].IsShown);
            Assert.AreEqual("", pc.Started[0].Arguments);
        }

        [TestMethod]
        public void The_file_cannot_be_changed_between_the_checks_and_the_end()
        {
            if (Path.DirectorySeparatorChar == '\\') Assert.IsTrue(Went(new Pretend()).WasLocked);
        }

        // ---- 6. Never force an app to close ----
        [TestMethod]
        public void An_app_that_stays_open_is_left_alone()
        {
            var pc = new Pretend { OpenFor = 5 };
            Refused(pc, "still open", Ending.LeftOut);
            StringAssert.Contains(pc.Asked[0], "Save your work");
        }

        [TestMethod]
        public void An_app_that_was_open_opens_again() => Assert.IsTrue(Went(new Pretend { OpenFor = 1 }).Reopened);

        // ---- 8. Admin rights only through Windows ----
        [TestMethod]
        public void No_to_Windows_question()
        {
            var outcome = new Pretend { Code = null }.Run();
            Assert.AreEqual(Ending.LeftOut, outcome.Ending);
            StringAssert.Contains(outcome.Why, "said no");
        }

        [TestMethod]
        public void An_app_that_must_not_be_installed_as_administrator()
        {
            var pc = new Pretend { Extra = "  ElevationRequirement: elevationProhibited\n" };
            pc.Facts.IsAdmin = true;
            Refused(pc, "administrator");
        }

        // ---- Afterwards ----
        [TestMethod]
        public void Updated_is_only_said_when_the_version_changed()
        {
            var outcome = new Pretend { Installs = false }.Run();
            Assert.AreEqual(Ending.Refused, outcome.Ending);
            StringAssert.Contains(outcome.Why, "old version is still here");
            Assert.AreEqual("https://example.com/kite", outcome.Page);
        }

        [TestMethod] public void An_installer_that_hands_over_gets_time() => Went(new Pretend { WorksAfterWait = true });
        [TestMethod] public void The_app_list_beats_the_installers_code() => Went(new Pretend { Code = 5 });

        [DataTestMethod]
        [DataRow(3010, Ending.NeedsRestart, "Restart the PC")]
        [DataRow(1602, Ending.LeftOut, "closed before")]
        [DataRow(1618, Ending.Refused, "Another app is being installed")]
        [DataRow(1603, Ending.Refused, "code 1603")]
        [DataRow(77, Ending.Refused, "restarted before")]
        public void What_an_installers_code_means(int code, Ending ending, string why)
        {
            var outcome = new Pretend { Code = code, Installs = false, Extra = "  ExpectedReturnCodes:\n  - InstallerReturnCode: 77\n    ReturnResponse: rebootRequiredForInstall\n" }.Run();
            Assert.AreEqual(code == 1618 || code == 77, outcome.MayWorkLater);
            Assert.AreEqual(ending, outcome.Ending);
            StringAssert.Contains(outcome.Why, why);
        }

        [TestMethod]
        public void An_app_that_updated_itself_meanwhile_is_left_alone()
        {
            var pc = new Pretend { MovedOn = true };
            Refused(pc, "changed since the last check", Ending.LeftOut);
            pc = new Pretend { MovedOn = true, OpenFor = 1 };
            pc.Run();
            Assert.IsTrue(pc.Reopened, "it was closed for this");
        }

        [TestMethod]
        public void An_app_its_installer_took_away_is_not_still_here()
        {
            foreach (int code in new[] { 0, 5, 1602 })
            {
                var pc = new Pretend { TakesAway = true, Code = code };
                // Another line of the same app is no proof either.
                pc.Others.Add(new InstalledApp { Name = pc.App.Name, Publisher = pc.App.Publisher, ProductCode = "PaperKite2", ForEveryone = true, ListedVersion = "2.0" });
                var outcome = pc.Run();
                Assert.AreEqual(Ending.Refused, outcome.Ending);
                StringAssert.Contains(outcome.Why, "isn't on this PC now");
                StringAssert.Contains(outcome.Why, "kept at kept");
                Assert.IsNull(outcome.Now);
            }
        }

        [TestMethod]
        public void A_copy_signed_by_somebody_unreadable_needs_a_yes()
        {
            Refused(new Pretend { Here = Pretend.Signed(null) }, "left it out", Ending.LeftOut);
            Refused(new Pretend { Here = Pretend.Broken }, "left it out", Ending.LeftOut);
        }

        [DataTestMethod]
        [DataRow("wix", "/quiet", "/quiet /norestart")]
        [DataRow("inno", "/VERYSILENT", "/VERYSILENT /norestart")]
        [DataRow("inno", "/VERYSILENT /NORESTART", "/VERYSILENT /NORESTART")]
        [DataRow("wix", "/qn REBOOT=ReallySuppress", "/qn REBOOT=ReallySuppress")]
        [DataRow("nullsoft", "/S", "/S")]
        [DataRow("exe", "--silent", "--silent")]
        public void An_installer_never_restarts_the_PC(string type, string listed, string used)
        {
            string arguments = Updater.CommandFor(new Installer { Type = type, Quiet = listed }, new InstalledApp(), true).Arguments;
            Assert.AreEqual((type == "wix" ? "/i \"{file}\" " : "") + used, arguments);
        }

        [TestMethod]
        public void Unasked_never_opens_an_installer_to_click_through()
        {
            var pc = new Pretend { Unasked = true, Type = "exe" };
            Refused(pc, "clicked through", Ending.LeftOut);
            Assert.IsNull(pc.Folder, "nothing was downloaded");
            pc = new Pretend { Unasked = true };
            pc.App.ProgramPath = null;
            Refused(pc, "can't tell whether it's open", Ending.LeftOut);
        }

        [TestMethod]
        public void Unasked_leaves_an_app_opened_during_the_download_alone()
        {
            var pc = new Pretend { Unasked = true, OpensLate = true };
            Refused(pc, "is open", Ending.LeftOut);
            Assert.AreEqual(0, pc.Asked.Count);
        }

        [TestMethod]
        public void UnaskedLeavesAnOpenAppAlone()
        {
            var pc = new Pretend { Unasked = true, OpenFor = 1 };
            var outcome = pc.Run();
            Assert.AreEqual(Ending.LeftOut, outcome.Ending);
            Assert.IsTrue(outcome.MayWorkLater);
            Assert.AreEqual(1, pc.OpenFor, "it was never asked to close");
            Assert.IsNull(pc.Folder, "nothing was downloaded");
            Assert.AreEqual(0, pc.Started.Count);
            Assert.AreEqual(Ending.Updated, new Pretend { Unasked = true }.Run().Ending);
        }

        [TestMethod]
        public void UnaskedTakesEveryQuestionAsANo()
        {
            var pc = new Pretend { Unasked = true, Answer = true, Here = Pretend.Not, Confidence = Confidence.Medium };
            var outcome = pc.Run();
            Assert.AreEqual(Ending.LeftOut, outcome.Ending);
            Assert.IsFalse(outcome.MayWorkLater);
            Assert.AreEqual(0, pc.Asked.Count);
            Assert.AreEqual(0, pc.Started.Count);
        }
    }
}
