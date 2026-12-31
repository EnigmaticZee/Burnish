<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="windows/docs/showcase-dark.png">
    <img src="windows/docs/showcase.png" alt="Burnish for Windows: the main window listing updates, next to the pop-up by the clock." width="100%">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe"><b>Download Burnish for Windows</b></a>
  &nbsp;·&nbsp; <a href="https://www.getburnish.app/">Website</a>
  &nbsp;·&nbsp; free &nbsp;·&nbsp; Windows 10 and 11
</p>

<p align="center">
  <img alt="Version 1.0.0" src="https://img.shields.io/badge/version-1.0.0-B0641E">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-1d1d1f">
  <img alt="No tracking" src="https://img.shields.io/badge/tracking-none-2F9A5A">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-lightgrey"></a>
</p>

> [!NOTE]
> This is the Windows version. Looking for the Mac one? It's [over here](https://github.com/EnigmaticZee/Burnish/tree/main).

## Why Burnish

Most PCs collect apps from everywhere, and keeping them current means a dozen update windows, or an updater that guesses. Burnish does it properly, from the bell by the clock.

- **It finds updates for the apps you already have,** however you installed them.
- **It never guesses.** When Burnish isn't sure which app is which, it asks under *Questions*. Anything it can't check says why.
- **It checks every download before anything changes,** and asks apps to close instead of forcing them.
- **You can go back.** Burnish remembers what an app was updated from, and can often put it back.

## Install

1. **[Download Burnish-Setup.exe](https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe)** and open it. You need Windows 10 (version 1903 or later) or Windows 11.
2. **If Windows says it protected your PC,** choose **More info**, then **Run anyway**. Burnish is free and has no paid certificate, so Windows doesn't know its maker.
3. **Look for the bell by the clock.** Burnish installs for you only and needs no admin rights.

It checks once a day. When there's a new Burnish it tells you, and you choose when to install it.

## Where it looks

| Source | What it covers |
| --- | --- |
| Microsoft's WinGet catalogue | Most apps |
| The app's own update feed | Apps made with Electron that have a feed Burnish can read. It is asked on every check, and some feeds are told the version you have. Apps made with Tauri are shown, and install their own updates |
| GitHub releases | Apps whose download is on GitHub, when the catalogue is behind |
| Community fixes | Corrections [anyone can send in](windows/overrides/README.md) |

Apps from the Microsoft Store are left to the Store.

## Before anything is installed

1. **Only secure addresses,** from the catalogue, the app's own feed or its GitHub releases.
2. **The published checksum** has to match the file exactly. No checksum, no installation.
3. **The same company.** A signed app is only replaced by one signed by the same company. If Burnish can't tell who signed your copy, it asks you first and says who signed the new one. If your copy isn't signed, the update has to come from the same place as before, or Burnish asks you first.
4. **A virus scan.** Burnish hands every download to Windows for scanning. It can't tell whether your scanner is switched on.
5. **The same kind of copy:** the same type of installer, for your PC's chip and the same people, as far as the maker's listing says.
6. **Never over something newer.** An app that changed since the last check is left alone.
7. **No forcing.** Burnish never forces an app to close and never restarts your PC itself. An installer it runs for you is told not to either, if it's a kind with an option for that; some aren't.
8. **Your password stays yours.** When admin rights are needed, Windows asks you itself.

If a check fails, the file is thrown away and Burnish tells you why. When it updates without asking, it only says which app needs you; update that one yourself to see the reason. Major upgrades may cost money, so they're left out until you choose them.

## Silent updates

Switch on **Silent updates**, above the Update button, and one click on Update does the rest: Burnish downloads, checks and installs, without an installer to click through. Windows may still ask for admin rights, and Burnish still asks when it isn't sure. The few installers without a silent way open as usual.

## Updates without asking

Off until you turn it on, for every app or just one. Burnish then waits until an update has been out for three days, or as long as you choose. Open apps, major upgrades and anything that needs an answer wait for you. Windows may still ask for admin rights.

## From a terminal

The installer adds a `burnish` command. Open a new terminal window afterwards.

```powershell
burnish check              # what's out of date
burnish update Firefox     # one app, by its name or package
burnish update --all       # everything except major upgrades and what you skipped
burnish back Firefox       # the version before
```

It runs the same checks as the window, and asks before anything the window would ask about.

## Where your data goes

No account, no analytics, no crash reports, no server of ours. Checking does mean asking: apps' own feeds are asked on every check, Microsoft's catalogue can see which of its apps you have, and GitHub can see which of your apps are downloaded from there. [Every request Burnish makes](windows/README.md#what-it-connects-to) is listed.

## FAQ

<details>
<summary><b>Why does it say "Can't check" for some apps?</b></summary>
<br>
Some apps have no public update source Burnish can read. It says so rather than guessing.
</details>

<details>
<summary><b>Can every app go back to an older version?</b></summary>
<br>
No. Some installers refuse older versions, and some old versions can't be downloaded any more. Burnish offers it only when it has a way, and says what you may lose before it starts.
</details>

<details>
<summary><b>Does it update Windows?</b></summary>
<br>
No. Windows Update does that.
</details>

<details>
<summary><b>How do I remove it?</b></summary>
<br>
In Windows' Settings, under Apps, like any other app. Its settings and saved files go with it.
</details>

## Build from source

You need the .NET 10 SDK, and Windows to run it.

```powershell
git clone -b burnish-windows https://github.com/EnigmaticZee/Burnish.git
cd Burnish/windows
dotnet test tests/Burnish.Core.Tests
dotnet publish src/Burnish.App -c Release -o out/app
```

[windows/README.md](windows/README.md) and [windows/ARCHITECTURE.md](windows/ARCHITECTURE.md) explain how it works inside. What changed in each version is in [windows/HISTORY.md](windows/HISTORY.md).

---

<p align="center">
  Made by <b>Polite Owl</b>, part of Observant Systems · <a href="LICENSE">MIT License</a>
</p>
