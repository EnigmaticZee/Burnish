using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>Asks Windows whether a file's signature is valid, and who signed it.</summary>
    public static class Signature
    {
        const int NoSignature = unchecked((int)0x800B0100), UnknownForm = unchecked((int)0x800B0003), UnknownProvider = unchecked((int)0x800B0001);
        const int CantAsk = unchecked((int)0x80092012), Offline = unchecked((int)0x80092013), ChainCantAsk = unchecked((int)0x800B010E);

        /// <param name="ask">Also ask the certificate's issuer, over the network, whether it was withdrawn.</param>
        public static SignatureFacts Read(string path, bool ask = false)
        {
            int result = Verify(path, ask, out string subject);
            // No answer from the issuer isn't a no.
            if (ask && (result == CantAsk || result == Offline || result == ChainCantAsk)) result = Verify(path, false, out subject);
            if (result == 0 && subject != null) return new SignatureFacts { State = Signed.Yes, Company = SignedBy.Company(subject) };
            return new SignatureFacts { State = result == NoSignature || result == UnknownForm || result == UnknownProvider ? Signed.No : Signed.Broken };
        }

        static int Verify(string path, bool ask, out string subject)
        {
            subject = null;
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr filePointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                UIChoice = 2, // no windows
                RevocationChecks = ask ? 1u : 0u,
                UnionChoice = 1, // a file
                File = filePointer,
                StateAction = 1, // keep the details until closed
                ProviderFlags = ask ? 0x80u : 0x10u, // the whole chain but its root, or nobody
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            Marshal.StructureToPtr(file, filePointer, false);
            try
            {
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                if (result != 0) return result;
                IntPtr provider = WTHelperProvDataFromStateData(data.StateData);
                IntPtr signer = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                IntPtr entry = signer == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signer, 0);
                if (entry == IntPtr.Zero) return 0;
                // CRYPT_PROVIDER_CERT: a size, then the certificate, aligned to a pointer.
                using (var certificate = new X509Certificate2(Marshal.ReadIntPtr(entry, IntPtr.Size))) subject = certificate.Subject;
                return 0;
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
