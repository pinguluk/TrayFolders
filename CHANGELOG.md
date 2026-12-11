# Changelog

All notable changes to Tray Folders. Versions follow [Semantic Versioning](https://semver.org/); while the
version starts with 0, anything may still change.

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
