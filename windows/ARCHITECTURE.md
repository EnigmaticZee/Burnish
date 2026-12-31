# Burnish for Windows: architecture

Status: 31 December 2026. Everything here is built. The first published release is 1.1.0.

## Goal

The same promise as on the Mac: find updates for the apps people already have, never guess, and
install only what passes every check. A wrong alert costs more than a missed one.

In scope: desktop apps, wherever they were installed from. Out of scope, as on the Mac: command-line
tools, code packages, drivers and Windows itself.

## What carries over

The rules carry over; the code doesn't. The Mac app is Swift and SwiftUI, and this is C# and .NET.
These keep the same behaviour and get the same test cases:

- version parsing and comparison (`Versions`)
- the decision order and its honest end states (`StatusDecider`)
- match confidence: confirmed, high, medium, low; only medium and above may raise an alert
- ignore rules, "stay on this major version", and the automatic-update policy
- major upgrades marked "may be paid" and left out of Update All

## Layout

```
windows/
  ARCHITECTURE.md
  VERSION                 its own version, separate from the Mac's
  Burnish.Windows.slnx
  src/
    Burnish.Core/         rules, matching, sources, decisions; no Windows calls
    Burnish.Windows/      registry, signatures, installing, notifications
    Burnish.App/          tray, window, settings
    Burnish.Cli/          the burnish command, installed beside the app
  tests/
  overrides/              community match fixes for Windows apps
```

`Burnish.Core` has no Windows calls, so its tests also run on a Mac or Linux. Nothing outside
`windows/` changes, except new workflow files and the small release fix described under Releases.

## How a check works

1. **List the installed apps** from the registry's uninstall entries (all users 64-bit, all users
   32-bit, this user) and from Windows' own app packages.
2. **Work out the installed version** from two places: the registry entry and the program file.
3. **Match** each app to a source.
4. **Ask the sources** for the newest version.
5. **Decide**, and always end in an honest state: update available, up to date, needs confirmation,
   can't check, or ignored.

### The installed version

Apps that update themselves don't always correct their registry entry, which makes other updaters
offer updates that are already installed. So:

- If the registry and the program file are both readable and comparable, **both** must be older than
  the new version before Burnish raises an alert.
- If only one can be compared, use that one.
- If neither can, the app is "Can't check". It is never an update.

### Sources, in order

No source needs updating by hand, and none waits for a new Burnish. The catalogue is fetched afresh every
day, and an app's own feed or GitHub page is found from the app or the catalogue, not from a list in
Burnish. The community file only adds corrections, and is fetched too.

| Order | Source | How the app is recognised | Newest version |
| --- | --- | --- | --- |
| 1 | Microsoft Store | The app package's signature kind | Not looked up: Burnish opens the Store's updates page |
| 2 | Electron | `resources\app-update.yml` beside the app | The developer's `latest.yml` |
| 3 | Tauri | The updater address compiled into the app | The developer's update server |
| 4 | Community file | `windows/overrides` | The feed it lists; read, never installed from |
| 5 | WinGet's catalogue | Matching, below | The catalogue |
| 6 | GitHub Releases | A WinGet download hosted on GitHub | The newest stable release |

They only ever add to the catalogue: a version counts when it is newer than the catalogue's, or when the
catalogue doesn't have the app. So a feed its maker stopped using changes nothing. A GitHub release counts
only when it has the same Windows files as the one before, with checksums, and its tags are written the way
the catalogue writes versions. Pre-releases are ignored unless the installed copy is one.

Apps installed by Chocolatey or Scoop are shown as managed by them and left alone.

### Reading WinGet's catalogue

Burnish reads Microsoft's catalogue over HTTPS itself, as the Mac app reads Homebrew's. It doesn't
need the `winget` program.

1. `source2.msix`, at most once a day: a 4.5 MB file, signed by Microsoft, holding a small database of
   package names, publishers, product codes and newest versions.
2. For a matched app only: that package's version list, then the details of the version wanted.

Every step carries the checksum of the next: catalogue → version list → package details → installer.

Measured on 30 December 2026:

| | |
| --- | --- |
| Packages in the catalogue | 18,479 |
| Packages with a product code | 10,547 (57%) |
| Normalised names shared by more than one package | 894 of 21,637 name entries |
| Product codes shared by more than one package | 640 |
| Random packages read end to end | 59 of 60 (one was missing from the server) |
| Of those 59: both catalogue checksums correct, HTTPS installer with a SHA-256 | 59 |
| Of those 59: more than one version listed | 39 |

The checksum in the last step was seen in the details; no installer was downloaded to test it. The
catalogue's own signature hasn't been checked by code yet.

### Matching

| Confidence | Evidence |
| --- | --- |
| Confirmed | The person or the community file said so |
| High | A product code, upgrade code or package family name belongs to one package, and the name agrees |
| Medium | The normalised name and publisher both match, and only one package fits |
| Low | The name alone; shown under Needs confirmation, never an alert |

- When several packages fit (stable, beta, one per language), pick the one whose version line, language
  and chip fit the installed copy. A tie means Burnish asks.
- Some packages list the version Windows shows separately from their own. Use it when it's there.
- Command-line tools and code packages are left out of the results.

## Installing

Mac apps are folders that can be swapped. Windows apps mostly come as installers: programs that run and
change the system. Three promises have to be reworded for that.

| # | On the Mac | On Windows |
| --- | --- | --- |
| 1 | Trusted source over HTTPS | The same: the app's own feed or WinGet's catalogue |
| 2 | Sparkle signature when the app pins a key | Tauri apps are left to their own updater, which checks its key; Burnish shows the update and says to open the app |
| 3 | Published checksum must match | The same: SHA-256 (WinGet) or SHA-512 (Electron) |
| 4 | Same developer, passes Gatekeeper, right chip | **Changed:** signed apps need a valid Windows signature from the same publisher as the installed copy; unsigned apps go through the checks below. When Burnish can't tell who signed the installed copy, it names the new signer and asks. The chip and Windows version have to fit, as far as the listing gives them |
| 5 | `.pkg` files never run on their own | **Changed:** the person chooses in Settings. Burnish can run a fully verified installer quietly, using only the options its source lists, or open every installer for them to click through |
| 6 | Never force-quit | The same: ask the app to close, wait, then let the person decide |
| 7 | Old version goes to the Trash | **Changed:** Burnish keeps each installer it used, and notes the catalogue's own installer of the version it replaces, so that one can be put back |
| 8 | Password only through macOS | Admin rights only through Windows' own prompt, one per app that needs it; no background service with admin rights |

- **The installer setting** is asked once, before the first update: "Update silently" or "Show me each installer".
  On the Updates page it is one switch, Silent updates. An installer without known silent options opens either way.
- **Going back** reinstalls the earlier version, from the installer Burnish kept (30 days, 3 GB at most) or
  from the catalogue's own entry for that version. The same checks as for an update come first. It can't
  promise to keep an app's settings, and says so before anything starts.
  - Windows Installer refuses older versions, so the newer one is removed first, but only once the older
    installer is checked and safe on this PC. If it then doesn't go in, Burnish keeps offering to try again.
  - Other installers go in over the newer version. Burnish says "went back" only when the program itself
    changed as well. Installers made with WiX Burn refuse older versions, so there it isn't offered.
  - The version left behind is skipped, so it isn't offered again the next minute.
- **After installing,** Burnish reads the version again. It says "updated" only if it really changed.
- **Restarts:** Burnish never restarts the PC, and tells MSI, Inno Setup and WiX Burn installers it runs quietly not to. Other
  kinds have no such option that Burnish could count on. If an installer asks for one, it tells the person.

### When the signer isn't known

Some apps don't tell Windows which program is theirs, so there is no signature to read. Burnish then looks at
the installer Windows kept, and after that at its own note of who signed the installer it put this very version
in with. A company found that way counts like one read from the program. Without one, no update goes in
silently, signed or not: a valid signature only says who made the file, not that it's the maker of the copy
here. Burnish names the new signer and asks; an update without asking is left out before anything is
downloaded. Going back asks as well, unless the file is the very one Burnish used for that version before.

### Unsigned apps

Many good free Windows apps aren't signed, so Burnish updates them too, including in Update All. With
no signature to compare, all of these must pass instead:

1. **A checksum from WinGet's catalogue**, reached through the whole chain, and an exact match. When only
   the app's own feed or GitHub has the version yet, Burnish asks first.
2. **The same app:** a confirmed or high-confidence match, not just a similar name.
3. **The same source:** the download comes from the same website, or the same GitHub account and
   repository, as the version before it. If that changed, or there is no earlier version to compare,
   Burnish asks first.
4. **Nothing was lost:** if the installed copy is signed and the new one isn't, Burnish refuses. That
   is what a tampered release looks like.
5. **Windows' virus scan** has no objection. Burnish hands it the file, but can't tell whether a scanner is switched on.

If any of them fails, or the source gives no checksum, Burnish opens the download page. The app's
details say "Not signed by its developer" and list the checks it passed instead.

What this can't prove: a checksum shows the file is the one the catalogue lists, not who made it. If a
developer's own download were replaced before the catalogue picked it up, these checks could pass. The
automatic-update wait (three days unless changed) gives such a release time to be caught, so unsigned
updates always keep the wait, even ones marked as security fixes.

## Privacy

No account, no telemetry, no server of our own. These are the only requests, and the README lists them
before any code makes them:

| Request | When |
| --- | --- |
| WinGet's catalogue (`cdn.winget.microsoft.com`) | At most once a day |
| Version list and details for matched apps (same address) | When something changed, then kept; **this shows Microsoft's server which packages were asked for** |
| Each app's own update feed | Each check |
| GitHub's releases API | Each check, cached |
| Community match fixes | At most once a day; can be turned off |
| The update itself | When the person updates |
| Burnish's own update feed | About once a day |

The second row is a real difference from the Mac, where Homebrew's list arrives whole. The catalogue
alone is enough to spot most updates, but it doesn't say which apps are on GitHub, so details are fetched once
for each version of each matched app.

Windows may also contact Microsoft when it checks a downloaded file.

## App toolkit

C# and WPF on .NET Framework 4.8, as in the Windows version of Paws Off. It is already part of
Windows 10 since version 1903, the oldest Burnish installs on, and of Windows 11, so the app is one small file with nothing else to install. Paws Off already has
working code for the parts that are hard in WinUI: the tray icon and its panel, light and dark themes,
an installer that needs no admin rights, and updates checked with our own Ed25519 key.

`Burnish.Core` is built so its tests also run on current .NET, which works on a Mac.

WinUI 3 looks more at home on Windows 11, but Microsoft has acknowledged memory problems and missing
tray support. It isn't worth the risk when WPF is proven here.

Memory: Paws Off measured 84 MB on GitHub's Windows machine (18 November 2026, total working set).
Burnish should stay under 100 MB by that measure with its window closed. The Mac's 60 MB target counts
memory differently, so the two don't compare directly.

No third-party code in the app; the font, Hanken Grotesk, is the one thing made by others. The catalogue's database is read with the SQLite that ships with
Windows.

Supported: Windows 11 and Windows 10 22H2, on Intel/AMD (x64) and Arm.

## Releases

**Windows releases must never disturb Mac users.** The Mac download link, the Mac app's own updates and
the Homebrew cask all follow the repository's "latest" release. A Windows release marked latest would
break all three.

- Tags are `windows-v0.1.0`. The Mac release build only reacts to tags starting with `v`.
- Windows releases are always published with `--latest=false`, and the workflow checks afterwards that
  "latest" is still a Mac release.
- The Mac workflow finds the previous version from the nearest tag of any kind. Limit it to `v*`
  before the first Windows tag.
- The Mac build runs on every branch push. Skip it when only `windows/` changed.

**Signing:** no paid certificate and no Microsoft Store listing. The beta ships unsigned, and the
download page explains the Windows warning. Unsigned rules out the MSIX format for normal downloads, so
Burnish uses an ordinary per-user installer. Free signing for open source projects can be tried later.

**Burnish's own updates.** Once a day it reads the repository's list of releases and takes the newest `windows-v` one
that isn't a draft or a test. It tells the person, who chooses when. The installer is signed with an Ed25519 key of our
own, separate from the Mac's, over `Burnish for Windows <version>` and its SHA-256, so neither a fake nor an old
installer passes for a new one. Windows' signature check can't help an unsigned app, so this is what keeps a fake update
out. `UPDATE-KEY` holds the public half and is built in; the other half is a GitHub secret, used only by
`windows-release.yml`. That workflow refuses to publish when the two don't belong together.

The installer asks a running Burnish to quit (`Burnish.exe --quit`), waits for it, and starts it again. Burnish doesn't
quit in the middle of an update.

## Updating without asking

Off unless it is switched on, for all apps or for one. After a regular check Burnish installs what has been out for the
chosen wait (three days at first): from the day its source gives, or else from when Burnish first saw it. It leaves out
major upgrades, open apps, apps it can't tell are open, installers that have to be clicked through, and anything that
would need an answer. What was refused isn't tried again without asking until there is a newer version. Windows' own
question about admin rights can still come up.

## What this can't protect against

Burnish is installed for one person and runs with that person's rights. A program that already runs as that person can
change Burnish itself, its saved catalogue or its history. The checks are there for what comes in from outside.

## Tests

- The Mac's version-comparison cases, moved over, so both apps agree.
- A truth set of 50 installed Windows apps with known answers. **Any false alert fails the build.**
- Every install promise, and every check for unsigned apps, gets a bad file that must be refused.
- No network in tests; they use a small cut of the real catalogue.
- Rules are tested on every push. Installing is tested on GitHub's Windows machines, using the app
  like a person would, with a screenshot of every step.

## Order of work

| Step | What | Done when |
| --- | --- | --- |
| W0 | Empty app: tray icon and window, from Paws Off's | It builds and passes a hands-on test on GitHub's Windows machine |
| W1 | Core rules and WinGet reading | The Mac's version cases and the truth set pass |
| W2 | `burnish check` on Windows | Run on GitHub's machines and volunteers' PCs with no false alerts |
| W3 | Tray and window | Every state from W2 has a screen |
| W4 | Installing and Put Back | Every promise has a refusal test |
| W5 | Installer, own updates, beta | A test copy updates itself, and Mac "latest" is untouched |

Nothing installs anything before W4.

## Decided on 30 December 2026

1. **Running installers:** the person chooses, in Settings.
2. **Unsigned apps are updated too,** checked by source and checksum instead of signature. This is
   different from the Mac, where unsigned apps are never replaced.
3. **No Windows PC, and no virtual one needed.** As with Paws Off, GitHub's Windows machine builds the
   app, renders every screen, then uses it like a person would and saves a screenshot of each step.
   Those machines don't have years of mixed apps on them, so before the beta a few volunteers with
   real PCs should run `burnish check`.
