# Tray Folders

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Group Windows 11 system tray icons into folders.

![Before: fourteen icons in the tray. After: three folders, one of them open.](docs/images/hero.png)

Each folder is one icon in the tray. Hover or click it and the icons you put in it show in a small pop-up.
A click on one of them goes to the real icon, so the app's menu or window opens as usual.

## Get it

1. Download the zip from the [latest release](https://github.com/pinguluk/TrayFolders/releases/latest). Windows 11, 64-bit.
2. Unzip it to a folder where it can stay, and start `TrayFolders.exe`.
3. Press **Auto-group**, or press **New folder** and drag icons onto it.

There is no installer and it needs no administrator rights. It does change a few of Windows' own tray
settings for your user account, and you can put them back at any time: see
[What it changes in Windows](#what-it-changes-in-windows).

The small zip needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0); the
"self-contained" one needs nothing, and holds a few DLLs that stay in the folder next to `TrayFolders.exe`.
The files are not code-signed, so Windows SmartScreen may ask once
(More info → Run anyway), and some antivirus products stop the app:
see [If your antivirus stops it](#if-your-antivirus-stops-it).

## What it looks like

![The Folders page: tray icons on the left, your folders on the right](docs/images/folders.png)

![The Settings page: themes, the folder pop-up's look, and a live preview](docs/images/settings.png)

![Four looks of the folder pop-up](docs/images/popups.png)

## What it does

- Left, right and double clicks in a folder reach the app that owns the icon
- **Auto-group** sorts your tray by kind of app (games, chat, cloud, hardware and so on)
- **Skip** keeps an icon out of Auto-group. In Settings you can also turn on grouping for newly detected icons.
- A skippable first-run tutorial and a language picker cover English, Spanish, French, German, Brazilian Portuguese, Simplified Chinese and Japanese.
- Adjust the background opacity inside a pop-up and pick a separate symbol colour for each folder.
- Drag icons and folders to put them in order
- Themes for the window and for the pop-up, or colours of your own; icon size, names, icons per row
- Icons of apps that are not running can stay, faded, or be left out; a whole folder can be hidden
- Icons in folders show what their app draws now (a chat app's unread mark, say); this can be switched off
- Windows' own `^` arrow can be switched off, so that only your folders are left
- A folder's icon is made from the icons inside, or pick one of 48 symbols or a picture of your own

## What it changes in Windows

These changes apply to your user account. See **Settings → Help and feedback** to review them or replay the tutorial.

Tray Folders checks GitHub for a new release once a day by default. You control downloads and installation.
Turn off **Automatically check for updates** under **Settings → About** to disable background checks.
Problem reports and feedback open editable GitHub forms for you to review before posting.

- Icons you put in a folder are switched to hidden with Windows' own switch for each icon (Settings →
  Personalization → Taskbar → Other system tray icons), and each folder's own icon is switched to shown.
  Icons of security software, such as an antivirus, are never hidden.
- While a folder in the tray holds icons, a hidden window that stands in for the taskbar's window is kept in
  front of the taskbar, so that folders show icons as their apps draw them now: programs that look for the
  taskbar find it first and it passes their messages on. Untick **Show icons as their apps draw them now**
  (Settings page) if a tool that styles or rearranges the taskbar stops working. It goes when the app exits.
- Only if you tick it: Windows' `^` arrow is switched off while the app runs (**Hidden icon menu** on the
  same page of Windows' Settings).
- Only if you tick it: the app is added to the programs that start with Windows.
- Your folders and options are saved in `%AppData%\TrayFolders`.

To undo it:

- **Exit Tray Folders**, a button at the top right of the app's window and an entry in a folder icon's menu,
  switches the arrow back on, and puts the icons back too unless you unticked **Put the icons back in the
  tray when Tray Folders exits** on the Settings page.
- **Put all icons back now** on the Settings page puts both back without exiting. `TrayFolders.exe --restore`
  does the same from a shortcut or a command line, and closes the app if it is running.
- If the app is ended some other way (killed, a crash, the power goes), the icons it hid stay hidden. The
  app writes down which icons it hides before it hides them, so none is forgotten. Start it again: its
  window says what happened, your folders work as before, and the ways above put everything back.
- Without the app, switch the icons and **Hidden icon menu** on yourself on that page of Windows' Settings.
- To remove the app, see [Your data, and removing the app](docs/guide.md#your-data-and-removing-the-app).

## If your antivirus stops it

Some antivirus products stop Tray Folders as a threat. It changes tray settings in the registry, talks to
other programs' tray icons, and is new and not code-signed: that is what behaviour monitors watch for.

1. Check that your download is the one that was published: its SHA-256 must match the line for it in
   `SHA256SUMS.txt` on the release page.
2. Allow the exe alone, by its full path, for the behaviour monitor only. In Bitdefender that is an exception
   with only **Advanced Threat Defense** switched on; file scanning stays on. Keep the exe in that one place.
3. Do not switch any protection off for it.

[Antivirus](docs/troubleshooting.md#antivirus) has the steps, what the strip at the top of the app's window
means when Windows refuses its changes, and how to report the false alarm to your antivirus maker.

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
