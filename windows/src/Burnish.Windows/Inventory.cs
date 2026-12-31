using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Burnish.Core;
using Microsoft.Win32;

namespace Burnish.Windows
{
    /// <summary>
    /// Lists the apps on this PC the way Windows' own Settings does: the uninstall entries (all users
    /// 64-bit, all users 32-bit, this user) and the installed app packages. Read only.
    /// </summary>
    public static class Inventory
    {
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        /// <param name="problems">Places that couldn't be read, in plain words.</param>
        public static List<InstalledApp> Read(List<string> problems)
        {
            var apps = new List<InstalledApp>();
            var upgradeCodes = UpgradeCodes(problems);
            foreach (var (hive, view) in new[]
            {
                (RegistryHive.LocalMachine, RegistryView.Registry64),
                (RegistryHive.LocalMachine, RegistryView.Registry32),
                (RegistryHive.CurrentUser, RegistryView.Default),
            })
            {
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(hive, view))
                    using (var list = root.OpenSubKey(Uninstall))
                    {
                        if (list == null) continue;
                        foreach (var name in list.GetSubKeyNames())
                        {
                            // One locked or half removed entry must not hide every app after it.
                            try
                            {
                                using (var key = list.OpenSubKey(name))
                                    if (key != null && FromKey(name, key, upgradeCodes, hive, view) is InstalledApp app) apps.Add(app);
                            }
                            catch (Exception e) when (IsUnreadable(e)) { problems.Add($"Couldn't read the app entry {name}: {e.Message}"); }
                        }
                    }
                }
                catch (Exception e) when (IsUnreadable(e))
                {
                    problems.Add($"Couldn't read the app list for {hive} ({view}): {e.Message}");
                }
            }
            apps.AddRange(Packages(problems));
            // An app can be listed twice, for example in both the 64-bit and the 32-bit list.
            return apps.GroupBy(a => (a.Name, a.Version, a.Kind)).Select(g => g.OrderByDescending(a => a.FileVersion != null).First())
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool IsUnreadable(Exception e) => e is UnauthorizedAccessException || e is IOException || e is System.Security.SecurityException;

        /// <summary>Burnish itself, as its installer lists it. It has a way of its own to update.</summary>
        const string Itself = "{5F0C6C1B-7C0E-4B0A-9A53-3B8C5C1E7D42}_is1";

        static InstalledApp FromKey(string code, RegistryKey key, Dictionary<string, string> upgradeCodes, RegistryHive hive, RegistryView view)
        {
            string Text(string name) => (key.GetValue(name) as string)?.Trim();
            string display = Text("DisplayName");
            if (string.IsNullOrEmpty(display) || code == Itself) return null;
            // Parts of other apps, and Windows' own updates.
            if (key.GetValue("SystemComponent") is int hidden && hidden == 1) return null;
            if (!string.IsNullOrEmpty(Text("ParentKeyName"))) return null;
            string release = Text("ReleaseType") ?? "";
            if (release.EndsWith("Update", StringComparison.OrdinalIgnoreCase) || release.Equals("Hotfix", StringComparison.OrdinalIgnoreCase)) return null;

            string program = ProgramPath(Text("DisplayIcon"));
            var (iconPath, iconIndex) = IconPath(Text("DisplayIcon") ?? InstallerSays(code, "ProductIcon"));
            var setup = key.GetValue("WindowsInstaller") is int msi && msi == 1 ? SetupKind.Msi : code.EndsWith("_is1", StringComparison.OrdinalIgnoreCase) ? SetupKind.Inno
                : key.GetValue("BundleCachePath") != null || key.GetValue("BundleVersion") != null ? SetupKind.Burn : SetupKind.Other;
            bool forEveryone = hive == RegistryHive.LocalMachine;
            return new InstalledApp
            {
                Name = display,
                Publisher = Text("Publisher") ?? "",
                ListedVersion = Text("DisplayVersion"),
                FileVersion = FileVersion(program),
                ProgramPath = program,
                PackagePath = setup == SetupKind.Msi ? InstallerSays(code, "LocalPackage") : null,
                Folder = Text("InstallLocation")?.Trim('"') is string place && place.Length > 0 ? place : null,
                IconPath = iconPath,
                IconIndex = iconIndex,
                ProductCode = code,
                UpgradeCode = upgradeCodes.TryGetValue(code.ToUpperInvariant(), out var upgrade) ? upgrade : null,
                Kind = InstallKind.Desktop,
                Setup = setup,
                ForEveryone = forEveryone,
                Chip = (setup == SetupKind.Msi && forEveryone ? null : Pc.ChipOf(program)) ?? (forEveryone ? ChipOf(view, setup) : null),
            };
        }

        /// <summary>What the list an app is in says about its chip. Only 64-bit apps are in the 64-bit list; the other one holds some of both.</summary>
        static string ChipOf(RegistryView view, SetupKind setup) =>
            view == RegistryView.Registry32 ? (setup == SetupKind.Msi ? "x86" : null) : Pc.NativeChip() == "x64" ? "x64" : null;

        /// <summary>What Windows Installer keeps for a product: its icon, as Chrome and others don't name one themselves, or its installer.</summary>
        static string InstallerSays(string code, string property)
        {
            if (code.Length != 38 || code[0] != '{') return null;
            var text = new StringBuilder(1024);
            int length = text.Capacity;
            return MsiGetProductInfo(code, property, text, ref length) == 0 && text.Length > 0 ? text.ToString() : null;
        }

        [DllImport("msi.dll", CharSet = CharSet.Unicode, EntryPoint = "MsiGetProductInfoW")]
        static extern uint MsiGetProductInfo(string product, string property, StringBuilder value, ref int length);

        /// <summary>Splits "C:\App\app.exe,2" into the file and the icon's place in it.</summary>
        internal static (string Path, int Index) IconPath(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return (null, 0);
            string path = Environment.ExpandEnvironmentVariables(icon).Trim();
            int index = 0, comma = path.LastIndexOf(',');
            if (comma > 0 && int.TryParse(path.Substring(comma + 1).Trim(), out index)) path = path.Substring(0, comma);
            return (path.Trim().Trim('"'), index);
        }

        /// <summary>The program an entry's icon comes from, or null when that isn't the app itself.</summary>
        internal static string ProgramPath(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return null;
            string path = IconPath(icon).Path;
            if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            string file = path.Substring(path.LastIndexOf('\\') + 1).ToLowerInvariant();
            // An installer's own version says nothing about the app's.
            if (new[] { "unins", "setup", "install", "msiexec", "update" }.Any(file.Contains)) return null;
            try { return File.Exists(path) ? path : null; }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is NotSupportedException) { return null; }
        }

        static string FileVersion(string path)
        {
            if (path == null) return null;
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                // The product version is what people see; some apps put words in it, so fall back.
                foreach (var text in new[] { info.ProductVersion, info.FileVersion })
                    if (AppVersion.Parse(text) != null) return text.Trim();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return null;
        }

        /// <summary>Windows Installer's upgrade codes, by product code: {GUID} to {GUID}.</summary>
        static Dictionary<string, string> UpgradeCodes(List<string> problems)
        {
            var codes = new Dictionary<string, string>();
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UpgradeCodes"))
                {
                    if (list == null) return codes;
                    foreach (var packedUpgrade in list.GetSubKeyNames())
                        using (var key = list.OpenSubKey(packedUpgrade))
                            foreach (var packedProduct in key?.GetValueNames() ?? new string[0])
                                if (Unpack(packedProduct) is string product && Unpack(packedUpgrade) is string upgrade) codes[product] = upgrade;
                }
            }
            catch (Exception e) when (IsUnreadable(e))
            {
                problems.Add("Couldn't read Windows Installer's upgrade codes: " + e.Message);
            }
            return codes;
        }

        /// <summary>Windows Installer stores {GUID}s with their digits shuffled and no punctuation.</summary>
        public static string Unpack(string packed)
        {
            if (packed == null || packed.Length != 32 || !packed.All(Uri.IsHexDigit)) return null;
            string Reverse(int start, int length) => new string(packed.Substring(start, length).Reverse().ToArray());
            string pairs = string.Concat(Enumerable.Range(0, 8).Select(i => Reverse(16 + i * 2, 2)));
            return $"{{{Reverse(0, 8)}-{Reverse(8, 4)}-{Reverse(12, 4)}-{pairs.Substring(0, 4)}-{pairs.Substring(4)}}}".ToUpperInvariant();
        }

        /// <summary>Reads one property by name. C#'s "dynamic" would do it too, but keeps several megabytes loaded for good.</summary>
        static object Get(object from, string name)
        {
            var type = from.GetType();
            return type.GetProperty(name) is PropertyInfo property ? property.GetValue(from) : type.GetField(name).GetValue(from);
        }

        /// <summary>Store and sideloaded app packages for this user, through Windows' package manager.</summary>
        static IEnumerable<InstalledApp> Packages(List<string> problems)
        {
            var apps = new List<InstalledApp>();
            try
            {
                var type = Type.GetType("Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType=WindowsRuntime", true);
                object manager = Activator.CreateInstance(type);
                var packages = (IEnumerable)type.GetMethod("FindPackagesForUser", new[] { typeof(string) }).Invoke(manager, new object[] { "" });
                foreach (object package in packages)
                {
                    try
                    {
                        if ((bool)Get(package, "IsFramework") || (bool)Get(package, "IsResourcePackage") || (bool)Get(package, "IsBundle")) continue;
                        string signedBy = Get(package, "SignatureKind").ToString();
                        if (signedBy == "System") continue; // part of Windows
                        object id = Get(package, "Id"), v = Get(id, "Version");
                        string logo = null;
                        try { logo = ((Uri)Get(package, "Logo"))?.LocalPath; } catch (Exception) { /* no picture, so the plain icon is used */ }
                        apps.Add(new InstalledApp
                        {
                            Name = (string)Get(package, "DisplayName"),
                            Publisher = (string)Get(package, "PublisherDisplayName"),
                            ListedVersion = $"{Get(v, "Major")}.{Get(v, "Minor")}.{Get(v, "Build")}.{Get(v, "Revision")}",
                            FamilyName = (string)Get(id, "FamilyName"),
                            IconPath = logo,
                            Kind = signedBy == "Store" ? InstallKind.StoreApp : InstallKind.Sideloaded,
                        });
                    }
                    catch (Exception) { /* a package that is half removed has no name to read */ }
                }
            }
            catch (Exception e)
            {
                problems.Add("Couldn't list Microsoft Store apps: " + e.Message);
            }
            return apps.Where(a => !string.IsNullOrWhiteSpace(a.Name));
        }
    }
}
