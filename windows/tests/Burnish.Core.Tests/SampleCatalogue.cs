using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Burnish.Core.Tests
{
    /// <summary>The sample cut from the real catalogue (tests/make-fixture.py), held in memory.</summary>
    sealed class SampleCatalogue : ICatalogue
    {
        sealed class Entry { public Package Package; public string[] Codes, Upgrades, Families; }
        readonly List<Entry> entries = new List<Entry>();

        public static readonly SampleCatalogue Shared = new SampleCatalogue();

        SampleCatalogue()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "catalogue.tsv");
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 0 && l[0] != '#'))
            {
                var f = line.Split('\t');
                string[] List(int i) => f[i].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                entries.Add(new Entry
                {
                    Package = new Package
                    {
                        Row = long.Parse(f[0]), Id = f[1], Name = f[2], LatestVersion = f[3], ListedMin = f[4], ListedMax = f[5],
                        Names = new HashSet<string>(List(6)), Publishers = new HashSet<string>(List(7)), Tags = new HashSet<string>(List(11)),
                    },
                    Codes = List(8), Upgrades = List(9), Families = List(10),
                });
            }
        }

        public Package ById(string id) => entries.FirstOrDefault(e => e.Package.Id == id)?.Package;
        public Package this[string id] => entries.Single(e => e.Package.Id == id).Package;
        IReadOnlyList<Package> Where(Func<Entry, bool> test) => entries.Where(test).Select(e => e.Package).ToList();
        public IReadOnlyList<Package> ByAll() => Where(e => true);
        public IReadOnlyList<Package> ByProductCode(string code) => Where(e => e.Codes.Contains(code));
        public IReadOnlyList<Package> ByUpgradeCode(string code) => Where(e => e.Upgrades.Contains(code));
        public IReadOnlyList<Package> ByFamilyName(string family) => Where(e => e.Families.Contains(family));
        public IReadOnlyList<Package> ByName(string name) => Where(e => e.Package.Names.Contains(name));
    }
}
