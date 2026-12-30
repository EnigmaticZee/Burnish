# Burnish for Windows

In the making: nothing to download yet. The plan is in [ARCHITECTURE.md](ARCHITECTURE.md).

What exists so far:

- **The check command**, `burnish-cli check`: lists the apps on a PC and which are out of date, using
  Microsoft's WinGet catalogue. It only reads; it changes nothing.
- **An empty app:** a tray icon and a window with nothing in it.

## What it connects to

No account, no telemetry, no server of our own. This is every request it makes:

| Request | When |
| --- | --- |
| WinGet's catalogue, `cdn.winget.microsoft.com` | At most once a day, on a check |

The list of installed apps never leaves the PC.

## Tests

`dotnet test tests/Burnish.Core.Tests` runs the rules on Windows, a Mac or Linux. On every push, GitHub
also builds the app and uses it on a clean Windows machine (`tests/hands-on.ps1`).
