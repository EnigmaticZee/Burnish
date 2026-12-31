# Version history: Burnish for Windows

## 1.0.0 — not released yet
The bell now rings on Windows.

+ Burnish finds updates for the apps you already have, and installs them once every check passes.
+ Changed your mind? Go back to the version you had before.
+ It asks when it isn't sure. It would rather say "can't check" than guess.
+ No account, no tracking, and nothing leaves your PC except the questions it takes to find updates.

- **One place for your updates.** Burnish looks in Microsoft's app catalogue, in each app's own
  update feed and on GitHub. Updates that may cost money are marked, and left out until you choose them.
- **Every download is checked before anything is touched.** The file has to match its published
  checksum, a signed app has to come from the same company as the copy you have, and Windows
  is asked to scan it. If Burnish can't tell who signed your copy, it asks you first. If a check fails, the file is
  thrown away. Burnish tells you why, or, when it updates without asking, which app needs you.
- **Going back.** Burnish remembers what an app was updated from and can put it back. Some apps lose
  settings or refuse, and Burnish says so before it starts.
- **Silent updates.** With the switch above the Update button on, one click on Update does everything. With it off,
  each installer opens for you. An installer without a silent way opens either way.
- **Updates without asking, if you like.** Off unless you switch it on. Burnish waits three days after a
  release, leaves open apps alone and never installs a major upgrade by itself.
- **It works from a terminal as well.** `burnish check`, `burnish update <app>`, `burnish update --all` and
  `burnish back <app>` use the same checks and the same settings as the window.
- **Burnish updates itself too.** It looks once a day and tells you. You choose when.
- **Windows will warn you the first time.** Burnish is free and has no paid certificate, so Windows
  says it doesn't know the maker. Choose **More info**, then **Run anyway**.
