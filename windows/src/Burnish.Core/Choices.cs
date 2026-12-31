using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Burnish.Core
{
    /// <summary>What to do when one app has an update.</summary>
    public enum Policy { Ask, Install, Never }

    [DataContract]
    public sealed class FirstSeen
    {
        [DataMember] public string Version { get; set; }
        [DataMember] public DateTime When { get; set; }
    }

    public enum Look { SameAsWindows, Pale, Dark }

    /// <summary>Where an app belongs in the window.</summary>
    public enum Place { Update, Question, Skipped, UpToDate, CantCheck }

    /// <summary>
    /// Everything the person has chosen, kept in one small file on this PC: the settings, the updates
    /// they skipped and the questions they answered.
    /// </summary>
    [DataContract]
    public sealed class Choices
    {
        /// <summary>0 means only when asked.</summary>
        [DataMember] public int CheckEveryHours { get; set; }
        [DataMember] public bool Notify { get; set; }
        [DataMember] public Look Look { get; set; }
        /// <summary>Lets the desktop show softly through the window, on Windows 11.</summary>
        [DataMember] public bool Glass { get; set; }
        [DataMember] public bool KeepBurnishUpdated { get; set; }
        /// <summary>Burnish runs verified installers itself, or opens each one. Null until it has been asked.</summary>
        [DataMember] public bool? RunInstallers { get; set; }
        [DataMember] public bool UpdateWithoutAsking { get; set; }
        [DataMember] public int WaitDays { get; set; }
        [DataMember] public bool KeepOldVersions { get; set; }
        [DataMember] public bool CommunityFixes { get; set; }

        /// <summary>By app: the version that was skipped.</summary>
        [DataMember] public Dictionary<string, string> Skipped { get; private set; }
        /// <summary>By app: the package the person said it is.</summary>
        [DataMember] public Dictionary<string, string> Confirmed { get; private set; }
        /// <summary>Apps whose question was answered with "leave it alone".</summary>
        [DataMember] public HashSet<string> LeftAlone { get; private set; }
        [DataMember] public Dictionary<string, Policy> Policies { get; private set; }
        /// <summary>By app: the version last mentioned in a notification.</summary>
        [DataMember] public Dictionary<string, string> Announced { get; private set; }
        [DataMember] public DateTime LastAnnounced { get; set; }
        /// <summary>By app: the update it has, and when Burnish first saw it.</summary>
        [DataMember] public Dictionary<string, FirstSeen> Seen { get; private set; }
        /// <summary>By app: the version that failed when Burnish installed it without asking. It isn't tried that way again.</summary>
        [DataMember] public Dictionary<string, string> Failed { get; private set; }
        /// <summary>When Burnish last looked for a newer Burnish.</summary>
        [DataMember] public DateTime LookedForBurnish { get; set; }
        /// <summary>The newer Burnish the person has been told about.</summary>
        [DataMember] public string ToldAboutBurnish { get; set; }
        [DataMember] public DateTime? LastChecked { get; set; }

        public Choices() => SetDefaults(default);

        // Reading a file skips the constructor, so anything the file doesn't mention gets its default here.
        [OnDeserializing]
        void SetDefaults(StreamingContext context)
        {
            CheckEveryHours = 24;
            Notify = KeepBurnishUpdated = KeepOldVersions = CommunityFixes = true;
            WaitDays = 3;
            Skipped = new Dictionary<string, string>();
            Confirmed = new Dictionary<string, string>();
            LeftAlone = new HashSet<string>();
            Policies = new Dictionary<string, Policy>();
            Announced = new Dictionary<string, string>();
            // Not DateTime.MinValue: saving that fails in every time zone ahead of UTC.
            LastAnnounced = LookedForBurnish = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Seen = new Dictionary<string, FirstSeen>();
            Failed = new Dictionary<string, string>();
        }

        /// <summary>A file changed by hand can hold nothing where a list belongs, or a time that makes no sense.</summary>
        [OnDeserialized]
        void Repair(StreamingContext context)
        {
            Skipped = Skipped ?? new Dictionary<string, string>();
            Confirmed = Confirmed ?? new Dictionary<string, string>();
            LeftAlone = LeftAlone ?? new HashSet<string>();
            Policies = Policies ?? new Dictionary<string, Policy>();
            Announced = Announced ?? new Dictionary<string, string>();
            Seen = Seen ?? new Dictionary<string, FirstSeen>();
            Failed = Failed ?? new Dictionary<string, string>();
            if (WaitDays < 1 || WaitDays > 365) WaitDays = 3;
            if (CheckEveryHours < 0 || CheckEveryHours > 24 * 365) CheckEveryHours = 24;
        }

        /// <summary>
        /// The same app keeps the same key after an update. Product codes don't: many installers get a
        /// new one with every version.
        /// </summary>
        static string KeyOf(InstalledApp app) => NameCleaner.Name(app.Name) + "|" + NameCleaner.Publisher(app.Publisher);

        /// <summary>
        /// The package, when Burnish is sure of it: Python 3.12 and 3.13 have one name and maker between them,
        /// and skipping an update to one says nothing about the other.
        /// </summary>
        public static string KeyOf(CheckResult result) => result.Match.CanRaiseAlert ? result.Match.Package.Id : KeyOf(result.App);

        /// <summary>What a check found, with the person's answers put in.</summary>
        public List<CheckResult> Apply(IEnumerable<CheckResult> found) => Decider.WithoutTwins(found.Select(r =>
        {
            var match = Answer(r.App, r.Match);
            return match == r.Match ? r : Decider.Decide(r.App, match, LeftAlone.Contains(KeyOf(r.App)) ? null : r.Offer);
        }).ToList());

        /// <summary>Uses the person's answer when Burnish wasn't sure. A sure match is never changed.</summary>
        public Match Answer(InstalledApp app, Match match)
        {
            if (match.IsFromCommunity ? match.Candidates.Count == 0 : match.CanRaiseAlert || match.Package == null) return match;
            string key = KeyOf(app);
            if (LeftAlone.Contains(key)) return new Match { Reason = "You asked Burnish to leave it alone" };
            if (Confirmed.TryGetValue(key, out var id) && match.Candidates.FirstOrDefault(p => p.Id == id) is Package chosen)
                return new Match { Package = chosen, Confidence = Confidence.High, Reason = "You said this is the one" };
            return match;
        }

        public Place PlaceOf(CheckResult result)
        {
            switch (result.Status)
            {
                case Status.UpToDate: return Place.UpToDate;
                case Status.NeedsConfirmation: return Place.Question;
                case Status.UpdateAvailable: return IsQuiet(result) ? Place.Skipped : Place.Update;
                default: return Place.CantCheck;
            }
        }

        bool IsQuiet(CheckResult result)
        {
            if (PolicyOf(result) == Policy.Never) return true;
            if (!Skipped.TryGetValue(KeyOf(result), out var version)) return false;
            if (version == result.NewVersion) return true;
            // Anything newer than the skipped version shows again.
            var verdict = UpdateComparator.Compare(version, result.NewVersion);
            return verdict == Verdict.Same || verdict == Verdict.Older;
        }

        public Policy PolicyOf(CheckResult result) => Policies.TryGetValue(KeyOf(result), out var policy) ? policy : Policy.Ask;

        public void SetPolicy(CheckResult result, Policy policy)
        {
            if (policy == Policy.Ask) Policies.Remove(KeyOf(result));
            else Policies[KeyOf(result)] = policy;
        }

        public void Skip(CheckResult result) => Skipped[KeyOf(result)] = result.NewVersion;

        /// <summary>
        /// Skips the version somebody just went back from. Windows' list and the catalogue can number one version in two
        /// ways, and updates are counted the catalogue's way.
        /// </summary>
        public void SkipAfterGoingBack(CheckResult result)
        {
            var package = result.Match.CanRaiseAlert ? result.Match.Package : null;
            Skipped[KeyOf(result)] = result.Status == Status.UpToDate && !string.IsNullOrEmpty(package?.ListedMax) && !string.IsNullOrEmpty(package.LatestVersion) ? package.LatestVersion : result.App.Version;
        }

        /// <summary>Undoes Skip and Never tell me.</summary>
        public void BringBack(CheckResult result)
        {
            Skipped.Remove(KeyOf(result));
            if (PolicyOf(result) == Policy.Never) SetPolicy(result, Policy.Ask);
        }

        public void Confirm(InstalledApp app, Package package)
        {
            Confirmed[KeyOf(app)] = package.Id;
            LeftAlone.Remove(KeyOf(app));
        }

        public void LeaveAlone(InstalledApp app)
        {
            LeftAlone.Add(KeyOf(app));
            Confirmed.Remove(KeyOf(app));
        }

        public bool WasAnswered(InstalledApp app) => LeftAlone.Contains(KeyOf(app)) || Confirmed.ContainsKey(KeyOf(app));

        public void AskAgain(InstalledApp app)
        {
            LeftAlone.Remove(KeyOf(app));
            Confirmed.Remove(KeyOf(app));
        }

        public bool IsCheckDue(DateTime? last, DateTime now) =>
            CheckEveryHours > 0 && (last == null || now < last || now - last >= TimeSpan.FromHours(CheckEveryHours));

        // ---- Updating without asking ----

        /// <summary>Notes when each update first showed up, for the wait of those that come without a date. True when something changed.</summary>
        public bool See(IEnumerable<CheckResult> updates, DateTime now)
        {
            var seen = new Dictionary<string, FirstSeen>();
            foreach (var u in updates)
                seen[KeyOf(u)] = Seen.TryGetValue(KeyOf(u), out var before) && before?.Version == u.NewVersion && before.When <= now ? before : new FirstSeen { Version = u.NewVersion, When = now };
            bool changed = seen.Count != Seen.Count || seen.Any(s => !Seen.TryGetValue(s.Key, out var before) || before != s.Value);
            Seen = seen;
            return changed;
        }

        /// <summary>What "update --all" takes: nothing that was skipped, that Burnish can't install, or that is a major upgrade, which may cost money.</summary>
        public bool IsInUpdateAll(CheckResult result) => PlaceOf(result) == Place.Update && !result.IsTool && !result.IsMajorUpgrade && !(result.UsesOffer && !result.Offer.CanInstall);

        /// <summary>Whether Burnish will install this by itself, now or once it has been out long enough. Never a major upgrade, which may cost money.</summary>
        public bool WillInstall(CheckResult result) => PlaceOf(result) == Place.Update && !result.IsMajorUpgrade && !(result.UsesOffer && !result.Offer.CanInstall)
            && (PolicyOf(result) == Policy.Install || (UpdateWithoutAsking && RunInstallers == true))
            && !(Failed.TryGetValue(KeyOf(result), out var failed) && failed == result.NewVersion);

        /// <param name="released">The day it came out, when its source says so.</param>
        public bool IsTimeToInstall(CheckResult result, DateTime? released, DateTime now) => WillInstall(result)
            && (released ?? (Seen.TryGetValue(KeyOf(result), out var seen) ? seen.When : now)) <= now.AddDays(-WaitDays);

        public void Fail(CheckResult result) => Failed[KeyOf(result)] = result.NewVersion;

        /// <summary>Once a day, on top of whenever somebody asks.</summary>
        public bool IsTimeToLookForBurnish(DateTime now) => KeepBurnishUpdated && (now < LookedForBurnish || now - LookedForBurnish >= TimeSpan.FromHours(24));

        /// <summary>The updates worth a notification: at most one a day, and never the same version twice.</summary>
        public List<CheckResult> TakeNews(IEnumerable<CheckResult> updates, DateTime now)
        {
            var none = new List<CheckResult>();
            if (!Notify || (now >= LastAnnounced && now - LastAnnounced < TimeSpan.FromHours(24))) return none;
            var news = updates.Where(u => !Announced.TryGetValue(KeyOf(u), out var said) || said != u.NewVersion).ToList();
            if (news.Count == 0) return none;
            foreach (var u in news) Announced[KeyOf(u)] = u.NewVersion;
            LastAnnounced = now;
            return news;
        }

        /// <summary>Reads the saved choices. A damaged file is put aside, not deleted, and the defaults are used.</summary>
        public static Choices Load(string path) => SavedFile.Load<Choices>(path);
        public void Save(string path) => SavedFile.Save(this, path);
    }
}
