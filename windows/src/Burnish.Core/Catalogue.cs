using System.Collections.Generic;

namespace Burnish.Core
{
    /// <summary>One app in WinGet's catalogue.</summary>
    public sealed class Package
    {
        public long Row;
        public string Id = "";
        public string Name = "";
        public string LatestVersion = "";
        /// <summary>What Windows lists for the newest version, when the catalogue says it differs.</summary>
        public string ListedMin, ListedMax;
        /// <summary>The checksum of this package's version list, as lowercase hex.</summary>
        public string Hash = "";
        public HashSet<string> Names = new HashSet<string>();
        public HashSet<string> Publishers = new HashSet<string>();
        public HashSet<string> Tags = new HashSet<string>();
    }

    /// <summary>The questions the matcher asks of the catalogue. Names and publishers are in cleaned form.</summary>
    public interface ICatalogue
    {
        /// <summary>The package with exactly this ID, or null.</summary>
        Package ById(string id);
        IReadOnlyList<Package> ByProductCode(string code);
        IReadOnlyList<Package> ByUpgradeCode(string code);
        IReadOnlyList<Package> ByFamilyName(string family);
        IReadOnlyList<Package> ByName(string cleanName);
    }
}
