<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase-dark.png">
    <img src="docs/images/showcase.png" alt="Burnish: every app you have, kept current. The menu bar popover listing updates next to the main window." width="100%">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/EnigmaticZee/Burnish/releases/latest/download/Burnish.dmg"><b>Download Burnish for Mac</b></a>
  &nbsp;·&nbsp; <a href="https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe"><b>Download Burnish for Windows</b></a>
  &nbsp;·&nbsp; <a href="https://www.getburnish.app/">Website</a>
</p>

<p align="center">
  Free &nbsp;·&nbsp; macOS 14+, Apple silicon &amp; Intel &nbsp;·&nbsp; Windows 10 and 11
</p>

<p align="center">
  <a href="https://github.com/EnigmaticZee/Burnish/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/EnigmaticZee/Burnish?color=B0641E&label=release"></a>
  <img alt="macOS 14 or later" src="https://img.shields.io/badge/macOS-14%2B-1d1d1f">
  <img alt="Swift 6" src="https://img.shields.io/badge/Swift-6-F05138">
  <img alt="No tracking" src="https://img.shields.io/badge/tracking-none-2F9A5A">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-lightgrey"></a>
</p>

> [!NOTE]
> **Found a wrong match?** Detection has been tested on a handful of Macs, not hundreds. It's careful by design (it would rather say "can't check" than guess), but if it ever matches an app to the wrong thing, **Wrong Match? → Report a Wrong Match on GitHub** in the app opens a ready-made issue.

## Why Burnish

Most Macs collect apps from everywhere: direct downloads, the App Store, Homebrew. Keeping all of them current means visiting a dozen update windows, or trusting an updater that guesses. Burnish does it properly, from your menu bar.

- **It finds updates for apps from anywhere.** Each app is checked against the best source it has: its developer's own update feed first, the App Store for App Store apps, and Homebrew's public app list for everything else, however the app was installed.
- **It never guesses.** When Burnish isn't sure which app is which, it asks under *Needs confirmation* instead of raising a false alarm. Anything it can't check says why.
- **It updates like a careful person would.** Every download is checked before anything changes, apps are asked politely to quit, and the old version goes to the Trash, so there's a way back.
- **It shows its working.** Every update lists where it comes from and the checks it has to pass, and release notes come with a quick read up top when the developer publishes them.

## What it checks

| Source | How Burnish recognises it | Where the latest version comes from |
| --- | --- | --- |
| Mac App Store | The App Store receipt inside the app | Apple's public lookup, batched by bundle ID |
| Sparkle | `SUFeedURL` in the app's Info.plist, or a feed address inside the app that proves to be its own | The developer's appcast |
| Electron | `app-update.yml` inside the app | The developer's `latest-mac.yml` |
| Tauri | The updater address compiled into the app | The developer's update server; the app installs it, checking its own signature |
| Homebrew | Matched to Homebrew's cask list by bundle ID, file name and name | `formulae.brew.sh` |
| GitHub Releases | A Homebrew download hosted on GitHub | The newest stable release |

Homebrew's data has no bundle IDs to join on, so Burnish scores every candidate. Unless you or the community file has settled it, a match normally raises an alert only when a bundle ID and the app's name agree, or the file name and display name both match. When several versions of one app share a bundle ID (stable, beta, ESR), the one whose version line fits the installed copy wins, and a tie means Burnish asks you.

Some apps are meant to be updated by their developer's own tool: Microsoft AutoUpdate for Office and Teams, Adobe Creative Cloud, Setapp for apps installed through it, JetBrains Toolbox for its IDEs. When that tool is on your Mac, Burnish's **Update** opens it instead of downloading anything, and **Update All** opens each one once.

Apps you installed with `brew install --cask` show as **Managed by Homebrew**; Burnish leaves them to `brew upgrade` unless you turn on Homebrew updates in Settings. The exception is a cask that came as an installer package: Burnish may still offer that one itself.

## Before you click Update

Pick an app and its details open beside the list:

- **Hallmarks.** Where the download comes from and each check it must pass: the developer's signature, the published checksum, the same developer as your copy, Gatekeeper, and a build for your Mac's chip. The ones that matter most show first; a check the source can't offer says so instead of quietly passing.
- **A quick read.** The developer's notes sorted into security fixes, new things, fixes and improvements, picked only from what the developer wrote. The full notes are a click away, and if you skipped versions, so are theirs when the feed lists them. Homebrew's list carries no notes, so some updates have none.
- **Its own rules.** Install this app's updates automatically or only announce them, stay on the major version you have, or include betas where the developer publishes them.
- **Intel only?** Apps built only for Intel chips are flagged, since Rosetta is going away for most apps after macOS 27.

## Automatic updates

Off until you turn them on. Then Burnish installs minor updates by itself for apps that aren't open, once each update has been out as long as you choose (three days unless you say otherwise), so a bad release has time to be pulled. Updates the developer marks as critical skip the wait. Major upgrades, anything Burnish can't install with all eight promises, and everything on Low Data Mode wait for you.

## Eight promises

Burnish replaces other apps on your Mac, so everything it installs itself keeps all eight of these, or it doesn't happen and Burnish tells you why. Updates it hands over (to the App Store, Apple's Installer, `brew upgrade` or a developer's own updater) are installed by them, their way:

1. **Only trusted sources.** The download comes from the app's own update feed, Homebrew's data, or the developer's GitHub releases when Homebrew's download lives there, over HTTPS.
2. **The developer's signature.** If the update comes from the app's own Sparkle feed and the app pins a signing key, it must be signed with that key.
3. **The published checksum.** If the source gives one, the file must match it exactly.
4. **The same developer, built for your Mac.** The new copy must pass Gatekeeper and be signed by an Apple-issued certificate for the same team as the copy you have, with the same bundle ID. It must run on your Mac's chip and macOS version, and natively on Apple silicon if your copy does, so an update never swaps a native app for one that needs Rosetta. If your copy isn't signed by its developer, Burnish warns you first and replaces it only if you say so, only with the download Homebrew lists, only when its checksum matches, and only if the new copy is signed and passes Gatekeeper. If the new copy isn't signed, Burnish saves the download for you and doesn't install it.
5. **No installer packages run on their own.** A verified `.pkg` opens in Apple's Installer, so you see every step.
6. **No force-quitting.** Burnish asks an app to quit and waits. If it has unsaved work, you decide.
7. **Nothing deleted.** The old version goes to the Trash; the new one takes its place and reopens if it was running. Changed your mind? **Put Back** returns the earlier version while it's still there, after checking its signature again (not for a copy its developer didn't sign). Turn on **Keep replaced versions for 30 days** (Settings → Updates) and it waits in Burnish's own folder instead, safe from an emptied Trash.
8. **Your password stays yours.** When a folder needs admin rights, macOS asks you itself.

Major upgrades (5.x → 6.x) are marked *May be paid* and never included in **Update All**. Apps numbered by year or with fast-moving numbers (2025 → 2026, 155 → 156) don't count as major.

## Where your data goes

No account, no analytics, no crash reports. Logs stay on your Mac. These are the only requests Burnish makes:

| Request | When | What it sends |
| --- | --- | --- |
| Homebrew's app list (`formulae.brew.sh`) | At most once a day, once it has loaded | Nothing about your apps |
| Apple's App Store lookup (`itunes.apple.com`) | Each check, if you have App Store apps | Their bundle IDs and your Mac's region (you can turn this off) |
| Each app's own update feed (named in its Info.plist or compiled into it), one the community file lists for it, or one you add yourself, and release-notes links in it | Each check; notes when you open an app's details | Nothing beyond the request, except that some developers' addresses ask for your version of the app and your Mac's chip |
| GitHub's releases API, for apps whose download lives on GitHub or that the community file points there | Each check, cached | Which project it's asking about, so GitHub can see which of those apps you have |
| Community match fixes and update feeds (this repository) | At most once a day, once it has loaded (you can turn this off) | Nothing |
| The update download itself | When you update, or when an automatic update installs | Nothing beyond the request |
| Burnish's own update feed (this repository's releases) | About once a day, and shortly after Burnish opens (you can turn this off) | Nothing beyond the request |

macOS may also contact Apple when Burnish asks Gatekeeper to check a downloaded app, the same check that runs when you open anything you've downloaded. If you let Burnish run `brew upgrade`, Homebrew makes its own requests.

## Install

**On a Mac**

1. **[Download Burnish.dmg](https://github.com/EnigmaticZee/Burnish/releases/latest/download/Burnish.dmg)**, open it and drag Burnish into Applications. Or with Homebrew: `brew install --cask enigmaticzee/tap/burnish`.
2. **Open it.** Burnish is signed with a Developer ID and notarised by Apple, so it opens like any other app.
3. **Let it update apps.** Burnish asks for **App Management** (System Settings → Privacy & Security), which macOS requires before one app can replace another. Finding updates works without it.

While it's open, Burnish lives in your menu bar, checks once a day, and tells you when there's a new version of itself. Turn on **Open Burnish at login** in Settings to keep it there.

**On Windows 10 or 11**

**[Download Burnish-Setup.exe](https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe)** and open it, then look for the bell by the clock. If Windows says it protected your PC, choose **More info**, then **Run anyway**: Burnish has no paid certificate, so Windows doesn't know its maker. The Windows app is a version of its own, and [its page](https://github.com/EnigmaticZee/Burnish/tree/burnish-windows) says where it looks and what it checks. The rest of this page is about the Mac app.

## FAQ

<details>
<summary><b>Is it safe to let an app replace other apps?</b></summary>
<br>
That's what the <a href="#eight-promises">eight promises</a> are for. Every check runs before the installed app is touched, and each promise has automated tests. The checks on the download are tested with bad files, which must be refused. When Burnish replaces an app, the old version goes to the Trash.
</details>

<details>
<summary><b>Will it fight with Homebrew?</b></summary>
<br>
No. Apps installed with Homebrew are shown but left to <code>brew upgrade</code>, unless you turn on <b>Update with brew upgrade</b> in Settings. Ones that came as an installer package may still be offered by Burnish.
</details>

<details>
<summary><b>What about App Store apps?</b></summary>
<br>
Burnish finds their updates and hands them to the App Store, which installs them: one update opens its page, and several open the App Store's Updates page so Apple's <b>Update All</b> does them in one go. Burnish's own <b>Update All</b> does that hand-off for you after its own installs. It doesn't use private Apple APIs.
</details>

<details>
<summary><b>Why does it say "Can't check" for some apps?</b></summary>
<br>
Some apps have no public update source Burnish can read, or set their update feed only while running. Burnish says so rather than guessing. If an app is in Homebrew under a different name, <b>Wrong Match? → Choose a Different Homebrew App</b> fixes it for you, and <a href="overrides/README.md">community match fixes</a> fix it for everyone. Know where an app announces its updates? <b>Add Update Feed…</b> on the app in Burnish watches it for you, and <b>Share This Feed…</b> offers it to everyone through the <a href="overrides/README.md#update-feeds">community feeds</a>.
</details>

<details>
<summary><b>Does it update macOS?</b></summary>
<br>
No. Apple's Software Update handles macOS and the Apple apps that come with it.
</details>

## From the command line

The `burnish` tool ships inside the app and uses the same engine:

```sh
B=/Applications/Burnish.app/Contents/Helpers/burnish
$B check                 # every app's status; add --csv or --json
$B count                 # how many updates are waiting (--cached answers instantly)
$B update Firefox        # one verified install
$B restore Firefox       # put back the version that update replaced
$B history Firefox       # what Burnish has done with an app
$B inventory             # every app with bundle ID, versions, Team ID and update hints
```

## For IT admins

Settings can be enforced with a configuration profile, and the bundled `burnish` tool produces
JSON and CSV reports. [docs/ADMINS.md](docs/ADMINS.md) has every key and an example.

## Shortcuts

- **Open URL** with `burnish://check`, `burnish://update-all` or `burnish://open` runs a check,
  updates everything Burnish can install, or opens the window.
- **Run Shell Script** with `/Applications/Burnish.app/Contents/Helpers/burnish count` gives you the
  number of updates waiting, for widgets, Focus filters or a morning summary.
- The daily notification has an **Update All** button too, when there's something Burnish can install.

## Roadmap

**In 1.0**

✅ Updates from the App Store, Sparkle, Electron, Homebrew and GitHub<br>
✅ Safe one-click and Update All installs, with the old version kept in the Trash<br>
✅ Ignore a version or an app, and correct a match<br>
✅ Put back the version an update replaced, and a history for every app<br>
✅ Hallmarks for every update, and a quick read of the release notes where there are any<br>
✅ Automatic updates after a wait you choose, and rules for each app<br>
✅ Intel-only apps flagged before Rosetta goes<br>
✅ A desktop widget, Shortcuts links and configuration profiles for IT<br>
✅ Daily check with at most one notification a day about your apps<br>
✅ Tells you about new versions of Burnish, and installs them when you say so

**Next**

✅ Signed and notarised builds, so there's no first-launch prompt<br>
✅ A Homebrew cask for Burnish<br>
⬜ More apps matched out of the box

## Support

Burnish is made by one person in their spare time, and it's free. It tells you when a new version is out, and issues are read in batches rather than answered quickly. If something goes wrong, **Settings → Privacy → Save Diagnostics…** writes a file with everything a report needs, and nothing leaves your Mac unless you attach it. [SUPPORT.md](SUPPORT.md) has the details.

## Build from source

```sh
git clone https://github.com/EnigmaticZee/Burnish.git && cd Burnish
scripts/test.sh              # run the tests
scripts/build-app.sh         # build/Burnish.app
open build/Burnish.app
```

SwiftUI's macros ship with Xcode, so have Xcode installed; the scripts find it on their own. See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for how the project is put together and the rules every change follows.

**Contributing:** issues and pull requests are welcome, and are read in batches. The fastest way to help is a wrong-match fix or an update feed in [overrides/community-overrides.json](overrides/README.md); a check runs on every pull request, and green ones are merged together.

---

<p align="center">
  Made by <b>Polite Owl</b>, part of Observant Systems · <a href="LICENSE">MIT License</a> · Updates by <a href="https://sparkle-project.org">Sparkle</a>
</p>
