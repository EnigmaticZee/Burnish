using System;
using System.IO;
using System.Reflection;
using System.Security;
using Microsoft.Win32;

namespace Burnish.App
{
    /// <summary>Whether Windows starts Burnish when this person signs in. Windows' own lists are the only record.</summary>
    static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        /// <summary>Where Task Manager and Windows' Settings note that something was switched off there.</summary>
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        static string Command => $"\"{Assembly.GetExecutingAssembly().Location}\" --minimized";

        public static bool IsOn
        {
            get
            {
                using (var run = Registry.CurrentUser.OpenSubKey(Run))
                using (var approved = Registry.CurrentUser.OpenSubKey(Approved))
                    // An entry for a copy of Burnish that has since moved starts nothing. An odd first byte means switched off.
                    return string.Equals(run?.GetValue("Burnish") as string, Command, StringComparison.OrdinalIgnoreCase)
                        && !(approved?.GetValue("Burnish") is byte[] state && state.Length > 0 && state[0] % 2 == 1);
            }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var run = Registry.CurrentUser.CreateSubKey(Run))
                using (var approved = Registry.CurrentUser.CreateSubKey(Approved))
                {
                    if (on) run.SetValue("Burnish", Command);
                    else run.DeleteValue("Burnish", false);
                    approved.DeleteValue("Burnish", false);
                }
            }
            // Some work PCs don't allow it. The switch then simply stays where it was.
            catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException || e is IOException) { }
        }
    }
}
