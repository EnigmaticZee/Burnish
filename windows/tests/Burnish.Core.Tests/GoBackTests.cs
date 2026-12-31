using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>Going back to an earlier version: the same checks as an update, and never an app that is suddenly gone.</summary>
    [TestClass]
    public class GoBackTests
    {
        static readonly byte[] Real = Encoding.ASCII.GetBytes("the installer of 1.0");
        static string Sha(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        static SignatureFacts By(string company) => new SignatureFacts { State = company == null ? Signed.No : Signed.Yes, Company = company };

        /// <summary>A pretend PC with 2.0 on it, where going back to 1.0 goes well until a test spoils something.</summary>
        sealed class Pretend : IPc, IWatcher
        {
            public InstalledApp App = new InstalledApp { Name = "Paper Kite", Publisher = "Kite Ltd", ListedVersion = "2.0", FileVersion = "2.0.0.0", ProductCode = "PaperKite", ProgramPath = @"C:\Kite\kite.exe" };
            public PastVersion Past = new PastVersion { Version = "1.0", Listed = "1.0", File = "1.0.0.0", Company = "Kite Ltd", Again = Way("nullsoft") };
            public SignatureFacts Here = By("Kite Ltd"), Arrived = By("Kite Ltd");
            public byte[] Sent = Real, OnThisPC;
            public Offer Offer;
            public Func<string, bool> Answer = question => true;
            public int RemovalCode;
            public bool MovedOn, NoRoom, NotFound, RemovalFails;
            public int InstallFails; // how many times
            public string FileAfter = "1.0.0.0";
            public readonly List<string> Asked = new List<string>(), Started = new List<string>(), Sources = new List<string>();
            public readonly List<string> Safe = new List<string>();
            public string Folder;
            bool removed, back;

            public static Installer Way(string type) => new Installer { Type = type, Chip = "x64", Address = "https://dl.example.com/1.0/kite", Sha256 = Sha(Real) };
            public Pretend Msi()
            {
                App.Setup = SetupKind.Msi;
                App.ProductCode = "{11111111-2222-3333-4444-555555555555}";
                App.ForEveryone = true;
                Past.Again = Way("wix");
                return this;
            }

            public Outcome Run(bool quietly = true) =>
                new Updater(this).GoBack(new CheckResult { App = App, Match = Match.None, Status = Status.UpToDate, Offer = Offer }, Past, quietly, this);

            public PcFacts Facts { get; } = new PcFacts();
            public byte[] Read(string address, int most) => throw new IOException("not needed");
            public byte[] Unpack(byte[] versionList) => versionList;
            public byte[] Saved(string sha256) => null;
            public void Save(string sha256, byte[] bytes) { }
            public Arriving Download(string address) => NotFound ? throw new InvalidOperationException("404") : new Arriving { Content = new MemoryStream(Sent), Size = Sent.Length, Address = address };
            public Stream Kept(string checksum) => OnThisPC == null ? null : new MemoryStream(OnThisPC);
            public string Keep(Stream installer, string checksum, string ending)
            {
                if (NoRoom) return null;
                Assert.AreEqual(0, Started.Count, "the installer is safe before anything is removed");
                Safe.Add(checksum);
                return @"C:\kept\" + checksum + ending;
            }
            public string NewFolder() => Folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "burnish-test-" + Guid.NewGuid().ToString("N"))).FullName;
            public void Remove(string folder) => Directory.Delete(folder, true);
            public string Noted;
            public string SignerNoted(CheckResult result) => Noted;
            public SignatureFacts SignatureOf(string file) => file == App.ProgramPath ? Here : Arrived;
            public string VirusIn(string file, string address) => null;
            public bool IsOpen(InstalledApp app) => false;
            public bool Close(InstalledApp app) => true;
            public void OpenAgain(InstalledApp app) { }
            public int? Run(Command command, string file)
            {
                Started.Add((command.Program + " " + command.Arguments.Replace("{file}", "file")).Trim());
                if (command.Arguments.StartsWith("/x"))
                {
                    removed = !RemovalFails;
                    Assert.IsNotNull(Note, "a power cut now has to leave a note");
                    return RemovalFails ? 1603 : RemovalCode;
                }
                if (InstallFails-- > 0) return 1603;
                back = true;
                return 0;
            }
            public List<InstalledApp> Apps()
            {
                var app = new InstalledApp { Name = App.Name, Publisher = App.Publisher, ForEveryone = App.ForEveryone, Setup = App.Setup, ProductCode = App.ProductCode, ListedVersion = MovedOn ? "2.1" : "2.0", FileVersion = "2.0.0.0" };
                if (removed) app.ProductCode = "{99999999-2222-3333-4444-555555555555}";
                if (back) { app.ListedVersion = "1.0"; app.FileVersion = FileAfter; }
                return removed && !back ? new List<InstalledApp>() : new List<InstalledApp> { app };
            }
            public string Note;
            public void Unfinished(string note) => Note = note;
            public void Wait(TimeSpan time) { }
            public void Found(string source, string company) => Sources.Add(source);
            public void Downloading(long done, long size) { }
            public void Checking() { }
            public void Installing() { }
            public bool Ask(string question, string yes) { Asked.Add(question); return Answer(question); }
        }

        static Pretend Went(Pretend pc)
        {
            var outcome = pc.Run();
            Assert.AreEqual(Ending.Updated, outcome.Ending, outcome.Why);
            Assert.IsNull(pc.Note, "it is over");
            Assert.AreEqual("2.0", outcome.Before.Version);
            Assert.AreEqual("1.0", outcome.Now.Version);
            Assert.IsFalse(Directory.Exists(pc.Folder));
            return pc;
        }

        static void Refused(Pretend pc, string why, Ending ending = Ending.Refused)
        {
            var outcome = pc.Run();
            Assert.AreEqual(ending, outcome.Ending, outcome.Why);
            StringAssert.Contains(outcome.Why, why);
            Assert.AreEqual(0, pc.Started.Count, "nothing may be started");
            Assert.IsNull(outcome.Now);
        }

        [TestMethod]
        public void It_says_what_it_means_first_and_then_goes_over_the_new_one()
        {
            var pc = Went(new Pretend());
            StringAssert.Contains(pc.Asked.Single(), "1.0 goes in over 2.0");
            StringAssert.Contains(pc.Asked.Single(), "security fixes");
            CollectionAssert.AreEqual(new[] { "/S" }, pc.Started);
        }

        [TestMethod] public void No_means_no() => Refused(new Pretend { Answer = q => false }, "You kept 2.0", Ending.LeftOut);

        [TestMethod]
        public void Windows_Installer_removes_the_new_one_first()
        {
            var pc = Went(new Pretend().Msi());
            StringAssert.Contains(pc.Asked.Single(), "Windows removes 2.0 first");
            CollectionAssert.AreEqual(new[] { "msiexec /x {11111111-2222-3333-4444-555555555555} /quiet /norestart", "msiexec /i \"file\" /quiet /norestart" }, pc.Started);
            Assert.AreEqual(1, pc.Safe.Count);
        }

        [TestMethod] public void Without_a_safe_copy_nothing_is_removed() => Refused(new Pretend { NoRoom = true }.Msi(), "Nothing was changed");

        [TestMethod]
        public void Nothing_is_removed_for_a_bad_file()
        {
            Refused(new Pretend { Sent = new byte[] { 6 } }.Msi(), "isn't the file its maker published");
            Refused(new Pretend { Arrived = By("Evil Ltd") }.Msi(), "this one by Evil Ltd");
            Refused(new Pretend { NotFound = true }.Msi(), "couldn't be downloaded again");
        }

        [TestMethod]
        public void A_removal_that_fails_stops_there()
        {
            var pc = new Pretend { RemovalFails = true }.Msi();
            StringAssert.Contains(pc.Run().Why, "couldn't remove 2.0");
            Assert.AreEqual(1, pc.Started.Count);
            Assert.IsNull(pc.Note);
        }

        [TestMethod]
        public void Windows_not_knowing_the_app_any_more_is_no_removal()
        {
            var pc = new Pretend { RemovalCode = 1605 }.Msi();
            StringAssert.Contains(pc.Run().Why, "couldn't remove 2.0");
            Assert.AreEqual(1, pc.Started.Count);
        }

        [TestMethod]
        public void A_removal_that_wants_a_restart_says_so()
        {
            var outcome = new Pretend { RemovalCode = 3010 }.Msi().Run();
            Assert.AreEqual(Ending.Updated, outcome.Ending, outcome.Why);
            StringAssert.Contains(outcome.Why, "Restart the PC");
        }

        [TestMethod] public void What_moved_on_by_itself_is_not_taken_back() => Refused(new Pretend { MovedOn = true }.Msi(), "changed since the last check", Ending.LeftOut);

        [TestMethod]
        public void After_a_removal_it_keeps_offering_to_try_again()
        {
            var pc = Went(new Pretend { InstallFails = 2 }.Msi());
            Assert.AreEqual(2, pc.Asked.Count(q => q.Contains("isn't in yet")));

            pc = new Pretend { InstallFails = 9, Answer = q => !q.Contains("isn't in yet") }.Msi();
            var outcome = pc.Run();
            Assert.AreEqual(Ending.Refused, outcome.Ending);
            StringAssert.Contains(outcome.Why, "isn't on this PC now");
            StringAssert.Contains(outcome.Why, @"C:\kept\", "and says where the installer is");
        }

        [TestMethod]
        public void A_kept_installer_needs_no_download_and_is_checked_all_the_same()
        {
            Installer kept = Pretend.Way("nullsoft"), moved = Pretend.Way("nullsoft");
            kept.Address = moved.Address = "https://dl.example.com/latest/kite";
            var pc = new Pretend { OnThisPC = Real, NotFound = true };
            pc.Past.Used = kept;
            pc.Past.Again = null;
            StringAssert.Contains(Went(pc).Sources.Single(), "kept on this PC");

            pc = new Pretend { OnThisPC = new byte[] { 6 } };
            pc.Past.Used = kept;
            Refused(pc, "isn't the file its maker published");

            // Without the file, an address that has moved on to a newer version is no use.
            pc = new Pretend();
            pc.Past.Used = moved;
            pc.Past.Again = null;
            Refused(pc, "no installer for 1.0");
        }

        [TestMethod] public void The_older_one_lost_its_signature() => Refused(new Pretend { Arrived = By(null) }, "isn't signed at all");

        [TestMethod]
        public void An_older_version_from_before_its_maker_signed_needs_a_yes()
        {
            var pc = new Pretend { Arrived = By(null), Answer = q => !q.Contains("isn't signed") };
            pc.Past.Company = null;
            Refused(pc, "left it out", Ending.LeftOut);
        }

        static Pretend Unknown(string arrived, string before = null)
        {
            var pc = new Pretend { Arrived = By(arrived), Answer = q => !q.Contains("signed") };
            pc.App.ProgramPath = null;
            pc.Past.Company = before;
            return pc;
        }

        [TestMethod]
        public void When_nobody_knows_who_signed_either_copy_it_names_the_signer_and_needs_a_yes()
        {
            var pc = Unknown("Evil Ltd").Msi();
            Refused(pc, "left it out", Ending.LeftOut);
            StringAssert.Contains(pc.Asked.Last(), "can't tell who signed your copy. 1.0 is signed by Evil Ltd.");
            pc = Unknown(null);
            Refused(pc, "left it out", Ending.LeftOut);
            StringAssert.Contains(pc.Asked.Last(), "1.0 isn't signed");
            pc = new Pretend { Here = new SignatureFacts { State = Signed.Broken }, Arrived = By("Evil Ltd"), Answer = q => !q.Contains("signed") };
            pc.Past.Company = null;
            Refused(pc, "left it out", Ending.LeftOut);
            pc = Unknown("Kite Ltd");
            pc.Answer = q => true;
            Assert.AreEqual(2, Went(pc).Asked.Count);
        }

        [TestMethod]
        public void A_noted_signer_or_the_very_file_from_back_then_spares_that_question()
        {
            Assert.AreEqual(1, Went(Unknown("Kite Ltd", "Kite Ltd")).Asked.Count);
            Refused(Unknown("Evil Ltd", "Kite Ltd"), "this one by Evil Ltd");
            var pc = Unknown("Kite Ltd");
            pc.Noted = "Kite Ltd";
            Assert.AreEqual(1, Went(pc).Asked.Count);
            pc = Unknown("Evil Ltd");
            pc.Noted = "Kite Ltd";
            Refused(pc, "this one by Evil Ltd");
            pc = Unknown(null);
            pc.OnThisPC = Real;
            pc.Past.Used = pc.Past.Again;
            Assert.AreEqual(1, Went(pc).Asked.Count, "Burnish put exactly this file in before");
        }

        [TestMethod]
        public void A_maker_who_changed_name_is_still_the_same()
        {
            var pc = new Pretend { Here = By("Kite Holdings"), Arrived = By("Kite Ltd") };
            Went(pc);
        }

        [TestMethod]
        public void Only_the_program_itself_proves_it_went_back()
        {
            var outcome = new Pretend { FileAfter = "2.0.0.0" }.Run();
            Assert.AreEqual(Ending.Refused, outcome.Ending);
            StringAssert.Contains(outcome.Why, "didn't go back to 1.0");
        }

        [TestMethod]
        public void What_has_no_way_back()
        {
            var burn = new Pretend();
            burn.App.Setup = SetupKind.Burn;
            Refused(burn, "refuses older versions");
            var newer = new Pretend();
            newer.Past.Version = "3.0";
            Refused(newer, "no installer");
            var other = new Pretend().Msi();
            other.Past.Again = Pretend.Way("inno");
            Refused(other, "no installer");
            var open = new Pretend();
            open.Past.Again.Address = "http://dl.example.com/kite";
            Refused(open, "secure address");
            var none = new Pretend();
            none.Past.Again.Sha256 = "";
            Refused(none, "no checksum");
        }

        [TestMethod]
        public void An_app_that_updates_itself_may_move_on_again()
        {
            var pc = Went(new Pretend { Offer = new Offer { Kind = OfferKind.OwnFeed, Details = new PackageDetails { Version = "2.0" } } });
            StringAssert.Contains(pc.Asked[0], "updates itself too");
        }

        // ---- The history ----

        static CheckResult On(string version) => new CheckResult { App = new InstalledApp { Name = "Paper Kite", Publisher = "Kite Ltd", ListedVersion = version, ForEveryone = true }, Match = Match.None };
        static Outcome Went(string from, string to) => new Outcome { Before = new PastVersion { Version = from, Listed = from }, Now = new PastVersion { Version = to, Used = Pretend.Way("inno") } };

        [TestMethod]
        public void The_history_is_saved_and_read_back_whole()
        {
            string path = Path.Combine(Path.GetTempPath(), "burnish-" + Guid.NewGuid().ToString("N"), "history.json");
            var history = History.Load(path);
            var day = new DateTime(2026, 12, 31, 8, 0, 0, DateTimeKind.Utc);
            var first = Went("1.0", "2.0");
            first.Now.Used.GoodCodes.Add(-5);
            first.Now.Used.KnownCodes[7] = "diskFull";
            history.Add(On("1.0"), first, day);
            history.Add(On("2.0"), Went("2.0", "3.0"), day.AddDays(1));
            history.Save(path);
            var read = History.Load(path).Of(On("3.0"));
            CollectionAssert.AreEqual(new[] { "3.0", "2.0", "1.0" }, read.Select(v => v.Version).ToArray());
            Assert.AreEqual(day, read[1].Since.Value.ToUniversalTime());
            Assert.IsNull(read[2].Since);
            Assert.AreEqual(Sha(Real), read[1].Used.Checksum);
            Assert.AreEqual("diskFull", read[1].Used.KnownCodes[7]);
            Assert.IsTrue(read[1].Used.GoodCodes.Contains(-5));
            Assert.AreEqual("2.0", read[1].Listed, "what the PC said about it afterwards");
            var mine = On("3.0");
            mine.App.ForEveryone = false;
            Assert.AreEqual(0, History.Load(path).Of(mine).Count, "another copy");

            File.WriteAllText(path, "{\"Apps\":{\"paper kite|kite\":null,\"b\":[null,{\"Version\":\"1\",\"Used\":{\"Type\":null}}]}}");
            Assert.AreEqual(0, History.Load(path).Of(On("3.0")).Count);
            File.WriteAllText(path, "nonsense");
            Assert.AreEqual(0, History.Load(path).Apps.Count);
            Directory.Delete(Path.GetDirectoryName(path), true);
        }

        [TestMethod]
        public void The_history_knows_who_signed_what_Burnish_put_in_last()
        {
            var history = new History();
            Assert.IsNull(history.SignerOf(On("2.0")));
            var update = Went("1.0", "2.0");
            update.Before.Company = "Somebody";
            update.Now.Company = "Kite Ltd";
            history.Add(On("1.0"), update, DateTime.UtcNow);
            Assert.AreEqual("Kite Ltd", history.SignerOf(On("2.0")));
            Assert.IsNull(history.SignerOf(On("3.0")), "it moved on without Burnish");
            Assert.IsNull(history.SignerOf(On("1.0")), "somebody else put that one back");
            var mine = On("2.0");
            mine.App.ForEveryone = false;
            Assert.IsNull(history.SignerOf(mine), "another copy");
        }

        [TestMethod]
        public void Going_back_moves_it_to_the_top_and_five_are_enough()
        {
            var history = new History();
            history.Add(On("1.0"), Went("1.0", "2.0"), DateTime.UtcNow);
            history.Add(On("2.0"), Went("2.0", "1.0"), DateTime.UtcNow);
            CollectionAssert.AreEqual(new[] { "1.0", "2.0" }, history.Of(On("1.0")).Select(v => v.Version).ToArray());
            for (int i = 1; i < 9; i++) history.Add(On(i + ".0"), Went(i + ".0", i + 1 + ".0"), DateTime.UtcNow);
            Assert.AreEqual(5, history.Of(On("9.0")).Count);
            history.Add(On("9.0"), new Outcome { Ending = Ending.Refused }, DateTime.UtcNow);
            Assert.AreEqual("9.0", history.Of(On("9.0"))[0].Version, "a refused one leaves no trace");
        }
    }
}
