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
