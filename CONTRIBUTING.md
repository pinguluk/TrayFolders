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

- Read [docs/how-it-works.md](docs/how-it-works.md) first: most of the code exists because of something
  Explorer or a particular tray app does, and the comments say what.
- Build, with the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows, from the
  repository's folder: `dotnet build TrayFolders -c Release -r win-x64 --self-contained false`. It should end
  with no warnings and no errors.
- Then run the off-screen checks: `pwsh -NoProfile -File tests/offscreen.ps1`. They take a minute or two;
  the last line says how many checks ran and how many failed, and the exit code is 0 only when none
  failed. Windows are drawn outside the screen and no click is sent. The settings go to a folder of the
  script's own; the made-up icon records and Windows' `^` arrow switch it writes go under
  `HKCU\Software\TrayFoldersTest\<process id>`. Both are removed at the end, and the real icon records are
  only read. [What is tested](docs/testing.md#automated-checks) lists what the checks cover.
- A change comes with checks. For each behaviour you add or change, add checks to `tests/offscreen.ps1` in
  the style of the ones there: `Check "what was done: the values seen" (condition)`. Code that writes
  registry values or files is pointed at the test folder and the test key with the hooks the script already
  uses (`AppConfig.DirOverride`, `TrayChevron.KeyPath`, `TrayRegistry.Root`, `TrayRegistry.RefuseWrite`), or
  with a small hook of the same kind: a check never touches real values. A change goes in with every check
  passing and a build without warnings.
- The checks do not reach the real tray, Explorer or other programs' icons, so also say in the pull request
  what you tried by hand in the real tray, and on which Windows build.
- If your change shows in the window or in the pop-up, draw the pictures in `docs/images` again:
  `pwsh -NoProfile -File tools/make-screenshots.ps1` draws them from the built app into `tools/out`, with
  made-up folders and a test settings folder. Look at each one and copy those that changed to `docs/images`
  under the same names. It takes the example apps' icons (Steam, Discord, Slack and other well-known apps)
  from Windows' own records of tray icons, which it only reads, so it stops with "no stored icon for …" on
  a PC where one of them never had a tray icon. Then say so in the pull request and leave the pictures.
- Keep comments about why, in plain words. Files are UTF-8 without a byte order mark, with LF line endings
  and four spaces (two in JSON, YAML, the project file and the manifest); `.editorconfig` and
  `.gitattributes` say the same. Some Windows tools add a byte order mark or CRLF line endings when they
  write a file (Windows PowerShell's `Set-Content` and `Out-File`, for example): look at `git diff --stat`
  before you commit, and if a file shows as changed from top to bottom, that is what happened.
- One change per pull request. For anything bigger than a fix, open an issue first so the direction can be
  agreed on before you spend the time.

By contributing you agree that your contribution is licensed under the [MIT License](LICENSE).
