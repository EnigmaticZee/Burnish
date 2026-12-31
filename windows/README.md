# Burnish for Windows

**[Download Burnish-Setup.exe](https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe)** for Windows 10
(version 1903 or later) and Windows 11. Windows may say it protected your PC, because Burnish has no paid certificate:
choose **More info**, then **Run anyway**.

How it works inside is in [ARCHITECTURE.md](ARCHITECTURE.md), and what changed in each version
in [HISTORY.md](HISTORY.md).

What there is:

- **The `burnish` command:** `burnish check` lists the apps on a PC and which are out of date. `burnish update <app>`
  updates one, `burnish update --all` updates everything except major upgrades and what you skipped, and `burnish back <app>`
  puts the earlier version back. It keeps to the app's settings and never updates at the same time as the app.
  The installer puts it in `bin` and adds that folder to your own Path; removing Burnish takes it off again.
- **The app:** the bell by the clock with its pop-up, and a window with Updates, Installed, Questions,
  Skipped and Settings, in pale and dark, with a glass effect on Windows 11. The big box takes a light tint
  of the picked app's icon. It checks for updates and installs them: quietly, or by opening each installer. Installed shows what
  an app was updated from, and can go back to it.
  It can also update apps without asking, once a release has been out for a few days, and it updates itself.
- **The installer**, `installer/Burnish.iss`, for one person and without admin rights.

## What it connects to

No account, no telemetry, no server of our own. This is every request it makes:

| Request | When |
| --- | --- |
| WinGet's catalogue, `cdn.winget.microsoft.com` | At most once a day, on a check. Again only if that failed, or if the saved copy is damaged |
| Details of the apps it knows, same address | On a check, once for each new version of each app; then a saved copy is used. **This shows Microsoft's server which of its packages you have** |
| Apps' own update feeds, at the address inside the app | On every check, for apps made with Electron or Tauri that have a feed Burnish can read. It is the request the app makes itself; some include the version you have |
| Newest releases, `github.com` | On each check, for apps whose download is there. **This shows GitHub which of those you have** |
| One release's list of files, `api.github.com` | When that finds something newer than the catalogue has |
| Community fixes, `raw.githubusercontent.com` | At most once a day, unless switched off in Settings |
| The update itself, from the address in the catalogue, the feed or the release | When you update an app or have chosen to update without asking, or go back and Burnish has no copy of the earlier installer |
| Burnish's own releases, `api.github.com` | Once a day, unless switched off in Settings, and when you press Look for a new version |
| Burnish's own installer and its signature, `github.com` | Only when you press Update beside Burnish's name |

The list of installed apps is never sent anywhere; the notes in bold are what a server can piece together from being asked. When a download arrives, Windows may ask the company behind
its certificate whether that was withdrawn, and your virus scanner may use its own online service.

## Before anything is installed

The details and the download must match their checksums, all the way from the catalogue Microsoft signed, or
the one in the app's own feed or on GitHub when the version is too new for the catalogue. A
signed app is only replaced by one signed by the same company. When Burnish can't tell who signed the copy you have, it
names the new signer and asks. An unsigned app's update must come from the same place as
the version before it, or Burnish asks; it also asks when the catalogue doesn't list that version yet. Every download is handed to
Windows for its virus scan, though Burnish can't tell whether a scanner is switched on. If a check fails, the file is thrown away
and Burnish says why. For updates without asking, its notification only says which app needs you; updating that app yourself shows the reason. An app that changed since the last check is left alone, so an older installer never goes over a newer version. It never forces an app to close and never restarts the PC itself. MSI, Inno Setup and WiX Burn installers that it runs itself are told not to restart either; other kinds, and installers you click through, may still do so or ask.

## Files it keeps

In `%LOCALAPPDATA%\Burnish`: the saved catalogue, `details` and `community.json` (copies of what it
fetched) and `choices.json` (settings, skipped updates and
answers). A download is in `updates` until its installer has finished, and then in `kept`
for 30 days (3 GB at most, or not at all: that is a setting). `history.json` lists what was updated, and `unfinished.txt` is there only while going back has an app removed for a moment. Removing Burnish removes all of it. Turning on "Start with Windows" adds Burnish to this user's list of startup apps.

## Its own updates

The installer has no paid certificate, so Windows can't say who made it. Burnish checks that itself: each release is
signed with a key of its own (Ed25519), together with its version, and an installer without that signature is thrown away.
The public half is in `UPDATE-KEY`. A copy built without that file doesn't update itself.

## The font

Hanken Grotesk, © 2021 The Hanken Grotesk Project Authors, comes with the app under the
[SIL Open Font License](src/Burnish.App/Assets/Fonts/OFL.txt). It is the only thing in it made by others.

## Tests

`dotnet test tests/Burnish.Core.Tests` runs the rules on Windows, a Mac or Linux. On every push, GitHub
also builds the app and uses it on a clean Windows machine (`tests/hands-on.ps1`).

`Burnish.exe --render-previews <folder>` saves a picture of every screen, with made-up apps.
