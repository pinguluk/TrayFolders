# Changelog

All notable changes to Tray Folders. Versions follow [Semantic Versioning](https://semver.org/); while the
version starts with 0, anything may still change.

## 0.2.0 - not released yet

### Added

- Icons of apps that are not running can be left out of their folder instead of staying in it, faded: for
  all icons (Settings page) or one by one (the eye on an icon's chip). A click on a faded icon starts its app
- A folder can be hidden: the eye on its card takes its icon out of the tray while the icons in it stay
  grouped
- An icon in a folder can have a name of your own: the pencil on its chip, or a double click on the chip.
  The window and the pop-up show it; the app's own name stays in the tooltips, and finding the icon and
  Auto-group still go by it. The name goes along to another folder. Version 0.1.0 does not know these names
  and drops them when it saves, but the next start of this version puts them back from `settings.backup.json`
- The folder pop-up has a theme of its own, separate from the window's
- "Your own" theme for the window and for the pop-up, made from one colour, and a colour picker for it and
  for the highlight colour. It replaces the box for typing `#RRGGBB`; a colour can still be typed in the
  picker
- Icon background in the pop-up: decided by the app, none, or a colour
- Background of the folder icons in the tray: a soft tile, none, or a tile in a colour of your own
- "Hide Windows' ^ arrow": Windows' own menu of hidden icons is off while the app runs and back when it
  exits. A click that has to go through that menu switches the arrow on for as long as it takes
- A live preview on the Settings page; changing "open on hover" or "close after a click" is acted out
- **Exit Tray Folders** is also a button at the top right of the app's window, so the app can be stopped
  when no folder icon is in the tray
- At the first start, a card on the Folders page says what the app changes in Windows and how to undo it
- **Put all icons back now** on the Settings page puts every icon the app hid back in the tray, switches
  Windows' `^` arrow on again if the app switched it off and unticks "Hide grouped icons", without exiting
- After a run that did not end with Exit or with the Windows session (the app was killed, crashed or lost
  power), the next start says in the window that the grouped icons stayed hidden
- When Windows refuses the app's changes to the tray (security software can block them), the window says so
  in a strip under both pages: how many changes were refused and what that means (grouped icons are not
  hidden, icons could not be put back, the `^` arrow stays as it is), with "Try again" and a button that
  opens the Troubleshooting page. The strip goes away once a later try works. A failed save of the settings
  shows there too. `--restore` says what it could not do, and so does Exit, in a message before the app
  closes, since nothing tries again after that
- Every save of the settings keeps a second copy, `settings.backup.json`. If an older version of the app
  rewrote `settings.json` and dropped the options it does not know, the next start puts them back from the
  copy and keeps what was changed in the older version. A missing `settings.json` is loaded from the copy.
  The window says what happened in a strip with an OK button
- **Save settings to a file…** and **Load settings from a file…** on the Settings page: your folders and
  options in a `.json` file, to keep as a copy or to take to another PC. Loading says what it replaces and
  asks first. What only this PC knows stays out of the file and is never taken from one: which icons the app
  hid here, the numbers Windows knows the folder icons by, and "Start with Windows". A `settings.json` copied
  from another PC is read too, also one written by version 0.1.0. A damaged file, or one that holds no Tray
  Folders settings, is refused and changes nothing. When a file cannot be read or saved (it is gone, another
  program holds it, the disk is full), the line under the buttons says so in plain words
- `--restore` ends with exit code 1 when Windows refused to show an icon again or to switch the `^` arrow
  on, when the settings could not be saved (the next start would hide the icons again), or when a copy of
  the app that is running did not close; then it changes nothing, as that copy would save its own settings
  over these. 0 when everything is back, so a script can tell (see "Command line" in `docs/guide.md`)
- `--exit` asks the copy that is running to exit as **Exit Tray Folders** does (the icons go back in the
  tray unless you unticked that) and waits up to 10 seconds: exit code 0 when it closed or none was running,
  1 when it did not close. `--quiet` leaves out the messages. `--show` opens the window of the copy that is
  running, or starts the app with its window open
- The Troubleshooting page says why an antivirus may stop the app, how to check a download against
  `SHA256SUMS.txt`, how to allow the app alone without switching any protection off, and how to report the
  false alarm
- A ring in the highlight colour shows which control the keyboard is on, after Tab or the arrow keys (not
  after a click). It stands out at least 3 to 1 from what is around it in every theme. The icon picker and
  the colour picker, opened with the keyboard, take the keyboard with them; Tab goes round inside them and
  Esc closes them. When a change draws the folder cards anew, the keyboard stays on the control it was on,
  also after Tab out of an icon's name box
- A screen reader can say the name of every control in the window, also of those that show only a symbol or
  a colour (the eyes, ✕ on a chip, a folder's icon, the theme and highlight colours, the symbols in the icon
  picker), and of each icon in a folder's pop-up. It is told which theme, highlight colour and pop-up theme
  are in use. Lists of choices are no longer stops of their own for Tab
- For contributors: `tests/offscreen.ps1` checks the windows, the themes, the settings file and more against
  the built app without showing anything on screen, and ends with a count and an exit code;
  `tools/make-screenshots.ps1` draws the pictures in `docs/images`; `pwsh tools/check-categories.ps1` checks
  `categories.json` before a pull request. The build on GitHub runs that check first, the way the app judges
  a list it fetches: it turns down an `updated` day that has not come yet (every copy that fetched such a
  list would refuse all later ones until that day) and a changed list that kept its old date

### Changed

- A DLL (or other file that stores icons) chosen as a folder's icon shows the first icon stored in it, not
  Windows' plain icon for DLLs. A program chosen as one shows its icon as before
- The two buttons that go online (**Get the latest list from GitHub**, **Check for a newer version**) say in
  their tooltip what they fetch and from which address, and **See the list on GitHub**, **Project page** and
  **Report a problem** say which page they open in the browser. When GitHub cannot be reached, the line
  under the button says so in plain words ("Could not reach GitHub. Check the connection and try again.")
  instead of the text of the error; with the troubleshooting log on, the error goes to the log
- Security software (antivirus, endpoint protection) is left alone. Auto-group never puts it in a folder.
  If you put its icon in a folder yourself, you can click it there, but it is never hidden from the tray,
  and the folder's card says so; one that an earlier version hid is put back. The app never asks such a
  program about its icon and never sends it a click: a click on it in a folder goes through Explorer. Which
  programs count is a fixed list of product names in the app that no category list can change. In
  `categories.json` the antivirus names moved from "Security" to the leave-alone list; password managers
  stay in "Security"
- The list of icons the app hid is saved before any icon is hidden, so a copy that is killed half-way loses
  track of none. If the list cannot be saved, the icons are left showing and the window says so. An icon
  that Windows refused to put back stays on the list for the next try
- A `settings.json` that cannot be read is moved aside as `settings.broken-<date>-<time>.json` and the copy
  is loaded, instead of the file being replaced. A copy that is needed and cannot be read either is moved
  aside too, as `settings.backup.broken-<date>-<time>.json`. Settings written by a newer version are kept
  and written back
- A save writes the settings to the disk before it puts them in place, and waits a moment for another
  program that holds the file (a scan, a sync) instead of failing at once
- With no folder at all, closing the window closes the app instead of leaving it running unseen. With every
  folder hidden it keeps running, and the window says how to stop it
- The self-contained download is no longer one compressed file that unpacks the .NET runtime's DLLs into a
  temporary folder when it starts. The zip now holds `TrayFolders.exe` with those DLLs next to it, as
  ordinary files; keep them together in one folder. The small download is unchanged
- The list of tray icons has two parts, "In the tray now" and "Not in the tray now", and finds icons that
  Explorer does not report by their recorded id
- With **Animation effects** off in Windows (Settings → Accessibility → Visual effects), a folder's pop-up and
  the icon and colour pickers in the window appear at once instead of fading in, as the preview on the
  Settings page already did
- "Add selected" is now "Add selected icons": it shows how many are selected and cannot be pressed when none are
- The yellow banner suggests dragging the icons first and restarting Explorer second, or only the restart
  when Windows' `^` arrow is off
- The exe is called "Tray Folders" in Task Manager and in its Properties
- The README is short and has screenshots; the details moved to `docs/guide.md` and
  `docs/troubleshooting.md`

### Fixed

- An app whose program file does not end in `.exe` (a `.bin`, say) shows its own icon in the pop-up, on its
  chip and in the folder's icon. Before, Windows' small snapshot of the tray icon was swapped for the icon of
  the file's type, a blank page. The icon stored in a program file is now taken whatever the file is called,
  and a small snapshot is kept rather than a type's icon when the file stores none
- `--restore` also makes Windows' menu of hidden icons visible again if a killed copy left it invisible
- The yellow banner no longer counts a folder you hid as an icon still inside the `^` area, so it no longer
  stays up for good once a folder is hidden; a folder with a very long name is found in the tray too
- The folder cards are no longer drawn anew every few seconds while the window reads the tray again, only
  when something on them changed. A folder's name being typed keeps what was typed, and a tooltip stays open
- An icon moved to another folder with **Add selected icons**, or by dragging its row onto a folder, keeps
  what was set for it, such as being left out while its app is closed. Before, it started over as a new icon
- Auto-group: a category of your own list is the same as a built-in one whatever its upper and lower case.
  `games` in your list and the built-in `Games` make one folder, named as in your list, instead of two
  categories of one icon each that were both left out
- On a pop-up colour of your own, the text is black or white, whichever reads better on that colour. Before,
  many medium blues, greens, reds and greys got white text that was hard to read. The folder's name and the
  names under the icons are drawn in a quieter colour that is kept readable, instead of see-through
- With the taskbar set to hide automatically, a folder's pop-up opens above its icon. Before, it opened
  beside the icon, over the taskbar. With a taskbar that stays, it opens where it always did
- Starting the app while the copy that started with Windows is still coming up opens its window once it is
  up. Before, that second start did nothing at all. If the running copy does not answer within five seconds,
  a message says so and how to stop it. `--restore` reaches a copy that is still starting the same way
- A second start no longer reads the settings file while another copy runs. Reading it can put options back
  from the backup or move a damaged file aside, and that is now left to the copy that owns the file
- A folder icon that Explorer was not ready for, at sign-in with **Start with Windows** or while Explorer
  restarts, is put in the tray a moment later: it is tried again every 2 seconds for two minutes, then every
  30 seconds. Before, it stayed away until Explorer's next restart. A folder icon that Explorer dropped is
  added again the next time it changes. The troubleshooting log notes both
- After an Explorer restart, and when the display, its scale or the size of small icons changes, the folder
  icons are drawn again at the size the taskbar wants now. Before, they kept the size they were drawn at and
  looked blurred, too small or too big
- A double click, or two quick clicks, on the faded icon of a closed app starts the app once. Before, it was
  started twice. Another start of the same app within five seconds does nothing; a click after that, or
  after a click has reached its icon, starts it as before
- Every text in the window and in the pop-up keeps a contrast of at least 4.5 to 1 with what is behind it,
  in every theme, with every highlight colour, on colours of your own, and under the pointer. Before, the
  names of apps that are not running, buttons and choices that cannot be pressed, and the quieter text could
  be too pale or see-through. An app that is not running now has only its icon faded, its name stays
  readable in the quieter colour; a button that cannot be pressed loses its edge instead of fading. A window
  colour of your own in the middle tones is taken a little darker or lighter so that its text reads well
- The README and "How it works" said that the app changes nothing in Windows and that nothing is lost after
  a kill. They now list what is changed and the ways back, the one by hand included

### Removed

- "Open on hover" in a folder icon's menu. It is on the Settings page only
- The app no longer tries every private message number on a program that runs with higher rights than it
  does (as administrator or as a system service) to find the one Windows lets through. Clicks on such an
  icon now go through Explorer, unless the program refreshes its icon while the app is listening

## 0.1.0 - 2026-12-12

First public version.

- Folders in the system tray: each folder is one tray icon; hover or click opens a pop-up with the icons in it
- Left, right and double clicks on an icon in a folder go straight to the app that owns it, with a fallback
  through Explorer for apps that cannot be reached directly
- A folder stays open after a right click, together with the app's menu
- Grouped icons are hidden from the tray with Windows' own per-icon switch, and put back in their places when
  the app exits, when an icon leaves its folder, or with `--restore`
- Auto-group: sorts the ungrouped tray icons into folders by kind of app, after showing what it would do
- A folder's icon is made from the icons inside, or one of 48 built-in symbols, or a picture, `.ico` or
  program of your choice
- The click layout that a right click settled for an app is remembered, so the first click after a restart
  is as fast as the rest
- "Folder settings…" and "App settings…" in a folder icon's menu; start with Windows; open on hover
- Themes: Match Windows, Light, Dark, Black, Midnight, Slate, Forest, Grape, Sand and Rose, each with a
  highlight colour of its own, one of eight others, or any `#RRGGBB`
- A Settings page: icon size, icons per row and icon names in the folder pop-up; whether a click closes the
  folder; automatic folder icons with or without their tile; how long hovering takes
- Reordering by dragging: folders and the icons in them in the app's window, and icons inside an open
  folder. As in Windows' tray, the dragged icon stays in place, faded, a copy follows the pointer, and a bar
  marks where it will land
- One shared list of app categories for Auto-group (`TrayFolders/categories.json`), which the app can
  refresh from GitHub on request, plus a list of your own that is asked first
- "Check for a newer version" on the Settings page. The app goes online only for that and for the list, and
  only when asked
