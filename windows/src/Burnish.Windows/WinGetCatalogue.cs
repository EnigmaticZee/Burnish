using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>
    /// Microsoft's WinGet catalogue: one signed file with a small database inside, fetched at most once a
    /// day and used only when Windows confirms that Microsoft signed it.
    /// </summary>
    public sealed class WinGetCatalogue : ICatalogue, IDisposable
    {
        const string Address = "https://cdn.winget.microsoft.com/cache/source2.msix";
        static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
        const long MaxSize = 100L * 1024 * 1024;

        readonly Database database;
        readonly Dictionary<long, Package> packages = new Dictionary<long, Package>();

        WinGetCatalogue(string path)
        {
            database = new Database(path);
            try
            {
                var version = database.Query("select value from metadata where name='majorVersion'");
                if (version.Count != 1 || (string)version[0][0] != "2") throw new InvalidDataException("The catalogue is a version Burnish can't read");
            }
            catch { database.Dispose(); throw; }
        }

        public int Count => (int)(long)database.Query("select count(*) from packages")[0][0];

        /// <summary>Opens today's catalogue, fetching it when the saved one is over a day old.</summary>
        /// <param name="note">Set when an older saved copy had to be used.</param>
        public static async Task<WinGetCatalogue> OpenAsync(string folder, Action<string> note)
        {
            Directory.CreateDirectory(folder);
            string saved = Path.Combine(folder, "catalogue.db");
            var age = File.Exists(saved) ? DateTime.UtcNow - File.GetLastWriteTimeUtc(saved) : TimeSpan.MaxValue;
            if (age < TimeSpan.Zero || age > MaxAge)
            {
                try { await FetchAsync(folder, saved).ConfigureAwait(false); }
                catch (Exception e) when (File.Exists(saved) &&
                    (e is HttpRequestException || e is TaskCanceledException || e is IOException || e is InvalidDataException))
                {
                    note($"Using the catalogue from {File.GetLastWriteTime(saved):d MMMM}: {e.Message}");
                }
            }
            return new WinGetCatalogue(saved);
        }

        static async Task FetchAsync(string folder, string saved)
        {
            string download = Path.Combine(folder, "catalogue-" + Guid.NewGuid().ToString("N") + ".msix"), unpacked = download + ".db";
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Burnish-Windows/" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                    using (var response = await client.GetAsync(Address, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        if (response.RequestMessage.RequestUri.Scheme != "https") throw new InvalidDataException("The catalogue wasn't sent securely");
                        if (response.Content.Headers.ContentLength > MaxSize) throw new InvalidDataException("The catalogue is far larger than expected");
                        using (var from = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var to = File.Create(download)) await from.CopyToAsync(to).ConfigureAwait(false);
                    }
                }
                Unpack(download, unpacked);
                using (new WinGetCatalogue(unpacked)) { } // readable, or the saved copy stays
                File.Delete(saved);
                File.Move(unpacked, saved);
                File.SetLastWriteTimeUtc(saved, DateTime.UtcNow);
            }
            finally
            {
                File.Delete(download);
                File.Delete(unpacked);
            }
        }

        /// <summary>Takes the database out of the catalogue file, but only if Microsoft signed that file.</summary>
        public static void Unpack(string msix, string database)
        {
            string signer = Signature.ValidSigner(msix);
            if (signer == null || !signer.Split(',').Any(p => p.Trim() == "O=Microsoft Corporation"))
                throw new InvalidDataException(signer == null ? "The catalogue's signature isn't valid" : "The catalogue wasn't signed by Microsoft: " + signer);
            using (var zip = ZipFile.OpenRead(msix))
            {
                var entry = zip.GetEntry("Public/index.db") ?? throw new InvalidDataException("There's no database in the catalogue");
                if (entry.Length > MaxSize) throw new InvalidDataException("The catalogue is far larger than expected");
                using (var from = entry.Open())
                using (var to = File.Create(database)) from.CopyTo(to);
            }
        }

        public IReadOnlyList<Package> ByProductCode(string code) => Find("productcodes2", "productcode", code);
        public IReadOnlyList<Package> ByUpgradeCode(string code) => Find("upgradecodes2", "upgradecode", code);
        public IReadOnlyList<Package> ByFamilyName(string family) => Find("pfns2", "pfn", family);

        // The catalogue adds the chip to some names: "7zip(X64)".
        public IReadOnlyList<Package> ByName(string name) => new[] { name, name + "(X64)", name + "(X86)" }
            .SelectMany(n => Find("norm_names2", "norm_name", n)).GroupBy(p => p.Row).Select(g => g.First()).ToList();

        IReadOnlyList<Package> Find(string table, string column, string value) =>
            database.Query($"select package from {table} where {column}=?", value).Select(r => Load((long)r[0])).Where(p => p != null).ToList();

        Package Load(long row)
        {
            if (packages.TryGetValue(row, out var known)) return known;
            var found = database.Query("select id,name,latest_version,arp_min_version,arp_max_version,hash from packages where rowid=?", row);
            if (found.Count == 0) return null;
            var r = found[0];
            HashSet<string> Set(string sql) => new HashSet<string>(database.Query(sql, row).Select(x => (string)x[0]));
            return packages[row] = new Package
            {
                Row = row, Id = (string)r[0], Name = (string)r[1], LatestVersion = (string)r[2], ListedMin = (string)r[3], ListedMax = (string)r[4],
                Hash = r[5] is byte[] hash ? BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant() : "",
                Names = Set("select norm_name from norm_names2 where package=?"),
                Publishers = Set("select norm_publisher from norm_publishers2 where package=?"),
                Tags = Set("select t.tag from tags2 t join tags2_map m on m.tag=t.rowid where m.package=?"),
            };
        }

        public void Dispose() => database.Dispose();
    }
}
