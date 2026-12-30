#!/usr/bin/env python3
"""Cuts a small sample from WinGet's catalogue for the tests: the packages listed below and every other
package that shares a name or a code with one of them, so the lookalikes are in the sample too.
    python3 tests/make-fixture.py <index.db> > tests/Burnish.Core.Tests/Fixtures/catalogue.tsv
"""
import sqlite3
import sys

IDS = """7zip.7zip Audacity.Audacity BlenderFoundation.Blender Brave.Brave Discord.Discord Dropbox.Dropbox
Figma.Figma Git.Git GIMP.GIMP.3 GitHub.GitHubDesktop Google.Chrome Google.Chrome.Beta HandBrake.HandBrake
Inkscape.Inkscape KeePassXCTeam.KeePassXC TheDocumentFoundation.LibreOffice Microsoft.Edge Microsoft.PowerToys
Microsoft.VisualStudioCode Microsoft.VisualStudioCode.Insiders Mozilla.Firefox Mozilla.Firefox.de
Mozilla.Firefox.ESR Mozilla.Thunderbird Mozilla.Thunderbird.ESR Notepad++.Notepad++
Notion.Notion OBSProject.OBSStudio Obsidian.Obsidian OpenJS.NodeJS OpenJS.NodeJS.LTS OpenJS.NodeJS.22
OpenJS.NodeJS.24 Opera.Opera PuTTY.PuTTY Python.Python.3.12 Python.Python.3.13 Python.Python.3.14
RARLab.WinRAR ShareX.ShareX SlackTechnologies.Slack Spotify.Spotify Telegram.TelegramDesktop Valve.Steam
VideoLAN.VLC Vivaldi.Vivaldi WinSCP.WinSCP Zoom.Zoom qBittorrent.qBittorrent voidtools.Everything
Microsoft.VCRedist.2015+.x64 Microsoft.Teams Microsoft.WindowsTerminal""".split()

db = sqlite3.connect(f"file:{sys.argv[1]}?mode=ro", uri=True)
LINKS = {"norm_names2": "norm_name", "norm_publishers2": "norm_publisher", "productcodes2": "productcode",
         "upgradecodes2": "upgradecode", "pfns2": "pfn"}


def values(table, row):
    return sorted(v for (v,) in db.execute(f"select {LINKS[table]} from {table} where package=?", (row,)))


wanted = {}
for id in IDS:
    row = db.execute("select rowid from packages where id=?", (id,)).fetchone()
    if row:
        wanted[row[0]] = id
    else:
        print("not in the catalogue:", id, file=sys.stderr)
rows = set(wanted)
for row in wanted:
    for table in ("norm_names2", "productcodes2", "upgradecodes2"):
        for v in values(table, row):
            rows.update(r for (r,) in db.execute(f"select package from {table} where {LINKS[table]}=?", (v,)))
print("# A sample of WinGet's catalogue (github.com/microsoft/winget-pkgs, MIT), made by tests/make-fixture.py")
print("# row, id, name, latest, listed min, listed max, names, publishers, product codes, upgrade codes, families, tags")
for row in sorted(rows):
    p = db.execute("select id,name,latest_version,arp_min_version,arp_max_version from packages where rowid=?", (row,)).fetchone()
    tags = [t for (t,) in db.execute("select t.tag from tags2 t join tags2_map m on m.tag=t.rowid where m.package=?", (row,))]
    keep = [t for t in tags if t in ("cli", "command-line", "sdk", "library", "runtime", "tui")]
    lists = [values(t, row) for t in LINKS] + [keep]
    # Some packages list hundreds of old codes; a few are enough.
    print("\t".join([str(row)] + [x or "" for x in p] + ["|".join(l[:12]) for l in lists]))
