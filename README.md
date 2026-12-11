# Tray Folders

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Group Windows 11 system tray icons into folders.

Each folder is one icon in the tray. Hover or click it and a small pop-up shows the icons you put in it.
Clicks on those go straight to the apps that own them, so their menus and windows open at once and at the
mouse pointer, as if you had clicked the real icon. The grouped icons themselves are tucked away in Windows'
own hidden-icons area, so only the folders are left in the tray.

Tray Folders does not replace or patch Explorer and needs no administrator rights. It is a normal program
that adds its own tray icons and uses Windows' own per-icon "show in tray" switch.

**Status: early.** It is used daily on one Windows 11 23H2 machine. See [what is tested](docs/testing.md) and
the [known limits](#known-limits) before relying on it.

## Download

Get the latest version from the [Releases page](../../releases/latest).

| File | Size | Needs |
| --- | --- | --- |
| `TrayFolders-x.y.z-win-x64.zip` | small | the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) |
| `TrayFolders-x.y.z-win-x64-self-contained.zip` | about 70 MB | nothing |

1. Unzip `TrayFolders.exe` to a folder where it can stay, for example `%LocalAppData%\Programs\TrayFolders`.
   Windows remembers tray icon settings per program path, so moving the exe later means Windows treats its
   folder icons as new ones.
2. Start it. The files are not code-signed: Windows SmartScreen may show "Windows protected your PC" the
   first time (More info → Run anyway). Some antivirus products object to what the app does; see
   [Antivirus](#antivirus).
3. Tick **Start with Windows** in the app if you want it to.

Requirements: Windows 11, 64-bit. It was developed on 23H2 (build 22631) with the taskbar at the bottom.
Windows 10 is not supported: its tray works differently.

## Using it

1. In the app's window, press **New folder**, select icons in the list on the left and press
   **Add selected** (or drag them onto the folder). Or press **Auto-group** (below).
2. A folder icon appears in the tray for each folder. A left click (or hovering, if enabled) opens it. A left,
   right or double click on an icon inside is passed on to the real icon. After a right click the folder stays
   open: the app's menu counts as part of the folder while it shows, so you can choose from it or right-click
   the next icon straight away. A click anywhere else closes the folder.
3. Right-click a folder icon for **Folder settings…** (the app's window, at that folder: name, icon,
   contents), **App settings…**, **Open on hover** and **Exit Tray Folders**.
4. Tick **Hide grouped icons from the tray** (on the Settings page) so only the folder icons remain. This
   applies within a few seconds.
5. Put things in the order you like. In the app's window, drag a folder by the handle at its left to move it
   up or down, and drag an icon to another place in its folder or onto another folder. In an open folder in
   the tray you can drag an icon to another place as well. Dragging works as it does in Windows' own tray:
   the icon stays where it is, faded, a copy of it follows the pointer, a bar marks where it will land, and
   the others move when you let go. (The order of the folder icons in the tray itself is kept by Windows:
   drag them there, like any tray icon.)

Exiting the app puts the grouped icons back in the tray, in the places they had; the next start groups them
again.

### Settings and themes

The window's **Settings** page (also reached with **App settings…** in a folder icon's menu):

- **Theme**: Match Windows (light or dark as Windows is set, with the folder pop-up following the taskbar),
  Light, Dark, Black, Midnight, Slate, Forest, Grape, Sand and Rose. The highlight colour is the theme's own
  (your Windows accent colour for the first four), one of eight others, or any colour typed as `#RRGGBB`.
- **Folder pop-up**: icon size (small to extra large), icons per row (automatic, or 1 to 8), each icon's name
  under it, and whether a left click on an icon closes the folder.
- **Folder icons in the tray**: automatic icons on a soft tile, or the icons alone.
- **Behaviour**: open on hover and how long the pointer has to rest first, hide grouped icons, put the icons
  back when the app exits, start with Windows.
- **App categories** and **About**: see [Auto-group](#auto-group) and
  [Your data](#your-data-and-removing-the-app).

### Folder icons

A folder's tray icon is made from the icons inside it (up to four) unless you give it one of its own. Click
the icon on the folder's card in the app's window and choose:

- **Automatic**: the icons inside.
- One of 48 built-in symbols (games, music, cloud, chat, tools and so on). They come from Windows' own symbol
  font and are drawn in the taskbar's text colour, like Windows' own tray icons.
- **Choose a file…**: a picture (`.png`, `.jpg`, `.bmp`, `.gif` and what else Windows can read), an `.ico`
  (the size that fits the tray best is used) or a program, whose icon is used.

The settings file keeps the file's path, not a copy. If the file is moved or deleted the folder shows the
icons inside again, and the tooltip of the icon on its card says so.

### Auto-group

**Auto-group** sorts the icons that are not in a folder yet by kind of app: Security, AI, Chat, Games, Remote
access, Network, Screenshots, Cloud, Dev tools, Media, Desktop tools, Hardware, and Other for apps it does not
know. It first shows what it would do and changes nothing until you press OK.

- It works from one shared list of well-known app names, [`categories.json`](TrayFolders/categories.json),
  matched on your PC against what each program says about itself (file name, folder, description, product,
  company) and then the icon's title. Nothing about your apps leaves the machine.
- The list is built into the app. **Settings → App categories → Get the latest list from GitHub** fetches the
  current one without waiting for a new version of the app.
- **Edit my own list…** opens `%AppData%\TrayFolders\my-categories.json`, where you can add apps to a
  category, make categories of your own, or name icons Auto-group should leave alone. Your list is asked
  first. If an app is missing that other people have too, a pull request for the shared list helps everybody
  (see [CONTRIBUTING.md](CONTRIBUTING.md)).
- A new folder is only made for two or more icons; a single icon of a kind stays in the tray.
- If you already have a folder for that kind (same name, or one you filled mostly with such apps), the icons
  are added to it instead.
- Icons that are small controls in their own right (virtual-desktop switchers, speed meters) and Explorer's
  own icons are left in the tray.

## Command line

- no arguments: start (or bring up the window of the copy that is already running)
- `--background`: start without opening the window (used by "Start with Windows")
- `--restore`: set every icon the app hid back to "show in tray", then exit (add `--quiet` for no message box)

## Your data, and removing the app

- Settings (your folders and options) are in `%AppData%\TrayFolders\settings.json`. The same folder holds
  `my-categories.json` if you made a category list of your own, and `categories.json` if you fetched a newer
  shared list. Nothing else is stored.
- The app goes online only when you press one of two buttons on the Settings page: **Get the latest list from
  GitHub** downloads one file (the shared category list), and **Check for a newer version** asks GitHub for
  the number of the newest release. Neither sends anything about your PC or your apps, and nothing is
  installed or updated by itself.
- To remove it: exit the app (that puts the icons back), untick **Start with Windows** first if you had
  ticked it, then delete the exe and the `%AppData%\TrayFolders` folder. If the app is gone and icons are
  still hidden, switch them on again under Settings → Personalization → Taskbar → Other system tray icons.

## Antivirus

A tool like this looks suspicious to behaviour monitors: it drives another program's interface (Explorer's
tray) through UI Automation, briefly makes Explorer's hidden-icons flyout transparent, captures small screen
regions to recognise icons, sends window messages to other programs' tray icons, and, while a folder is open,
listens for mouse button presses system-wide so that a click elsewhere closes the folder.

During development, Bitdefender's **Advanced Threat Defense** classed the app as malware about ten seconds
after the first forwarded click, killed it and quarantined the exe together with its settings file. An
exception for the exe's full path (Protection → Advanced Threat Defense → Settings → Manage exceptions)
solved it; file scanning still applies to the exe. Other products may react in a similar way. The source is
here for you to read and build yourself.

If a save of the settings ever fails (an antivirus blocking the file is one cause), the app's window says so
instead of losing the folders silently.

## Troubleshooting log

Create an empty file named `TrayFolders.debug` next to the exe and restart the app. It then writes what it
does to `TrayFolders.log` in the same folder. Delete `TrayFolders.debug` and restart to switch it off.

- Lines starting with `channels:` are about learning: which programs were asked, what each registered, what
  was worked out without an answer, and a summary `know N: …` with window, icon id, message number and layout
  per program. `nothing known about …` names the programs that stay on the fallback.
- Lines starting with `forward` are clicks. `directly to window …: sent` is the direct way; `the app reacted`
  or `no reaction to the v4 layout, the app reacted to v0` is a right click settling an assumed layout.
  Anything else is the fallback: what it found, where, how long the `^` flyout stayed open and why it closed.
- Indented lines starting with `folder:` follow a right click: `the app's menu is up after … ms, staying open
  with it`, then `the app's menu is gone`, or `the app showed no menu`. `folder closed: …` says why a folder
  closed after a click was passed on. `folder menu of …` is the folder icon's own menu and what was chosen.

## Known limits

- An icon Explorer does not locate is recognised by tooltip text and by comparing pixels with the picture
  Windows stored for it. Such an icon can be mismatched if its tooltip is empty or keeps changing; if tooltip
  **and** picture both differ from what Windows recorded it is not found at all, and the flyout says
  "Couldn't reach …" rather than clicking a guess.
- A pop-up is recognised when it is a standard Windows menu, or a window of the icon's program or of a helper
  program from the same folder. A pop-up shown by some unrelated process is not; the `^` flyout then closes
  after its short wait, which can close that pop-up.
- After a right click the folder follows the clicked app's menu, which is recognised the same way. A menu it
  does not recognise is not followed: with open on hover, the folder then closes when the pointer leaves it,
  and a click on that menu counts as a click elsewhere. If the app shows no menu, the folder waits 3 s for one.
- The app's menu opens at the pointer, on top of the folder, so the folder steps behind it in the window
  order while it shows. A menu that is not an always-on-top window can be covered by the folder for up to
  about a tenth of a second before that happens.
- A folder icon is drawn for the taskbar's colour. When Windows switches between light and dark, the app
  draws its icons and windows again. The built-in symbols need Windows' "Segoe Fluent Icons" or "Segoe MDL2
  Assets" font; without them the folder shows the icons inside.
- The order of the folder icons in the tray is Windows' own. Reordering folders in the app's window changes
  the list there, not the tray.
- Tray icons are drawn by their apps for the taskbar's colour. A theme whose pop-up is light over a dark
  taskbar (or the other way round) therefore puts a small backdrop in the taskbar's tone behind each icon.
- Through Explorer, a double click reaches the real icon as click, click, double click, and borrows the
  mouse pointer for a moment; a right click leaves the pointer at the real icon's place, where its menu
  opens. Direct clicks do neither.
- While the app is asking programs for their message numbers (seconds, at start and when a folder gets a new
  program), other programs that look for the taskbar window by its class name find the app's stand-in. Tray
  icon traffic is passed on; a program that expects the real taskbar's inner windows there will not find them
  during those seconds.
- Asking makes the grouped programs register their icons again. Wallpaper Engine creates a new hidden window
  each time; Electron apps remove and re-add their icon.
- The first right click on an icon with an assumed layout can take up to a second longer when the first
  layout tried is the wrong one. If such a program showed its menu from a different process, the app would not
  see the reaction and would repeat the click through Explorer.
- After a left click through Explorer on an icon that is still visible in the tray, Explorer shows that
  icon's tooltip.
- Pictures in the flyout are Windows' stored snapshot of each icon, so animated or status-changing icons
  look static.
- After an Explorer restart, the occasional app does not put its tray icon back until that app is restarted.
- Tools that force "always show all tray icons" will fight the hiding.

## Build from source

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
dotnet publish TrayFolders -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=embedded -o dist
```

The app is then the single file `dist\TrayFolders.exe`. Exit a running copy before publishing over it.

[How it works](docs/how-it-works.md) explains the two ways a click reaches a real tray icon, how hiding
works, and where things are in the source.

## Contributing

Bug reports and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). Reports about a specific
app whose icon does not react are the most useful ones: the troubleshooting log shows why.

## License

[MIT](LICENSE)
