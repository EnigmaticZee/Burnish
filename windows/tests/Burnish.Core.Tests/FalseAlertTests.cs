using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>
    /// The promise that matters most: a wrong "Update available" costs more than a missed one. Installed
    /// apps whose right answer is known, checked against a sample of the real catalogue. Versions follow
    /// the sample and are never typed in, so it can be cut again from today's catalogue.
    /// </summary>
    [TestClass]
    public class FalseAlertTests
    {
        public enum Pin { At, Behind, Ahead }

        // Name as Windows lists it ({v} is the version), publisher, package it came from, age, answer.
        [DataRow("7-Zip {v} (x64)", "Igor Pavlov", "7zip.7zip", Pin.At, Status.UpToDate)]
        [DataRow("7-Zip {v} (x64)", "Igor Pavlov", "7zip.7zip", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Audacity {v}", "Audacity Team", "Audacity.Audacity", Pin.At, Status.UpToDate)]
        [DataRow("blender", "Blender Foundation", "BlenderFoundation.Blender", Pin.At, Status.UpToDate)]
        [DataRow("blender", "Blender Foundation", "BlenderFoundation.Blender.LTS.4.2", Pin.At, Status.UpToDate)]
        [DataRow("blender", "Blender Foundation", "BlenderFoundation.Blender.LTS.4.2", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Brave", "Brave Software Inc", "Brave.Brave", Pin.At, Status.UpToDate)]
        [DataRow("Brave", "Brave Software Inc", "Brave.Brave", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Brave Beta", "Brave Software Inc", "Brave.Brave.Beta", Pin.At, Status.UpToDate)]
        [DataRow("Brave Nightly", "Brave Software Inc", "Brave.Brave.Nightly", Pin.At, Status.UpToDate)]
        [DataRow("Discord", "Discord Inc.", "Discord.Discord", Pin.At, Status.UpToDate)]
        [DataRow("Discord", "Discord Inc.", "Discord.Discord", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Figma", "Figma, Inc.", "Figma.Figma", Pin.At, Status.UpToDate)]
        [DataRow("Git", "The Git Development Community", "Git.Git", Pin.At, Status.UpToDate)]
        [DataRow("Git", "The Git Development Community", "Git.Git", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("GIMP {v}", "The GIMP Team", "GIMP.GIMP.2", Pin.At, Status.UpToDate)]
        [DataRow("GIMP {v}", "The GIMP Team", "GIMP.GIMP.3", Pin.At, Status.UpToDate)]
        [DataRow("GitHub Desktop", "GitHub, Inc.", "GitHub.GitHubDesktop", Pin.At, Status.UpToDate)]
        [DataRow("Google Chrome", "Google LLC", "Google.Chrome", Pin.At, Status.UpToDate)]
        [DataRow("Google Chrome", "Google LLC", "Google.Chrome", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Google Chrome Beta", "Google LLC", "Google.Chrome.Beta", Pin.At, Status.UpToDate)]
        [DataRow("Inkscape", "Inkscape", "Inkscape.Inkscape", Pin.At, Status.UpToDate)]
        [DataRow("KeePassXC", "KeePassXC Team", "KeePassXCTeam.KeePassXC", Pin.At, Status.UpToDate)]
        [DataRow("LibreOffice {v}", "The Document Foundation", "TheDocumentFoundation.LibreOffice", Pin.At, Status.UpToDate)]
        [DataRow("Microsoft Edge", "Microsoft Corporation", "Microsoft.Edge", Pin.At, Status.UpToDate)]
        [DataRow("Microsoft Visual Studio Code", "Microsoft Corporation", "Microsoft.VisualStudioCode", Pin.At, Status.UpToDate)]
        [DataRow("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "Microsoft.VisualStudioCode", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Microsoft Visual Studio Code Insiders (User)", "Microsoft Corporation", "Microsoft.VisualStudioCode.Insiders", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Firefox (x64 en-US)", "Mozilla", "Mozilla.Firefox", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Firefox (x64 en-US)", "Mozilla", "Mozilla.Firefox", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Mozilla Firefox (x64 de)", "Mozilla", "Mozilla.Firefox.de", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Firefox ESR (x64 en-US)", "Mozilla", "Mozilla.Firefox.ESR", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Firefox ESR (x64 en-US)", "Mozilla", "Mozilla.Firefox.ESR", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Firefox Developer Edition (x64 en-US)", "Mozilla", "Mozilla.Firefox.DeveloperEdition", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Thunderbird (x64 en-US)", "Mozilla", "Mozilla.Thunderbird", Pin.At, Status.UpToDate)]
        [DataRow("Mozilla Thunderbird ESR (x64 en-US)", "Mozilla", "Mozilla.Thunderbird.ESR", Pin.At, Status.UpToDate)]
        [DataRow("Notepad++ (64-bit x64)", "Notepad++ Team", "Notepad++.Notepad++", Pin.At, Status.UpToDate)]
        [DataRow("Notepad++ (64-bit x64)", "Notepad++ Team", "Notepad++.Notepad++", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("Notion {v}", "Notion Labs, Inc", "Notion.Notion", Pin.At, Status.UpToDate)]
        [DataRow("OBS Studio", "OBS Project", "OBSProject.OBSStudio", Pin.At, Status.UpToDate)]
        [DataRow("Obsidian", "Obsidian", "Obsidian.Obsidian", Pin.At, Status.UpToDate)]
        [DataRow("Node.js", "Node.js Foundation", "OpenJS.NodeJS.22", Pin.At, Status.UpToDate)]
        [DataRow("Node.js", "Node.js Foundation", "OpenJS.NodeJS.24", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("PuTTY release {v} (64-bit)", "Simon Tatham", "PuTTY.PuTTY", Pin.At, Status.UpToDate)]
        [DataRow("Python {v} (64-bit)", "Python Software Foundation", "Python.Python.3.12", Pin.At, Status.UpToDate)]
        [DataRow("Python {v} (64-bit)", "Python Software Foundation", "Python.Python.3.13", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("qBittorrent", "The qBittorrent project", "qBittorrent.qBittorrent", Pin.At, Status.UpToDate)]
        // Another edition goes by the same name and publisher, so an older copy is a question, not an alert.
        [DataRow("qBittorrent", "The qBittorrent project", "qBittorrent.qBittorrent", Pin.Behind, Status.NeedsConfirmation)]
        [DataRow("ShareX", "ShareX Team", "ShareX.ShareX", Pin.At, Status.UpToDate)]
        [DataRow("Slack", "Slack Technologies Inc.", "SlackTechnologies.Slack", Pin.At, Status.UpToDate)]
        [DataRow("Steam", "Valve Corporation", "Valve.Steam", Pin.At, Status.UpToDate)]
        [DataRow("VLC media player", "VideoLAN", "VideoLAN.VLC", Pin.At, Status.UpToDate)]
        [DataRow("VLC media player", "VideoLAN", "VideoLAN.VLC", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("VLC media player", "VideoLAN", "VideoLAN.VLC", Pin.Ahead, Status.UpToDate)]
        [DataRow("Vivaldi", "Vivaldi Technologies AS.", "Vivaldi.Vivaldi", Pin.At, Status.UpToDate)]
        [DataRow("Vivaldi", "Vivaldi Technologies AS.", "Vivaldi.Vivaldi", Pin.Behind, Status.UpdateAvailable)]
        [DataRow("WinRAR {v} (64-bit)", "win.rar GmbH", "RARLab.WinRAR", Pin.At, Status.UpToDate)]
        [DataRow("WinSCP {v}", "Martin Prikryl", "WinSCP.WinSCP", Pin.At, Status.UpToDate)]
        [DataRow("Everything {v} (x64)", "voidtools", "voidtools.Everything", Pin.At, Status.UpToDate)]
        [DataRow("Everything {v} (x64)", "voidtools", "voidtools.Everything", Pin.Behind, Status.UpdateAvailable)]
        [DataTestMethod]
        public void KnownAnswers(string name, string publisher, string id, Pin pin, Status expected)
        {
            var package = SampleCatalogue.Shared[id];
            string version = Shift(string.IsNullOrEmpty(package.ListedMax) ? package.LatestVersion : package.ListedMax, pin);
            var app = new InstalledApp { Name = name.Replace("{v}", version), Publisher = publisher, ListedVersion = version };
            var result = Check(app);
            Assert.AreEqual(expected, result.Status, $"{version}: {result.Match.Package?.Id} {result.Match.Reason}; {result.Reason}");
            if (expected == Status.UpdateAvailable) Assert.AreEqual(package.LatestVersion, result.NewVersion);
        }

        [TestMethod]
        public void SomeoneElsesAppWithTheSameNameNeverAlerts()
        {
            foreach (var name in new[] { "Notion", "Git", "Everything", "Discord", "Steam" })
                NoAlert(new InstalledApp { Name = name, Publisher = "Somebody Else", ListedVersion = "0.0.1" });
        }

        [TestMethod]
        public void AProductCodeAloneIsNotEnough()
        {
            var app = new InstalledApp { Name = "Something Different", Publisher = "Somebody", ListedVersion = "0.1", ProductCode = "7-Zip" };
            Assert.AreEqual(Status.NeedsConfirmation, Check(app).Status);
        }

        [TestMethod]
        public void AProductCodeAndNameAreEnoughWithoutAPublisher()
        {
            string latest = SampleCatalogue.Shared["7zip.7zip"].LatestVersion;
            var app = new InstalledApp { Name = "7-Zip", ListedVersion = Shift(latest, Pin.Behind), ProductCode = "7-Zip" };
            Assert.AreEqual(Status.UpdateAvailable, Check(app).Status);
            Assert.AreEqual(Confidence.High, Check(app).Match.Confidence);
        }

        [TestMethod]
        public void AnAppThatUpdatedItselfIsNotOfferedAgain()
        {
            // The list entry is stale, but the program file is already the newest version.
            string latest = SampleCatalogue.Shared["Google.Chrome"].LatestVersion;
            var app = new InstalledApp { Name = "Google Chrome", Publisher = "Google LLC", ListedVersion = Shift(latest, Pin.Behind), FileVersion = latest };
            Assert.AreEqual(Status.UpToDate, Check(app).Status);
            app.FileVersion = Shift(latest, Pin.Behind);
            Assert.AreEqual(Status.UpdateAvailable, Check(app).Status);
        }

        [TestMethod]
        public void TwoNodeReleaseLinesThatBothFitAskFirst()
        {
            var node = SampleCatalogue.Shared["OpenJS.NodeJS"];
            var lts = SampleCatalogue.Shared["OpenJS.NodeJS.LTS"];
            var older = AppVersion.Parse(node.LatestVersion) < AppVersion.Parse(lts.LatestVersion) ? node : lts;
            NoAlert(new InstalledApp { Name = "Node.js", Publisher = "Node.js Foundation", ListedVersion = Shift(older.LatestVersion, Pin.Behind) });
        }

        [TestMethod]
        public void OnArmAnAppWithItsOwnArmPackageAsksFirst()
        {
            var app = new InstalledApp
            {
                Name = "Discord", Publisher = "Discord Inc.", ListedVersion = Shift(SampleCatalogue.Shared["Discord.Discord.arm64"].LatestVersion, Pin.Behind),
            };
            var result = Decider.Decide(app, new Matcher(SampleCatalogue.Shared, arm: true).Find(app));
            Assert.AreEqual(Status.NeedsConfirmation, result.Status);
        }

        [TestMethod]
        public void AnAppListedTwiceIsShownOnce()
        {
            string version = Shift(SampleCatalogue.Shared["Microsoft.Edge"].LatestVersion, Pin.Behind);
            InstalledApp Edge(InstallKind kind, string v) => new InstalledApp { Name = "Microsoft Edge", Publisher = "Microsoft Corporation", ListedVersion = v, Kind = kind };
            var program = Check(Edge(InstallKind.Desktop, version));
            var twin = Check(Edge(InstallKind.Sideloaded, version));
            var other = Check(Edge(InstallKind.Sideloaded, "1.0"));
            CollectionAssert.AreEqual(new[] { program, other }, Decider.WithoutTwins(new List<CheckResult> { twin, program, other }));
        }

        [DataRow("Mozilla Firefox (en-US)", "Mozilla Firefox")]
        [DataRow("Mozilla Firefox (de)", "Mozilla Firefox")]
        [DataRow("Vivaldi (Snapshot)", "Vivaldi (Snapshot)")]
        [DataRow("Tool (x86)", "Tool (x86)")]
        [DataTestMethod]
        public void LanguagesAreLeftOutOfShownNames(string listed, string shown) => Assert.AreEqual(shown, NameCleaner.Display(listed));

        [TestMethod]
        public void StoreAppsAreLeftToTheStore()
        {
            var app = new InstalledApp { Name = "Spotify", Publisher = "Spotify AB", ListedVersion = "1.0", Kind = InstallKind.StoreApp };
            Assert.AreEqual(Status.CantCheck, Check(app).Status);
        }

        [TestMethod]
        public void UnreadableVersionsAreNeverUpdates()
        {
            foreach (var version in new[] { null, "", "latest", "unknown", "20261023" })
                NoAlert(new InstalledApp { Name = "VLC media player", Publisher = "VideoLAN", ListedVersion = version });
        }

        /// <summary>Every package in the sample, installed at its newest version, under its own name.</summary>
        [TestMethod]
        public void NothingAtItsNewestVersionIsEverAnUpdate()
        {
            var wrong = new List<string>();
            foreach (var p in SampleCatalogue.Shared.ByAll())
            foreach (var publisher in p.Publishers)
            {
                string version = string.IsNullOrEmpty(p.ListedMax) ? p.LatestVersion : p.ListedMax;
                var app = new InstalledApp { Name = p.Name, Publisher = publisher, ListedVersion = version };
                // An Arm package can only be installed on an Arm PC.
                bool arm = p.Id.EndsWith(".arm64", StringComparison.OrdinalIgnoreCase);
                var r = Decider.Decide(app, new Matcher(SampleCatalogue.Shared, arm).Find(app));
                // The same program under its old ID, which has fallen behind: a real update.
                if (p.Id == "GIMP.GIMP" && r.Match.Package?.Id == "GIMP.GIMP.3") continue;
                if (r.Status == Status.UpdateAvailable) wrong.Add($"{p.Id} {version} -> {r.Match.Package.Id} {r.NewVersion}");
            }
            Assert.AreEqual(0, wrong.Count, string.Join("\n", wrong));
        }

        static void NoAlert(InstalledApp app)
        {
            var r = Check(app);
            Assert.AreNotEqual(Status.UpdateAvailable, r.Status, $"{app.Name} {app.ListedVersion}: {r.Match.Package?.Id}");
        }

        static CheckResult Check(InstalledApp app) => Decider.Decide(app, new Matcher(SampleCatalogue.Shared).Find(app));

        /// <summary>The version itself, or one a small step older or newer.</summary>
        static string Shift(string version, Pin pin)
        {
            if (pin == Pin.At) return version;
            var parts = AppVersion.Parse(version).Parts.Where(p => p.IsNumber).Select(p => long.Parse(p.Text)).ToList();
            if (pin == Pin.Ahead) { parts[parts.Count - 1]++; return string.Join(".", parts); }
            int i = parts.FindLastIndex(n => n > 0);
            parts[i]--;
            return string.Join(".", parts);
        }
    }
}
