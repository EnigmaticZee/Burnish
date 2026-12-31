# Burnish for Windows

In the making: nothing to download yet. The plan is in [ARCHITECTURE.md](ARCHITECTURE.md).

What exists so far:

- **The check command**, `burnish-cli check`: lists the apps on a PC and which are out of date, using
  Microsoft's WinGet catalogue. It only reads; it changes nothing.
- **The app:** the bell by the clock with its pop-up, and a window with Updates, Installed, Questions,
  Skipped and Settings, in pale and dark, with a glass effect on Windows 11. The big box takes a light tint
  of the picked app's icon. It checks for updates. **It can't install them yet**, so the
  Update buttons are off, and the settings about installing, community fixes and Burnish's own updates
  are saved but do nothing until those parts exist.

## What it connects to

No account, no telemetry, no server of our own. This is every request it makes:

| Request | When |
| --- | --- |
| WinGet's catalogue, `cdn.winget.microsoft.com` | At most once a day, on a check. Again only if that failed, or if the saved copy is damaged |

The list of installed apps never leaves the PC.

## Files it keeps

In `%LOCALAPPDATA%\Burnish`: the saved catalogue and `choices.json` (settings, skipped updates and
answers). Turning on "Start with Windows" adds Burnish to this user's list of startup apps.

## The font

Hanken Grotesk, © 2021 The Hanken Grotesk Project Authors, comes with the app under the
[SIL Open Font License](src/Burnish.App/Assets/Fonts/OFL.txt). It is the only thing in it made by others.

## Tests

`dotnet test tests/Burnish.Core.Tests` runs the rules on Windows, a Mac or Linux. On every push, GitHub
also builds the app and uses it on a clean Windows machine (`tests/hands-on.ps1`).

`Burnish.exe --render-previews <folder>` saves a picture of every screen, with made-up apps.
