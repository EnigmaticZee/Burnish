using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>One whole check: list the apps, open the catalogue, decide. Changes nothing on the PC.</summary>
    public static class Checker
    {
        public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Burnish");

        /// <param name="note">Told about anything that couldn't be read, in plain words.</param>
        /// <param name="choices">The person's own answers, used only where Burnish isn't sure.</param>
        public static async Task<List<CheckResult>> RunAsync(Action<string> note, Choices choices = null)
        {
            var problems = new List<string>();
            var apps = Inventory.Read(problems);
            problems.ForEach(note);
            using (var catalogue = await WinGetCatalogue.OpenAsync(DataFolder, note).ConfigureAwait(false))
            {
                var matcher = new Matcher(catalogue, IsArm());
                Match Find(InstalledApp a) => choices == null ? matcher.Find(a) : choices.Answer(a, matcher.Find(a));
                return Decider.WithoutTwins(apps.Select(a => Decider.Decide(a, a.Kind == InstallKind.StoreApp ? Match.None : Find(a))).ToList());
            }
        }

        /// <summary>The PC's own chip, even when Burnish itself is being translated.</summary>
        static bool IsArm() => IsWow64Process2(GetCurrentProcess(), out _, out ushort native) && native == 0xAA64;

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);
    }
}
