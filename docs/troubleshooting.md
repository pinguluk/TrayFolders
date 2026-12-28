# Troubleshooting

## Antivirus

Some antivirus products stop Tray Folders as a threat, or let it run and block its changes to Windows' tray
settings. Neither means the app does harm, but both have real causes, explained first below.

- The app was stopped, or its file was taken away: [check the download](#check-the-download), then
  [allow the app, and only the app](#allow-the-app-and-only-the-app).
- The app runs, and a strip at the top of its window says that Windows refused its changes:
  [the strip in the window](#the-strip-in-the-window).

### Why an antivirus may stop it

Behaviour monitors judge a program by what it does, and Tray Folders does several things they watch for:

- It changes Windows' tray settings in the registry: the "show in tray" switch of each icon you put in a
  folder, and, only if you tick them, Windows' `^` arrow and the list of programs that start with Windows.
- It talks to other programs' tray icons. A click in a folder is passed on as the message Explorer sends
  when an icon is clicked. To learn those messages, the app asks the grouped programs to register their
  icons again, and for those few seconds a hidden window of the app stands in for the taskbar to hear them.
- Where it cannot reach a program that way, it clicks the real icon through Explorer: with UI Automation
  (what Windows offers screen readers), with Explorer's hidden-icons flyout made transparent for a moment,
  and by copying small parts of the screen to recognise icons.
- While a folder is open, it notices mouse button presses anywhere, so that a click elsewhere closes the
  folder. Only the buttons are looked at, and nothing is kept.
- It is new, few people run it yet, and its files are not code-signed, so the antivirus has no track record
  to go by.

Tray detection and grouping happen locally. A daily GitHub release check is enabled by default.
Turn it off under **Settings → About**. See [Your data](guide.md#your-data-and-removing-the-app)
for details about the optional category download and GitHub feedback forms.

During development, Bitdefender's **Advanced Threat Defense** classed the app as malware about ten seconds
after the first click it passed on through Explorer, stopped it, and put the exe and the app's settings file
in its quarantine. Other products may react in a similar way.

Security software itself is left alone, so that its warnings stay in view: Auto-group never puts it in a
folder, its icons are never hidden, and it is never sent a message. That is a fixed list of product names
in the app; it does not depend on which security software is installed.

### Check the download

Before you allow the app, make sure your download is the one that was published. Every release has a file
`SHA256SUMS.txt` next to its zips, with one line for each zip. Open PowerShell and run this, with the name of
the zip you downloaded:

```powershell
Get-FileHash "$env:USERPROFILE\Downloads\TrayFolders-1.0.0-win-x64.zip"
```

The `Hash` it shows must be the one in `SHA256SUMS.txt` for that zip (upper and lower case do not matter).
If it is not, delete the download and get it again from the
[Releases page](https://github.com/pinguluk/TrayFolders/releases). Check every new version the same way: an
exception trusts whatever file sits at its path.

### Allow the app, and only the app

In Bitdefender: Protection → Advanced Threat Defense → Settings → Manage exceptions → Add an exception. Enter
the full path of `TrayFolders.exe` (the file itself, not its folder), and of the protections the exception
can cover, switch on **Advanced Threat Defense** only. The exe is then still scanned like every other file,
and nothing else on your PC is let through.

- The exception is for that one path. Unzip the app to a folder where it can stay, for example
  `%LocalAppData%\Programs\TrayFolders`, and start it from there. A copy started from Downloads, or from
  anywhere else, is not covered and is stopped again. For a new version, exit the app, check the new zip,
  and put its files in the same folder.
- If Bitdefender already put the exe in its quarantine, it can be restored from there. Restoring it with
  **Create exceptions for restored files** ticked is broader than the exception above: Bitdefender then
  leaves those files out of its scans as well. The narrow way is the exception above, and the app unzipped
  again from a checked download.
- Do not switch Advanced Threat Defense, or any other protection, off for the app. The exception is all it
  needs.
- Other antivirus products have a similar setting, called an exception or an exclusion. Choose the narrowest
  one they offer: the one file, by its full path, and only for the protection that stopped it.

An antivirus that cleans up after an alarm can also take away other files it links to it: the app's settings
file, and sometimes files that have nothing to do with the app. They are kept in its quarantine and can be
restored from there.

### Report the false alarm

Tell your antivirus maker that the app was flagged by mistake. Most have a form for sending a sample: for
Bitdefender it is <https://www.bitdefender.com/submit>, where you choose "False positive"; for Microsoft
Defender it is <https://www.microsoft.com/wdsi/filesubmission>. Say which version of Tray Folders it is,
give the name of the detection your antivirus showed, and attach the exe, or give the link to the release if
the file is too large for the form. Each report helps the antivirus maker correct the detection for
everyone.

### The strip in the window

Security software can also let the app run and block its changes to Windows' tray settings. The app then
cannot hide grouped icons, put them back or switch the `^` arrow, and its window says so in a strip at the
top, above both pages, for example "Windows refused 12 of 12 changes to the tray icons (access denied), so
grouped icons are not hidden." The strip names each kind of change that was refused (the tray icons, the `^`
arrow, saving the settings) and what follows from it, and ends with a pointer to this page.

- **Try again** makes the same changes once more. The strip goes away by itself once a later try works: at
  the next start, after any change made in the window, or with this button. The app does not try to get
  around the block.
- **Troubleshooting page** opens this part of this page in your browser.
- Your security software's own list of what it blocked says which protection did it. Allow the app there in
  the narrowest way it offers, as above, rather than switching that protection off.
- `--restore` says in its message what it could not do. Such icons can also be switched on in Windows itself
  (Settings → Personalization → Taskbar → Other system tray icons).

If a save of the settings ever fails (an antivirus blocking the file is one cause), the same strip says so
instead of losing the folders silently.

## An older version next to a newer one

Do not run an older version of Tray Folders next to a newer one. Both use the same `settings.json`, and an
older version saves only the options it knows, so everything newer is dropped from the file.

If it happened, start the newer version again. From 1.0.0 on the app keeps a second copy of its last save
(`settings.backup.json`) and puts the dropped options back from it. What you changed in the older version
stays: folders and icons you added, moved, renamed or removed there, and every option it has. The window says
it once: "An older version of Tray Folders rewrote the settings. Options it does not know were put back from
the backup." Names of your own for icons in folders come back the same way, also for an icon the older
version moved to another folder.

Two options that version 0.1.0 has in a simpler form come back the way it saved them: a window theme or a
folder icon background made from a colour of your own has to be chosen again. The colour itself is kept.

A `settings.json` that is damaged is never overwritten either: see
[Your data](guide.md#your-data-and-removing-the-app) in the guide.

## Icons stayed hidden after the app was killed

Exit puts the grouped icons back. A copy of the app that is killed, crashes or loses power cannot, so its
icons stay hidden, and Windows' `^` arrow stays off if the app had switched it off. The app writes down
which icons it hides before it hides them, so none of them is forgotten.

- Start the app again. Its window says once that the last run did not close properly, and your folders work
  as before.
- To have everything back in the tray instead, press **Put all icons back now** on the Settings page, or run
  `TrayFolders.exe --restore`.
- Without the app: Settings → Personalization → Taskbar → Other system tray icons. Switch the icons on
  there, and **Hidden icon menu** for the arrow.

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
- Lines starting with `tray icons:` and `exit:` say how many icons were hidden or set to show in the tray
  again. If Windows refused changes, the same line adds how many, and the first error.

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
  program), and all the time while **Show icons as their apps draw them now** is on (as it is unless you
  untick it) and a folder in the tray holds icons, other programs that look for the taskbar window by its
  class name find the app's stand-in. Tray icon traffic is passed on; a program
  that expects the real taskbar's inner windows there will not find them meanwhile.
- Asking makes the grouped programs register their icons again. Wallpaper Engine creates a new hidden window
  each time; Electron apps remove and re-add their icon.
- A program that runs with higher rights than the app (as administrator, or as a system service) usually
  cannot be reached directly: Windows does not pass the app's messages on to it. Clicks on its icon then go
  through Explorer.
- Icons of security software stay in the tray even when they are in a folder, and a click on one in a
  folder always goes through Explorer.
- The first right click on an icon with an assumed layout can take up to a second longer when the first
  layout tried is the wrong one. If such a program showed its menu from a different process, the app would not
  see the reaction and would repeat the click through Explorer.
- After a left click through Explorer on an icon that is still visible in the tray, Explorer shows that
  icon's tooltip.
- Pictures in the flyout and on the folder icons are the snapshot Windows saves of each icon the first time it
  sees it and never updates, or the icon stored in the app's program file when the snapshot is small. So
  animated or status-changing icons look as they did then: a chat app's mark for unread messages, for example,
  does not show there. **Show icons as their apps draw them now** (Settings page, on unless you untick it)
  shows them as they are, at the cost the [guide](guide.md#icons-as-they-are-now) describes. A folder of one
  icon that shows that icon itself shows it as its app draws it.
- With that setting on, an icon whose app does not answer when asked to register it again keeps Windows'
  picture until its app changes it. A change made in the tenth of a second after a click on the taskbar (which
  then comes to the front for a moment) is seen only with the app's next change.
- With that setting on, tools that find the taskbar's window by its class name find the app's hidden
  stand-in: a tool that styles or rearranges the taskbar, or hides it, does nothing to the real one, and an
  installer that restarts Explorer by ending the process of the taskbar's window ends Tray Folders instead.
  Untick the setting if a taskbar or tray tool stops working.
- After an Explorer restart, the occasional app does not put its tray icon back until that app is restarted.
- Tools that force "always show all tray icons" will fight the hiding.
- With Windows' `^` arrow hidden by the app, a click that has to go through Explorer makes the arrow show
  for as long as that click takes (while the clicked app's menu is open, for example). Clicks that reach the
  app directly do not.
- Whether an app's icon is in the tray right now is put together from what Explorer says about the icon's
  recorded id, what the app itself said when it registered the icon, and what is plainly visible in the
  tray. An icon that none of these finds counts as absent although it is there: the list then says
  "running, no icon found", and in a folder the icon is drawn faded (or left out, if you chose that). Use
  the eye on its chip to keep it in the folder; a click on it still goes to the real icon.
