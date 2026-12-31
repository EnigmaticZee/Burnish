# Burnish for Windows

In the making: nothing to download yet. The plan is in [ARCHITECTURE.md](ARCHITECTURE.md).

What exists so far:

- **The check command**, `burnish-cli check`: lists the apps on a PC and which are out of date, using
  Microsoft's WinGet catalogue. It only reads. `burnish-cli update <package>` updates one app.
- **The app:** the bell by the clock with its pop-up, and a window with Updates, Installed, Questions,
  Skipped and Settings, in pale and dark, with a glass effect on Windows 11. The big box takes a light tint
  of the picked app's icon. It checks for updates and installs them: quietly, or by opening each installer.
  The settings about updating without asking, waiting after a release, keeping older versions, community
  fixes and Burnish's own updates are saved but do nothing until those parts exist.

## What it connects to

No account, no telemetry, no server of our own. This is every request it makes:

| Request | When |
| --- | --- |
| WinGet's catalogue, `cdn.winget.microsoft.com` | At most once a day, on a check. Again only if that failed, or if the saved copy is damaged |
| Details of the updates it found, same address | After a check, for each new update, and again when installing it. **This shows Microsoft's server which apps have an update waiting** |
| The update itself, from the address in those details | Only when you update an app |

The list of installed apps never leaves the PC. When a download arrives, Windows may ask the company behind
its certificate whether that was withdrawn, and your virus scanner may use its own online service.

## Before anything is installed

The details and the download must match their checksums, all the way from the catalogue Microsoft signed. A
signed app is only replaced by one signed by the same company. An unsigned one must come from the same place as
the version before it. Windows' virus scan looks at every download. If a check fails, the file is thrown away
and Burnish says why; if it isn't sure, it asks. It never forces an app to close and never restarts the PC.

## Files it keeps

In `%LOCALAPPDATA%\Burnish`: the saved catalogue and `choices.json` (settings, skipped updates and
answers). A download is kept in `updates` until its installer
has finished. Turning on "Start with Windows" adds Burnish to this user's list of startup apps.

## The font

Hanken Grotesk, © 2021 The Hanken Grotesk Project Authors, comes with the app under the
[SIL Open Font License](src/Burnish.App/Assets/Fonts/OFL.txt). It is the only thing in it made by others.

## Tests

`dotnet test tests/Burnish.Core.Tests` runs the rules on Windows, a Mac or Linux. On every push, GitHub
also builds the app and uses it on a clean Windows machine (`tests/hands-on.ps1`).

`Burnish.exe --render-previews <folder>` saves a picture of every screen, with made-up apps.
