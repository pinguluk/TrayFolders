# Guide

Everything the app can do, in more words than the [README](../README.md).

## Installing

Get the latest version from the [Releases page](https://github.com/pinguluk/TrayFolders/releases/latest).

| File | Size | Needs |
| --- | --- | --- |
| `TrayFolders-x.y.z-win-x64.zip` | small | the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) |
| `TrayFolders-x.y.z-win-x64-self-contained.zip` | about 70 MB | nothing |

1. Unzip it to a folder where it can stay, for example `%LocalAppData%\Programs\TrayFolders`. The small zip
   holds `TrayFolders.exe`; the self-contained one also has a few DLLs of .NET that stay next to it.
   Windows remembers tray icon settings per program path, so moving the exe later means Windows treats its
   folder icons as new ones.
2. Start it. The files are not code-signed: Windows SmartScreen may show "Windows protected your PC" the
   first time (More info → Run anyway).
3. Tick **Start with Windows** on the Settings page if you want it to.

Requirements: Windows 11, 64-bit. It was developed on 23H2 (build 22631) with the taskbar at the bottom.
Windows 10 is not supported: its tray works differently.

## Folders

1. In the app's window, press **New folder**. In the **Tray icons** list on the left, click an icon to select
   it (Ctrl or Shift for several) and press **Add selected icons** on the folder, or drag the icons onto it.
   Or press **Auto-group** (below).
2. A folder icon appears in the tray for each folder. A left click (or hovering, if enabled) opens it. A left,
   right or double click on an icon inside is passed on to the real icon. After a right click the folder stays
   open: the app's menu counts as part of the folder while it shows, so you can choose from it or right-click
   the next icon straight away. A click anywhere else closes the folder.
3. Right-click a folder icon for **Folder settings…** (the app's window, at that folder: name, icon,
   contents), **App settings…** and **Exit Tray Folders**. The same **Exit Tray Folders** is a button at the
   top right of the app's window. With no folder at all, closing the window closes the app.
4. Put things in the order you like. In the app's window, drag a folder by the handle at its left to move it
   up or down, and drag an icon to another place in its folder or onto another folder. In an open folder in
   the tray you can drag an icon to another place as well. Dragging works as it does in Windows' own tray:
   the icon stays where it is, faded, a copy of it follows the pointer, a bar marks where it will land, and
   the others move when you let go. (The order of the folder icons in the tray itself is kept by Windows:
   drag them there, like any tray icon.)

Exiting the app puts the grouped icons back in the tray, in the places they had; the next start groups them
again. If the app is ended some other way (killed, a crash, the power goes), they stay hidden until it runs
again. Its next start says so in the window, and **Put all icons back now** on the Settings page puts them
back.

### The list of tray icons

Windows keeps a record of every app that ever showed a tray icon, so the list has two parts:

- **In the tray now**: the icon exists at this moment, in the tray or behind Windows' `^` arrow.
- **Not in the tray now**: the app is not running, or it runs without an icon (an app that works in the
  background as a service does). Such an app can still be put in a folder, ready for when its icon is back.
  Tick **Also list apps that aren't running** to see all of them.

### Apps that are not running

An icon in a folder whose app shows no tray icon right now is drawn faded. A click on it starts the app.
If you would rather not see it:

- the eye on the icon's chip (Folders page) leaves that one icon out of the folder until its app is back
- **Hide icons of apps that are not running** (Settings page) does so for all of them

### Hiding a folder

The eye on a folder's card takes the folder's icon out of the tray. The icons in it stay grouped, so with
**Hide grouped icons from the tray** on they stay out of the tray too: a place for icons you never want to
see. Windows still shows them behind its `^` arrow, unless that is switched off too (below). If every folder
is hidden, nothing of Tray Folders is in the tray: start it again to get its window. It keeps running until
you press **Exit Tray Folders** there.

### Windows' own ^ arrow

The `^` arrow at the left of the tray is Windows' own menu of hidden icons, and that is where grouped icons
live while they are hidden. **Hide Windows' ^ arrow** (Settings page, under Behaviour) switches it off. It
is the same switch as Windows' own (Settings → Personalization → Taskbar → Other system tray icons →
**Hidden icon menu**), and Windows follows it at once, without restarting Explorer.

- Tray Folders keeps the arrow off while it runs and switches it on again when it exits: without the app
  there are no folders, and whatever is still hidden has to be reachable. `--restore` switches it on too.
  An arrow you switched off in Windows yourself is left as it is. Windows shows the arrow only while
  something is behind it, so after an exit that put every icon back there is none to see.
- Icons behind the arrow that are in no folder cannot be reached while it is off. The note under the box
  names them.
- A click that has to go through Explorer (see [How it works](how-it-works.md)) needs that menu. The app
  then switches the arrow on for as long as the click takes, and off again.

## Settings

The window's **Settings** page (also reached with **App settings…** in a folder icon's menu). The pane on
the right is a live preview: it shows a folder with the settings as they are, and acts out a change of
"open on hover" or "close after a click".

- **Settings window**: the theme of the app's own window (Match Windows, Light, Dark, Black, Midnight,
  Slate, Forest, Grape, Sand, Rose, or **Your own**, made from one colour you pick) and its highlight colour
  (the theme's own, one of eight others, or your own).
- **Folder pop-up**: its theme, separate from the window's (the same as the window, matching the taskbar,
  any of the themes, or a colour of your own); what is behind each icon (decided by the app, nothing, or a
  colour); icon size (small to extra large); icons per row (automatic, or 1 to 8); each icon's name under
  it; whether a left click on an icon closes the folder; whether icons of apps that are not running are
  left out.
- **Folder icons in the tray**: what is behind a folder's icon. Automatic (a soft tile in the taskbar's
  tone behind icons made from the icons inside), none (the icons alone, a little larger), or a tile in a
  colour you pick, which is also put behind a folder's symbol.
- **Behaviour**: open on hover and how long the pointer has to rest first, hide grouped icons, hide Windows'
  `^` arrow, put the icons back when the app exits, start with Windows. **Put all icons back now** puts
  every icon the app has hidden back in the tray, switches Windows' `^` arrow on again if the app switched
  it off, and unticks **Hide grouped icons from the tray**, so they stay. Your folders are kept.
- **App categories** and **About**: see [Auto-group](#auto-group) and
  [Your data](#your-data-and-removing-the-app).

"Your own" and "A colour…" open a colour picker: drag on the square (how strong, how bright) or on the
strip (which colour), or type a colour as `#RRGGBB` and press Enter. The colour is put to use each time you
let go of the mouse.

## Folder icons

A folder's tray icon is made from the icons inside it (up to four) unless you give it one of its own. Click
the icon on the folder's card in the app's window and choose:

- **Automatic**: the icons inside.
- One of 48 built-in symbols (games, music, cloud, chat, tools and so on). They come from Windows' own symbol
  font and are drawn in the taskbar's text colour, like Windows' own tray icons.
- **Choose a file…**: a picture (`.png`, `.jpg`, `.bmp`, `.gif` and what else Windows can read), an `.ico`
  (the size that fits the tray best is used) or a program, whose icon is used.

The settings file keeps the file's path, not a copy. If the file is moved or deleted the folder shows the
icons inside again, and the tooltip of the icon on its card says so.

## Auto-group

**Auto-group** sorts the icons that are not in a folder yet by kind of app: Security, AI, Chat, Games, Remote
access, Network, Screenshots, Cloud, Dev tools, Media, Desktop tools, Hardware, and Other for apps it does not
know. It first shows what it would do and changes nothing until you press OK.

- It works from one shared list of well-known app names, [`categories.json`](../TrayFolders/categories.json),
  matched on your PC against what each program says about itself (file name, folder, description, product,
  company) and then the icon's title. Nothing about your apps leaves the machine.
- The list is built into the app. **Settings → App categories → Get the latest list from GitHub** fetches the
  current one without waiting for a new version of the app.
- **Edit my own list…** opens `%AppData%\TrayFolders\my-categories.json`, where you can add apps to a
  category, make categories of your own, or name icons Auto-group should leave alone. Your list is asked
  first. Upper and lower case do not matter in a category's name: `games` in your list is the built-in
  `Games`, and the folder is named as you wrote it. If an app is missing that other people have too, a pull
  request for the shared list helps everybody (see [CONTRIBUTING.md](../CONTRIBUTING.md)).
- A new folder is only made for two or more icons; a single icon of a kind stays in the tray.
- If you already have a folder for that kind (same name, or one you filled mostly with such apps), the icons
  are added to it instead.
- Icons that are small controls in their own right (virtual-desktop switchers, speed meters) and Explorer's
  own icons are left in the tray.
- Security software (antivirus, endpoint protection) is always left in the tray, whatever a category list
  says. If you put its icon in a folder yourself, you can click it there, but it is not hidden from the tray,
  and the folder's card says so. The "Security" folder is for password managers and the like.

## Command line

- no arguments: start (or bring up the window of the copy that is already running; a copy that is still
  starting opens it once it is up, and if it does not answer within a few seconds a message says so)
- `--background`: start without opening the window (used by "Start with Windows")
- `--restore`: set every icon the app hid back to "show in tray", then exit (add `--quiet` for no message box).
  It does what **Put all icons back now** on the Settings page does, and works when no folder icon is left
  in the tray to exit the app from. Its exit code is 0 when everything is back and 1 when Windows refused
  something (an icon is still hidden, or the `^` arrow is still off). PowerShell and the Command Prompt do
  not wait for a windowed program like this one, so a script gets the code this way:
  `(Start-Process TrayFolders.exe '--restore --quiet' -Wait -PassThru).ExitCode`

## Your data, and removing the app

- Settings (your folders and options) are in `%AppData%\TrayFolders\settings.json`. After every save the app
  keeps a second copy next to it, `settings.backup.json`. The same folder holds `my-categories.json` if you
  made a category list of your own, `categories.json` if you fetched a newer shared list, and a damaged
  settings file if there ever was one (see below). Nothing else is stored.
- If `settings.json` cannot be read when the app starts (it was cut short, or edited by hand with a mistake
  in it), the app does not write over it. It moves the file aside as `settings.broken-<date>-<time>.json`,
  loads the second copy instead, and its window says what happened and where the file is, with the line of
  the mistake when it found one. Without a usable copy it starts with no folders. To go back to a file you
  repaired, exit the app and put the file there as `settings.json`.
- If `settings.json` is missing and the second copy is there, the copy is loaded and the window says so. To
  start from nothing, delete both files while the app is not running.
- If an older version of the app saved the settings, the options it does not know are put back from the
  second copy at the next start of the newer version: see
  [Troubleshooting](troubleshooting.md#an-older-version-next-to-a-newer-one).
- The app goes online only when you press one of two buttons on the Settings page: **Get the latest list from
  GitHub** downloads one file (the shared category list), and **Check for a newer version** asks GitHub for
  the number of the newest release. Neither sends anything about your PC or your apps, and nothing is
  installed or updated by itself.
- To remove it: exit the app (that puts the icons back), untick **Start with Windows** first if you had
  ticked it, then delete the exe and the `%AppData%\TrayFolders` folder. If the app is gone and icons are
  still hidden, switch them on again under Settings → Personalization → Taskbar → Other system tray icons.

