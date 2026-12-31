using System;
using System.IO;

namespace Burnish.Windows
{
    /// <summary>
    /// Whose turn it is to update apps: the app and the burnish command never do it at the same time. It is an
    /// open file, so Windows ends the turn by itself when a program stops halfway.
    /// </summary>
    public sealed class Turn : IDisposable
    {
        readonly FileStream file;
        Turn(FileStream file) => this.file = file;

        /// <summary>Null when the other one is busy.</summary>
        public static Turn Take()
        {
            Directory.CreateDirectory(Checker.DataFolder);
            try { return new Turn(new FileStream(Path.Combine(Checker.DataFolder, "updating.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)); }
            catch (IOException e) when ((e.HResult & 0xFFFF) == 32) { return null; } // somebody else has it open
        }

        public void Dispose() => file.Dispose();
    }
}
