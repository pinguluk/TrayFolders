# How Tray Folders works

This is the technical background: how grouped icons are hidden, how a click on a tile in a folder reaches the
real tray icon, and where things are in the source. For what the app does and how to use it, see the
[README](../README.md) and the [guide](guide.md).

## How hiding works

"Hidden" uses Windows' own per-icon switch (Settings → Personalization → Taskbar → Other system tray icons):
a grouped icon is moved into the `^` hidden-icons area, where the app still reaches it.

- Windows 11 (23H2, build 22631) acts on the switch by itself within a few seconds, both ways. No Explorer
  restart is needed.
- Only icons that were showing in the tray are touched, and the app remembers which ones it hid. Removing an
  icon from a folder, deleting a folder, unticking the option or `--restore` puts exactly those back; an icon
  that already lived in `^` stays there.
- Icons of security software (antivirus, endpoint protection) are never hidden, also when the user put one
  in a folder, so that its warnings stay in view. Which programs count is a fixed list of product names in
  `Categorizer.cs`, matched against what the program says about itself and the icon's title; no category
  list can change it. It is a rule about which icons the app acts on: the app does not check whether such a
  program is installed, and does nothing differently when one is. An icon of theirs that an earlier version
  hid is put back.
- Leaving the app (Exit in a folder icon's menu) puts them back as well, and the next start hides them
  again. Windows keeps its own list of where each tray icon sits (`UIOrderList` in the same registry key),
  and hiding does not change that list, so an icon returns to the place it had. The taskbar reads that list
  only when it starts and writes it when an icon is dragged, so editing it moves nothing. If Windows refuses
  to put one back, a message says so before the app goes, since nothing tries again after that.
- When Windows shuts down or you sign out and the app starts with Windows, the icons are left hidden on
  purpose: the app is back before anyone looks at the tray.
- If the app is ended some other way (killed, a crash, the power goes), nothing puts the icons back. They
  stay in `^`, and out of reach if the app had switched the `^` arrow off, until the app runs again or
  they are switched on by hand. Two things make that recoverable:
  - The list of icons the app hid is written to `settings.json` before the first switch is flipped, so a
    kill half-way through leaves no hidden icon unrecorded. If the list cannot be saved, the icons are not
    hidden.
  - The settings carry a mark (`CleanExit`) that is off while the app runs and on after Exit or the end of
    the Windows session. A start that finds it off logs it, and the window says once that the icons stayed
    hidden.
- To put everything back: **Put all icons back now** on the Settings page, or `TrayFolders.exe --restore`
  (it also works with no folder icon in the tray). Both set every icon on the list to show again, untick
  "Hide grouped icons" so that they stay, and switch the `^` arrow on if the app had it off. If the app is
  running, `--restore` closes it first. If it does not close, `--restore` changes nothing, since the running
  copy would later save its own settings over what `--restore` saved. `--restore`
  also undoes a hidden-icons menu that was left invisible by a kill in the middle of a click, as every
  normal start does. By hand: Settings → Personalization → Taskbar → Other system tray icons, where
  **Hidden icon menu** is the arrow.
- If the tray still looks wrong after Windows settles, **Restart Tray Folders** starts another copy that
  waits for the current one to exit. It checks again after startup. If the problem persists, it offers
  **Restart Explorer…** with a confirmation dialog. A successful check clears the retry state.

## How clicks are forwarded

There are two ways. The direct one is used whenever the app knows how to reach an icon's owner; the one
through Explorer is the fallback.

### Directly to the app

A program registers its tray icon with Windows by naming one of its windows and a private message number.
Explorer reports every click on the icon by sending that message to that window. Tray Folders does the same:
the program reacts at once, its menu opens at the mouse pointer, and Explorer's `^` flyout is not involved.

Windows does not hand out those message numbers, so the app learns them, when it starts and when a folder
gets a program it does not know yet:

- **Asking.** For a moment a hidden window of the app stands in front of the taskbar, where icon
  registrations arrive. The grouped programs are sent the message Windows broadcasts after an Explorer
  restart ("TaskbarCreated"), register their icons again, and the app notes window, icon id, message number
  and layout and passes everything on to the real taskbar unchanged. This takes one to three seconds, and
  up to seven when a program that is asked for the first time stays silent (next point). Every window of a
  program is asked, also message-only ones, which Explorer's own broadcast cannot reach.
- **Reading along.** Some programs never answer but keep refreshing their icon, message number included
  (DesktopOK, every five seconds). That is enough.
- **Known libraries.** Two tray libraries do neither in useful time, but always use the same message number
  and layout and can be recognised by their hidden icon window. WPF-UI (CompactGUI): window title
  `wpfui_th_…`, message 0x800, classic layout, and it never registers again. Intel's library (Driver &
  Support Assistant): window class `NotifyIconListenerWindowClass`, message 0x8001, version 4; it ignores
  the question and instead registers its icon afresh once a minute, too rarely to wait for.
- **Programs with higher rights.** Windows does not deliver messages from a normal program to one that runs
  elevated or as a system service, so the question may never arrive. The app does not try to find the
  number another way. Unless such a program refreshes its icon while the app is listening, clicks on its
  icon go through Explorer.

- **Security software** (antivirus, endpoint protection) is never asked, and a click on its icon in a folder
  always goes through Explorer, even when the app heard its number by reading along.

Where the number was not learned from the program's own registration, the layout of the message (classic or
"version 4") is only assumed. The first right click on such an icon settles it: the app sends the assumed
layout, watches whether the program shows a menu, and tries the other layout if not. Until then, left and
double clicks on that icon go through Explorer, because a click delivered twice could switch something on
and off again.

What a right click settled is kept in the settings file (per program path, message number and icon id), so
after the next start the right layout is used from the first click on, for left and double clicks too. If a
remembered layout gets no reaction (the program was updated and changed it), the other one is tried and
remembered instead.

A program that was asked twice without result, or that reacts to neither layout twice, is left to the
fallback.

### Icons as they are now

Windows keeps a picture of each tray icon in its record under `NotifyIconSettings` (`IconSnapshot`), but
writes it only when the record has none, so it never changes. Each new picture an app gives its icon travels
in the same message as its registration (`Shell_NotifyIcon`, which sends `WM_COPYDATA` to the first top-level
window of class `Shell_TrayWnd`). With **Show icons as their apps draw them now** on (the default), the hidden
window used for asking stays in front of the taskbar while a folder in the tray holds icons, on a thread of
its own. Every tenth of a second it takes the taskbar's place and size and steps back in front of it if a
click on the taskbar brought that to the front. It goes away at once if the taskbar does (Explorer ended or
restarts), and stands again once the new taskbar has been up for three seconds (measured from the start of its
process when the app did not see it come). It is never shown: a request to show it is turned into one that
leaves it hidden.

It passes every icon request on to the visible taskbar, one at a time and in the order they came, and returns
the taskbar's answer as soon as it is given (waiting up to ten seconds, and not at all for a taskbar that has
stopped responding). An add that Explorer turns down because it has the icon already changes nothing about how
the icon is called. While programs asked to register again are still waiting for an answer, the window stays
in front (also with the setting off), and the quiet that ends the asking counts from the answer, since what an
app sends next (the layout it wants) comes after it. Other messages meant for the taskbar are passed on as
well (appbar messages, commands, and everything from `WM_USER` up). A request to close the window neither
closes it nor is passed on: ending Tray Folders gently sends one to each of its windows, and the taskbar would
answer it by asking to shut Windows down. A quit message posted to it does not end its thread's message loop.

From each icon request it copies the icon handle (icons belong to the session, so another program's icon can
be copied while the program waits for the answer), draws it on another thread and keeps the picture by program
and icon id, or GUID. The same picture given again (many apps send the icon with each change of the tooltip)
is no news. An icon whose program ended without taking it away goes back to Windows' picture within five
seconds. A program whose icon id changes with every start, so that no record of its other icons names the id
it uses now, gets the picture of its one icon, unless Explorer still has an icon under the record's own id.
The pop-up and the folder icons use it in place of the snapshot, and the folders whose icons changed are drawn
again at most twice a second, since some apps animate their icons. Each time the window comes (at the start,
when the setting goes on, or when the first icon goes into a folder in the tray), the programs of the grouped
icons are asked to register their icons again (as above), so their pictures are known as they are at that
moment.

### Through Explorer (fallback)

- **Finding the icon.** The app asks Explorer where each tray icon's button is (`Shell_NotifyIconGetRect`),
  which does not depend on tooltip text. For the few icons Explorer does not answer for (f.lux here), it falls
  back to matching the tooltip text and the icon's picture.
- **Left click**: UI Automation "Invoke" on the real button. The mouse pointer stays where it is.
- **Right click**: keyboard focus on the real button plus the Menu key. Explorer moves the pointer to the
  icon's place and the app's own menu opens there (for a hidden icon: just above the tray).
- **Double click**: the first click is forwarded as a click; the second one sends a real mouse double click,
  borrowing the pointer for a moment. The icon receives click, click, double click.
- **Hidden icons**: the `^` flyout is opened invisibly for the click. It stays open (and invisible) while the
  clicked app's menu or pop-up is showing, because closing it would dismiss that pop-up, and closes once the
  pop-up is gone. If the app shows nothing, it closes after about 0.7 s (3 s after a right click). A window
  the app opened is brought to the front.
- **Tooltips**: while any tray tooltip is showing, UI Automation reports the taskbar as empty when asked
  from its top-level window. The app then reads the buttons from the taskbar's content window instead.
  (Before this, a click made while the pointer rested on a folder icon failed with "Couldn't reach …".)

## Source layout

- `TrayRegistry.cs`: reads `HKCU\Control Panel\NotifyIconSettings` (identity, picture and show/hide switch of
  every icon) and asks Explorer for each icon's place (`IconLocator`).
- `TrayChannels.cs`: learns how each grouped icon's owner wants to be told about clicks and tells it directly.
- `TrayAutomation.cs`: the fallback. Finds the live tray buttons through UI Automation and clicks them; opens
  the `^` flyout invisibly when the target sits in there, and decides when to close it again.
- `Matcher.cs`: pairs live buttons with registry entries (exact place first, tooltip and picture as fallback).
- `Categorizer.cs`: the rules behind Auto-group. The table of app names it uses is `categories.json`, read
  by `Categories.cs`: the copy built into the exe, a newer one fetched from this repository if the user asked
  for it (`%AppData%\TrayFolders\categories.json`, used only when its `updated` date is later), and the
  user's own `my-categories.json`, which is asked first. The list of security software the app leaves alone
  (`SecuritySoftware`) is in the code, not in these files.
- `DragGhost.cs`: the copy that follows the pointer while an icon or a folder is dragged to another place. A
  small window of its own that lets the mouse through, so drops reach what is under it.
- `Themes.cs`: the themes. The chosen one becomes a set of named brushes in the application's resources;
  both windows refer to them dynamically, so a change shows at once. Text colours are derived so that they
  stay readable on whatever highlight colour was picked. A theme of the user's own is derived whole from
  one colour (`FromColor`); the pop-up's colours come from its own theme setting (`FlyColor`). The pop-up's
  text is black or white, whichever reads better on its colour, and its quieter text is kept readable too.
- `IconLocator` (in `TrayRegistry.cs`): whether an icon exists right now. `Locate` asks Explorer for each
  recorded icon by window and id; `PresentKeys` adds the icons whose current window and id the app itself
  told us (`TrayChannels.IconIds`), because some apps use a new id at every start. The manager window also
  adds what UI Automation sees in the visible tray.
- `TrayChevron.cs`: Windows' "Hidden icon menu" switch (the `^` arrow), one registry value that Explorer
  follows at once. The app switches it off at its start and on at its exit when asked to. `OverflowSession`
  (in `TrayAutomation.cs`) switches it on for the length of a click that has to go through the flyout.
- `Config.cs`: the settings file and its defaults; values edited by hand are brought back into range.
  Properties it does not know (a newer version wrote them) are kept and written back. Every save also writes
  a copy, `settings.backup.json`. Reading compares the two as written: a `settings.json` whose
  `SchemaVersion` is lower than the copy's (version 0.1.0 writes none, which counts as 1) was rewritten by an
  older version, and what is missing in it is taken from the copy. A file that cannot be read is moved aside
  and the copy is used.
- `TrayHost.cs`: the folder icons in the tray. It keeps track of which ones Explorer really took. One that
  Explorer refuses (it is not ready at sign-in, or it is restarting) is tried again every 2 s for two
  minutes, then every 30 s; one that Explorer no longer has when its picture changes is added again. After
  an Explorer restart, and when the display, its scale or the size of small icons changes, the icons are
  drawn again at the size the taskbar wants then. Such messages come in bursts: the icons are drawn once,
  half a second after the last. A new scale on the taskbar's monitor is noticed by its new work area, since
  the app's hidden window gets Windows' scale message only for the monitor it counts as on.
- `TrayHost.cs`, `FlyoutWindow`, `ManagerWindow`, `App`: the folder icons and the UI. While a flyout is open it
  receives raw mouse input (button presses only are looked at) so that a click anywhere else closes it; this
  is switched off again when the flyout closes. After a right click it watches for the clicked app's menu.
- `FolderIcons.cs`: a folder's own icon: the built-in symbols, and reading a picture, icon or program file.
- `Log.cs`: the troubleshooting log.

## Notes for developers

- Windows remembers tray icon settings per exe path. Keep a build you use daily at one path (the project
  publishes to `dist\TrayFolders.exe`), and exit the app before publishing over it.
- Do not start the app from a terminal that runs inside a packaged (MSIX) app: such a process gets a private
  copy of the registry and of `%AppData%`, so the folders show up but hiding does nothing and the settings
  are a separate copy. From an ordinary terminal, `explorer.exe "<full path>\TrayFolders.exe"` starts it the
  same way a double click does.
- The project file sends intermediate build output to `obj\r2\` instead of the default folder: an antivirus
  once quarantined a freshly compiled file in the default folder and refused new files at that exact path
  from then on.
- `tools\make-icon.ps1` draws `TrayFolders\app.ico`.
- A WPF `Application` object queues its start-up as soon as it is created. A script that loads the built
  assembly and creates `App` to try windows off-screen therefore runs `OnStartup` at the first message pump:
  the single-instance check then tells the running copy to show its window. Cancel that queued operation
  (catch it with `Dispatcher.Hooks.OperationPosted`) before pumping.
