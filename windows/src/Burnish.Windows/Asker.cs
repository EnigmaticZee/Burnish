using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>Asks the apps' own places for their newest versions, a few at a time.</summary>
    sealed class Asker : IAsk
    {
        // Until the Windows version is part of the main branch, its community file is on this one.
        const string CommunityAddress = "https://raw.githubusercontent.com/EnigmaticZee/Burnish/burnish-windows/windows/overrides/community-overrides.json";
        const int Most = 8 * 1024 * 1024, Together = 8;
        static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        readonly Updater updater = new Updater(new Pc());
        readonly object oneProgram = new object();

        static Asker() => ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, Together);

        /// <summary>The verdicts with everybody's answer in. Whoever hasn't answered in time is left out.</summary>
        public static List<CheckResult> Ask(List<CheckResult> results, Community community, Report report)
        {
            var finder = new OfferFinder(new Asker(), community, Pc.NativeChip());
            var waiting = new ConcurrentQueue<CheckResult>(results);
            var answers = new ConcurrentDictionary<CheckResult, (Offer Offer, string Trouble)>();
            var askers = Enumerable.Range(0, Together).Select(_ => Task.Factory.StartNew(() =>
            {
                while (waiting.TryDequeue(out var result)) answers[result] = (finder.Find(result, out string trouble), trouble);
            }, TaskCreationOptions.LongRunning)).ToArray();
            if (!Task.WaitAll(askers, Patience))
            {
                while (waiting.TryDequeue(out _)) { } // so the late ones stop after the app they are at
                report.Late = results.Count - answers.Count;
            }
            return results.Select(r =>
            {
                if (!answers.TryGetValue(r, out var answer)) return r;
                if (answer.Offer != null) return Decider.Decide(r.App, r.Match, answer.Offer);
                if (answer.Trouble != null && r.Status == Status.CantCheck) r.Reason = answer.Trouble;
                return r;
            }).ToList();
        }

        public byte[] Read(string address)
        {
            using (var response = Web.Open(address))
            using (var from = response.GetResponseStream())
            using (var to = new MemoryStream())
            {
                Web.Copy(from, to, Most);
                return to.ToArray();
            }
        }

        public string Forward(string address) => Web.Forward(address);
        public PackageDetails Newest(Package package) => updater.DetailsOf(package, package.LatestVersion);

        public string ElectronConfig(InstalledApp app)
        {
            string folder = FolderOf(app);
            string file = folder == null ? null : Path.Combine(folder, "resources", "app-update.yml");
            return file != null && File.Exists(file) && new FileInfo(file).Length < 65536 ? File.ReadAllText(file) : null;
        }

        /// <summary>Tauri's installer puts one program and its uninstaller together, so only those are read in full.</summary>
        public byte[] Program(InstalledApp app)
        {
            if (app.ProgramPath == null || app.Setup != SetupKind.Other) return null;
            string folder = Path.GetDirectoryName(app.ProgramPath);
            if (!File.Exists(Path.Combine(folder, "uninstall.exe")) || Directory.Exists(Path.Combine(folder, "locales"))) return null;
            long size = new FileInfo(app.ProgramPath).Length;
            if (size < 1024 * 1024 || size > 80 * 1024 * 1024) return null;
            lock (oneProgram) return File.ReadAllBytes(app.ProgramPath);
        }

        static string FolderOf(InstalledApp app)
        {
            string folder = app.ProgramPath != null ? Path.GetDirectoryName(app.ProgramPath) : app.Folder;
            return !string.IsNullOrEmpty(folder) && folder.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(folder) ? folder : null;
        }

        /// <summary>The community file, fetched at most once a day. The last copy does when that fails.</summary>
        public static Community CommunityFile(string folder)
        {
            string saved = Path.Combine(folder, "community.json");
            try
            {
                var age = File.Exists(saved) ? DateTime.UtcNow - File.GetLastWriteTimeUtc(saved) : TimeSpan.MaxValue;
                if (age < TimeSpan.Zero || age > TimeSpan.FromDays(1))
                {
                    try
                    {
                        var bytes = new Asker().Read(CommunityAddress);
                        Community.Read(bytes); // readable, or the last copy stays
                        Directory.CreateDirectory(folder);
                        File.WriteAllBytes(saved, bytes);
                    }
                    catch (Exception e) when (e is WebException || e is IOException || e is InvalidDataException) { /* tried again at the next check */ }
                }
                return File.Exists(saved) ? Community.Read(File.ReadAllBytes(saved)) : Community.None;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException) { return Community.None; }
        }
    }
}
