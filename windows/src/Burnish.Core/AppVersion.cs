using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Burnish.Core
{
    /// <summary>
    /// A version string broken into comparable parts. The same rules as the Mac app's Version.swift:
    /// dotted numbers compare part by part and missing parts count as zero (1.2 == 1.2.0); pre-release
    /// tags sort below the release they precede, dev, alpha, beta, rc; other words compare
    /// alphabetically; strings that can't be read (latest, empty, odd characters) don't parse at all.
    /// </summary>
    public sealed class AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
    {
        public struct Part
        {
            /// <summary>Digits without leading zeros, or a lowercased word.</summary>
            public string Text;
            public bool IsNumber;
            /// <summary>The order of a known pre-release tag, or -1.</summary>
            public int Rank;
        }

        static readonly Dictionary<string, int> Ranks = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["dev"] = 0, ["devel"] = 0, ["develop"] = 0, ["development"] = 0, ["nightly"] = 0, ["canary"] = 0,
            ["snapshot"] = 0, ["internal"] = 0, ["test"] = 0,
            ["a"] = 1, ["alpha"] = 1,
            ["b"] = 2, ["beta"] = 2, ["eap"] = 2, ["ea"] = 2, ["pre"] = 2, ["preview"] = 2, ["prerelease"] = 2,
            ["rc"] = 3, ["cr"] = 3, ["candidate"] = 3,
        };

        /// <summary>Words that mark a release or a patch and carry no order of their own.</summary>
        static readonly HashSet<string> Neutral = new HashSet<string>(StringComparer.Ordinal)
        {
            "build", "r", "rev", "revision", "release", "final", "stable", "ga", "lts", "esr",
            "f", "p", "patch", "u", "update", "hotfix", "fix", "sp", "pl", "hf", "latest", "version", "ver", "v",
        };

        public string Raw { get; }
        public IReadOnlyList<Part> Parts { get; }

        readonly List<Part> telling;

        AppVersion(string raw, List<Part> parts) { Raw = raw; Parts = parts; telling = Telling(parts); }

        /// <summary>Zeros at the end or just before a word say nothing: 1.2.0-beta is 1.2-beta.</summary>
        static List<Part> Telling(List<Part> parts)
        {
            var kept = new List<Part>();
            for (int i = 0; i < parts.Count; i++)
            {
                int next = i;
                while (next < parts.Count && parts[next].IsNumber && parts[next].Text == "0") next++;
                if (i > 0 && next > i && (next == parts.Count || !parts[next].IsNumber)) i = next;
                if (i < parts.Count) kept.Add(parts[i]);
            }
            return kept;
        }

        /// <summary>The version, or null when it can't be read.</summary>
        public static AppVersion Parse(string text)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.Length == 0 || trimmed.Length > 100) return null;
            var parts = Split(StripPrefix(trimmed));
            if (parts == null || parts.Count == 0 || !parts[0].IsNumber) return null;
            return new AppVersion(trimmed, parts);
        }

        /// <summary>The first number, for shape checks. A double, so huge date-like numbers don't overflow.</summary>
        public double LeadingNumber => double.Parse(Parts[0].Text, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A beta, preview or the like.</summary>
        public bool IsEarly => Parts.Any(p => p.Rank >= 0);

        /// <summary>The first number, when it fits.</summary>
        public long? Major => Parts[0].Text.Length <= 18 ? long.Parse(Parts[0].Text) : (long?)null;

        /// <summary>True when the other version's parts start with all of this one's: 3.13 and 3.13.9.</summary>
        public bool IsPrefixOf(AppVersion other)
        {
            if (other == null || other.Parts.Count < Parts.Count) return false;
            for (int i = 0; i < Parts.Count; i++)
                if (Parts[i].IsNumber != other.Parts[i].IsNumber || Parts[i].Text != other.Parts[i].Text) return false;
            return true;
        }

        /// <summary>The parts after the first <paramref name="count"/>, or null when nothing numeric remains.</summary>
        internal AppVersion Dropping(int count)
        {
            var rest = Parts.Skip(count).ToList();
            if (rest.Count == 0 || !rest[0].IsNumber) return null;
            return new AppVersion(string.Join(".", rest.Select(p => p.Text)), rest);
        }

        public int CompareTo(AppVersion other)
        {
            if (other is null) return 1;
            int count = Math.Max(telling.Count, other.telling.Count);
            for (int i = 0; i < count; i++)
            {
                int c = Compare(i < telling.Count ? telling[i] : (Part?)null, i < other.telling.Count ? other.telling[i] : (Part?)null);
                if (c != 0) return c;
            }
            return 0;
        }

        /// <summary>
        /// Null means the version has ended. An ended version equals trailing zeros and beats any
        /// trailing word: a release beats its own pre-releases.
        /// </summary>
        static int Compare(Part? left, Part? right)
        {
            if (left == null && right == null) return 0;
            if (left == null) return -Compare(right, null);
            var l = left.Value;
            if (right == null) return !l.IsNumber ? -1 : l.Text == "0" ? 0 : 1;
            var r = right.Value;
            if (l.IsNumber != r.IsNumber) return l.IsNumber ? 1 : -1;
            if (l.IsNumber && l.Text.Length != r.Text.Length) return l.Text.Length < r.Text.Length ? -1 : 1;
            if (!l.IsNumber && l.Rank >= 0 && r.Rank >= 0) return l.Rank.CompareTo(r.Rank);
            return Math.Sign(string.CompareOrdinal(l.Text, r.Text));
        }

        public bool Equals(AppVersion other) => !(other is null) && CompareTo(other) == 0;
        public override bool Equals(object obj) => Equals(obj as AppVersion);
        public override string ToString() => Raw;

        public override int GetHashCode()
        {
            int hash = 17;
            foreach (var p in telling) hash = unchecked(hash * 31 + (p.Rank >= 0 ? p.Rank : StringComparer.Ordinal.GetHashCode(p.Text)));
            return hash;
        }

        public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
        public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;

        static string StripPrefix(string s)
        {
            if (s.StartsWith("version ", StringComparison.OrdinalIgnoreCase)) return s.Substring("version ".Length);
            if (s.Length > 1 && (s[0] == 'v' || s[0] == 'V') && IsDigit(s[1])) return s.Substring(1);
            return s;
        }

        static List<Part> Split(string s)
        {
            var parts = new List<Part>();
            var run = new StringBuilder();
            bool digits = false;

            void Flush()
            {
                if (run.Length == 0) return;
                string text = run.ToString();
                run.Clear();
                if (digits)
                {
                    text = text.TrimStart('0');
                    parts.Add(new Part { Text = text.Length == 0 ? "0" : text, IsNumber = true, Rank = -1 });
                    return;
                }
                text = text.ToLowerInvariant();
                if (Neutral.Contains(text)) return;
                parts.Add(new Part { Text = text, Rank = Ranks.TryGetValue(text, out int rank) ? rank : -1 });
            }

            foreach (char c in s)
            {
                if (IsDigit(c) || IsLetter(c))
                {
                    if (digits != IsDigit(c)) Flush();
                    digits = IsDigit(c);
                    run.Append(c);
                }
                else if (".-_+~ ".IndexOf(c) >= 0) Flush();
                else return null;
            }
            Flush();
            return parts;
        }

        static bool IsDigit(char c) => c >= '0' && c <= '9';
        static bool IsLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }
}
