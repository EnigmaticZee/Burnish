using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>
    /// Looks for a newer Burnish and starts its installer. The rules are in Burnish.Core's SelfUpdate. The key and the
    /// addresses are built in, from Burnish.Windows.csproj, so that a test can build a copy with its own.
    /// </summary>
    public static class SelfUpdater
    {
        static string BuiltIn(string name) => Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == name)?.Value ?? "";
        static readonly byte[] Key = Convert.FromBase64String(BuiltIn("UpdateKey"));

        /// <summary>A copy built without a key can't tell a real update from a fake, so it doesn't look for one.</summary>
        public static bool CanUpdate => Key.Length == 32;

        public static SelfUpdate Look(string current) => SelfUpdate.Newest(new Pc().Read(BuiltIn("ReleaseList"), 16 * 1024 * 1024), current, BuiltIn("ReleaseFiles"));

        /// <summary>Downloads the installer, checks it and starts it. Burnish has to quit after this: the installer waits for that, then opens the new one.</summary>
        public static void Start(SelfUpdate update)
        {
            var pc = new Pc();
            string folder = pc.NewFolder(), file = Path.Combine(folder, "Burnish-Setup.exe");
            try
            {
                string signature = Encoding.ASCII.GetString(pc.Read(update.SignatureAddress, 1024));
                using (var arriving = pc.Download(update.Address))
                using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    Web.Copy(arriving.Content, to, 200 * 1024 * 1024);
                if (pc.VirusIn(file, update.Address) is string found) throw new InvalidDataException(found);
                using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) // nobody can change it between the check and the start
                {
                    if (!SelfUpdate.IsGenuine(held, update.Version, signature, Key)) throw new InvalidDataException("the download isn't signed with Burnish's own key, so it was thrown away");
                    Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = false })?.Dispose();
                }
            }
            catch
            {
                pc.Remove(folder);
                throw;
            }
        }
    }
}
