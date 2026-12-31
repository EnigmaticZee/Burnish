using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>The real PC, for an update. It decides nothing: the checks are in Burnish.Core's Updater.</summary>
    public sealed class Pc : IPc
    {
        static string Updates => Path.Combine(Checker.DataFolder, "updates");

        public PcFacts Facts { get; } = new PcFacts { Chip = NativeChip(), Windows = WindowsVersion(), Language = CultureInfo.CurrentUICulture.Name, IsAdmin = IsAdmin() };

        // ---- The network ----

        public byte[] Read(string address, int most)
        {
            using (var response = Web.Open(address))
            using (var from = response.GetResponseStream())
            using (var to = new MemoryStream())
            {
                Web.Copy(from, to, most);
                return to.ToArray();
            }
        }

        /// <summary>Where a server sends an address on to, or null.</summary>
        public static string Forward(string address) => Web.Forward(address);

        public Arriving Download(string address)
        {
            var response = Web.Open(address);
            return new Arriving { Content = response.GetResponseStream(), Size = Math.Max(0, response.ContentLength), Address = response.ResponseUri.AbsoluteUri };
        }

        /// <summary>Version lists are packed with Windows' own MSZIP.</summary>
        public byte[] Unpack(byte[] packed)
        {
            if (!CreateDecompressor(2, IntPtr.Zero, out var unpacker)) throw new InvalidDataException("Windows can't unpack the version list");
            try
            {
                Decompress(unpacker, packed, (IntPtr)packed.Length, null, IntPtr.Zero, out var size);
                if ((long)size <= 0 || (long)size > 32 * 1024 * 1024) throw new InvalidDataException("The version list can't be read");
                var bytes = new byte[(int)size];
                if (!Decompress(unpacker, packed, (IntPtr)packed.Length, bytes, size, out _)) throw new InvalidDataException("The version list can't be read");
                return bytes;
            }
            finally { CloseDecompressor(unpacker); }
        }

        // ---- Details kept from before, so the same file is never asked for twice ----

        static string Details => Path.Combine(Checker.DataFolder, "details");
        static int tidied;

        public byte[] Saved(string sha256)
        {
            string file = Path.Combine(Details, sha256);
            try
            {
                if (!File.Exists(file)) return null;
                var bytes = File.ReadAllBytes(file);
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(7)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow); // still in use
                return bytes;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        public void Save(string sha256, byte[] bytes)
        {
            try
            {
                Directory.CreateDirectory(Details);
                if (Interlocked.Exchange(ref tidied, 1) == 0)
                    foreach (var old in new DirectoryInfo(Details).GetFiles())
                        if (DateTime.UtcNow - old.LastWriteTimeUtc > TimeSpan.FromDays(30)) old.Delete();
                File.WriteAllBytes(Path.Combine(Details, sha256), bytes);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* it is asked for again next time */ }
        }

        public Stream Kept(string checksum) => Past.Open(checksum);
        public string Keep(Stream installer, string checksum, string ending) => Past.Keep(installer, checksum, ending);

        // ---- The downloaded file ----

        public string NewFolder()
        {
            Directory.CreateDirectory(Updates);
            // Left behind when an installer was still using its file, or the PC went off half way.
            foreach (var old in Directory.GetDirectories(Updates))
                if (DateTime.UtcNow - Directory.GetCreationTimeUtc(old) > TimeSpan.FromDays(1)) Remove(old);
            string folder = Path.Combine(Updates, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        public void Remove(string folder)
        {
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* still in use; the next update clears it */ }
        }

        public string SignerNoted(CheckResult result) => Past.Read().SignerOf(result);

        /// <summary>For a new download Windows also asks whether the certificate has been withdrawn.</summary>
        public SignatureFacts SignatureOf(string file) => Signature.Read(file, file.StartsWith(Updates, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Hands the file to Windows the way a browser does: it is marked as coming from the internet and the
        /// PC's virus scanner looks at it. The mark stays, so Windows' own warnings keep working.
        /// </summary>
        public string VirusIn(string file, string address)
        {
            int result = 0;
            var thread = new Thread(() =>
            {
                IAttachmentExecute save = null;
                try
                {
                    save = (IAttachmentExecute)new AttachmentServices();
                    var id = new Guid("6f1f3b2e-0d57-4b8c-9a3d-5c1d1c8f2a47"); // Burnish's own, so its settings are kept apart
                    save.SetClientGuid(ref id);
                    save.SetLocalPath(file);
                    save.SetSource(address);
                    result = save.Save();
                }
                // Whatever goes wrong, the file wasn't scanned. On a thread of its own, nothing else would catch it.
                catch (Exception e) { result = e.HResult < 0 ? e.HResult : unchecked((int)0x80004005); }
                finally { if (save != null) Marshal.ReleaseComObject(save); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (result >= 0 && File.Exists(file)) return null;
            return $"Windows' virus scan or download rules stopped it (code 0x{result:X8})";
        }

        // ---- The app that is being updated ----

        /// <summary>The app's own running programs: its main one, and anything else in its folder that has a window.</summary>
        static List<Process> Running(InstalledApp app)
        {
            var found = new List<Process>();
            // Windows' list doesn't always name the program, but often the folder.
            string place = string.IsNullOrEmpty(app.ProgramPath) ? app.Folder : Path.GetDirectoryName(app.ProgramPath);
            if (string.IsNullOrEmpty(place) || place.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(place)) return found;
            string folder = place.Replace('/', '\\').TrimEnd('\\') + "\\";
            bool isOwn = folder.Length > 3 && !new[]
            {
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86, Environment.SpecialFolder.UserProfile,
            }.Any(f => (Environment.GetFolderPath(f) + "\\").StartsWith(folder, StringComparison.OrdinalIgnoreCase));
            int session = Process.GetCurrentProcess().SessionId;
            foreach (var process in Process.GetProcesses())
            {
                bool keep = false;
                try
                {
                    string path = process.SessionId == session ? PathOf(process.Id) : null;
                    keep = path != null && (path.Equals(app.ProgramPath ?? "", StringComparison.OrdinalIgnoreCase)
                        || (isOwn && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && process.MainWindowHandle != IntPtr.Zero));
                }
                catch (InvalidOperationException) { /* it ended in the meantime */ }
                if (keep) found.Add(process);
                else process.Dispose();
            }
            return found;
        }

        static string PathOf(int id)
        {
            var process = OpenProcess(0x1000, false, id); // may only be asked its name
            if (process == IntPtr.Zero) return null;
            try
            {
                var text = new StringBuilder(1024);
                int length = text.Capacity;
                return QueryFullProcessImageName(process, 0, text, ref length) ? text.ToString() : null;
            }
            finally { CloseHandle(process); }
        }

        public bool IsOpen(InstalledApp app)
        {
            var running = Running(app);
            running.ForEach(p => p.Dispose());
            return running.Count > 0;
        }

        public bool Close(InstalledApp app)
        {
            var running = Running(app);
            foreach (var process in running)
            {
                try { process.CloseMainWindow(); }
                catch (InvalidOperationException) { /* it has closed already */ }
                process.Dispose();
            }
            for (int i = 0; i < 40; i++)
            {
                if (!IsOpen(app)) return true;
                Thread.Sleep(250);
            }
            return false;
        }

        public void OpenAgain(InstalledApp app)
        {
            if (!File.Exists(app.ProgramPath) || IsOpen(app)) return;
            // Through Explorer, so the app gets the person's ordinary rights even when Burnish has more.
            try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{app.ProgramPath}\""))?.Dispose(); }
            catch (Win32Exception) { /* the person can open it */ }
        }

        public int? Run(Command command, string file)
        {
            var start = new Execute
            {
                Size = Marshal.SizeOf(typeof(Execute)),
                Flags = 0x40 | 0x100, // gives the process back, and waits until it has started
                File = command.Program == null ? file : Path.Combine(Environment.SystemDirectory, command.Program + ".exe"),
                Arguments = command.Arguments.Replace("{file}", file),
                Folder = Path.GetDirectoryName(file),
                Verb = command.AsAdmin && !Facts.IsAdmin ? "runas" : null, // Windows itself asks for permission, also when the installer turns out to need it
                Show = 1,
            };
            // Windows' extra "this came from the internet, run it?" makes no sense for an update the person chose and
            // Burnish checked, and on a quiet one nobody expects it. Asking for admin rights is another question, and stays.
            if (!command.IsShown) start.Flags |= 0x800000;
            int error = 0;
            var thread = new Thread(() => { if (!ShellExecuteEx(ref start)) error = Marshal.GetLastWin32Error(); });
            thread.SetApartmentState(ApartmentState.STA); // as the shell wants it
            thread.Start();
            thread.Join();
            if (error == 1223) return null;
            if (error != 0 || start.Process == IntPtr.Zero) throw new IOException("Windows didn't start the installer" + (error == 0 ? "" : ": " + new Win32Exception(error).Message));
            try
            {
                WaitForSingleObject(start.Process, -1); // however long it takes: stopping one half way does the damage
                return GetExitCodeProcess(start.Process, out int code) ? code : throw new IOException("Windows didn't say how the installer ended");
            }
            finally { CloseHandle(start.Process); }
        }

        public void Unfinished(string note) => Past.Unfinished = note;
        public List<InstalledApp> Apps() => Inventory.Read(new List<string>());
        public void Wait(TimeSpan time) => Thread.Sleep(time);

        // ---- This PC ----

        static bool IsAdmin()
        {
            using (var me = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
        }

        /// <summary>The PC's own chip, even when Burnish itself is being translated.</summary>
        internal static string NativeChip() => IsWow64Process2(GetCurrentProcess(), out _, out ushort native) ? NameOf(native) ?? "x64" : Environment.Is64BitOperatingSystem ? "x64" : "x86";

        static string NameOf(ushort machine) => machine == 0x8664 ? "x64" : machine == 0xAA64 ? "arm64" : machine == 0x14C ? "x86" : null;

        /// <summary>The chip a program was made for. Null when it can't be read, or runs on any.</summary>
        internal static string ChipOf(string program)
        {
            if (program == null) return null;
            try
            {
                using (var read = new BinaryReader(new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    if (read.ReadUInt16() != 0x5A4D) return null;
                    read.BaseStream.Position = 0x3C;
                    uint header = read.ReadUInt32();
                    read.BaseStream.Position = header;
                    if (read.ReadUInt32() != 0x4550) return null;
                    string chip = NameOf(read.ReadUInt16());
                    if (chip != "x86") return chip;
                    // Many .NET programs say x86 and run as 64-bit.
                    read.BaseStream.Position = header + 24 + 208;
                    if (read.ReadUInt32() == 0) return chip;
                }
                return System.Reflection.AssemblyName.GetAssemblyName(program).ProcessorArchitecture == System.Reflection.ProcessorArchitecture.X86 ? "x86" : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is BadImageFormatException || e is System.Security.SecurityException) { return null; }
        }

        /// <summary>The real version. Windows tells older programs an older one.</summary>
        static Version WindowsVersion()
        {
            var version = new OsVersion { Size = Marshal.SizeOf(typeof(OsVersion)) };
            return RtlGetVersion(ref version) == 0 ? new Version(version.Major, version.Minor, version.Build, 0) : new Version(10, 0, 0, 0);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OsVersion
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ServicePack;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Execute
        {
            public int Size, Flags;
            public IntPtr Window;
            [MarshalAs(UnmanagedType.LPWStr)] public string Verb;
            [MarshalAs(UnmanagedType.LPWStr)] public string File;
            [MarshalAs(UnmanagedType.LPWStr)] public string Arguments;
            [MarshalAs(UnmanagedType.LPWStr)] public string Folder;
            public int Show;
            public IntPtr Instance, List;
            [MarshalAs(UnmanagedType.LPWStr)] public string Class;
            public IntPtr ClassKey;
            public int HotKey;
            public IntPtr Icon, Process;
        }

        [ComImport, Guid("4125DD96-E03A-4103-8F70-E0597D803B9C")]
        class AttachmentServices { }

        [ComImport, Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAttachmentExecute
        {
            void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetClientGuid(ref Guid id);
            void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void SetSource([MarshalAs(UnmanagedType.LPWStr)] string source);
            void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string referrer);
            void CheckPolicy();
            void Prompt(IntPtr window, int prompt, out int action);
            [PreserveSig] int Save();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "ShellExecuteExW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool ShellExecuteEx(ref Execute start);
        [DllImport("kernel32.dll")]
        static extern int WaitForSingleObject(IntPtr handle, int milliseconds);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        static extern int RtlGetVersion(ref OsVersion version);
        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);
        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(int access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int length);
        [DllImport("cabinet.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CreateDecompressor(int algorithm, IntPtr allocation, out IntPtr decompressor);
        [DllImport("cabinet.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool Decompress(IntPtr decompressor, byte[] packed, IntPtr packedSize, byte[] unpacked, IntPtr room, out IntPtr size);
        [DllImport("cabinet.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CloseDecompressor(IntPtr decompressor);
    }
}
