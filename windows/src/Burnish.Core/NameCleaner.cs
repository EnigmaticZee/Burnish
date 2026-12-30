using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Burnish.Core
{
    /// <summary>
    /// Reduces "Mozilla Firefox (x64 en-US)" to "mozillafirefox", the form WinGet's catalogue uses for
    /// names, so the two can be compared. Agrees with the catalogue's own form for 99.7% of its names
    /// (18,430 of 18,479 on 30 December 2026); the rest simply don't match.
    /// </summary>
    public static class NameCleaner
    {
        const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string Before = @"(?<![A-Za-z0-9])", After = @"(?![A-Za-z0-9])";

        static readonly Regex Is64 = new Regex(Before + @"(x64|amd64|x86[-_]64|64[- ]?bit)" + After, Ignore);
        static readonly Regex Is86 = new Regex(Before + @"(x86|32[- ]?bit)" + After, Ignore);
        static readonly Regex Language = new Regex(Before + @"[a-z]{2,3}(-[A-Z][a-z]{3})?-[A-Z]{2}" + After, RegexOptions.CultureInvariant);
        static readonly Regex Dotted = new Regex(Before + @"(version |release |ver\.? |v)?[0-9]+([._][0-9]+)+[A-Za-z0-9.+_-]*", Ignore);
        static readonly Regex Single = new Regex(Before + @"(version |release |v)[0-9]+" + After, Ignore);
        static readonly Regex Bracketed = new Regex(@"\([^()]*\)|\[[^\[\]]*\]", Ignore);
        static readonly Regex Company = new Regex(
            @"[\s,]+(incorporated|inc|llc|l\.l\.c|ltd|limited|corporation|corp|company|co|gmbh|ag|s\.?a|s\.?r\.?l|s\.?r\.?o|b\.?v|ab|oy|as|a/s|kg|plc|pty|pte|foundation e\.?v|e\.?v|sp\. z o\.?o)\.?(?=[\s,]|$).*$", Ignore);

        public static string Name(string name)
        {
            string s = name ?? "";
            foreach (var r in new[] { Is64, Is86, Language, Dotted, Single, Bracketed }) s = r.Replace(s, " ");
            s = Letters(s);
            return s.Length > 0 ? s : Letters(name ?? "");
        }

        public static string Publisher(string publisher)
        {
            string s = Letters(Company.Replace(publisher ?? "", ""));
            return s.Length > 0 ? s : Letters(publisher ?? "");
        }

        static readonly Regex NamedLanguage = new Regex(@"\((?:(?:x64|x86|arm64|aarch64) )?([a-z]{2,3}(?:-[A-Za-z]{2,4})?)\)", RegexOptions.CultureInvariant);

        /// <summary>The language in an installed app's name: "de" in "Mozilla Firefox (x64 de)", or null.</summary>
        public static string LanguageOf(string name)
        {
            var m = NamedLanguage.Match(name ?? "");
            return m.Success ? m.Groups[1].Value : null;
        }

        static readonly Regex TrailingLanguage = new Regex(@"\s*\([a-z]{2}(-[A-Z]{2})?\)$", RegexOptions.CultureInvariant);

        /// <summary>A catalogue name as people say it: "Mozilla Firefox" for "Mozilla Firefox (en-US)".</summary>
        public static string Display(string name) => TrailingLanguage.Replace(name, "");

        static readonly string[] ChannelWords =
            { "beta", "dev", "nightly", "canary", "alpha", "preview", "insiders", "insider", "esr", "lts", "eap", "rc", "sxs", "prerelease", "unstable", "snapshot" };

        /// <summary>Words that say a copy isn't the ordinary stable one: Beta, Canary, ESR…</summary>
        public static HashSet<string> Channels(params string[] names) => new HashSet<string>(
            names.SelectMany(n => Regex.Split(n ?? "", "[^A-Za-z]+")).Select(w => w.ToLowerInvariant()).Where(w => ChannelWords.Contains(w)));

        static string Letters(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }
}
