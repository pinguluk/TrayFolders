# Contributing

Thanks for wanting to help. Tray Folders is a small project; this page is short on purpose.

## Reporting a problem

Open an issue and include:

- your Windows version and build (Settings → System → About), display scaling, and where the taskbar is
- what you did, what you expected and what happened instead
- for a tray icon that does not react, or reacts late: the app's name and version, and the lines of the
  troubleshooting log from one try ([Troubleshooting](docs/troubleshooting.md#troubleshooting-log) says how to switch the log on). Look through the lines before
  posting them: they name programs that run on your PC and their window titles.

## Adding an app to Auto-group

The list of app names is one file, [`TrayFolders/categories.json`](TrayFolders/categories.json). It is built
into the app, and the app can fetch the current copy from this repository when the user asks, so a merged
change reaches people without a new release.

A pull request that adds a well-known app to a category is welcome:

- add a lower-case keyword to the category's `apps`. A plain keyword matches at the start of a word (`steam`
  also finds `steamwebhelper`), `=word` must be a whole word, `*text` may sit anywhere (`*vpn` finds
  `nordvpn`). Keep it specific enough not to catch unrelated apps
- categories are checked in order and the first hit wins
- antivirus and other security software go in no category: the app leaves them alone by a fixed list in
  [`TrayFolders/Categorizer.cs`](TrayFolders/Categorizer.cs), which no category list can change
- set `updated` to the day of the change (`yyyy-MM-dd`): a fetched list only replaces an older one
- say in the pull request which program it is for, and what its exe is called
- run `pwsh tools/check-categories.ps1` before you open the pull request; the build runs the same check

## Code changes

- Build: `dotnet build TrayFolders -c Release -r win-x64 --self-contained false`. Then run the off-screen
  checks: `pwsh -NoProfile -File tests/offscreen.ps1` (about a minute; the last line says how many checks
  ran and how many failed). Windows are drawn outside the screen and no click is sent. The settings go to a
  folder of the script's own; the made-up icon records and Windows' `^` arrow switch it writes go under
  `HKCU\Software\TrayFoldersTest\<process id>`. Both are removed at the end, and the real icon records are
  only read. The checks cover the themes, the windows, reordering, the category list and the settings file,
  not the tray itself, so also say in the pull request what you tried by hand in the real tray, and on which
  Windows build.
- Read [docs/how-it-works.md](docs/how-it-works.md) first: most of the code exists because of something
  Explorer or a particular tray app does, and the comments say what.
- Keep comments about why, in plain words. Files use LF line endings and four spaces.
- One change per pull request. For anything bigger than a fix, open an issue first so the direction can be
  agreed on before you spend the time.

By contributing you agree that your contribution is licensed under the [MIT License](LICENSE).
