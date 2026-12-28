# What is tested

## Automated checks

`tests/offscreen.ps1` checks what can be checked without a real tray and a real mouse. It loads the built app
into PowerShell, creates its windows far outside the screen (or only lays them out in memory), works their
buttons and boxes the way a click would, and compares what comes out. It reports 366 checks, in parts:

- **A** the category list: sample apps land in the expected categories, a list of your own is asked first,
  a broken one is reported, and the list in the repository passes the same check the build runs
- **B** settings values: the defaults, and values edited by hand brought back into range
- **C** themes: every colour is there in every theme, and every text colour keeps its contrast on every
  surface it is drawn on, also under the pointer and pressed, over every theme, every highlight colour and
  colours of one's own
- **D** folder icons in the tray, with and without their tile, on a dark and a light taskbar, and the size of
  a single icon in a folder (three quarters of the width by default, centred) at four tray sizes.
  The checks also measure the layout of two to four icons, the fit of a picture with transparent margins
  and the optional padding at 24 pixels.
- **E** the folder pop-up: its size and layout, reordering by dragging, icons of apps that are not running,
  where it opens
- **F** the window: both pages in several themes, and **App settings…** and **Folder settings…**
- **G** the window's controls: reordering folders and icons, the add button, the eye buttons, the Exit
  button, every choice on the Settings page and the saved file, the colour picker, the arrow's box, the
  preview, the box that shows a folder's single icon itself (also toggled as a screen reader does), and the
  line about what was just done: above both pages with the strips, in that order, its OK, and the note that
  no folder icon is left in the tray
- **H** changes that Windows refuses: what the strip says, **Try again**, what `--restore` says and its exit
  code
- **I** the settings file after an older version of the app rewrote it, and one that is damaged, missing or
  held by another program
- **J** the card at the first start, what a run that was killed leaves behind, and **Put all icons back now**
- **K** security software is left alone
- **L** the version and name the app's files carry
- **M** a second start, also while the first copy is still starting
- **N** the folder icons in the tray, with a stand-in for Explorer that holds no real icon: an icon Explorer
  refuses is tried again (every 2 s, after two minutes every 30 s) until it is in, one Explorer dropped is
  added again, and leaving the app stops the tries. The icons are drawn again at the taskbar's size after an
  Explorer restart and after a change of display, scale or icon size, once for a burst of such messages
  (sent to the app's own window only, never broadcast)
- **O** a closed app is started once: another start of it within five seconds does nothing, while a later
  one, one after a click reached its icon, and one after a start that failed go through. Nothing is started:
  the starts are only counted
- **P** text as drawn: the window (both pages, the icon picker, the colour picker) and the pop-up are drawn
  in every theme and in three colours of one's own, and every text in view is measured against what is
  drawn behind it, with anything faded around it counted as it shows. The two pickers, which are pop-ups, are
  each shown in a window of their own outside the screen
- **Q** keyboard and screen readers: every control Tab can stop on, and every button, has a name a screen
  reader can say and the ring as its focus mark, and none marks the focus after a click; the rings are drawn
  as Windows draws them after a Tab and measured against the same place without them (3 to 1), in four looks
- **R** animation effects: with Windows' "Animation effects" off (stood in for by `Themes.MotionOverride`) the
  pop-up appears at once and the pickers open without a fade; with them on, both fade in
- **S** names of one's own for the icons in a folder: the name in the settings file and in one edited by
  hand, the pencil, a double click, Enter, Esc, leaving the box and an empty name on a chip, the name kept
  when the icon moves to another folder or is added to one, the pop-up's names and tooltips, the names put
  back after version 0.1.0 rewrote the file, and finding the icon and Auto-group going by the app's own name
- **T** settings in a file: what a saved file holds and leaves out, the file loaded on another PC and back on
  this one (which icons the app hid and the folder icons' numbers stay this PC's own, and a new number never
  takes one Explorer keeps a record of), a `settings.json` and a file edited by hand, files that are refused
  and change nothing, and a file loaded through the window, with made-up icon records: icons hidden and put
  back as the new folders say, the arrow, the Settings page. The file dialogs themselves are not opened
- **U** the command line: how the arguments are read, when the window opens, and `--exit` with no copy
  running, with one that closes when asked, one of an older version, one that ends without letting go of the
  single-instance mark, and one that does not answer. The copies "that run" are other processes with a mark
  and signals of the script's own names; the app itself is not started
- **V** the buttons that go online, answered in GitHub's place (nothing goes online): what they say with no
  connection, no answer in time, an error from GitHub, nothing found and an answer that cannot be read
  (plain words, never the text of the error), the details in the troubleshooting log, the two addresses
  asked, the tooltips, and that opening the window asks nothing
- **W** a program's own icon, whatever its file is called
- **X** `tools/suggest-categories.ps1` matches keywords the way the app does
- **Y** icons as their apps draw them now: the requests an app sends the taskbar are made by hand and handed
  to the code that reads them, with no window in front of the taskbar and nothing sent to any program. With
  the setting off nothing is kept; on, a new picture is kept and shown in place of Windows' and a later one
  replaces it, a change of tooltip keeps it, other icons, other programs, security software and the app's own
  icons get nothing, and it goes when the app takes its icon away or the setting goes off. A program whose icon
  id changed gets its one icon's picture, but not one another record names, nor one of two. Then the window's
  own procedure, with a window of the test as the taskbar: an add the taskbar turns down keeps the layout the
  app agreed on and the app hears the no, one it takes starts afresh, a request to show the window leaves it
  hidden, and one to close it neither closes it nor reaches the taskbar. The same picture given again is kept as
  it was. The setting is on in new settings and in a file without it, and acts only while a folder in the tray
  holds icons. Part N checks that only the folder whose pictures changed is drawn again. No check puts a window
  in front of the real taskbar: while the checks run the app holds no such window at all
- **Z** app updates that change the version in the program path. A folder follows an icon with the same
  tray key or a new one, keeps its name and eye setting, and skips ambiguous matches and other publishers

Build first, then run it from the repository's folder:

```powershell
dotnet build TrayFolders -c Release -r win-x64 --self-contained false
pwsh -NoProfile -File tests\offscreen.ps1
```

It takes a minute or two. Each line says PASS or FAIL, what was done and what was seen. The last
line gives the number of checks and of failures, and the exit code is 0 only when none failed. It warns at
the start if a source file is newer than the built app it loads. Pictures of what it drew go to `tests\out`,
which is not part of the repository.

It never touches your own settings or Windows' real switches. The app's settings go to a test folder of the
script's own. The made-up icon records and Windows' `^` arrow switch it writes go under
`HKCU\Software\TrayFoldersTest\<process id>`, and where refusals are tested a hook makes chosen writes fail.
The folder and the key are removed at the end. Windows' real icon records are only read, for their pictures:
the same hook refuses any write to them for the whole run, and a check at the end says that none was tried.
The folder icons go to a stand-in for Explorer, so no real tray icon is made. No click is sent and nothing
is shown on screen.

What it cannot check is what happens between Explorer, other programs' tray icons and the mouse. That is
tried by hand: the rest of this page is the record of what was tried, and of what was not.

## By hand

All of it on one machine: Windows 11 23H2 (build 22631), one 3840×2160 display at 150 %, taskbar at the
bottom, with the published `TrayFolders.exe` started from File Explorer and checked against the registry.

Round of 11 December 2026:

- **Auto-group**: the preview listed what it would do; after OK the folder "Remote access" held NoMachine and
  Apollo and both left the tray within seconds
- **Hide / un-hide, live**: removing an icon from a folder put it back in the tray within about seven
  seconds, adding it again hid it; deleting a folder works; each time the registry switch matched
- **Forwarding to real icons**: NoMachine, hidden, right click: its menu opened and stayed until dismissed,
  then the `^` flyout closed. f.lux and Cloudflare One Client, hidden, left click: the app's window opened in
  front and stayed. NoMachine, left click: delivered according to the app's log; NoMachine shows nothing on a
  left click, so there was nothing to see
- **Forwarding to a throwaway icon that logs every event**: left click → one click; right click → its menu
  opened and stayed open; double click → click, click, double click
- **Clicking while a tooltip is showing**: works (this was the "Couldn't reach …" bug)
- **Folder icon menu**: **Manage folders…** (now **App settings…**) opened the manager from closed, and
  **Exit Tray Folders** quit the app (at that time leaving the grouped icons in `^`). The menu was opened by
  posting the app the message Explorer sends for a right click, and the items were chosen with key
  messages. **Open on hover** was clicked with the mouse in an earlier round
- **Start with Windows**: the `Run` entry (`"…\dist\TrayFolders.exe" --background`) is written and removed
- **`--restore`** (run from a shortcut): the message appeared and all grouped icons were back in the tray
  within seconds; ticking **Hide grouped icons** again hid them again
- a second launch opens the manager of the running copy
- Bitdefender did not interfere during this round (see "Antivirus" in [Troubleshooting](troubleshooting.md#antivirus))

Direct clicks, night of 11 to 12 December 2026 (15 grouped programs):

- **Learning**, read from the app's log after a start: all 15 are known. Eleven answered within a second
  (SoundSwitch, Apollo, f.lux, Cloudflare One Client, Big Stretch Reminder, NoMachine, qBittorrent, NVIDIA
  Broadcast, BlueStacks, Razer, Wallpaper Engine). DesktopOK was read from its own icon updates, CompactGUI
  and Intel Driver & Support Assistant recognised by their tray libraries, and NVIDIA Settings (a system
  process) found as the one message number Windows lets through. For Apollo, which also runs with higher
  rights but does answer, that method gave the same number as its own answer. The library numbers were
  checked against the libraries themselves (decompiled) and, for Intel, against its own once-a-minute
  registration seen in two runs
- **Right click, direct** (f.lux, Wallpaper Engine): the menu appeared 30 to 100 ms after the click with
  its corner exactly at the mouse pointer
- **Double click, direct** (f.lux): its window opened
- **Wallpaper Engine** moves its icon to a new window each time it registers; the app followed it
- **Fallback** still works for a program the app knows nothing about (Intel, before the fix): menu after
  about 1.1 s

Round of 12 December 2026 (folder stays open after a right click, folder icons, new menu entries). The
mouse was not used for this round, so it rests on the app's log and on drawing things off-screen:

- **Right clicks made by the user on the build before this one, read from the log**: NVIDIA Settings, Intel
  Driver & Support Assistant and CompactGUI each answered a direct right click (`the app reacted`). NVIDIA
  Settings ignored the version 4 layout and reacted to the classic one. DesktopOK was not clicked
- **Folder icons**: all 48 symbols were drawn at 16, 20, 24 and 32 px without a failure and looked at, at
  24 px, in white and in black. From files: an `.ico` holding four sizes gave its 16 px picture for 16, 24 for
  24, 32 for 32 and 48 for both 40 and 64; a wide picture kept its shape, centred; a 1200 px picture and a
  program worked; a missing file and an unknown symbol name both gave the automatic icon. The tray icon made
  from a symbol keeps its transparency. A settings file from before this version loads, with automatic icons
- **Manager window**, drawn outside the screen with five test folders and looked at: each card shows its
  folder's icon; the icon picker opens with the current choice marked; **Folder settings…** marks that
  folder's card and scrolls to it, also when it is what opens the window; **App settings…** removes the mark
- **Start**: the new build learned all 15 grouped programs again in 2.3 s

Later on 12 December 2026 (restore on exit, themes, Settings page, reordering, the shared category list).
Again without the mouse:

- **Icons return on exit, to the same places**: with 17 grouped icons hidden, the tray showed 13 icons.
  Quitting the app logged `exit: 19 icon(s) set to show in the tray again`, every grouped icon's switch was
  on in the registry, and within 8 s the tray showed 24 icons, the returned ones in between the others, not
  at one end. Started again, the app hid them within 12 s; after a second exit all 24 icons sat at exactly
  the same positions as after the first. Windows' saved order (`UIOrderList`) was byte for byte the same
  before, between and after
- **Left clicks on the new build**, made by the user and read from the log: delivered directly, and the
  folder closed afterwards
- **Themes**, by script: all 30 named colours exist in all 10 themes; over every theme with every offered
  highlight colour, and with white, black and yellow as awkward ones, text keeps a contrast of at least 4.5
  against what it is drawn on (7 for ordinary text), the highlight at least 3 against its panel. The first
  run of this check failed (white text on mid-tone highlights); the colours are now derived
- **Settings page and Folders page**, drawn outside the screen in Light, Dark, Midnight and Sand and looked
  at; picking a theme, a highlight colour, a typed colour (nonsense is refused), icon size, icons per row,
  icon style, hover time and the tick boxes each changed the setting and the saved file; **App settings…**
  shows the Settings page and **Folder settings…** returns to the Folders page with the folder marked
- **Folder pop-up**, laid out in memory and looked at: 16 to 32 px icons, with and without names, automatic
  and fixed rows; the icon area is exactly rows × columns of cells. Automatic folder icons with and without
  the tile for zero to four members, on a dark and a light taskbar
- **Reordering, with the mouse, by the user**: dragging worked in its first form, where the dragged icon
  moved from cell to cell. It was then changed to behave like Windows' tray: the icon stays, faded, a copy
  follows the pointer, a bar marks the place, and the others move on release
- **Reordering, the new form, by script**: in the pop-up, where the bar stands and where the icon lands for
  pointer positions in and around the grid (ends of rows, a short last row, past the corners); that nothing
  moves or is saved before release; that a press without a move, a drop beside its own place and a
  broken-off drag change nothing; that a drop is ignored if the folder was edited meanwhile. The carried
  copy: its picture, its grab point, and that its window lets the mouse through and takes no focus. In the
  window, an icon dropped before or after another one, into another folder, onto a card, onto its own place,
  a stale drag, and folders dropped above and below each other; the cards and the saved file follow. The
  faded icon, the bars and the carried copies were looked at in pictures drawn off-screen
- **Category list**: the built-in file holds the same 12 categories and 285 names the code had; sample apps
  land in the expected categories; a list of the user's own is asked first, can add to a built-in category,
  and a broken one is reported without breaking Auto-group. An older settings file loads with the new
  defaults, and values out of range are brought back

Later still on 12 December 2026 (icons of closed apps, hidden folders, pop-up theme, own colours, colour
picker, icon background, live preview, the list in two parts). Again without the mouse:

- **Whether an icon is in the tray**: Explorer located the icons of four sample apps by their recorded id
  and none for two apps whose icons were plainly there (one uses a new id at every start, one keeps its
  icon on a window the listing does not find). With what the apps registered and what is visible in the
  tray added, both are found; the list then split into 29 icons in the tray and 26 not
- **By script, 122 checks in the end, none failing**: the pop-up's colours for every combination of window and pop-up
  theme, including colours of one's own; a theme derived from each of 216 colours keeps a text contrast of
  at least 4.5 on its panels; icon background automatic, none and a colour; hand-edited values in the
  settings file are brought back; the eye on a chip and on a folder card (the folder leaves the list given
  to the tray, the card says so, the file says so, and back); the add button's text and state following the
  selection; the colour picker (nothing is changed while dragging, the colour is used on release, a typed
  colour, nonsense refused); theme cards of both rows are the same size
- **Looked at**, drawn outside the screen: the Settings page with own colours, the colour picker, a hidden
  folder's card, and the four pictures in `docs/images` (which use example folders, not a real tray)

- **Windows' ^ arrow, in the real session**: the registry value was switched by hand first. Explorer followed
  within one look of the test (looks were 150 ms apart) in both directions, without a restart; with the
  arrow off it still located all 29 icons. With the app: the box on the Settings page was ticked and
  unticked with the mouse by the user (the log shows both); started with the setting on, the app switched
  the arrow off and the tray had no ^ button; at its exit it wrote the value back to "on". With the arrow
  off, the way a click through Explorer gets at the flyout was run up to the click itself: arrow switched
  on and there after about 20 ms, 18 icons read from the invisible flyout 0.5 s after the start, flyout
  closed, arrow off again 20 ms later
- **Folder icon background, by script**: "A colour…" puts a tile in the highlight colour there at once and
  opens the picker; a typed colour shows in the preview, on every folder card and in the saved file; a
  symbol sits on the tile in white on a dark colour and in black on a pale one; "None" and "Automatic" keep
  the colour for later. The slider changes the background transparency and keeps its value across styles.
  Both colour squares reopen their pickers. Padding starts off and stays set when the background changes.
  Hand-edited values are brought back. Icons at 16, 24 and 32 px in four colours on a
  dark and a light taskbar strip were looked at
- **The arrow's box, by script**: ticking and unticking it changes Windows' value, the saved setting, the
  preview and the note; an arrow switched off in Windows itself shows as ticked without the app taking it
  over; with the setting on while the arrow shows (switched on in Windows, or lent to a click) the box stays
  ticked and says so

Not tested from this round: all of it, except the arrow's box, with a real mouse on a real screen. In
particular dragging inside the colour picker (it sits in a pop-up that closes on a click elsewhere), the
eye buttons, the theme cards, the preview's animations, a hidden folder in the real tray, starting an app
by clicking its faded icon, a coloured folder icon in the real tray, and a real click through Explorer
while the arrow is off (every grouped app on the test machine is reached directly).

Seen, and explained by the numbers rather than by a test of its own: after an exit that put the icons back,
Windows' value was "on" but the tray had no ^ button. All 24 icons were visible then, so nothing was behind
the arrow, and Windows shows it only when something is. With icons still hidden (the manual tests above)
the arrow was back at once.

Not tested yet from the round before, because nothing was dragged or clicked with the mouse since: the new form of
dragging on a real screen (the copy following the pointer, in the pop-up and during a drag in the window,
which runs inside Windows' own drag-and-drop loop; scrolling the list while dragging); how the windows look
on a real screen (title bar colour);
a real switch of Windows between light and dark; the two buttons that go online (the repository did not
exist yet); **Edit my own list…** opening Notepad.

Not tested yet, because nothing has been clicked since the change: the folder staying open after a right
click and following the app's menu (and stepping behind it); the two new entries in the folder icon's menu;
choosing an icon in the picker and seeing it in the tray; the file dialog.

Not tested yet with the real app, only by script: the file dialogs of **Save settings to a file…** and **Load
settings from a file…**, and a file taken to a second PC (part T); `--exit` and `--show` against a copy of the
app that runs (part U stands in for it with another process); the two buttons that go online against the real
GitHub, with and without a connection (part V).

Not tested yet in the real tray, only with the stand-in for Explorer (part N) and counted starts (part O): a
folder icon that Explorer refuses at a real sign-in and that comes in later; the folder icons after a real
Explorer restart, after a change of scale on the taskbar's monitor and after a change of resolution;
whether Windows' own messages for those reach the app's hidden window (they were sent to it directly); a
double click on the faded icon of a closed app.

Not tested yet for the direct way: any click on DesktopOK; left and double clicks on Intel Driver & Support
Assistant, CompactGUI and NVIDIA Settings (right clicks only, see above); a program started after Tray
Folders; a program with several icons; the start after a real sign-in.

From the earlier round, not repeated: dragging a row onto a folder; open on hover; click the folder icon to
keep the flyout open; a click anywhere else closes it; an icon the app cannot find (the flyout says so and
stays in place); **Restart Explorer…** (Explorer restarted and all tray icons came back, one app needed about
a minute).

Not tested: clicks on qBittorrent's icon, and other real apps beyond NoMachine, f.lux and Cloudflare One
Client; a left click that opens a frameless panel rather than a window or
a menu; a planned sign-out or reboot (autostart after sign-in, and the layout afterwards); a taskbar on
another edge; other monitors or scaling factors; other Windows versions.
