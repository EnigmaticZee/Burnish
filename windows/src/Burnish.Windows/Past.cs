using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>What Burnish updated before, and the installers it kept for going back.</summary>
    public static class Past
    {
        static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
        const long Room = 3L * 1024 * 1024 * 1024;

        static string List => Path.Combine(Checker.DataFolder, "history.json");
        static string Installers => Path.Combine(Checker.DataFolder, "kept");

        public static History Read()
        {
            try { return History.Load(List); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new History(); }
        }

        /// <summary>Notes a finished update. The 30 days of the version it replaced start now.</summary>
        public static void Note(CheckResult result, Outcome outcome)
        {
            try
            {
                var history = History.Load(List);
                history.Add(result, outcome, DateTime.UtcNow);
                history.Save(List);
                foreach (var version in history.Of(result))
                    if (version.Used != null && FileOf(version.Used.Checksum) is string file) File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* the update went well; only going back is lost */ }
        }

        static string FileOf(string checksum) => string.IsNullOrEmpty(checksum) || !checksum.All(char.IsLetterOrDigit) || !Directory.Exists(Installers) ? null
            : Directory.GetFiles(Installers, checksum + ".*").FirstOrDefault(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase));

        public static bool IsKept(string checksum) => FileOf(checksum) != null;

        /// <summary>The same answer for many at once, from one look in the folder.</summary>
        public static Func<string, bool> WhatIsKept()
        {
            try
            {
                var kept = new HashSet<string>(Directory.Exists(Installers) ? Directory.GetFiles(Installers).Where(f => !f.EndsWith(".part")).Select(Path.GetFileNameWithoutExtension) : new string[0]);
                return kept.Contains;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return checksum => false; }
        }

        internal static Stream Open(string checksum)
        {
            try { return FileOf(checksum) is string file ? File.OpenRead(file) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        internal static string Keep(Stream installer, string checksum, string ending)
        {
            string file = Path.Combine(Installers, checksum + ending), next = Path.Combine(Installers, checksum + ".part");
            try
            {
                Directory.CreateDirectory(Installers);
                using (var to = File.Create(next)) installer.CopyTo(to);
                File.Delete(file);
                File.Move(next, file);
                return file;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                try { File.Delete(next); } // half of it would only fill a full disk
                catch (Exception f) when (f is IOException || f is UnauthorizedAccessException) { /* Tidy gets it */ }
                return null;
            }
        }

        static string Reminder => Path.Combine(Checker.DataFolder, "unfinished.txt");

        /// <summary>What Burnish was in the middle of when it or the PC stopped, or null.</summary>
        public static string Unfinished
        {
            get
            {
                try { return File.Exists(Reminder) ? File.ReadAllText(Reminder) : null; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            }
            set
            {
                try
                {
                    if (value == null) File.Delete(Reminder);
                    else File.WriteAllText(Reminder, value);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* only the reminder is lost */ }
            }
        }

        /// <summary>Removes what is older than 30 days, and the oldest when they take too much room.</summary>
        public static void Tidy()
        {
            if (!Directory.Exists(Installers)) return;
            long taken = 0;
            foreach (var file in new DirectoryInfo(Installers).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc))
                try
                {
                    var age = DateTime.UtcNow - file.LastWriteTimeUtc;
                    if (file.Extension == ".part" ? age > TimeSpan.FromDays(1) : (taken += file.Length) > Room || age > KeepFor) file.Delete();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* the next check tries again */ }
        }

        /// <summary>For when the person doesn't want installers kept any more.</summary>
        public static void Forget()
        {
            try { if (Directory.Exists(Installers)) Directory.Delete(Installers, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* they go after 30 days */ }
        }
    }
}
