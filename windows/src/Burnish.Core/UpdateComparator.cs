using System;

namespace Burnish.Core
{
    public enum Verdict
    {
        Newer,
        /// <summary>Newer, with a jump in the first number (5.x to 6.x) that may be a paid upgrade.</summary>
        NewerMajor,
        Same,
        /// <summary>The installed copy is ahead of the source. Never a downgrade.</summary>
        Older,
        /// <summary>Burnish can't tell. Never shown as an update.</summary>
        CantCompare,
    }

    /// <summary>Compares what's installed with what a source offers. The same rules as on the Mac.</summary>
    public static class UpdateComparator
    {
        public static Verdict Compare(string installed, string available)
        {
            AppVersion current = AppVersion.Parse(installed), latest = AppVersion.Parse(available);
            if (current == null || latest == null) return Verdict.CantCompare;
            if (latest.Equals(current)) return Verdict.Same;
            if (IsCompatible(latest, current))
                return latest > current ? (IsMajorUpgrade(current, latest) ? Verdict.NewerMajor : Verdict.Newer) : Verdict.Older;

            // Chromium-based apps put the engine's major first: Brave 155.1.97.57 is Brave 1.97.57.
            if (current.Parts.Count >= 4 && current.Major is long engine && engine >= 50 && engine <= 999 && latest.Parts.Count >= 3)
            {
                var own = current.Dropping(1);
                if (own != null && own.LeadingNumber == latest.LeadingNumber)
                    return latest.Equals(own) ? Verdict.Same : latest > own ? Verdict.Newer : Verdict.Older;
            }
            return Verdict.CantCompare;
        }

        public static bool IsNewer(Verdict v) => v == Verdict.Newer || v == Verdict.NewerMajor;

        /// <summary>
        /// Two versions use the same scheme when their first numbers are in the same range. This stops
        /// 8226 (a build) being read as newer than 8.2.26 (a version).
        /// </summary>
        public static bool IsCompatible(AppVersion a, AppVersion b)
        {
            double low = Math.Min(a.LeadingNumber, b.LeadingNumber), high = Math.Max(a.LeadingNumber, b.LeadingNumber);
            return high < 100 || (low >= 50 && high <= low * 2);
        }

        /// <summary>Rapid-release apps with big first numbers (155 to 156) and 0.x to 1.0 don't count.</summary>
        static bool IsMajorUpgrade(AppVersion from, AppVersion to) =>
            from.Major is long a && to.Major is long b && b > a && a >= 1 && b < 50;
    }
}
