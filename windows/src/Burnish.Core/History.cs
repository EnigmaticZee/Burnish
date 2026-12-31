using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Burnish.Core
{
    /// <summary>A version an app had, and what it takes to put it back.</summary>
    [DataContract]
    public sealed class PastVersion
    {
        [DataMember] public string Version { get; set; }
        /// <summary>What Windows' list and the program itself said, to recognise it by afterwards.</summary>
        [DataMember] public string Listed { get; set; }
        [DataMember] public string File { get; set; }
        /// <summary>Who had signed it, or null.</summary>
        [DataMember] public string Company { get; set; }
        /// <summary>When Burnish installed it; null when somebody else did.</summary>
        [DataMember] public DateTime? Since { get; set; }
        [DataMember] public string Page { get; set; }
        /// <summary>The installer Burnish used. Its file may still be on this PC, but its address may have moved on to a newer version.</summary>
        [DataMember] public Installer Used { get; set; }
        /// <summary>The catalogue's installer of exactly this version, which can be downloaded again.</summary>
        [DataMember] public Installer Again { get; set; }

        /// <summary>The installer that puts this version back over the one that's here, or null.</summary>
        public Installer WayBack(InstalledApp app, Func<string, bool> isKept)
        {
            // This kind has a rule against older versions built in.
            if (app.Setup == SetupKind.Burn || !UpdateComparator.IsNewer(UpdateComparator.Compare(Version, app.Version))) return null;
            var way = Used != null && isKept(Used.Checksum) ? Used : Again;
            return way != null && way.IsMsi == (app.Setup == SetupKind.Msi) ? way : null;
        }

        internal bool IsSame(string version) => version == Version || UpdateComparator.Compare(version, Version) == Verdict.Same;
    }

    /// <summary>The versions apps had before Burnish updated them, in one small file on this PC.</summary>
    [DataContract]
    public sealed class History
    {
        const int Most = 5; // for each app

        [DataMember] public Dictionary<string, List<PastVersion>> Apps { get; private set; } = new Dictionary<string, List<PastVersion>>();

        [OnDeserialized]
        void Repair(StreamingContext context)
        {
            Apps = (Apps ?? new Dictionary<string, List<PastVersion>>()).Where(a => a.Value != null)
                .ToDictionary(a => a.Key, a => a.Value.Where(v => !string.IsNullOrEmpty(v?.Version)).ToList());
            foreach (var version in Apps.Values.SelectMany(v => v))
            {
                if (version.Used?.IsWhole == false) version.Used = null;
                if (version.Again?.IsWhole == false) version.Again = null;
            }
        }

        // One person's copy and everyone's can be on the same PC.
        static string KeyOf(CheckResult result) => Choices.KeyOf(result) + (result.App.ForEveryone ? "" : "|me");

        /// <summary>Newest first.</summary>
        public List<PastVersion> Of(CheckResult result) => Apps.TryGetValue(KeyOf(result), out var versions) ? Enumerable.Reverse(versions).ToList() : new List<PastVersion>();

        /// <summary>Who signed the installer Burnish itself put the copy that's here in with, or null when it didn't or nobody had.</summary>
        public string SignerOf(CheckResult result)
        {
            var last = Of(result).FirstOrDefault();
            return last?.Since != null && last.IsSame(result.App.Version) ? last.Company : null;
        }

        /// <summary>Notes what an update, or going back, replaced and put there.</summary>
        public void Add(CheckResult result, Outcome outcome, DateTime when)
        {
            if (outcome.Before == null || outcome.Now == null) return;
            if (!Apps.TryGetValue(KeyOf(result), out var versions)) Apps[KeyOf(result)] = versions = new List<PastVersion>();
            var before = outcome.Before;
            var known = versions.LastOrDefault(v => v.IsSame(before.Version));
            if (known == null) versions.Add(before);
            else
            {
                known.Listed = before.Listed;
                known.File = before.File;
                known.Company = before.Company;
                known.Again = known.Again ?? before.Again;
            }
            versions.RemoveAll(v => v.IsSame(outcome.Now.Version));
            outcome.Now.Since = when;
            versions.Add(outcome.Now);
            if (versions.Count > Most) versions.RemoveRange(0, versions.Count - Most);
        }

        public static History Load(string path) => SavedFile.Load<History>(path);
        public void Save(string path) => SavedFile.Save(this, path);
    }
}
