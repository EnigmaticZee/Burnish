using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Burnish.Core
{
    /// <summary>
    /// A newer Burnish. It shares its place on GitHub with the Mac's, so only releases whose tag starts with "windows-v"
    /// count, and the installer has to be signed with Burnish's own key: without a paid certificate that is what tells
    /// a real one from a fake.
    /// </summary>
    public sealed class SelfUpdate
    {
        const string Tag = "windows-v", Setup = "Burnish-Setup.exe";

        public string Version, Address, Page;
        public string SignatureAddress => Address + ".sig";

        /// <summary>The newest release for Windows, or null when this is it.</summary>
        /// <param name="files">Where releases keep their files. An address anywhere else doesn't count.</param>
        public static SelfUpdate Newest(byte[] releases, string current, string files)
        {
            SelfUpdate newest = null;
            foreach (var release in Json.Read<List<GitHub.Release>>(releases))
            {
                if (release?.Tag == null || release.IsDraft || release.IsEarly || !release.Tag.StartsWith(Tag, StringComparison.Ordinal)) continue;
                string version = release.Tag.Substring(Tag.Length), address = files + release.Tag + "/" + Setup;
                bool Has(string file) => release.Assets?.Any(a => a?.Address == file) == true;
                if (!IsPlain(version) || !(System.Version.Parse(version) > System.Version.Parse(newest?.Version ?? current)) || !Has(address) || !Has(address + ".sig")) continue;
                newest = new SelfUpdate { Version = version, Address = address, Page = Source.IsSecure(release.Page) ? release.Page : "" };
            }
            return newest;
        }

        static bool IsPlain(string version) => System.Version.TryParse(version, out var v) && v.Build >= 0 && v.ToString(3) == version;

        /// <summary>The version is signed along with the file, so an old installer can't be passed off as a new one.</summary>
        public static bool IsGenuine(Stream setup, string version, string signature, byte[] key)
        {
            byte[] signed;
            try { signed = Convert.FromBase64String(signature.Trim()); }
            catch (FormatException) { return false; }
            using (var sha = SHA256.Create())
            {
                string sum = BitConverter.ToString(sha.ComputeHash(setup)).Replace("-", "").ToLowerInvariant();
                return Ed25519.IsSigned(Encoding.ASCII.GetBytes($"Burnish for Windows {version}\n{sum}\n"), signed, key);
            }
        }
    }
}
