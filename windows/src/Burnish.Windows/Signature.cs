using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Burnish.Windows
{
    /// <summary>Asks Windows whether a file's signature is valid, and who signed it.</summary>
    public static class Signature
    {
        /// <summary>The signer's subject when the signature is valid and trusted; otherwise null.</summary>
        public static string ValidSigner(string path)
        {
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr filePointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                UIChoice = 2, // no windows
                RevocationChecks = 0,
                UnionChoice = 1, // a file
                File = filePointer,
                StateAction = 1, // keep the details until closed
                ProviderFlags = 0x10, // no revocation request over the network
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            Marshal.StructureToPtr(file, filePointer, false);
            try
            {
                if (WinVerifyTrust(new IntPtr(-1), ref action, ref data) != 0) return null;
                IntPtr provider = WTHelperProvDataFromStateData(data.StateData);
                IntPtr signer = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                IntPtr entry = signer == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signer, 0);
                if (entry == IntPtr.Zero) return null;
                // CRYPT_PROVIDER_CERT: a size, then the certificate, aligned to a pointer.
                using (var certificate = new X509Certificate2(Marshal.ReadIntPtr(entry, IntPtr.Size))) return certificate.Subject;
            }
            finally
            {
                data.StateAction = 2; // close
                WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                Marshal.DestroyStructure(filePointer, typeof(FileInfo));
                Marshal.FreeHGlobal(filePointer);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle, KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr PolicyCallback, SipClient;
            public uint UIChoice, RevocationChecks, UnionChoice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr StateData, Url;
            public uint ProviderFlags, UIContext;
            public IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll")]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll")]
        static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll")]
        static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint signer, [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint index);
        [DllImport("wintrust.dll")]
        static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);
    }
}
