using System.Reflection;
using Microsoft.Win32;

namespace Burnish.App
{
    /// <summary>Whether Windows starts Burnish when this person signs in. Windows' own list is the only record.</summary>
    static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsOn
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Run)) return key?.GetValue("Burnish") != null;
            }
        }

        public static void Set(bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Run))
            {
                if (on) key.SetValue("Burnish", $"\"{Assembly.GetExecutingAssembly().Location}\" --minimized");
                else key.DeleteValue("Burnish", false);
            }
        }
    }
}
