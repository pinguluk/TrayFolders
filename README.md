# Tray Folders

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Group Windows 11 system tray icons into folders.

![Before: fourteen icons in the tray. After: three folders, one of them open.](docs/images/hero.png)

Each folder is one icon in the tray. Hover or click it and the icons you put in it show in a small pop-up.
A click on one of them goes to the real icon, so the app's menu or window opens as usual.

## Get it

1. Download the zip from the [latest release](../../releases/latest). Windows 11, 64-bit.
2. Unzip it to a folder where it can stay, and start `TrayFolders.exe`.
3. Press **Auto-group**, or press **New folder** and drag icons onto it.

There is no installer and it needs no administrator rights. It does change a few of Windows' own tray
settings for your user account, and exiting the app puts them back: see
[What it changes in Windows](#what-it-changes-in-windows).

The small zip needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0); the
"self-contained" one needs nothing, and holds a few DLLs that stay in the folder next to `TrayFolders.exe`.
The files are not code-signed, so Windows SmartScreen may ask once
(More info → Run anyway), and some antivirus products object to what the app does:
see [Troubleshooting](docs/troubleshooting.md#antivirus).

## What it looks like

![The Folders page: tray icons on the left, your folders on the right](docs/images/folders.png)

![The Settings page: themes, the folder pop-up's look, and a live preview](docs/images/settings.png)

![Four looks of the folder pop-up](docs/images/popups.png)

## What it does

- Left, right and double clicks in a folder reach the app that owns the icon
- **Auto-group** sorts your tray by kind of app (games, chat, cloud, hardware and so on)
- Drag icons and folders to put them in order
- Themes for the window and for the pop-up, or colours of your own; icon size, names, icons per row
- Icons of apps that are not running can stay, faded, or be left out; a whole folder can be hidden
- Windows' own `^` arrow can be switched off, so that only your folders are left
- A folder's icon is made from the icons inside, or pick one of 48 symbols or a picture of your own

## What it changes in Windows

All of it is for your user account only. The app's window says the same in a card at the first start.

- Icons you put in a folder are switched to hidden with Windows' own switch for each icon (Settings →
  Personalization → Taskbar → Other system tray icons), and each folder's own icon is switched to shown.
  Icons of security software, such as an antivirus, are never hidden.
- Only if you tick it: Windows' `^` arrow is switched off while the app runs (**Hidden icon menu** on the
  same page of Windows' Settings).
- Only if you tick it: the app is added to the programs that start with Windows.
- Your folders and options are saved in `%AppData%\TrayFolders`.

To undo it:

- **Exit Tray Folders**, a button at the top right of the app's window and an entry in a folder icon's menu,
  puts the icons and the arrow back, unless you unticked that on the Settings page.
- **Put all icons back now** on the Settings page does it without exiting. `TrayFolders.exe --restore` does
  it from a shortcut or a command line.
- If the app is ended some other way (killed, a crash, the power goes), the icons it hid stay hidden. The
  app writes down which icons it hides before it hides them, so none is forgotten. Start it again: its
  window says what happened, your folders work as before, and the ways above put everything back.
- Without the app, switch the icons and **Hidden icon menu** on yourself on that page of Windows' Settings.
- To remove the app, see [Your data, and removing the app](docs/guide.md#your-data-and-removing-the-app).

## More

- [Guide](docs/guide.md): every setting, Auto-group, the command line, your data, removing the app
- [Troubleshooting](docs/troubleshooting.md): antivirus, the log, known limits
- [How it works](docs/how-it-works.md) · [What is tested](docs/testing.md) · [Changelog](CHANGELOG.md) ·
  [Contributing](CONTRIBUTING.md)

Status: early. It is used daily on one Windows 11 23H2 machine.

## Build from source

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
dotnet publish TrayFolders -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=embedded -o dist
```

## License

[MIT](LICENSE)
