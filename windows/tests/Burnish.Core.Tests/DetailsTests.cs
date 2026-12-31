using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>Package details, on ten real ones (github.com/microsoft/winget-pkgs, MIT) and on damaged ones.</summary>
    [TestClass]
    public class DetailsTests
    {
        static string File(string id) => System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "details", id + ".yaml"), Encoding.UTF8);

        static string Plain(object value) =>
            value is Dictionary<string, object> map ? "{" + string.Join(",", map.Select(p => p.Key + ":" + Plain(p.Value))) + "}"
            : value is List<object> list ? "[" + string.Join(",", list.Select(Plain)) + "]" : (string)value;

        // The checksums are of what PyYAML reads in the same files.
        [DataTestMethod]
        [DataRow("7zip.7zip", "c042e0085881b9f1")]
        [DataRow("Git.Git", "616dcc123bf9b39e")]
        [DataRow("Google.Chrome", "82cd23024c6aef66")]
        [DataRow("Notepad++.Notepad++", "63681665e626830f")]
        [DataRow("Obsidian.Obsidian", "25d79a160f2222f1")]
        [DataRow("RARLab.WinRAR", "90996d0d29bfaccc")]
        [DataRow("Spotify.Spotify", "5860b3be152ec831")]
        [DataRow("VideoLAN.VLC", "02e31be222e6b3f9")]
        [DataRow("WinSCP.WinSCP", "6b1b3f9e6dbca15d")]
        [DataRow("qBittorrent.qBittorrent", "b4f4866e17ee2eb7")]
        public void Real_details_read_exactly_as_another_reader_reads_them(string id, string expected)
        {
            using (var sha = SHA256.Create())
                Assert.AreEqual(expected, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Plain(Yaml.Read(File(id)))))).Replace("-", "").ToLowerInvariant().Substring(0, 16));
        }

        [DataTestMethod]
        [DataRow("")]
        [DataRow("just words")]
        [DataRow("a: 1\na: 2")]
        [DataRow("a: \"never closed")]
        [DataRow("a: 'closed' and more")]
        [DataRow("a: &anchor 1\nb: *anchor")]
        [DataRow("a: !!binary x")]
        [DataRow("a: {b: 1}")]
        [DataRow("a: [1, 2]")]
        [DataRow("a:\n\tb: 1")]
        [DataRow("a: \"\\q\"")]
        [DataRow("a:\n  b: 1\n c: 2")]
        public void What_it_cannot_read_it_refuses(string text) => Assert.ThrowsException<InvalidDataException>(() => Yaml.Read(text));

        [TestMethod]
        public void Text_over_several_lines()
        {
            var read = Yaml.Read("a: 'one\n  two\n\n  three'\nb: \"x\\\n  \\ y\"\nc: |-\n  p\n  q\nd: plain\n  goes on # but not this\ne: it''s\nf: 'it''s'");
            Assert.AreEqual("one two\nthree", read["a"]);
            Assert.AreEqual("x y", read["b"]);
            Assert.AreEqual("p\nq", read["c"]);
            Assert.AreEqual("plain goes on", read["d"]);
            Assert.AreEqual("it''s", read["e"]);
            Assert.AreEqual("it's", read["f"]);
        }

        [TestMethod]
        public void The_facts_the_window_shows()
        {
            var git = PackageDetails.Read(File("Git.Git"));
            Assert.AreEqual(new DateTime(2026, 11, 30), git.Released);
            Assert.AreEqual("Comes with Bash v5.3.20.", git.Notes[0]);
            Assert.AreEqual("https://gitforwindows.org/", git.Page);
            Assert.AreEqual("inno", git.Installers[0].Type, "said once, at the top of the file");
        }

        static readonly PcFacts Pc = new PcFacts();

        static Installer Choose(string id, InstalledApp app, PcFacts pc = null) => InstallerChoice.Choose(app, PackageDetails.Read(File(id)), pc ?? Pc, out _);

        [TestMethod]
        public void The_download_is_of_the_same_kind_as_the_copy_here()
        {
            StringAssert.EndsWith(Choose("7zip.7zip", new InstalledApp { ProductCode = "7-Zip", ForEveryone = true, Chip = "x64" }).Address, "-x64.exe");
            StringAssert.EndsWith(Choose("7zip.7zip", new InstalledApp { ProductCode = "{X}", ForEveryone = true, Chip = "x64", Setup = SetupKind.Msi }).Address, "-x64.msi");
            StringAssert.EndsWith(Choose("VideoLAN.VLC", new InstalledApp { ForEveryone = true, Chip = "x86" }).Address, "-win32.exe");
            StringAssert.EndsWith(Choose("VideoLAN.VLC", new InstalledApp { ForEveryone = true, Chip = "x64", Setup = SetupKind.Msi }).Address, "-win64.msi");
            Assert.IsNull(Choose("VideoLAN.VLC", new InstalledApp { ForEveryone = true, Chip = "x64", Setup = SetupKind.Inno }), "another kind would be a second copy");
            Assert.IsNull(Choose("Git.Git", new InstalledApp { ForEveryone = true, Chip = "x64", Setup = SetupKind.Msi }));
        }

        [TestMethod]
        public void And_for_the_same_people()
        {
            Assert.AreEqual("/ALLUSERS", Choose("WinSCP.WinSCP", new InstalledApp { ForEveryone = true, Chip = "x86", Setup = SetupKind.Inno }).Extra);
            Assert.AreEqual("/CURRENTUSER", Choose("WinSCP.WinSCP", new InstalledApp { ForEveryone = false, Chip = "x86", Setup = SetupKind.Inno }).Extra);
            Assert.IsNull(Choose("VideoLAN.VLC", new InstalledApp { ForEveryone = false, Chip = "x64" }));
        }

        [TestMethod]
        public void And_for_the_same_chip()
        {
            Assert.IsNull(Choose("VideoLAN.VLC", new InstalledApp { ForEveryone = true }), "three chips, and nothing says which one this copy is for");
            Assert.IsNull(Choose("qBittorrent.qBittorrent", new InstalledApp { ForEveryone = true, Chip = "x86" }), "only x64 is left");
            Assert.IsNotNull(Choose("qBittorrent.qBittorrent", new InstalledApp { ForEveryone = true }));
            Assert.IsNull(Choose("qBittorrent.qBittorrent", new InstalledApp { ForEveryone = true }, new PcFacts { Chip = "x86" }));
            Assert.IsNotNull(Choose("qBittorrent.qBittorrent", new InstalledApp { ForEveryone = true }, new PcFacts { Chip = "arm64" }));
        }

        [TestMethod]
        public void The_language_follows_the_app_and_then_the_PC()
        {
            var app = new InstalledApp { Name = "WinRAR 7.13 (64-bit)", ForEveryone = true, Chip = "x64" };
            Assert.AreEqual("en-US", Choose("RARLab.WinRAR", app).Language);
            StringAssert.StartsWith(Choose("RARLab.WinRAR", app, new PcFacts { Language = "de-AT" }).Language, "de");
            Assert.AreEqual("en-US", Choose("RARLab.WinRAR", app, new PcFacts { Language = "xx-XX" }).Language);
        }

        [DataTestMethod]
        [DataRow("https://github.com/ip7z/7zip/releases/download/26.07/7z.exe", "https://github.com/ip7z/7zip/releases/download/26.06/7z.exe", true)]
        [DataRow("https://github.com/IP7Z/7zip/a", "https://github.com/ip7z/7zip/b", true)]
        [DataRow("https://github.com/somebody/7zip/releases/download/26.07/7z.exe", "https://github.com/ip7z/7zip/releases/download/26.06/7z.exe", false)]
        [DataRow("https://github.com/ip7z/other/x.exe", "https://github.com/ip7z/7zip/x.exe", false)]
        [DataRow("https://github.com/x.exe", "https://github.com/x.exe", false)]
        [DataRow("https://sourceforge.net/projects/winscp/files/a", "https://sourceforge.net/projects/winscp/files/b", true)]
        [DataRow("https://sourceforge.net/projects/winscp/files/a", "https://sourceforge.net/projects/other/files/a", false)]
        [DataRow("https://dl.example.com/2/a.exe", "https://dl.example.com/1/a.exe", true)]
        [DataRow("https://dl.example.com/a.exe", "https://dl.example.com.evil.test/a.exe", false)]
        [DataRow("https://dl.example.com@evil.test/a.exe", "https://dl.example.com/a.exe", false)]
        [DataRow("https://dl.example.com:8443/a.exe", "https://dl.example.com/a.exe", false)]
        [DataRow("http://dl.example.com/a.exe", "http://dl.example.com/a.exe", false)]
        [DataRow("https://drive.google.com/file/1", "https://drive.google.com/file/2", false)]
        public void The_same_source(string one, string other, bool same) => Assert.AreEqual(same, Source.IsSame(one, other));

        [TestMethod]
        public void Quiet_options_come_from_the_maker_or_the_kind_of_installer()
        {
            var app = new InstalledApp { ForEveryone = true };
            Assert.AreEqual("/S", Updater.CommandFor(new Installer { Type = "nullsoft" }, app, true).Arguments);
            Assert.AreEqual("--silent", Updater.CommandFor(new Installer { Type = "exe", Quiet = "--silent" }, app, true).Arguments);
            Assert.AreEqual("/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /ALLUSERS", Updater.CommandFor(new Installer { Type = "inno", Extra = "/ALLUSERS" }, app, true).Arguments);
            var msi = Updater.CommandFor(new Installer { Type = "wix" }, app, true);
            Assert.AreEqual("msiexec /i \"{file}\" /quiet /norestart", msi.Program + " " + msi.Arguments);
            Assert.IsTrue(msi.AsAdmin);
            // Unknown options are never guessed: the installer is opened instead.
            foreach (var shown in new[] { Updater.CommandFor(new Installer { Type = "exe" }, app, true), Updater.CommandFor(new Installer { Type = "inno" }, app, false),
                Updater.CommandFor(new Installer { Type = "exe", Quiet = "/S /D=<INSTALLPATH>" }, app, true) })
            {
                Assert.IsTrue(shown.IsShown);
                Assert.AreEqual("", shown.Arguments);
            }
        }
    }
}
