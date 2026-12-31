using System;
using System.Collections.Generic;
using System.Linq;

namespace Burnish.Core
{
    /// <summary>The PC an update is for.</summary>
    public sealed class PcFacts
    {
        public string Chip = "x64";
        public Version Windows = new Version(10, 0, 19045, 0);
        public string Language = "en-US";
        /// <summary>Burnish itself was started as administrator.</summary>
        public bool IsAdmin;
    }

    /// <summary>
    /// Picks the download that replaces the installed copy: the same kind of installer, for the same chip and
    /// the same people. Anything else would leave a second copy beside the first, so then there is no answer.
    /// </summary>
    public static class InstallerChoice
    {
        static readonly string[] Known = { "msi", "wix", "inno", "nullsoft", "burn", "exe" };

        /// <param name="why">Why there is none, in plain words.</param>
        public static Installer Choose(InstalledApp app, PackageDetails details, PcFacts pc, out string why)
        {
            why = "The catalogue only offers it as a kind of download Burnish can't install";
            var left = details.Installers.Where(i => Known.Contains(i.Type)).ToList();
            if (left.Count == 0) return null;

            why = "It was put on this PC with a different kind of installer than the new version has";
            left = left.Where(i => Fits(app.Setup, i)).ToList();
            if (left.Count == 0) return null;

            why = app.ForEveryone ? "The new version only installs for one person, and yours is installed for everyone" : "The new version only installs for everyone, and yours is installed just for you";
            left = left.Where(i => i.Scope.Length == 0 || i.Scope == (app.ForEveryone ? "machine" : "user")).ToList();
            if (left.Count == 0) return null;

            why = "The new version needs a newer Windows";
            left = left.Where(i => i.MinimumWindows.Length == 0 || (Version.TryParse(i.MinimumWindows, out var least) && least <= pc.Windows)).ToList();
            if (left.Count == 0) return null;

            why = "The new version doesn't run on this PC's chip";
            left = left.Where(i => Runs(i.Chip, pc.Chip)).ToList();
            if (left.Count == 0) return null;

            why = "Burnish can't tell which of its downloads fits the copy you have";
            var chips = left.Select(i => i.Chip).Where(c => c != "neutral").Distinct().ToList();
            if (app.Chip != null && chips.Contains(app.Chip)) left = left.Where(i => i.Chip == app.Chip || i.Chip == "neutral").ToList();
            // A maker who offers one chip only often labels the installer, not the app: "x86" for a 64-bit app.
            else if (chips.Count > 1 || (app.Chip != null && chips.Count == 1 && chips[0] != "x86")) return null;

            left = Prefer(left, i => i.Chip == app.Chip);
            left = Prefer(left, i => app.ProductCode != null && i.Codes.Contains(app.ProductCode, StringComparer.OrdinalIgnoreCase));
            if (left.Select(i => i.Language).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                foreach (var language in new[] { NameCleaner.LanguageOf(app.Name), pc.Language, "en-US" })
                {
                    if (string.IsNullOrEmpty(language)) continue;
                    var same = left.Where(i => i.Language.Equals(language, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (same.Count == 0) same = left.Where(i => i.Language.Length > 0 && Start(i.Language) == Start(language)).ToList();
                    if (same.Count > 0) { left = same; break; }
                }
            why = "";
            return left[0];
        }

        static string Start(string language) => language.Split('-')[0].ToLowerInvariant();

        static bool Fits(SetupKind setup, Installer i)
        {
            switch (setup)
            {
                case SetupKind.Msi: return i.IsMsi;
                case SetupKind.Inno: return i.Type == "inno";
                case SetupKind.Burn: return i.Type == "burn" || i.Type == "exe";
                default: return i.Type == "nullsoft" || i.Type == "exe";
            }
        }

        static bool Runs(string chip, string pc) => chip == "neutral" || chip == "x86" || chip == pc || (chip == "x64" && pc == "arm64");

        static List<Installer> Prefer(List<Installer> found, Func<Installer, bool> passes)
        {
            var kept = found.Where(passes).ToList();
            return kept.Count > 0 ? kept : found;
        }
    }
}
