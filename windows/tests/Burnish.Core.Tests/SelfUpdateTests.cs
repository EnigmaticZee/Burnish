using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    /// <summary>What Burnish accepts as a newer Burnish. The signatures were made by OpenSSL, with keys thrown away since.</summary>
    [TestClass]
    public class SelfUpdateTests
    {
        const string Files = "https://github.com/EnigmaticZee/Burnish/releases/download/";

        static byte[] Hex(string text) => Enumerable.Range(0, text.Length / 2).Select(i => Convert.ToByte(text.Substring(i * 2, 2), 16)).ToArray();

        [TestMethod]
        [DataRow("abbf05053cd5a2ee98eb42eb42bcc8e8d469fc843c521c18d6c0d389e3906a0f", "85725071f54512590ad817eb6b5941dde84fe40bdd99c3a950d25bc7839de6ec4a76e55ce5", "b97d4e288771f82f8108895ca4c93e48211bfa3f79dceaf80529b2afca904a5429123f37bd8bdf98d0e95cd9bb97589e216578597b9b6d7c66448e35fb94fe0b")]
        [DataRow("676f62926269539f05128d9fbb7acdd7dff6008dd2af5f2c6fa915f63e50c9ed", "16717ad0a9bf30ea5c06933103982535c937764483b26a26e02db81e437d3b5678d56fe81e78acc897da8f6f68d21542bcfa5f93d38d4e2cf7abf2572688db828fa6a89c6be530447f9b", "eee67c5ee37466146487d8ace371914a74b22f1471b9cde26fe83b2ffa938d7cfee91d7bd3bbd764c4626ca7f1d0775beecc5c460252cb14c874221128ab2c0f")]
        [DataRow("834f4f589454ee8bda694a453d7a9ae7743edc08f11eb14355b35dd2d52356ea", "40ec77e709b3c3291654a62eb2664d48ed8004ba74d42684168e6a777a7150b12a5004756ab852e3159647533f74a5c807ffdb67065f036e42898fee1648b6b5b7e745a6f4d83da54174dade7cb1cb098d4332840e3a174bfbf9de258b10982de4f63c2dda5f9e660d12c0c91ffb01", "bd8ab8a8e739c6a41189b0c90ba70468d208dfaf77d7f0b41e05d891a2786c4bdd1886a907f13f192890dcb88eb4efb08b1b16c4aa8dbf9e2ee062c183b15001")]
        public void ASignatureCountsOnlyWhenNothingChanged(string key, string message, string signature)
        {
            byte[] k = Hex(key), m = Hex(message), s = Hex(signature);
            Assert.IsTrue(Ed25519.IsSigned(m, s, k));
            foreach (var part in new[] { k, m, s })
                foreach (int at in new[] { 0, part.Length / 2, part.Length - 1 })
                {
                    part[at] ^= 1;
                    Assert.IsFalse(Ed25519.IsSigned(m, s, k), "byte " + at);
                    part[at] ^= 1;
                }
            Assert.IsFalse(Ed25519.IsSigned(m, s.Take(63).ToArray(), k));
            Assert.IsFalse(Ed25519.IsSigned(m, s, k.Take(31).ToArray()));
            Assert.IsFalse(Ed25519.IsSigned(m, null, null));
            Assert.IsFalse(Ed25519.IsSigned(m, new byte[64], new byte[32]));
        }

        const string Key = "NrQ2YryF+0GCO/2GIkso6KgdbJ675wZKqE43RjSdnwY=", Signature = "Uf/YivQgPac/03WrUmFSdWMG826jllOId/1erP1TRmaH16juaM4RwLD9yhc89tYoiLAaKdhKaEcxXLmMTsJcCQ==\n";

        static bool IsGenuine(string setup = "a new Burnish", string version = "1.1.0", string signature = Signature, string key = Key) =>
            SelfUpdate.IsGenuine(new MemoryStream(Encoding.ASCII.GetBytes(setup)), version, signature, Convert.FromBase64String(key));

        [TestMethod]
        public void OnlyAnInstallerSignedForThatVersionIsGenuine()
        {
            Assert.IsTrue(IsGenuine());
            Assert.IsFalse(IsGenuine(setup: "a fake Burnish"));
            Assert.IsFalse(IsGenuine(version: "1.2.0"), "an old installer passed off as a new one");
            Assert.IsFalse(IsGenuine(signature: ""));
            Assert.IsFalse(IsGenuine(signature: "<html>Not found</html>"));
            Assert.IsFalse(IsGenuine(key: "//////////////////////////////////////////8="));
        }

        static string Release(string tag, string more = "", string files = Files, string setup = "Burnish-Setup.exe", bool signed = true) =>
            $@"{{""tag_name"":""{tag}"",""html_url"":""https://github.com/EnigmaticZee/Burnish/releases/tag/{tag}""{more},""assets"":[{{""browser_download_url"":""{files}{tag}/{setup}""}}"
            + (signed ? $@",{{""browser_download_url"":""{files}{tag}/{setup}.sig""}}" : "") + "]}";

        static SelfUpdate Newest(params string[] releases) => SelfUpdate.Newest(Encoding.UTF8.GetBytes("[" + string.Join(",", releases) + "]"), "1.0.0", Files);

        [TestMethod]
        public void TheNewestWindowsReleaseIsFoundAmongTheMacs()
        {
            var newest = Newest(Release("v9.0.0"), Release("windows-v1.2.0"), Release("windows-v1.10.0"), Release("windows-v1.9.0"));
            Assert.AreEqual("1.10.0", newest.Version);
            Assert.AreEqual(Files + "windows-v1.10.0/Burnish-Setup.exe", newest.Address);
            Assert.AreEqual(newest.Address + ".sig", newest.SignatureAddress);
        }

        [TestMethod]
        public void NothingElseCounts()
        {
            Assert.IsNull(Newest());
            Assert.IsNull(Newest(Release("v9.0.0")), "the Mac's");
            Assert.IsNull(Newest(Release("windows-v1.0.0")), "the one that is here");
            Assert.IsNull(Newest(Release("windows-v0.9.0")), "older");
            Assert.IsNull(Newest(Release("windows-v1.1.0", @",""draft"":true")));
            Assert.IsNull(Newest(Release("windows-v1.1.0", @",""prerelease"":true")));
            Assert.IsNull(Newest(Release("windows-v1.1.0", signed: false)));
            Assert.IsNull(Newest(Release("windows-v1.1.0", setup: "Other.exe")));
            Assert.IsNull(Newest(Release("windows-v1.1.0", files: "https://example.com/")), "a file kept somewhere else");
            Assert.IsNull(Newest(Release("windows-v1.1")));
            Assert.IsNull(Newest(Release("windows-v1.1.0-beta")));
            Assert.IsNull(Newest(Release("windows-v1.1.0.1")));
            Assert.IsNull(Newest("null"));
        }

        [TestMethod]
        public void AnAnswerThatIsNoListIsRefused() =>
            Assert.ThrowsException<InvalidDataException>(() => SelfUpdate.Newest(Encoding.UTF8.GetBytes("<html>"), "1.0.0", Files));
    }
}
