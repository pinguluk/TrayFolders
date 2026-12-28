# Off-screen checks of themes, the settings page, reordering and the categories file.
# Build first (from TrayFolders\): dotnet build -c Release -r win-x64 --self-contained false
# Then: pwsh -NoProfile -File tests\offscreen.ps1    (about a minute; the last line says how many checks ran and how many
# failed, and the exit code is 0 only when none failed)
# No click is sent and nothing is shown on screen: windows sit far outside it, or are only laid out in memory.
# The app saves its settings while this runs: into a test folder of its own (AppConfig.DirOverride), and the
# registry values it writes go to a test key: Windows' ^ arrow (TrayChevron.KeyPath) and, in parts H, J and K, made-up
# icon records (TrayRegistry.Root). Both are removed at the end. The user's settings.json and the real arrow switch are
# never read or written; the real icon records are read (for their pictures) and never written: a guard refuses any
# write to them (TrayRegistry.RefuseWrite), and a check at the end says that none was tried. In part N the folder icons
# go to a stand-in for Explorer (TrayHost.ShellOverride): no real tray icon is made.
param([string]$Dll = (Join-Path $PSScriptRoot '..\TrayFolders\bin\Release\net8.0-windows\win-x64\TrayFolders.dll'),
      [string]$OutDir = (Join-Path $PSScriptRoot 'out'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$asm = [Reflection.Assembly]::LoadFrom($Dll)
$BF = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
function T($n) { $asm.GetType("TrayFolders.$n", $true) }
# no check puts a window in front of the real taskbar, whatever it switches on (see part Y)
(T 'LiveIcons').GetField('NoStandIn', $BF).SetValue($null, $true)
function Call($method, $target, [object[]]$a) {
  $raw = [object[]]::new($a.Length)
  for ($i = 0; $i -lt $a.Length; $i++) { $v = $a[$i]; if ($null -ne $v -and $v -is [psobject]) { $v = $v.psobject.BaseObject }; $raw[$i] = $v }
  , $method.Invoke($target, $raw)
}
function M($type, $name) { $m = $type.GetMethod($name, $BF); if (-not $m) { throw "no method $name on $($type.Name)" }; $m }
function F($obj, $name) { $obj.GetType().GetField($name, $BF).GetValue($obj) }
function SetF($obj, $name, $value) { $obj.GetType().GetField($name, $BF).SetValue($obj, $value) }
function Save-Png($bmp, $path) {
  $enc = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
  $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
  $fs = [IO.File]::Create($path); $enc.Save($fs); $fs.Close()
}
function Pump([int]$ms) {
  $frame = [System.Windows.Threading.DispatcherFrame]::new()
  $timer = [System.Windows.Threading.DispatcherTimer]::new()
  $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
  $timer.add_Tick({ $frame.Continue = $false; $timer.Stop() }.GetNewClosure())
  $timer.Start()
  [System.Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Render($visual, [double]$w, [double]$h, [double]$scale, $path, $backdrop = $null) {
  $r = [System.Windows.Media.Imaging.RenderTargetBitmap]::new([int]($w * $scale), [int]($h * $scale), 96 * $scale, 96 * $scale, [System.Windows.Media.PixelFormats]::Pbgra32)
  if ($backdrop) {
    $dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen()
    $dc.DrawRectangle($backdrop, $null, [System.Windows.Rect]::new(0, 0, $w, $h)); $dc.Close(); $r.Render($dv)
  }
  $r.Render($visual); Save-Png $r $path
}
function Raise0($el) { $el.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)) }
function Find-All($el, [type]$type) {
  $n = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($el)
  for ($i = 0; $i -lt $n; $i++) { $ch = [System.Windows.Media.VisualTreeHelper]::GetChild($el, $i); if ($type.IsInstanceOfType($ch)) { $ch }; Find-All $ch $type }
}
function Opaque-Pixels($bmp) {
  $stride = $bmp.PixelWidth * 4; $buf = [byte[]]::new($stride * $bmp.PixelHeight); $bmp.CopyPixels($buf, $stride, 0)
  $n = 0; for ($i = 3; $i -lt $buf.Length; $i += 4) { if ($buf[$i] -gt 40) { $n++ } }; $n
}
function Win-Rect($hwnd) { $a = [object[]]@($hwnd, $null); [void](T 'Native').GetMethod('GetWindowRect', $BF).Invoke($null, $a); $a[1] }
function Check($what, $ok) { $script:checks++; "{0}  {1}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $what; if (-not $ok) { $script:fails++ } }
$script:fails = 0
$script:checks = 0
$dataDir = Join-Path $OutDir "testdata-$PID"
$testKey = "Software\TrayFoldersTest\$PID"
New-Item -ItemType Directory -Force $dataDir | Out-Null
$settings = Join-Path $dataDir 'settings.json'
$ownList = Join-Path $dataDir 'my-categories.json'
$ownListWasThere = $false

$appT = T 'App'; $cfgT = T 'AppConfig'; $themesT = T 'Themes'; $folderT = T 'Folder'; $itemT = T 'FolderItem'
$mgrT = T 'ManagerWindow'; $flyT = T 'FlyoutWindow'; $gfx = T 'Gfx'; $catsT = T 'Categories'; $catzT = T 'Categorizer'; $entT = T 'TrayRegEntry'
# before anything of the app runs: its settings folder and the arrow's registry value are test copies
$cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
(T 'TrayChevron').GetField('KeyPath', $BF).SetValue($null, "$testKey\TrayNotify")
"test settings folder: $((T 'AppConfig').GetProperty('Dir', $BF).GetValue($null)); test registry key: HKCU\$testKey"
# Windows' real icon records are read for their pictures, and some checks put those records' keys in folders. No check
# may write one: until a part points the app at made-up records (parts H, J and K, which put this guard back when they
# are done), every write of a switch under the real records is refused, the way Windows refuses one, and noted. Part L
# checks that none was tried.
$realRecords = (T 'TrayRegistry').GetField('Root', $BF).GetValue($null); $script:realWrites = [System.Collections.ArrayList]::new()
$guard = [Func[string, Exception]] { param($path)
  if ($path -like "$realRecords\*") { [void]$script:realWrites.Add($path); [UnauthorizedAccessException]::new("the off-screen checks write no real tray switch: $path") } }
(T 'TrayRegistry').GetField('RefuseWrite', $BF).SetValue($null, $guard)
$probe = $guard.Invoke("$realRecords\example"); $letThrough = $guard.Invoke("$testKey\NotifyIconSettings\example"); $script:realWrites.Clear()
Check "the guard refuses a write under HKCU\$realRecords ('$($probe.Message)') and lets one under the test key through ($($null -eq $letThrough))" ($probe -is [UnauthorizedAccessException] -and $null -eq $letThrough)
# The app object is only here to carry the theme's colours and to answer App.Instance. It must never START:
# creating a WPF Application queues its start-up (OnStartup: the real settings, the single-instance check, a
# "show your window" signal to the copy that is running). That queued step is caught here and cancelled.
$dispatcher = [System.Windows.Threading.Dispatcher]::CurrentDispatcher
# the window's code waits for background work and expects to carry on on this thread afterwards, as it does in the app
[System.Threading.SynchronizationContext]::SetSynchronizationContext([System.Windows.Threading.DispatcherSynchronizationContext]::new($dispatcher))
$script:queued = [System.Collections.ArrayList]::new()
$hook = [System.Windows.Threading.DispatcherHookEventHandler] { param($s, $e) [void]$script:queued.Add($e.Operation) }
$dispatcher.Hooks.add_OperationPosted($hook)
$app = [Activator]::CreateInstance($appT)
$dispatcher.Hooks.remove_OperationPosted($hook)
$aborted = @($script:queued | ForEach-Object { $_.Abort() })
if ($aborted.Count -ne 1 -or -not $aborted[0]) { throw "the app's queued start-up could not be cancelled ($($aborted -join ',')): stopping before anything runs" }
"the app's queued start-up step was cancelled: $($aborted[0])"
$app.ShutdownMode = 'OnExplicitShutdown'
# asking the app to exit (the window's Exit button, or closing the window with no folder) is only counted here:
# it must never reach the real exit, which would put icons back and shut this host down
$script:exitAsked = 0; $appT.GetField('ExitOverride', $BF).SetValue($null, [Action] { $script:exitAsked++ })
function Set-Config($cfg) { Call $appT.GetProperty('Config', $BF).GetSetMethod($true) $null @($cfg) | Out-Null }
function Brush($key) { $app.Resources[$key] }
# a tray icon's record as the app reads it, made up (nothing is read from or written to the registry)
function Reg-Entry($key, $exe, $tip) { $e = [Activator]::CreateInstance($entT); foreach ($kv in @(@('Key', $key), @('ExePath', $exe), @('Tooltip', $tip))) { $entT.GetProperty($kv[0]).SetValue($e, $kv[1]) }; $e }
function New-List($type) { , [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($type)) }
# a DLL older than the code is the likeliest reason a new check fails: it is not what the checks were written for
$newest = Get-ChildItem (Join-Path $PSScriptRoot '..\TrayFolders') -Recurse -File -Include '*.cs', '*.xaml' |
  Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newest -and $newest.LastWriteTime -gt (Get-Item $Dll).LastWriteTime) { "WARNING  $($newest.Name) is newer than the DLL: build again before trusting what follows" }

try {
# ---------- A. categories ----------
"== A. categories"
$table = $catsT.GetProperty('Current', $BF).GetValue($null)
# 285 names until the 13 antivirus names moved from "Security" to the leave-alone list; 272 until 59 apps found
# with tools/suggest-categories.ps1 were added and the keywords that caught the wrong apps were narrowed
Check "built-in list: $($table.Rules.Count) categories, $($table.Names) app names, $($table.LeaveAlone.Count) left alone, dated $($table.Updated), downloaded=$($table.Downloaded)" `
  ($table.Rules.Count -eq 12 -and $table.Names -eq 342 -and $table.LeaveAlone.Count -eq 18 -and -not $table.Downloaded)
$cat = $catzT.GetMethod('CategoryOf', $BF, $null, [Type[]]@([string], [string], [string]), $null)
$expect = [ordered]@{ 'C:\Program Files (x86)\Steam\steam.exe|Steam' = 'Games'; 'C:\Apps\Discord\Discord.exe|Discord' = 'Chat'
  'C:\Program Files\NordVPN\NordVPN.exe|NordVPN' = 'Network'; 'C:\Apps\ShareX\ShareX.exe|ShareX' = 'Screenshots'
  'C:\Apps\Acme\timesheet.exe|Acme Timesheet' = $null
  # keywords that caught the wrong apps: '=zoom' and '=signal' hit the CamelCase copies 'zoom it' and 'signal rgb',
  # 'hotspot' the folder of a Java runtime, 'radmin' the remote-control tools and '=flux' a download manager
  'C:\Apps\ZoomIt\ZoomIt64.exe|ZoomIt' = 'Desktop tools'; 'C:\Apps\Zoom\bin\Zoom.exe|Zoom Workplace' = 'Chat'
  'C:\Apps\SignalRgb\SignalRgb.exe|SignalRGB' = 'Hardware'; 'C:\Apps\signal-desktop\Signal.exe|Signal' = 'Chat'
  'C:\Apps\jdk-21.0.5.11-hotspot\bin\planner.exe|Planner' = $null
  'C:\Apps\Radmin Viewer 3\Radmin.exe|Radmin Viewer' = 'Remote access'; 'C:\Apps\fluxdown\current\flux_down.exe|FluxDown' = 'Network' }
foreach ($k in $expect.Keys) {
  $p, $t = $k -split '\|'; $got = (Call $cat $null @($p, $t, ''))
  Check "'$t' -> $(if ($null -eq $got) { 'no category' } else { $got })" ($got -eq $expect[$k])
}
# the check the build runs on the shared list before it can reach anyone (tools/check-categories.ps1), run as a
# contributor runs it: on the list in the repository, and on copies of it in the test folder
$pwshExe = (Get-Process -Id $PID).Path; $checker = Join-Path $PSScriptRoot '..\tools\check-categories.ps1'
$repoList = Join-Path $PSScriptRoot '..\TrayFolders\categories.json'; $listCopy = Join-Path $dataDir 'check-copy.json'
function Check-List([string[]]$a) { $out = @(& $pwshExe -NoProfile -File $checker @a | ForEach-Object { "$_" }); [pscustomobject]@{ Code = $LASTEXITCODE; Said = $out -join ' / ' } }
$r1 = Check-List @()
Check "the list in the repository passes the build's check, counted as the app counts it: exit $($r1.Code), '$($r1.Said)'" `
  ($r1.Code -eq 0 -and $r1.Said -eq "categories.json: $($table.Rules.Count) categories, $($table.Names) keywords, dated $($table.Updated): fine")
$listText = Get-Content $repoList -Raw; $ahead = (Get-Date).AddYears(1).ToString('yyyy-MM-dd')
Set-Content $listCopy ($listText -replace '"updated"\s*:\s*"[^"]*"', "`"updated`": `"$ahead`"") -NoNewline; $r2 = Check-List @('-Path', $listCopy)
Set-Content $listCopy $listText -NoNewline; $r3 = Check-List @('-Path', $listCopy, '-Base', $repoList)
$edited = $listText | ConvertFrom-Json; $edited.categories[0].apps[0] += 'x'; $edited | ConvertTo-Json -Depth 6 | Set-Content $listCopy
$r4 = Check-List @('-Path', $listCopy, '-Base', $repoList)
Set-Content $listCopy ($listText -replace '"updated"', '"Updated"') -NoNewline; $r5 = Check-List @('-Path', $listCopy)
Remove-Item -LiteralPath $listCopy
Check "a copy dated a year ahead ($ahead) is turned down: exit $($r2.Code), '$($r2.Said)'" ($r2.Code -eq 1 -and $r2.Said -like "*'updated' is $ahead, a day that has not come yet*")
Check "an unchanged copy against the list in the repository: exit $($r3.Code); one keyword changed and the date kept: exit $($r4.Code), '$($r4.Said)'" `
  ($r3.Code -eq 0 -and $r4.Code -eq 1 -and $r4.Said -like "*the list changed but 'updated' is still $($table.Updated)*")
Check "'Updated' written with a capital letter is named as such: exit $($r5.Code), '$($r5.Said)'" ($r5.Code -eq 1 -and $r5.Said -like "*'Updated' must be written 'updated'*")
if (-not $ownListWasThere) {
  Call (M $catsT 'EnsureOwnFile') $null @() | Out-Null
  $t2 = (Call (M $catsT 'Reload') $null @())
  Check "the starter file for the user's own list (comments and all) is read without complaint: own names $($t2.OwnNames), problem '$($t2.OwnProblem)'" ($null -eq $t2.OwnProblem -and $t2.OwnNames -eq 0)
  Set-Content $ownList '{ "categories": [ { "name": "Work", "apps": ["=acme", "Timesheet"] }, { "name": "Games", "apps": ["discord"] } ], "leaveAlone": ["sharex"] }'
  $t3 = (Call (M $catsT 'Reload') $null @())
  Check "own list: $($t3.OwnNames) names on top of $($t3.Names); first rules: $(($t3.Rules | Select-Object -First 3 | ForEach-Object { $_.Item1 }) -join ', ')" ($t3.OwnNames -eq 3 -and $t3.Rules[0].Item1 -eq 'Work')
  Check "own category wins: Acme Timesheet -> $((Call $cat $null @('C:\Apps\Acme\timesheet.exe', 'Acme Timesheet', '')))" ((Call $cat $null @('C:\Apps\Acme\timesheet.exe', 'Acme Timesheet', '')) -eq 'Work')
  Check "own entry for a built-in category wins: Discord -> $((Call $cat $null @('C:\Apps\Discord\Discord.exe', 'Discord', '')))" ((Call $cat $null @('C:\Apps\Discord\Discord.exe', 'Discord', '')) -eq 'Games')
  Check "own leave-alone list is added: $($t3.LeaveAlone -contains 'sharex')" ($t3.LeaveAlone -contains 'sharex')
  Set-Content $ownList '{ this is not json'
  $t4 = (Call (M $catsT 'Reload') $null @())
  Check "a broken own list is reported and the built-in one still works: '$($t4.OwnProblem)', $($t4.Rules.Count) categories" ($t4.OwnProblem -and $t4.Rules.Count -eq 12)
  # a category of one's own named like a built-in one in other letters ("games" and "Games") is that same category
  Set-Content $ownList '{ "categories": [ { "name": "games", "apps": ["discord"] } ] }'
  function Plan-Of($icons, $folders) { $p = Call (M $catzT 'Plan') $null @($icons, $folders)
    "$((@($p.Folders) | ForEach-Object { "$($_.Folder)[$(@($_.Icons).Count)]" }) -join ' ') left out $(@($p.Left).Count)"; $p }
  $two = New-List $entT; $two.Add((Reg-Entry 'k1' 'C:\Program Files (x86)\Steam\steam.exe' 'Steam')); $two.Add((Reg-Entry 'k2' 'C:\Apps\Discord\Discord.exe' 'Discord'))
  $folders = New-List $folderT
  $said, $planA = Plan-Of $two $folders
  Check "Auto-group with an own category 'games' for Discord and the built-in 'Games' for Steam: $said (one folder, named as in the own list)" `
    ($planA.Folders.Count -eq 1 -and $planA.Folders[0].Icons.Count -eq 2 -and $planA.Left.Count -eq 0 -and $planA.Folders[0].Folder -ceq 'games' -and $null -eq $planA.Folders[0].Target)
  $fun = [Activator]::CreateInstance($folderT); $fun.Name = 'Fun'
  foreach ($x in @(@('C:\Program Files (x86)\Steam\steam.exe', 'Steam'), @('C:\TrayFoldersTest\Epic Games\EpicGamesLauncher.exe', 'Epic Games Launcher'))) {
    $it = [Activator]::CreateInstance($itemT); $it.ExePath = $x[0]; $it.Title = $x[1]; $fun.Items.Add($it) }
  $folders.Add($fun); $one = New-List $entT; $one.Add((Reg-Entry 'k2' 'C:\Apps\Discord\Discord.exe' 'Discord'))
  $said, $planB = Plan-Of $one $folders
  Check "the same with a folder 'Fun' that holds two built-in 'Games' apps: Discord goes there: $said" `
    ($planB.Folders.Count -eq 1 -and [object]::ReferenceEquals($planB.Folders[0].Target, $fun) -and $planB.Folders[0].Icons.Count -eq 1 -and $planB.Left.Count -eq 0)
  Remove-Item $ownList
  Call (M $catsT 'Reload') $null @() | Out-Null
} else { "SKIP  own-list checks: a my-categories.json already exists and is left alone" }

# ---------- B. settings values ----------
"== B. settings"
$c = [Activator]::CreateInstance($cfgT)
Check "defaults: theme=$($c.Theme) accent='$($c.Accent)' icon=$($c.IconSize) columns=$($c.Columns) names=$($c.ShowNames) style=$($c.FolderIconStyle) hover=$($c.HoverDelayMs) closeAfterClick=$($c.CloseAfterClick) restoreOnExit=$($c.RestoreOnExit)" `
  ($c.Theme -eq 'system' -and $c.Accent -eq '' -and $c.IconSize -eq 16 -and $c.Columns -eq 0 -and -not $c.ShowNames -and $c.FolderIconStyle -eq 'tile' -and $c.HoverDelayMs -eq 170 -and $c.CloseAfterClick -and $c.RestoreOnExit)
$c.Theme = 'nope'; $c.Accent = 'zzz'; $c.IconSize = 23; $c.Columns = 99; $c.HoverDelayMs = -5; $c.FolderIconStyle = 'weird'
Call (M $cfgT 'Tidy') $c @() | Out-Null
Check "hand-edited nonsense is brought back: theme=$($c.Theme) accent='$($c.Accent)' icon=$($c.IconSize) columns=$($c.Columns) hover=$($c.HoverDelayMs) style=$($c.FolderIconStyle)" `
  ($c.Theme -eq 'system' -and $c.Accent -eq '' -and $c.IconSize -eq 24 -and $c.Columns -eq 8 -and $c.HoverDelayMs -eq 0 -and $c.FolderIconStyle -eq 'tile')
$old = '{"Folders":[{"Id":"x","Name":"Old","Uid":100,"Items":[]}],"OpenOnHover":true,"HideGrouped":true}'
$loaded = (Call (M $cfgT 'Tidy') ([System.Text.Json.JsonSerializer]::Deserialize($old, $cfgT)) @())
Check "a settings file from the previous version loads with the new defaults: $($loaded.Folders.Count) folder, theme=$($loaded.Theme), icon=$($loaded.IconSize), restoreOnExit=$($loaded.RestoreOnExit)" ($loaded.Folders.Count -eq 1 -and $loaded.Theme -eq 'system' -and $loaded.IconSize -eq 16 -and $loaded.RestoreOnExit)
$json = [System.Text.Json.JsonSerializer]::Serialize($c, $cfgT)
Check "new settings are written to the file" ($json -match '"Theme":"system"' -and $json -match '"IconSize":24' -and $json -match '"ClickLayouts"')

# ---------- C. themes: every brush there, text readable ----------
"== C. themes"
$linear = foreach ($v in 0..255) { $s = $v / 255.0; if ($s -le 0.03928) { $s / 12.92 } else { [Math]::Pow(($s + 0.055) / 1.055, 2.4) } }
function Lum($col) { 0.2126 * $linear[$col.R] + 0.7152 * $linear[$col.G] + 0.0722 * $linear[$col.B] }
function Over($top, $under) { $a = $top.A / 255.0   # a see-through colour as it looks on what is under it
  [System.Windows.Media.Color]::FromRgb([byte]($top.R * $a + $under.R * (1 - $a)), [byte]($top.G * $a + $under.G * (1 - $a)), [byte]($top.B * $a + $under.B * (1 - $a))) }
function Ratio($a, $b) { $la = Lum $a; $lb = Lum $b; ([Math]::Max($la, $lb) + 0.05) / ([Math]::Min($la, $lb) + 0.05) }
$keys = 'WinBg', 'PanelBg', 'SunkenBg', 'Edge', 'Ink', 'InkSoft', 'InkFaint', 'Accent', 'AccentInk', 'AccentHover', 'AccentPress', 'AccentText', 'FocusRing', 'AccentSoft', 'AccentSoftInk',
        'ChosenFill', 'ControlBg', 'ControlEdge', 'ControlHover', 'ControlPress', 'HoverTint', 'PressTint', 'ScrollThumb', 'IconBackdrop', 'WarnBg', 'WarnEdge', 'WarnInk',
        'FlyBg', 'FlyEdge', 'FlyInk', 'FlyInkSoft', 'FlyStatus', 'TileHover', 'TilePressed', 'TileBackdrop'
$apply = M $themesT 'Apply'
$themeList = $themesT.GetField('List', $BF).GetValue($null)
$accents = @('') + @($themesT.GetField('Accents', $BF).GetValue($null) | ForEach-Object { $_.Item2 }) + @('#FFFFFF', '#000000', '#FFFF00')
$black = [System.Windows.Media.Colors]::Black; $white = [System.Windows.Media.Colors]::White
# Every colour text is drawn in, on every surface it is drawn on, in the theme in use: the plain surfaces and the same
# under the pointer and pressed (the tints are see-through, so they are measured as they look on the surface). The
# pop-up is a little see-through itself: it is measured over a black and over a white desktop. 4.5 for all text; 7
# for ordinary text on the plain surfaces of the built-in themes; 3 for the highlight colour next to a panel and for the
# ring round the control the keyboard is on, wherever it can be drawn.
function Text-Pairs([bool]$builtIn) {
  $c = @{}; foreach ($k in $keys) { $c[$k] = (Brush $k).Color }
  function Touched($name, $s) { [ordered]@{ $name = $s; "$name under the pointer" = (Over $c['HoverTint'] $s); "$name pressed" = (Over $c['PressTint'] $s) } }
  $on = [ordered]@{ 'the window' = $c['WinBg'] }
  foreach ($t in (Touched 'a panel' $c['PanelBg']), (Touched 'a sunken part' $c['SunkenBg']), (Touched 'a box or button' $c['ControlBg']),
                 (Touched 'the chosen row' $c['ChosenFill']), (Touched 'a marked folder' $c['AccentSoft'])) { foreach ($k in $t.Keys) { $on[$k] = $t[$k] } }
  foreach ($s in $on.Keys) {
    , @('text', $s, $c['Ink'], $on[$s], $(if ($builtIn -and $s -in 'the window', 'a panel', 'a box or button') { 7 } else { 4.5 }))
    , @('quieter text', $s, $c['InkSoft'], $on[$s], 4.5)
  }
  , @('text', 'a button under the pointer', $c['Ink'], $c['ControlHover'], 4.5); , @('text', 'a button pressed', $c['Ink'], $c['ControlPress'], 4.5)
  foreach ($s in 'Accent', 'AccentHover', 'AccentPress') { , @('text on the highlight colour', $s, $c['AccentInk'], $c[$s], 4.5) }
  , @('highlight colour next to a panel', 'a panel', $c['Accent'], $c['PanelBg'], 3)
  foreach ($s in 'a panel', 'a panel under the pointer', 'a panel pressed', 'a sunken part', 'a sunken part under the pointer', 'a sunken part pressed',
                 'a marked folder', 'a marked folder under the pointer', 'a marked folder pressed') { , @('highlight colour as a sign', $s, $c['AccentText'], $on[$s], 4.5) }
  foreach ($s in $on.Keys) { , @('the ring of the keyboard', $s, $c['FocusRing'], $on[$s], 3) }
  , @('the ring of the keyboard', 'a yellow strip', $c['FocusRing'], $c['WarnBg'], 3)
  , @('a folder name on its badge', 'the badge', $c['AccentSoftInk'], $c['AccentSoft'], 4.5)
  , @('text in a yellow strip', 'the strip', $c['WarnInk'], $c['WarnBg'], 7)
  foreach ($desk in @(@('a black desktop', $black), @('a white desktop', $white))) {
    $fly = Over $c['FlyBg'] $desk[1]
    , @('pop-up text', "the pop-up over $($desk[0])", $c['FlyInk'], $fly, $(if ($builtIn) { 7 } else { 4.5 }))
    , @('pop-up text', "a tile under the pointer over $($desk[0])", $c['FlyInk'], (Over $c['TileHover'] $fly), 4.5)
    foreach ($s in @(@("the pop-up over $($desk[0])", $fly), @("a tile under the pointer over $($desk[0])", (Over $c['TileHover'] $fly)), @("a tile pressed over $($desk[0])", (Over $c['TilePressed'] $fly)))) {
      , @('pop-up quieter text', $s[0], $c['FlyInkSoft'], $s[1], 4.5)
    }
    , @('pop-up status line', "the pop-up over $($desk[0])", $c['FlyStatus'], $fly, 4.5)
  }
}
$worst = [ordered]@{}; $script:pairFails = 0
function Measure-Look($label, [bool]$builtIn) {
  foreach ($p in (Text-Pairs $builtIn)) {
    $r = Ratio $p[2] $p[3]
    if ($r -lt $p[4]) { $script:pairFails++; if ($script:pairFails -le 40) { "      below: {0} on {1}, {2}: {3:N2}, wanted {4}" -f $p[0], $p[1], $label, $r, $p[4] } }
    $k = "$($p[0]) ($($p[4]))"
    if (-not $worst.Contains($k) -or $r -lt $worst[$k][0]) { $worst[$k] = @($r, "$label, on $($p[1])") }
  }
}
$missing = @(); $looks = 0
foreach ($t in $themeList) {
  foreach ($acc in $accents) {
    $cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = $t.Key; $cfg.Accent = $acc
    Call $apply $null @($cfg) | Out-Null; $looks++
    foreach ($k in $keys) { if (-not (Brush $k)) { $missing += "$($t.Key):$k" } }
    Measure-Look "theme $($t.Key), highlight '$acc'" $true
  }
}
Check "all $($keys.Count) colours exist in all $($themeList.Count) themes (missing: $($missing -join ' '))" ($missing.Count -eq 0)
# a window colour of one's own: a light one, mid tones (the hardest for text) and a dark one, with every highlight colour
$ownSamples = '#E8D5B5', '#808080', '#767676', '#C0392B', '#1E2A38'
foreach ($own in $ownSamples) {
  foreach ($acc in $accents) {
    $cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = 'custom'; $cfg.ThemeColor = $own; $cfg.Accent = $acc
    Call $apply $null @($cfg) | Out-Null; $looks++
    Measure-Look "own colour $own, highlight '$acc'" $false
  }
}
Check "every text colour on every surface it is drawn on, also under the pointer and pressed, over $looks looks ($($themeList.Count) themes and $($ownSamples.Count) colours of one's own, each with $($accents.Count) highlight colours): $($script:pairFails) below what it needs" ($script:pairFails -eq 0)
"      lowest contrast found, by kind of text (what it needs):"
foreach ($k in $worst.Keys) { "        {0,-45} {1,5:N2}  ({2})" -f $k, $worst[$k][0], $worst[$k][1] }

$flyColor = M $themesT 'FlyColor'
$taskbarTones = '#F7F3F3F6', '#F5202028'
$f1 = "$(Call $flyColor $null @('forest', '', $null, $null))"; $f2 = "$(Call $flyColor $null @('forest', 'sand', $null, $null))"; $f3 = "$(Call $flyColor $null @('forest', 'system', $null, $null))"; $f4 = "$(Call $flyColor $null @('system', '', $null, $null))"
$f5 = "$(Call $flyColor $null @('custom', '', '#204060', $null))"; $f6 = "$(Call $flyColor $null @('forest', 'custom', $null, '#FFE0D0'))"; $f7 = "$(Call $flyColor $null @('forest', 'custom', $null, ''))"
Check "pop-up colour with colours of one's own: window's own colour carries over ($f5), the pop-up's own wins ($f6), 'own' without a colour falls back to the window's ($f7)" `
  ($f5 -eq '#F5204060' -and $f6 -eq '#F7FFE0D0' -and $f7 -eq '#F217221B')
# a window theme made from one colour, and a pop-up colour of one's own: every text stays readable whatever the colour
$steps = 0, 51, 102, 153, 204, 255
function Lowest { $k = @($worst.Keys | Sort-Object { $worst[$_][0] })[0]; "{0:N2} ({1}, {2})" -f $worst[$k][0], $k, $worst[$k][1] }
$worst = [ordered]@{}; $script:pairFails = 0; $n = 0
foreach ($r in $steps) { foreach ($g in $steps) { foreach ($b in $steps) {
  $cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = 'custom'; $cfg.ThemeColor = '#{0:X2}{1:X2}{2:X2}' -f $r, $g, $b
  Call $apply $null @($cfg) | Out-Null; $n++
  Measure-Look "own colour $($cfg.ThemeColor)" $false
} } }
Check "a window theme made from any of $n colours (its pop-up takes the colour too): every text $($script:pairFails) times below what it needs; lowest $(Lowest)" ($script:pairFails -eq 0)
$worst = [ordered]@{}; $script:pairFails = 0; $n = 0
$cfg = [Activator]::CreateInstance($cfgT); $cfg.FlyoutTheme = 'custom'
foreach ($r in $steps) { foreach ($g in $steps) { foreach ($b in $steps) {
  $cfg.FlyoutColor = '#{0:X2}{1:X2}{2:X2}' -f $r, $g, $b; Call $apply $null @($cfg) | Out-Null; $n++
  Measure-Look "own pop-up colour $($cfg.FlyoutColor)" $false
} } }
Check "a pop-up colour of one's own, any of $n, over a black or a white desktop: every text $($script:pairFails) times below what it needs; lowest $(Lowest)" ($script:pairFails -eq 0)
$cfg.FlyoutColor = '#4CAF50'; Call $apply $null @($cfg) | Out-Null
Check "a mid green pop-up of one's own (#4CAF50): text $((Brush 'FlyInk').Color), quieter text $((Brush 'FlyInkSoft').Color), status $((Brush 'FlyStatus').Color)" ("$((Brush 'FlyInk').Color)" -eq '#FF000000')
$cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = 'custom'; $cfg.ThemeColor = '#16324F'; $cfg.FlyoutTheme = 'custom'; $cfg.FlyoutColor = '#FFE9D6'; $cfg.IconBackground = '#C0FFEE'
Call $apply $null @($cfg) | Out-Null
$cur = $themesT.GetProperty('Current', $BF).GetValue($null)
Check "own window colour #16324F, own pop-up #FFE9D6, own icon background: window $((Brush 'WinBg').Color) (dark: $($cur.Dark)), text $((Brush 'Ink').Color), pop-up $((Brush 'FlyBg').Color) with text $((Brush 'FlyInk').Color), behind icons $((Brush 'TileBackdrop').Color)" `
  ("$((Brush 'WinBg').Color)" -eq '#FF16324F' -and $cur.Dark -and "$((Brush 'FlyBg').Color)" -eq '#F7FFE9D6' -and "$((Brush 'FlyInk').Color)" -eq '#FF000000' -and "$((Brush 'TileBackdrop').Color)" -eq '#FFC0FFEE')
$cfg.IconBackground = 'none'; Call $apply $null @($cfg) | Out-Null; $b1 = "$((Brush 'TileBackdrop').Color)"
$cfg.IconBackground = ''; $cfg.FlyoutTheme = 'light'; Call $apply $null @($cfg) | Out-Null; $b2 = "$((Brush 'TileBackdrop').Color)"
Check "icon background 'none': $b1; left to the app on a light pop-up: $b2 (a soft dark square when the taskbar is dark, nothing when it is light)" ($b1 -eq '#00FFFFFF' -and $b2 -in '#FF2B2B30', '#00FFFFFF')
$t1 = [Activator]::CreateInstance($cfgT); $t1.Theme = 'custom'; $t1.FlyoutTheme = 'CUSTOM'; $t1.FlyoutColor = '#102030'; $t1.IconBackground = 'zzz'; $t1.ThemeColor = 'nonsense'
[void]$t1.Tidy()
Check "a settings file edited by hand: 'custom' without a colour -> $($t1.Theme); pop-up 'CUSTOM' with one -> $($t1.FlyoutTheme); nonsense icon background -> '$($t1.IconBackground)', nonsense colour -> '$($t1.ThemeColor)'" `
  ($t1.Theme -eq 'system' -and $t1.FlyoutTheme -eq 'custom' -and $t1.IconBackground -eq '' -and $t1.ThemeColor -eq '')
Check "pop-up theme: none = the window's ($f1), one of its own wins ($f2), 'like the taskbar' ($f3), window on Match Windows ($f4)" `
  ($f1 -eq '#F217221B' -and $f2 -eq '#F7F6F1E8' -and $f3 -in $taskbarTones -and $f4 -in $taskbarTones)
$cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = 'dark'; $cfg.FlyoutTheme = 'rose'; Call $apply $null @($cfg) | Out-Null
Check "window Dark with pop-up Rose: window $((Brush 'WinBg').Color), pop-up $((Brush 'FlyBg').Color), its text $((Brush 'FlyInk').Color)" `
  ("$((Brush 'WinBg').Color)" -eq '#FF202020' -and "$((Brush 'FlyBg').Color)" -eq '#F7FCF3F5' -and "$((Brush 'FlyInk').Color)" -eq '#FF000000')
$cfg.FlyoutTheme = 'no such theme'; [void](Call (M $cfgT 'Tidy') $cfg @())
Check "a pop-up theme that does not exist is dropped: '$($cfg.FlyoutTheme)'" ($cfg.FlyoutTheme -eq '')

# ---------- D. folder icon with and without the tile ----------
"== D. folder icon styles"
$entries = (Call (M (T 'TrayRegistry') 'ReadAll') $null @())
$usable = @($entries | Where-Object { $_.ExePath -and (Test-Path $_.ExePath) -and $_.ExeName -ne 'TrayFolders.exe' -and $_.IconPng } | Group-Object ExePath | ForEach-Object { $_.Group[0] } | Select-Object -First 12)
"      tray records read: $($entries.Count); with a picture and a program that exists: $($usable.Count)"
$pic = $gfx.GetMethod('Picture', $BF, $null, [Type[]]@((T 'TrayRegEntry')), $null)
$render = $gfx.GetMethod('RenderFolderIcon', $BF)
function Tile-Settings($tile) {
  $config = [Activator]::CreateInstance($cfgT)
  if (-not $tile) { $config.FolderIconStyle = 'plain' }
  $config
}
$dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen()
$dc.DrawRectangle([System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(0x20, 0x20, 0x24)), $null, [System.Windows.Rect]::new(0, 0, 420, 50))
$dc.DrawRectangle([System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(0xEE, 0xEE, 0xF2)), $null, [System.Windows.Rect]::new(0, 50, 420, 50))
$x = 8; $made = 0
foreach ($count in 0, 1, 2, 3, 4) {
  foreach ($tile in $true, $false) {
    foreach ($light in $false, $true) {
      $pics = [System.Collections.Generic.List[System.Windows.Media.ImageSource]]::new()
      for ($i = 0; $i -lt $count -and $i -lt $usable.Count; $i++) { $pics.Add((Call $pic $null @($usable[$i]))) }
      $h = (Call $render $null @($pics, 32, $light, (Tile-Settings $tile)))
      if ($h -ne [IntPtr]::Zero) {
        $made++
        $src = [System.Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon($h, [System.Windows.Int32Rect]::Empty, [System.Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions())
        $dc.DrawImage($src, [System.Windows.Rect]::new($x, $(if ($light) { 59 } else { 9 }), 32, 32))
        [void](Call (M (T 'Native') 'DestroyIcon') $null @($h))
      }
    }
    $x += 40
  }
}
$dc.Close()
$sheet = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(420, 100, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32); $sheet.Render($dv)
$dv2 = [System.Windows.Media.DrawingVisual]::new(); [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($dv2, 'NearestNeighbor')
$dc2 = $dv2.RenderOpen(); $dc2.DrawImage($sheet, [System.Windows.Rect]::new(0, 0, 1260, 300)); $dc2.Close()
$zoom = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(1260, 300, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32); $zoom.Render($dv2)
Save-Png $zoom (Join-Path $OutDir 'folder-icons.png')
Check "folder icons drawn for 0-4 members, with and without tile, dark and light taskbar: $made of 20" ($made -eq 20)
# A single icon stays centred at three quarters of the folder size, with or without a tile.
function Solid-Pic($color) {
  $g = [System.Windows.Media.GeometryDrawing]::new([System.Windows.Media.SolidColorBrush]::new($color), $null, [System.Windows.Media.RectangleGeometry]::new([System.Windows.Rect]::new(0, 0, 32, 32)))
  $im = [System.Windows.Media.DrawingImage]::new($g); $im.Freeze(); $im }
function Red-Box($pics, $px, $tile, $padding = $false) {   # where the red square is drawn: x, y, width, height
  $list = [System.Collections.Generic.List[System.Windows.Media.ImageSource]]::new(); foreach ($p in $pics) { $list.Add($p) }
  $drawSettings = Tile-Settings $tile
  $drawSettings.FolderIconPadding = $padding
  $h = Call $render $null @($list, $px, $false, $drawSettings)
  $src = [System.Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon($h, [System.Windows.Int32Rect]::Empty, [System.Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions())
  [void](Call (M (T 'Native') 'DestroyIcon') $null @($h))
  $bgra = [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($src, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $w = $bgra.PixelWidth; $px32 = [byte[]]::new($w * $bgra.PixelHeight * 4); $bgra.CopyPixels($px32, $w * 4, 0)
  $x0 = $w; $y0 = $w; $x1 = -1; $y1 = -1
  for ($i = 0; $i -lt $px32.Length; $i += 4) {
    if ($px32[$i + 3] -gt 200 -and $px32[$i + 2] -gt 200 -and $px32[$i + 1] -lt 60 -and $px32[$i] -lt 60) {
      $x = ($i / 4) % $w; $y = [Math]::Floor(($i / 4) / $w)
      if ($x -lt $x0) { $x0 = $x }; if ($x -gt $x1) { $x1 = $x }; if ($y -lt $y0) { $y0 = $y }; if ($y -gt $y1) { $y1 = $y } } }
  [pscustomobject]@{ X = $x0; Y = $y0; W = $x1 - $x0 + 1; H = $y1 - $y0 + 1; Px = $w } }
$redPic = Solid-Pic ([System.Windows.Media.Colors]::Red); $bluePic = Solid-Pic ([System.Windows.Media.Colors]::Blue)
$loneSizes = foreach ($px in 16, 20, 24, 32) { foreach ($tile in $true, $false) {
  $one = Red-Box @($redPic) $px $tile; $two = Red-Box @($redPic, $bluePic) $px $tile
  $mid = [Math]::Abs(($one.X + $one.W / 2) - $px / 2) -le 1 -and [Math]::Abs(($one.Y + $one.H / 2) - $px / 2) -le 1
  $want = [Math]::Round($px * 0.75)
  [pscustomobject]@{ Text = "$px px $(if ($tile) { 'tile' } else { 'none' }): $($one.W)x$($one.H) at $($one.X),$($one.Y), among two $($two.W)x$($two.H)"
                     Ok = $one.W -eq $want -and $one.H -eq $want -and $one.W -gt $two.W -and $mid } } }
Check "a folder of one icon draws it at three quarters of the size, in the middle: $(($loneSizes | ForEach-Object Text) -join '; ')" `
  (@($loneSizes | Where-Object { -not $_.Ok }).Count -eq 0)

# Use a bitmap too: a red rectangle, off-centre in a larger transparent image.
$padded = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(48, 48, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
$dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen()
$dc.DrawRectangle([System.Windows.Media.Brushes]::Red, $null, [System.Windows.Rect]::new(7, 9, 24, 12))
$dc.Close(); $padded.Render($dv); $padded.Freeze()
$fits = foreach ($px in 16, 20, 24, 32) { foreach ($tile in $true, $false) {
  $single = Red-Box @($padded) $px $tile
  $pair = Red-Box @($redPic, $bluePic) $px $tile
  $third = Red-Box @($bluePic, $bluePic, $redPic) $px $tile
  $last = Red-Box @($bluePic, $bluePic, $bluePic, $redPic) $px $tile
  $side = [Math]::Round($px * 0.75)
  [pscustomobject]@{
    Trim = $single.W -eq $side -and [Math]::Abs(2 * $single.H - $side) -le 1
    Layout = $pair.W -eq ($px / 2 - 1) -and $last.W -eq $pair.W -and [Math]::Abs(2 * $pair.Y + $pair.H - $px) -le 1 -and
             $third.Y -ge $px / 2 -and [Math]::Abs(2 * $third.X + $third.W - $px) -le 1 -and
             $last.X -ge $px / 2 -and $last.Y -eq $last.X -and $last.W -eq $third.W
  } } }
Check "tray miniatures fill their cells without the transparent margins and keep their proportions" (@($fits | Where-Object { -not $_.Trim }).Count -eq 0)
Check "two icons sit across the centre, three form a triangle and four fill the grid" (@($fits | Where-Object { -not $_.Layout }).Count -eq 0)
$paddingFits = foreach ($tile in $true, $false) {
  $one = Red-Box @($redPic) 24 $tile $true
  $pair = Red-Box @($redPic, $bluePic) 24 $tile $true
  $four = Red-Box @($redPic, $bluePic, $bluePic, $bluePic) 24 $tile $true
  $one.W -eq 16 -and $one.X -eq 4 -and $pair.W -eq 10 -and $pair.X -eq 1 -and $four.W -eq 9 -and $four.X -eq 2
}
Check "padding restores the previous size for one, two and four icons with and without a background" ($paddingFits -notcontains $false)

# ---------- E. the pop-up: looks, and dragging an icon to another place ----------
"== E. folder pop-up"
function New-Folder($cfg, $name, $icon, $from, $count, [switch]$FakePaths) {
  $fo = (Call (M $cfgT 'AddFolder') $cfg @($name)); $fo.Icon = $icon
  for ($i = $from; $i -lt $from + $count -and $i -lt $usable.Count; $i++) {
    $it = [Activator]::CreateInstance($itemT); $it.RegKey = $usable[$i].Key; $it.Title = $usable[$i].Title
    $it.ExePath = $(if ($FakePaths) { "C:\TrayFoldersTest\app$i.exe" } else { $usable[$i].ExePath })
    $fo.Items.Add($it)
  }
  $fo
}
$looks = @(
  @{ name = 'small-dark'; theme = 'dark'; icon = 16; names = $false; cols = 0; n = 7 },
  @{ name = 'medium-names-light'; theme = 'light'; icon = 20; names = $true; cols = 3; n = 7 },
  @{ name = 'large-midnight'; theme = 'midnight'; icon = 24; names = $false; cols = 4; n = 7 },
  @{ name = 'xl-names-sand'; theme = 'sand'; icon = 32; names = $true; cols = 0; n = 5 },
  @{ name = 'system-two'; theme = 'system'; icon = 16; names = $false; cols = 0; n = 2 },
  @{ name = 'one-row-of-eight'; theme = 'grape'; icon = 20; names = $false; cols = 8; n = 8 }
)
$fill = M $flyT 'Fill'
foreach ($l in $looks) {
  $cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false
  $cfg.Theme = $l.theme; $cfg.IconSize = $l.icon; $cfg.ShowNames = $l.names; $cfg.Columns = $l.cols
  $fo = New-Folder $cfg 'Desktop tools' '' 0 $l.n
  Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
  $fly = [Activator]::CreateInstance($flyT)
  Call $fill $fly @($fo, $entries, $null) | Out-Null
  $card = $fly.Content
  $card.Measure([System.Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity))
  $card.Arrange([System.Windows.Rect]::new($card.DesiredSize)); $card.UpdateLayout()
  $cols = F $fly '_cols'; $tw = F $fly '_tileW'; $th = F $fly '_tileH'
  $rows = [Math]::Ceiling($fo.Items.Count / $cols)
  $tiles = $fly.FindName('Tiles')
  $taskbar = [System.Windows.Media.SolidColorBrush]::new($(if ((Call (M $gfx 'TaskbarIsLight') $null @())) { [System.Windows.Media.Color]::FromRgb(0xE6, 0xE6, 0xEA) } else { [System.Windows.Media.Color]::FromRgb(0x1C, 0x1C, 0x1F) }))
  Render $card $card.DesiredSize.Width $card.DesiredSize.Height 2 (Join-Path $OutDir "popup-$($l.name).png") $taskbar
  Check ("pop-up '{0}': {1} icons at {2} px in {3} column(s) x {4} row(s), cell {5}x{6}, icon area {7}x{8}, card {9}x{10}" -f $l.name, $fo.Items.Count, $l.icon, $cols, $rows, $tw, $th,
      [int]$tiles.ActualWidth, [int]$tiles.ActualHeight, [int]$card.DesiredSize.Width, [int]$card.DesiredSize.Height) `
    ([Math]::Abs($tiles.ActualWidth - $cols * $tw) -lt 1 -and [Math]::Abs($tiles.ActualHeight - $rows * $th) -lt 1)
  $fly.Close()
}
# a mid green pop-up of one's own, with names: the header and the names are drawn in the quieter text colour, at full strength
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.IconSize = 20; $cfg.ShowNames = $true; $cfg.FlyoutTheme = 'custom'; $cfg.FlyoutColor = '#4CAF50'
$fo = New-Folder $cfg 'Desktop tools' '' 0 5
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$fly = [Activator]::CreateInstance($flyT); Call $fill $fly @($fo, $entries, $null) | Out-Null
$card = $fly.Content; $card.Measure([System.Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity)); $card.Arrange([System.Windows.Rect]::new($card.DesiredSize)); $card.UpdateLayout()
Render $card $card.DesiredSize.Width $card.DesiredSize.Height 2 (Join-Path $OutDir 'popup-names-own-green.png') $taskbar
$soft = "$((Brush 'FlyInkSoft').Color)"; $header = $fly.FindName('Header')
$nameBlocks = @(Find-All $fly.FindName('Tiles') ([System.Windows.Controls.TextBlock]))
Check "pop-up in #4CAF50 with names: header in $($header.Foreground.Color) at $($header.Opacity); $($nameBlocks.Count) names, in that colour at full strength: $(@($nameBlocks | Where-Object { "$($_.Foreground.Color)" -eq $soft -and $_.Opacity -eq 1 }).Count); the quieter text colour is $soft" `
  ("$($header.Foreground.Color)" -eq $soft -and $header.Opacity -eq 1 -and $nameBlocks.Count -gt 0 -and @($nameBlocks | Where-Object { "$($_.Foreground.Color)" -ne $soft -or $_.Opacity -ne 1 }).Count -eq 0)
$fly.Close()

# dragging: 7 icons, 3 per row. Like in Windows' tray: the icon stays (faded), a copy is carried, a bar shows the place
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.Columns = 3
$fo = New-Folder $cfg 'Drag test' '' 0 7 -FakePaths
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$fly = [Activator]::CreateInstance($flyT)
Call $fill $fly @($fo, $entries, $null) | Out-Null
SetF $fly '<Folder>k__BackingField' $fo
$card = $fly.Content
$card.Measure([System.Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity))
$card.Arrange([System.Windows.Rect]::new($card.DesiredSize)); $card.UpdateLayout()
$script:reordered = 0
try {
  $actionT = [Action`1].MakeGenericType($folderT)
  $handler = [System.Management.Automation.LanguagePrimitives]::ConvertTo({ $script:reordered++ }, $actionT)
  $flyT.GetEvent('Reordered', $BF).GetAddMethod($true).Invoke($fly, @($handler)) | Out-Null
  $listening = $true
} catch { $listening = $false; "      (could not listen for the Reordered signal from the script: $($_.Exception.Message))" }
$tw = F $fly '_tileW'; $th = F $fly '_tileH'
$tilesBox = $fly.FindName('Tiles'); $bar = $fly.FindName('DropBar')
$orig = @($fo.Items | ForEach-Object Title)
function Order { (@(F $fly '_tiles') | ForEach-Object { [array]::IndexOf($orig, $_.Item.Title) }) -join '' }
function FolderOrder { (@($fo.Items) | ForEach-Object { [array]::IndexOf($orig, $_.Title) }) -join '' }
function Pt($x, $y) { [System.Windows.Point]::new($x, $y) }
function Bar { if ($bar.Visibility -ne 'Visible') { 'hidden' } else { '{0:0.#},{1:0.#}' -f [System.Windows.Controls.Canvas]::GetLeft($bar), [System.Windows.Controls.Canvas]::GetTop($bar) } }
function At($col, $row) { '{0:0.#},{1:0.#}' -f ($col * $tw - 1.5), ($row * $th + 5) }
# the left button goes down in the middle of the icon in place $i
function Press($i) {
  $card.UpdateLayout()
  $tile = (F $fly '_tiles')[$i]
  $button = @(Find-All $tilesBox ([System.Windows.Controls.Button])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $tile) } | Select-Object -First 1
  SetF $fly '_pressTile' $tile; SetF $fly '_pressElement' $button
  SetF $fly '_pressAt' (Pt (($i % 3 + 0.5) * $tw) (([Math]::Floor($i / 3) + 0.5) * $th))
  $tile
}
$begin = M $flyT 'BeginDrag'; $dragTo = M $flyT 'DragTo'; $end = M $flyT 'EndDrag'
Check "icons start in order $(Order)" ((Order) -eq '0123456')
[void](Press 0); Call $end $fly @($true) | Out-Null
Check "a press that never moved changes nothing: $(FolderOrder), signal sent $($script:reordered) time(s)" ((FolderOrder) -eq '0123456' -and $script:reordered -eq 0)

$dragged = Press 0; Call $begin $fly @() | Out-Null
$ghost = F $fly '_ghost'
Check "the dragged icon is marked (drawn faded) and stays in its place: $(Order)" ($dragged.Dragging -and (Order) -eq '0123456')
if ($ghost) {
  $pic = $ghost.Content.Source; $hwnd = F $ghost '_hwnd'
  $ex = (T 'Native').GetMethod('GetWindowLongPtr', $BF).Invoke($null, @($hwnd, -20)).ToInt64()
  $r0 = Win-Rect $hwnd
  Save-Png $pic (Join-Path $OutDir 'ghost-icon.png')
  Check ("a copy is carried: picture {0}x{1} px with {2} drawn pixels, held at {3},{4}" -f $pic.PixelWidth, $pic.PixelHeight, (Opaque-Pixels $pic), (F $ghost '_grabX'), (F $ghost '_grabY')) `
    ((Opaque-Pixels $pic) -gt 50 -and [Math]::Abs((F $ghost '_grabX') - $pic.PixelWidth / 2) -le 2 -and [Math]::Abs((F $ghost '_grabY') - $pic.PixelHeight / 2) -le 2)
  Check ("the copy's window lets the mouse through, takes no focus, is no taskbar window: style 0x{0:X}" -f $ex) (($ex -band 0x20) -and ($ex -band 0x08000000) -and ($ex -band 0x80) -and ($ex -band 0x80000))
  Check "until the pointer moves it waits outside the screen: at $($r0.Left),$($r0.Top)" ($r0.Left -lt -20000)
  [void]$ghost.GetType().GetMethod('MoveTo', $BF).Invoke($ghost, @(-20000, -21000)); $r1 = Win-Rect $hwnd
  Check "it goes where it is told, held by its grab point: $($r1.Left),$($r1.Top)" ($r1.Left -eq -20000 - (F $ghost '_grabX') -and $r1.Top -eq -21000 - (F $ghost '_grabY'))
} else { Check "a copy is carried" $false }
Call $dragTo $fly @((Pt ($tw * 2.6) ($th * 1.5))) | Out-Null
Check "pointer at the end of row 2: would land in front of number $(F $fly '_dropAt'), bar at $(Bar); nothing moved: $(Order)" ((F $fly '_dropAt') -eq 6 -and (Bar) -eq (At 3 1) -and (Order) -eq '0123456')
Call $dragTo $fly @((Pt -9 -9)) | Out-Null
Check "pointer past the top left corner: in front of number $(F $fly '_dropAt'), bar at $(Bar)" ((F $fly '_dropAt') -eq 0 -and (Bar) -eq (At 0 0))
Call $dragTo $fly @((Pt 5000 5000)) | Out-Null
Check "pointer far past the bottom right: after the last icon ($(F $fly '_dropAt')), bar at $(Bar)" ((F $fly '_dropAt') -eq 7 -and (Bar) -eq (At 1 2))
Call $dragTo $fly @((Pt ($tw * 1.6) ($th * 0.5))) | Out-Null
Check "pointer between the 2nd and 3rd icon of row 1: in front of number $(F $fly '_dropAt'), bar at $(Bar)" ((F $fly '_dropAt') -eq 2 -and (Bar) -eq (At 2 0))
$card.UpdateLayout()
Render $card $card.DesiredSize.Width $card.DesiredSize.Height 3 (Join-Path $OutDir 'popup-dragging.png') $taskbar
Check "nothing has moved or been saved while the button is down: shown $(Order), folder $(FolderOrder)" ((Order) -eq '0123456' -and (FolderOrder) -eq '0123456' -and $script:reordered -eq 0)
Call $end $fly @($true) | Out-Null
Check "letting go puts it there: shown $(Order), folder $(FolderOrder); mark gone: $(-not $dragged.Dragging); bar $(Bar); copy gone: $($null -eq (F $fly '_ghost'))" `
  ((Order) -eq '1023456' -and (FolderOrder) -eq '1023456' -and -not $dragged.Dragging -and (Bar) -eq 'hidden' -and $null -eq (F $fly '_ghost'))
if ($listening) { Check "the app is told once that the order changed: $($script:reordered)" ($script:reordered -eq 1) }

[void](Press 6); Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt 1 1)) | Out-Null
Call $end $fly @($false) | Out-Null
Check "a drag that is broken off (pop-up closes, mouse taken away) moves nothing: $(FolderOrder), bar $(Bar)" ((FolderOrder) -eq '1023456' -and (Bar) -eq 'hidden' -and $script:reordered -eq 1)
[void](Press 3); Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt ($tw * 0.2) ($th * 1.5))) | Out-Null; $d1 = F $fly '_dropAt'; Call $end $fly @($true) | Out-Null
[void](Press 3); Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt ($tw * 0.9) ($th * 1.5))) | Out-Null; $d2 = F $fly '_dropAt'; Call $end $fly @($true) | Out-Null
Check "dropped right in front of itself ($d1) or right after itself ($d2): stays, nothing sent: $(FolderOrder)" ($d1 -eq 3 -and $d2 -eq 4 -and (FolderOrder) -eq '1023456' -and $script:reordered -eq 1)
[void](Press 0); Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt 5000 5000)) | Out-Null; Call $end $fly @($true) | Out-Null
Check "first icon dropped after the last one: $(FolderOrder)" ((FolderOrder) -eq '0234561' -and $script:reordered -eq 2)
[void](Press 6); Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt 1 1)) | Out-Null
$fo.Items.RemoveAt(3)      # the folder is edited in the settings window while the icon is in the air
Call $end $fly @($true) | Out-Null
Check "if the folder was changed meanwhile, the drop is ignored: folder holds $(FolderOrder), shown $(Order)" ((FolderOrder) -eq '023561' -and (Order) -eq '0234561')
$fly.Close()

# icons of apps that are not running: faded (as before), or left out, per icon or for all
$me = (Get-Process -Id $PID).Path     # a program that is certainly running: this script's own
function Closed-Folder($cfg, [string[]]$kinds) {   # 'run' = a running program, 'off' = one that is not, 'off-hide' = not running and set to hide
  $fo = (Call (M $cfgT 'AddFolder') $cfg @('Closed test')); $i = 0
  foreach ($k in $kinds) {
    $it = [Activator]::CreateInstance($itemT); $it.RegKey = $usable[$i % $usable.Count].Key; $it.Title = "$k$i"
    $it.ExePath = $(if ($k -eq 'run') { $me } else { "C:\TrayFoldersTest\closed$i.exe" }); $it.HideWhenClosed = ($k -eq 'off-hide')
    $fo.Items.Add($it); $i++
  }
  $fo
}
$upSet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase); [void]$upSet.Add($me)   # what counts as open in these checks
function Shown($fly) { (@(F $fly '_tiles') | ForEach-Object { $_.Item.Title }) -join ' ' }
$sw = [Diagnostics.Stopwatch]::StartNew(); $runningNow = (Call (M (T 'ProcessSnapshot') 'RunningPaths') $null @()); $sw.Stop()
Check "the list of running programs takes $($sw.ElapsedMilliseconds) ms ($($runningNow.Count) programs; this script's own is in it: $($runningNow.Contains($me)))" ($runningNow.Contains($me) -and $sw.ElapsedMilliseconds -lt 400)
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false
$fo = Closed-Folder $cfg @('off', 'run', 'off-hide', 'run', 'off')
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$fly = [Activator]::CreateInstance($flyT); Call $fill $fly @($fo, $entries, $upSet) | Out-Null
Check "one icon set to hide while its app is closed: the pop-up shows [$(Shown $fly)]" ((Shown $fly) -eq 'off0 run1 run3 off4')
$cfg.HideClosedApps = $true; Call $fill $fly @($fo, $entries, $upSet) | Out-Null
Check "'hide icons of apps that are not running' for all: [$(Shown $fly)]" ((Shown $fly) -eq 'run1 run3')
$cfg.HideClosedApps = $false; $fo.Items[2].HideWhenClosed = $false; Call $fill $fly @($fo, $entries, $upSet) | Out-Null
Check "neither: all five, as before: [$(Shown $fly)]" ((Shown $fly) -eq 'off0 run1 off-hide2 run3 off4')
$none = Closed-Folder $cfg @('off-hide', 'off-hide'); Call $fill $fly @($none, $entries, $upSet) | Out-Null
$emptyText = $fly.FindName('EmptyText')
Check "a folder whose apps are all closed and hidden says so: '$($emptyText.Text)' ($($emptyText.Visibility))" ($emptyText.Visibility -eq 'Visible' -and $emptyText.Text -like 'None of*')
$empty = (Call (M $cfgT 'AddFolder') $cfg @('Nothing in it')); Call $fill $fly @($empty, $entries, $upSet) | Out-Null
Check "an empty folder still says it is empty: '$($emptyText.Text)'" ($emptyText.Text -like 'Empty folder*')
# reordering while some icons are left out: those keep their places in the folder
$fo = Closed-Folder $cfg @('off-hide', 'run', 'off-hide', 'run', 'run')
Call $fill $fly @($fo, $entries, $upSet) | Out-Null; SetF $fly '<Folder>k__BackingField' $fo
$card = $fly.Content; $card.Measure([System.Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity)); $card.Arrange([System.Windows.Rect]::new($card.DesiredSize)); $card.UpdateLayout()
$tilesBox = $fly.FindName('Tiles'); $bar = $fly.FindName('DropBar'); $tw = F $fly '_tileW'; $th = F $fly '_tileH'
SetF $fly '_pressTile' (F $fly '_tiles')[0]; Call $begin $fly @() | Out-Null; Call $dragTo $fly @((Pt 5000 5)) | Out-Null; Call $end $fly @($true) | Out-Null
Check "with two icons left out, the first shown one dragged to the end: shown [$(Shown $fly)], folder [$(($fo.Items | ForEach-Object Title) -join ' ')]" `
  ((Shown $fly) -eq 'run3 run4 run1' -and (($fo.Items | ForEach-Object Title) -join ' ') -eq 'off-hide0 run3 off-hide2 run4 run1')
$fly.Close()

# the same with a real window (outside the screen): does showing the carried copy disturb the drag?
Add-Type -Namespace T -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern IntPtr GetCapture();'
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.Columns = 3
$fo = New-Folder $cfg 'Drag test' '' 0 7 -FakePaths
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$fly = [Activator]::CreateInstance($flyT)
Call $fill $fly @($fo, $entries, $null) | Out-Null
SetF $fly '<Folder>k__BackingField' $fo
$fly.Left = -30000; $fly.Top = -30000
[System.Windows.Window].GetMethod('Show').Invoke($fly, @()) | Out-Null; Pump 500
$card = $fly.Content; $tilesBox = $fly.FindName('Tiles'); $bar = $fly.FindName('DropBar')
$tw = F $fly '_tileW'; $th = F $fly '_tileH'
$front = [T.U]::GetForegroundWindow()
$flyHwnd = [System.Windows.Interop.WindowInteropHelper]::new($fly).Handle
function Ghosts { @($app.Windows | Where-Object { $_.GetType().Name -eq 'DragGhost' }).Count }
# 1. the pop-up takes the mouse as a drag does, then the copy appears, moves and goes away
$took = $tilesBox.CaptureMouse()
$button = @(Find-All $tilesBox ([System.Windows.Controls.Button]))[1]
$gh = (T 'DragGhost').GetMethod('Carry', $BF).Invoke($null, @($button, (Pt 5 5), 1.0, $null)); Pump 400
$held1 = $tilesBox.IsMouseCaptured -and [T.U]::GetCapture() -eq $flyHwnd
[void]$gh.GetType().GetMethod('MoveTo', $BF).Invoke($gh, @(-25000, -25000)); Pump 200
$held2 = $tilesBox.IsMouseCaptured -and [T.U]::GetCapture() -eq $flyHwnd
$shown = $gh.IsVisible; $r = Win-Rect (F $gh '_hwnd')
$gh.Close(); Pump 200
$held3 = $tilesBox.IsMouseCaptured -and [T.U]::GetCapture() -eq $flyHwnd
Check "shown for real: the pop-up took the mouse ($took) and keeps it when the copy appears ($held1), moves ($held2, now at $($r.Left),$($r.Top)) and goes away ($held3)" ($took -and $held1 -and $held2 -and $held3 -and $shown)
Check "the copy never came to the front: the window in front is still the same one; copies left: $(Ghosts)" ([T.U]::GetForegroundWindow() -eq $front -and (Ghosts) -eq 0)
$tilesBox.ReleaseMouseCapture(); Pump 100
# 2. a drag started while the real mouse button is up (as it is for this script): WPF reports that at once, from
#    inside the start itself. The drag must end there, cleanly, without a copy left behind.
$dragged = Press 1; Call $begin $fly @() | Out-Null; Pump 300
Check "a drag started with the button up ends at once and leaves nothing: dragging=$(F $fly '_dragging') marked=$($dragged.Dragging) bar=$(Bar) mouse held=$($tilesBox.IsMouseCaptured) copies=$(Ghosts) order=$(FolderOrder)" `
  (-not (F $fly '_dragging') -and -not $dragged.Dragging -and (Bar) -eq 'hidden' -and -not $tilesBox.IsMouseCaptured -and (Ghosts) -eq 0 -and (FolderOrder) -eq '0123456')
Call $end $fly @($false) | Out-Null
$fly.Close()

# the yellow banner: which folder icons count as still inside the ^ area, and what it says (no window needed)
$behindM = M $mgrT 'FoldersBehindArrow'; $bannerM = M $mgrT 'BannerMessage'
$bcfg = [Activator]::CreateInstance($cfgT)
foreach ($n in 'Shown', 'Behind', 'Hidden', 'Single') { [void](Call (M $cfgT 'AddFolder') $bcfg @($n)) }; $bcfg.Folders[2].Hidden = $true
$bcfg.Folders[3].ShowSingleIcon = $true; $bcfg.Folders[3].Items.Add([Activator]::CreateInstance($itemT))
$visible = [System.Collections.Generic.HashSet[string]]::new([string[]]@('Shown'))
$n1 = Call $behindM $null @($bcfg.Folders, $visible); [void]$visible.Add('Behind'); $n2 = Call $behindM $null @($bcfg.Folders, $visible)
Check "folder icons still inside the ^ area, with Shown in the tray: $n1; with Behind there too: $n2 (the folder the user hid, and the one that shows its single icon itself, have no icon on purpose and are not counted)" ($n1 -eq 1 -and $n2 -eq 0)
$long = [Activator]::CreateInstance($cfgT); [void](Call (M $cfgT 'AddFolder') $long @('x' * 130))
$n3 = Call $behindM $null @($long.Folders, [System.Collections.Generic.HashSet[string]]::new([string[]]@('x' * 120)))
Check "a folder named with 130 letters, seen in the tray by the first 120 (where its icon's tooltip is cut): counted $n3" ($n3 -eq 0)
$m1 = Call $bannerM $null @(1, 0, $false); $m2 = Call $bannerM $null @(0, 2, $true); $m3 = Call $bannerM $null @(2, 1, $false)
Check "the banner, ^ arrow showing: '$m1'" ($m1 -like '1 folder icon is still inside the ^ hidden-icons area. *' -and $m1.IndexOf('drag') -ge 0 -and $m1.IndexOf('drag') -lt $m1.IndexOf('restarting Explorer'))
Check "the banner, ^ arrow off: '$m2'; both kinds at once: '$m3'" `
  ($m2 -like '2 grouped icons are still showing in the tray. *' -and $m2 -like '*cannot be dragged*' -and $m2 -notlike '*You can drag*' -and
   $m3 -like '2 folder icons are still inside the ^ hidden-icons area and 1 grouped icon is still showing in the tray. *')

# where the pop-up opens (no window needed): a window of 200 x 150 with its shadow margin of 14, 6 away from the
# icon, on a 1920 x 1080 monitor. With the taskbar hiding itself the work area is the whole monitor.
$placeCard = M $flyT 'PlaceCard'
function IRect($x, $y, $w, $h) { [System.Windows.Int32Rect]::new($x, $y, $w, $h) }
$monitor = IRect 0 0 1920 1080
function Card-At($icon, $work, $mon = $monitor, $hasIcon = $true) { $p = Call $placeCard $null @($icon, $work, $mon, 200, 150, 14, 6, $hasIcon); "$($p.Item1),$($p.Item2)" }
$placed = [ordered]@{
  'taskbar at the bottom' = @((Card-At (IRect 1700 1040 24 24) (IRect 0 0 1920 1032)), '1612,890')
  'taskbar at the bottom, hiding itself (opens above the icon, not beside it)' = @((Card-At (IRect 1700 1040 24 24) $monitor), '1612,898')
  'taskbar at the top' = @((Card-At (IRect 1700 12 24 24) (IRect 0 48 1920 1032)), '1612,40')
  'taskbar at the top, hiding itself' = @((Card-At (IRect 1700 12 24 24) $monitor), '1612,28')
  'no icon known, at the pointer' = @((Card-At (IRect 1704 1044 16 16) $monitor $monitor $false), '1612,902')
  'a second monitor on the left, taskbar hiding itself' = @((Card-At (IRect -220 1040 24 24) (IRect -1920 0 1920 1080) (IRect -1920 0 1920 1080)), '-308,898')
  'an icon near the right end (kept on the monitor)' = @((Card-At (IRect 1890 1040 24 24) (IRect 0 0 1920 1032)), '1730,890')
  'taskbar on the right' = @((Card-At (IRect 1884 500 24 24) (IRect 0 0 1872 1080)), '1680,437')
}
foreach ($k in $placed.Keys) { Check "the pop-up's place, $($k): $($placed[$k][0])" ($placed[$k][0] -eq $placed[$k][1]) }

# ---------- F. the window: both pages in several themes ----------
"== F. window"
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false
$fA = New-Folder $cfg 'Desktop tools' '' 0 4
$fB = New-Folder $cfg 'Games' 'builtin:games' 4 3
$fC = New-Folder $cfg 'Network' '' 7 2
$fD = New-Folder $cfg 'Empty' 'builtin:star' 0 0
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Height = 1280
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$win.Show(); Pump 2500
$select = M $mgrT 'Select'; $look = M $mgrT 'LookChanged'
$foldersPage = $win.FindName('FoldersPage'); $settingsPage = $win.FindName('SettingsPage')
Check "the window opens on the Folders page" ($foldersPage.Visibility -eq 'Visible' -and $settingsPage.Visibility -eq 'Collapsed')
foreach ($theme in 'light', 'dark', 'midnight', 'sand') {
  $cfg.Theme = $theme; Call $apply $null @($cfg) | Out-Null; Call $look $win @() | Out-Null
  Call $select $win @($fB, $false) | Out-Null; Pump 1800
  Render $win $win.ActualWidth 700 1.25 (Join-Path $OutDir "window-folders-$theme.png")
  Call $select $win @($null, $true) | Out-Null; Pump 600
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir "window-settings-$theme.png")
}
Check "'App settings' shows the Settings page" ($settingsPage.Visibility -eq 'Visible' -and $foldersPage.Visibility -eq 'Collapsed')
$view = $win.FindName('IconList').ItemsSource
$parts = @($view.Groups); $rows = @($view)
$rowsNow = @($rows | Where-Object Group -eq 'In the tray now'); $rowsNot = @($rows | Where-Object Group -eq 'Not in the tray now')
Check "the list of tray icons is in parts: $(($parts | ForEach-Object { "$($_.Name) ($($_.ItemCount))" }) -join ', '); no row says otherwise than its part" `
  ($parts.Count -eq 2 -and $parts[0].Name -eq 'In the tray now' -and $rowsNow.Count -gt 0 -and $rowsNot.Count -gt 0 -and
   @($rowsNow | Where-Object { $_.Sub -like '*no icon found' -or $_.Sub -like '*not running' }).Count -eq 0 -and
   @($rowsNot | Where-Object { $_.Sub -notlike '*no icon found' -and $_.Sub -notlike '*not running' }).Count -eq 0)
"      in the tray now: $(($rowsNow | ForEach-Object { $_.Entry.ExeName } | Sort-Object -Unique) -join ', ')"
"      not in the tray now: $(($rowsNot | ForEach-Object { $_.Entry.ExeName + $(if ($_.Sub -like '*not running') { ' (stopped)' }) } | Sort-Object -Unique) -join ', ')"
# what Explorer says about three real apps: one with its icon in the tray, one running without it, one not running
$present = M (T 'IconLocator') 'Present'
function Item-Of($row) { $it = [Activator]::CreateInstance($itemT); $it.RegKey = $row.Entry.Key; $it.ExePath = $row.Entry.ExePath; $it.Title = $row.Entry.Title; $it }
$open = Item-Of $rowsNow[0]; $background = Item-Of (@($rowsNot | Where-Object { $_.Sub -like '*no icon found' })[0]); $stopped = Item-Of (@($rowsNot | Where-Object { $_.Sub -like '*not running' })[0])
$three = [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($itemT)); $three.Add($open); $three.Add($background); $three.Add($stopped)
$there = Call $present $null @($three, $entries)
Check "open or closed, as Explorer has it: with its icon ($([IO.Path]::GetFileName($open.ExePath))) $($there.Contains($open)); running without one ($([IO.Path]::GetFileName($background.ExePath))) $($there.Contains($background)); not running ($([IO.Path]::GetFileName($stopped.ExePath))) $($there.Contains($stopped))" `
  ($there.Contains($open) -and -not $there.Contains($background) -and -not $there.Contains($stopped))
$real = (Call (M $cfgT 'AddFolder') $cfg @('Real three')); $real.Items.AddRange($three); $background.HideWhenClosed = $true
$fly2 = [Activator]::CreateInstance($flyT); Call $fill $fly2 @($real, $entries, $null) | Out-Null
$shown1 = (@(F $fly2 '_tiles') | ForEach-Object { [IO.Path]::GetFileName($_.Item.ExePath) }) -join ' '
$cfg.HideClosedApps = $true; Call $fill $fly2 @($real, $entries, $null) | Out-Null
$shown2 = (@(F $fly2 '_tiles') | ForEach-Object { [IO.Path]::GetFileName($_.Item.ExePath) }) -join ' '
$cfg.HideClosedApps = $false; $background.HideWhenClosed = $false; $fly2.Close(); [void]$cfg.Folders.Remove($real)
Check "a real folder of the three: the one running without an icon set to hide -> [$shown1]; hide all closed -> [$shown2]" `
  ($shown1 -eq "$([IO.Path]::GetFileName($open.ExePath)) $([IO.Path]::GetFileName($stopped.ExePath))" -and $shown2 -eq [IO.Path]::GetFileName($open.ExePath))
$inner = $win.FindName('SettingsScroll').Content
Check ("settings page: content {0} wide, {1} high; shown in a window {2} wide" -f [int]$inner.ActualWidth, [int]$inner.ActualHeight, [int]$win.ActualWidth) ($inner.ActualHeight -gt 600)
Check "theme choices: $(@($win.FindName('ThemeChoices').ItemsSource).Count); highlight colours: $(@($win.FindName('AccentChoices').ItemsSource).Count)" (@($win.FindName('ThemeChoices').ItemsSource).Count -eq 11 -and @($win.FindName('AccentChoices').ItemsSource).Count -eq 10)
"      categories line: $($win.FindName('CategoryInfo').Text)"
"      version line: $($win.FindName('VersionText').Text)"
Call $select $win @($fC, $false) | Out-Null; Pump 1500
Check "'Folder settings' goes back to the Folders page and marks the folder: $(($win.FindName('FolderList').ItemsSource | Where-Object Marked | ForEach-Object Name) -join ',')" `
  ($foldersPage.Visibility -eq 'Visible' -and (($win.FindName('FolderList').ItemsSource | Where-Object Marked | ForEach-Object Name) -join ',') -eq 'Network')
$win.Close()

# ---------- G. the window: reordering and the settings controls (folders with made-up program paths) ----------
"== G. reordering and controls"
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false
$A = New-Folder $cfg 'A' '' 0 3 -FakePaths; $B = New-Folder $cfg 'B' '' 3 2 -FakePaths; $C = New-Folder $cfg 'C' '' 0 0 -FakePaths
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$a1, $a2, $a3 = $A.Items[0], $A.Items[1], $A.Items[2]; $b1, $b2 = $B.Items[0], $B.Items[1]
$names = @{}; $names[$a1] = 'a1'; $names[$a2] = 'a2'; $names[$a3] = 'a3'; $names[$b1] = 'b1'; $names[$b2] = 'b2'
function State { ($cfg.Folders | ForEach-Object { "$($_.Name)[" + ((@($_.Items) | ForEach-Object { $names[$_] }) -join ' ') + ']' }) -join ' ' }
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Height = 1280
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$picker = $win.FindName('ColorPopup'); $pickerBody = $picker.Child; $picker.Child = $null
$win.Show(); Pump 2000
$chipT = T 'Chip'
function Chip($folder, $item) { $c = [Activator]::CreateInstance($chipT); $chipT.GetProperty('Folder').SetValue($c, $folder); $chipT.GetProperty('Item').SetValue($c, $item); $c }
$moveItem = M $mgrT 'MoveItem'; $moveFolder = M $mgrT 'MoveFolder'
Check "start: $(State)" ((State) -eq 'A[a1 a2 a3] B[b1 b2] C[]')
Call $moveItem $win @((Chip $A $a1), $A, $a3, $true) | Out-Null
Check "a1 dropped on the right half of a3: $(State)" ((State) -eq 'A[a2 a3 a1] B[b1 b2] C[]')
Call $moveItem $win @((Chip $A $a1), $A, $a2, $false) | Out-Null
Check "a1 dropped on the left half of a2: $(State)" ((State) -eq 'A[a1 a2 a3] B[b1 b2] C[]')
Call $moveItem $win @((Chip $A $a2), $B, $b1, $false) | Out-Null
Check "a2 dropped on the left half of b1 (another folder): $(State)" ((State) -eq 'A[a1 a3] B[a2 b1 b2] C[]')
Call $moveItem $win @((Chip $B $b2), $C, $null, $true) | Out-Null
Check "b2 dropped on the empty folder's card: $(State)" ((State) -eq 'A[a1 a3] B[a2 b1] C[b2]')
Call $moveItem $win @((Chip $A $a1), $A, $null, $true) | Out-Null
Check "a1 dropped on its own folder's card (goes to the end): $(State)" ((State) -eq 'A[a3 a1] B[a2 b1] C[b2]')
Call $moveItem $win @((Chip $A $a3), $A, $a1, $false) | Out-Null
Check "a3 dropped where it already is: $(State)" ((State) -eq 'A[a3 a1] B[a2 b1] C[b2]')
Call $moveItem $win @((Chip $B $a3), $C, $null, $true) | Out-Null
Check "a stale drag (the icon is no longer in that folder) does nothing: $(State)" ((State) -eq 'A[a3 a1] B[a2 b1] C[b2]')
Call $moveFolder $win @($C, $A, $false) | Out-Null
Check "folder C dropped on the top half of A: $(State)" ((State) -eq 'C[b2] A[a3 a1] B[a2 b1]')
Call $moveFolder $win @($C, $B, $true) | Out-Null
Check "folder C dropped on the bottom half of B: $(State)" ((State) -eq 'A[a3 a1] B[a2 b1] C[b2]')
Call $moveFolder $win @($A, $B, $false) | Out-Null
Check "folder A dropped on the top half of B (where it already is): $(State)" ((State) -eq 'A[a3 a1] B[a2 b1] C[b2]')
Call $moveFolder $win @($B, $A, $false) | Out-Null
Check "folder B dropped on the top half of A: $(State)" ((State) -eq 'B[a2 b1] A[a3 a1] C[b2]')
Pump 1200
Check "the cards follow: $(($win.FindName('FolderList').ItemsSource | ForEach-Object Name) -join ' ')" ((($win.FindName('FolderList').ItemsSource | ForEach-Object Name) -join ' ') -eq 'B A C')
$saved = Get-Content $settings -Raw | ConvertFrom-Json
Check "the saved file has the same order: $(($saved.Folders | ForEach-Object Name) -join ' ')" ((($saved.Folders | ForEach-Object Name) -join ' ') -eq 'B A C')

# the drop marks: an element tagged "before"/"after" shows the line
$folderList = $win.FindName('FolderList')
$container = $folderList.ItemContainerGenerator.ContainerFromIndex(1)
$grid = [System.Windows.Media.VisualTreeHelper]::GetChild($container, 0)
$lines = @($grid.Children | Where-Object { $_ -is [System.Windows.Controls.Border] -and $_.Height -eq 3 })
$grid.Tag = 'before'; $win.UpdateLayout(); $v1 = "$($lines[0].Visibility)/$($lines[1].Visibility)"
$grid.Tag = 'after'; $win.UpdateLayout(); $v2 = "$($lines[0].Visibility)/$($lines[1].Visibility)"
$grid.Tag = $null; $win.UpdateLayout(); $v3 = "$($lines[0].Visibility)/$($lines[1].Visibility)"
Check "drop line of a folder card (top/bottom): before=$v1 after=$v2 none=$v3" ($v1 -eq 'Visible/Collapsed' -and $v2 -eq 'Collapsed/Visible' -and $v3 -eq 'Collapsed/Collapsed')

# an icon's chip: the bar in the gap beside it, and what is carried along
$chipT2 = T 'Chip'
$chipGrids = @(Find-All $folderList ([System.Windows.Controls.Grid])) | Where-Object { $_.AllowDrop -and $chipT2.IsInstanceOfType($_.DataContext) }
$g = $chipGrids[0]; $bars = @($g.Children | Where-Object { $_ -is [System.Windows.Controls.Border] -and $_.Width -eq 3 })
$g.Tag = 'before'; $win.UpdateLayout(); $v1 = "$($bars[0].Visibility)/$($bars[1].Visibility)"
$g.Tag = 'after'; $win.UpdateLayout(); $v2 = "$($bars[0].Visibility)/$($bars[1].Visibility)"
$g.Tag = $null; $win.UpdateLayout(); $v3 = "$($bars[0].Visibility)/$($bars[1].Visibility)"
Check "$($chipGrids.Count) icon chips; bar beside a chip (left/right): before=$v1 after=$v2 none=$v3" ($chipGrids.Count -eq 5 -and $v1 -eq 'Visible/Collapsed' -and $v2 -eq 'Collapsed/Visible' -and $v3 -eq 'Collapsed/Collapsed')
$chipBorder = $g.Children[0]
$carry = (T 'DragGhost').GetMethod('Carry', $BF)
$gh = $carry.Invoke($null, @($chipBorder, (Pt 10 10), 0.95, $null))
$pic = $gh.Content.Source; Save-Png $pic (Join-Path $OutDir 'ghost-chip.png'); $r = Win-Rect (F $gh '_hwnd')
Check ("what is carried for an icon: its chip, {0}x{1} px ({2} drawn), chip itself {3:0}x{4:0}; waiting off-screen at {5}" -f $pic.PixelWidth, $pic.PixelHeight, (Opaque-Pixels $pic), $chipBorder.ActualWidth, $chipBorder.ActualHeight, $r.Left) `
  ((Opaque-Pixels $pic) -gt 500 -and $r.Left -lt -20000)
$gh.Close()
$cardB = @($folderList.ItemsSource)[0]
$gh = (M $mgrT 'CarryFolder').Invoke($win, @($cardB))
$pic = $gh.Content.Source; Save-Png $pic (Join-Path $OutDir 'ghost-folder.png')
Check ("what is carried for a folder: a label with its icon and name, {0}x{1} px ({2} drawn)" -f $pic.PixelWidth, $pic.PixelHeight, (Opaque-Pixels $pic)) ((Opaque-Pixels $pic) -gt 1500 -and $pic.PixelHeight -lt 120)
$gh.Close()
# how it looks mid-drag: the first chip faded where it is, the bar after the second one; the first folder faded, a line under the second
$chipBorder.SetCurrentValue([System.Windows.UIElement]::OpacityProperty, 0.35); $chipGrids[1].Tag = 'after'
$win.UpdateLayout(); Pump 200
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-dragging-icon.png')
$chipGrids[1].Tag = $null; $chipBorder.SetCurrentValue([System.Windows.UIElement]::OpacityProperty, 1.0)
$grid0 = [System.Windows.Media.VisualTreeHelper]::GetChild($folderList.ItemContainerGenerator.ContainerFromIndex(0), 0)
$grid0.Children[0].SetCurrentValue([System.Windows.UIElement]::OpacityProperty, 0.35); $grid.Tag = 'after'
$win.UpdateLayout(); Pump 200
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-dragging-folder.png')
$grid0.Children[0].ClearValue([System.Windows.UIElement]::OpacityProperty); $grid.Tag = $null; $win.UpdateLayout()

# the "add" button on a folder says what it will add; the eye on a folder hides it from the tray
$iconList = $win.FindName('IconList'); $addBefore = "$($win.Resources['AddSelText'])/$($win.Resources['AddSelOn'])"
$iconList.SelectedItems.Add(@($iconList.Items)[0]); $iconList.SelectedItems.Add(@($iconList.Items)[1]); Pump 100
$addTwo = "$($win.Resources['AddSelText'])/$($win.Resources['AddSelOn'])"
$addButton = @(Find-All $folderList ([System.Windows.Controls.Button])) | Where-Object { "$($_.Content)" -like 'Add the 2*' } | Select-Object -First 1
$iconList.SelectedItems.Clear(); Pump 100
Check "the add button: nothing selected '$addBefore', two selected '$addTwo' (on a card: '$($addButton.Content)', enabled $($addButton.IsEnabled)), cleared '$($win.Resources['AddSelText'])/$($win.Resources['AddSelOn'])'" `
  ($addBefore -eq 'Add selected icons/False' -and $addTwo -eq 'Add the 2 selected icons/True' -and $addButton -and "$($win.Resources['AddSelOn'])" -eq 'False')
$cardA = @($folderList.ItemsSource) | Where-Object Name -eq 'A'
$hideA = (M $mgrT 'FolderHide_Click')
$eyeA = @(Find-All $folderList ([System.Windows.Controls.Button])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $cardA) -and $_.ToolTip -like 'Shown in the tray*' } | Select-Object -First 1
Raise0 $eyeA; Pump 1500
$cardA2 = @($folderList.ItemsSource) | Where-Object Name -eq 'A'
$savedHidden = (@((Get-Content $settings -Raw | ConvertFrom-Json).Folders | Where-Object Hidden) | ForEach-Object Name) -join ','
$shownInTray = ($cfg.Folders | Where-Object { -not $_.Hidden } | ForEach-Object Name) -join ' '
Check "the eye on folder A: hidden=$($A.Hidden); its card says '$($cardA2.HiddenNote)' ($($cardA2.HiddenVisibility)); saved as hidden: $savedHidden; folders that get a tray icon: $shownInTray" `
  ($A.Hidden -and $cardA2.HiddenVisibility -eq 'Visible' -and $cardA2.HiddenNote -like 'Hidden: no icon*' -and $savedHidden -eq 'A' -and $shownInTray -eq 'B C')
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-folder-hidden.png')
$eyeA = @(Find-All $folderList ([System.Windows.Controls.Button])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $cardA2) -and $_.ToolTip -like 'Hidden:*' } | Select-Object -First 1
Raise0 $eyeA; Pump 1200
Check "the eye again: hidden=$($A.Hidden)" (-not $A.Hidden)
# the box on a folder with a single icon (C holds only b2): that icon itself in the tray, or the folder. It is
# toggled here as a screen reader or voice control does (UI Automation), which raises no Click
function Single-Box { @(Find-All $folderList ([System.Windows.Controls.CheckBox])) | Where-Object { $_.Visibility -eq 'Visible' } }
function Toggle-Box($b) { $peer = [System.Windows.Automation.Peers.UIElementAutomationPeer]::CreatePeerForElement($b)
  [void]$peer.GetType().GetInterface('System.Windows.Automation.Provider.IToggleProvider').GetMethod('Toggle').Invoke($peer, @()) }
function Boxes-On { (@(Single-Box) | ForEach-Object { $_.DataContext.Name }) -join ' ' }
$boxes = @(Single-Box); $boxOn = Boxes-On
Toggle-Box $boxes[0]; Pump 1500
$cardC = @($folderList.ItemsSource) | Where-Object Name -eq 'C'; $boxC = @(Single-Box)[0]
$savedSingle = (@((Get-Content $settings -Raw | ConvertFrom-Json).Folders | Where-Object ShowSingleIcon) | ForEach-Object Name) -join ','
$inTray1 = ($cfg.FoldersInTray | ForEach-Object Name) -join ' '; $said1 = $win.FindName('StatusLine').Text
$boxName = [System.Windows.Automation.AutomationProperties]::GetName($boxC)
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-folder-single.png')
Check "the box '$($boxes[0].Content)' is on the one-icon folder only ($boxOn), named for a screen reader '$boxName'; ticked: C shows its icon itself $($C.ShowsItsIcon), its card's icon faded to $($cardC.IconOpacity), box ticked $($boxC.IsChecked), saved for '$savedSingle'; folder icons in the tray: $inTray1; said '$said1'; the eye's tooltip: '$($cardC.EyeTip -replace "`n", ' / ')'" `
  ($boxOn -eq 'C' -and $boxes[0].Content -eq 'Show the icon itself, not the folder' -and $boxName -like 'Show * itself in the tray, not the folder C' -and $C.ShowsItsIcon -and
   $cardC.IconOpacity -eq 0.4 -and $boxC.IsChecked -eq $true -and $savedSingle -eq 'C' -and $inTray1 -eq 'B A' -and $said1 -eq '' -and $cardC.EyeTip -like 'No icon of its own in the tray: *')
$A.Hidden = $true; $B.Hidden = $true
Toggle-Box (@(Single-Box)[0]); Pump 1200; $off = "$($C.ShowSingleIcon)/$($C.HasTrayIcon)/'$($win.FindName('StatusLine').Text)'"
Toggle-Box (@(Single-Box)[0]); Pump 1200; $said2 = $win.FindName('StatusLine').Text
# a folder icon back by another change: the note is taken back; an error said just before a change is not covered over
$changedM = M $mgrT 'Changed'; $sayM = M $mgrT 'Say'
$A.Hidden = $false; Call $changedM $win @() | Out-Null; Pump 1200; $taken = $win.FindName('StatusLine').Text
$A.Hidden = $true; Call $sayM $win @('Something else went wrong.') | Out-Null; Call $changedM $win @() | Out-Null; Pump 1200; $kept = $win.FindName('StatusLine').Text
$A.Hidden = $false; $B.Hidden = $false
Toggle-Box (@(Single-Box)[0]); Pump 1200; $said3 = $win.FindName('StatusLine').Text
Check "unticked: $off; ticked again while A and B are hidden: '$said2'; A shown again: '$taken'; hidden again right after another message: '$kept'; A and B shown again and C unticked: shows its icon itself $($C.ShowsItsIcon), said '$said3'" `
  ($off -eq "False/True/''" -and $said2 -like 'No folder has an icon of its own in the tray now, so nothing of Tray Folders is in the tray. It keeps running:*' -and
   $taken -eq '' -and $kept -eq 'Something else went wrong.' -and -not $C.ShowSingleIcon -and $said3 -eq '')
# what the window says is above both pages, in sight whatever is scrolled: the line, then the three strips; OK puts the
# line away, and a screen reader reads it out (a live region)
Call $sayM $win @('Something to see.') | Out-Null; Pump 300
$statusBar = $win.FindName('StatusBar'); $pageRow = [System.Windows.Controls.Grid]::GetRow($win.FindName('FoldersPage'))
$rows = (@('StatusBar', 'ProblemStrip', 'Banner', 'NoticeStrip', 'SettingsPage') | ForEach-Object { "$_ $([System.Windows.Controls.Grid]::GetRow($win.FindName($_)))" }) -join ', '
$barTop = $statusBar.TranslatePoint([System.Windows.Point]::new(0, 0), $win).Y; $listTop = $folderList.TranslatePoint([System.Windows.Point]::new(0, 0), $win).Y
$live = [System.Windows.Automation.AutomationProperties]::GetLiveSetting($win.FindName('StatusLine'))
$order = (@($statusBar.Parent.Children) | Where-Object { $_.Name } | ForEach-Object Name) -join ' '   # the order Tab and a screen reader go by
$shown = "$($statusBar.Visibility)"; Render $win $win.ActualWidth 300 1.5 (Join-Path $OutDir 'window-status-line.png')
Raise0 ($win.FindName('StatusOk')); Pump 300
Check "the line about what was just done is above the folders ($barTop px from the top, the list at $listTop px), as are the strips (rows: $rows, the pages in row $pageRow), and so in the order Tab and a screen reader go: $order; shown $shown, read out '$live'; OK puts it away: '$($win.FindName('StatusLine').Text)' $($statusBar.Visibility)" `
  ($barTop -lt $listTop -and $rows -eq 'StatusBar 1, ProblemStrip 2, Banner 3, NoticeStrip 4, SettingsPage 5' -and $pageRow -eq 5 -and $shown -eq 'Visible' -and
   $order -like '*StatusBar ProblemStrip Banner NoticeStrip FoldersPage SettingsPage*' -and
   "$live" -eq 'Polite' -and $win.FindName('StatusLine').Text -eq '' -and "$($statusBar.Visibility)" -eq 'Collapsed')
# the note that no folder icon is left: put away with OK, it stays away while it holds, through other changes too;
# said again once it held no more and holds again
$A.Hidden = $true; $B.Hidden = $true; $C.Hidden = $true; Call $changedM $win @() | Out-Null; Pump 900; $n1 = $win.FindName('StatusLine').Text
Raise0 ($win.FindName('StatusOk')); Pump 300
Call $changedM $win @() | Out-Null; Pump 900; $n2 = $win.FindName('StatusLine').Text
$A.Hidden = $false; Call $changedM $win @() | Out-Null; Pump 900; $A.Hidden = $true; Call $changedM $win @() | Out-Null; Pump 900; $n3 = $win.FindName('StatusLine').Text
$A.Hidden = $false; $B.Hidden = $false; $C.Hidden = $false; Call $changedM $win @() | Out-Null; Pump 900; $n4 = $win.FindName('StatusLine').Text
Check "every folder hidden: '$n1'; put away with OK, then another change: '$n2'; a folder shown and hidden again: '$n3'; all shown: '$n4'" `
  ($n1 -like 'Every folder is hidden now*' -and $n2 -eq '' -and $n3 -like 'Every folder is hidden now*' -and $n4 -eq '')
# C ticked again, then a3 dragged from A into it: two icons, so C is an ordinary folder from then on; dragged back,
# C holds one icon again and stays a folder (the box is there again, unticked)
Toggle-Box (@(Single-Box)[0]); Pump 1200
$cardA = @($folderList.ItemsSource) | Where-Object Name -eq 'A'; $a3 = $cardA.Items[0].Item
Call $moveItem $win @($cardA.Items[0], $C, $null, $true) | Out-Null; Pump 1200
$joined = "$(State) single=$($C.ShowSingleIcon) icon=$($C.HasTrayIcon) boxes on [$(Boxes-On)]"
$cardC = @($folderList.ItemsSource) | Where-Object Name -eq 'C'; $chipBack = @($cardC.Items | Where-Object { [object]::ReferenceEquals($_.Item, $a3) })[0]
Call $moveItem $win @($chipBack, $A, $A.Items[0], $false) | Out-Null; Pump 1200
$back = "$(State) single=$($C.ShowSingleIcon) icon=$($C.HasTrayIcon) boxes on [$(Boxes-On)] ticked $((@(Single-Box))[0].IsChecked)"
Check "a second icon joins C, which showed its icon itself: $joined; taken out again: $back" `
  ($joined -eq 'B[a2 b1] A[a1] C[b2 a3] single=False icon=True boxes on [A]' -and $back -eq 'B[a2 b1] A[a3 a1] C[b2] single=False icon=True boxes on [C] ticked False')

# the Exit button at the top right, on both pages. Pressed, it asks the app to exit (here that is only counted)
$exit = $win.FindName('ExitButton'); $onFolders = $exit -and $exit.IsVisible
$win.FindName('SettingsTab').IsChecked = $true; Pump 100; $onSettings = $exit.IsVisible
$win.FindName('FoldersTab').IsChecked = $true; Pump 100
Raise0 $exit; Pump 200
Check "the Exit button: '$($exit.Content)', in view on the Folders page ($onFolders) and on the Settings page ($onSettings); pressed, the app is asked to exit $($script:exitAsked) time(s), and the window is still open here ($($win.IsVisible))" `
  ($exit.Content -eq 'Exit Tray Folders' -and $onFolders -and $onSettings -and $script:exitAsked -eq 1 -and $win.IsVisible)
function Bounds($el) { $el.TransformToAncestor($win).TransformBounds([System.Windows.Rect]::new(0, 0, $el.ActualWidth, $el.ActualHeight)) }
$win.Width = $win.MinWidth; Pump 300
$rE = Bounds $exit; $rF = Bounds $win.FindName('FoldersTab'); $rS = Bounds $win.FindName('SettingsTab')
Check ("at the window's least width ({0:0}): the tabs end at {1:0}, the Exit button runs from {2:0} to {3:0}" -f $win.ActualWidth, $rS.Right, $rE.Left, $rE.Right) `
  (-not $rE.IntersectsWith($rF) -and -not $rE.IntersectsWith($rS) -and $rE.Left -gt $rS.Right -and $rE.Right -le $win.ActualWidth)
$win.Width = 1080; Pump 300
# closing the window: the app exits only when there is no folder at all, and not while Windows ends the session
$whenClosed = M $appT 'ExitsWhenWindowCloses'; $closed = M $appT 'ManagerClosed'
$noneCfg = [Activator]::CreateInstance($cfgT)
$oneCfg = [Activator]::CreateInstance($cfgT); [void](Call (M $cfgT 'AddFolder') $oneCfg @('Only'))
$hiddenCfg = [Activator]::CreateInstance($cfgT); (Call (M $cfgT 'AddFolder') $hiddenCfg @('Only')).Hidden = $true
$rule = (@($noneCfg, $oneCfg, $hiddenCfg) | ForEach-Object { [bool](Call $whenClosed $null @($_)) }) -join '/'
$asks = foreach ($closeCfg in $noneCfg, $oneCfg, $hiddenCfg) { $before = $script:exitAsked; Set-Config $closeCfg; Call $closed $app @() | Out-Null; $script:exitAsked - $before }
SetF $app '_sessionEnding' $true; $before = $script:exitAsked; Set-Config $noneCfg; Call $closed $app @() | Out-Null
$atSessionEnd = $script:exitAsked - $before; SetF $app '_sessionEnding' $false
Set-Config $cfg
Check "the window closed with no folder, one folder, one hidden folder: exits $rule, asked to exit $($asks -join '/') time(s); with no folder while Windows ends the session: $atSessionEnd" `
  ($rule -eq 'True/False/False' -and ($asks -join '/') -eq '1/0/0' -and $atSessionEnd -eq 0)
# only folders that show their single icon itself: the app has nothing to do in the tray, as with no folder
$singleCfg = [Activator]::CreateInstance($cfgT); $sf = Call (M $cfgT 'AddFolder') $singleCfg @('Solo'); $sf.ShowSingleIcon = $true; $sf.Items.Add([Activator]::CreateInstance($itemT))
$mixCfg = [Activator]::CreateInstance($cfgT); (Call (M $cfgT 'AddFolder') $mixCfg @('Away')).Hidden = $true; $mf = Call (M $cfgT 'AddFolder') $mixCfg @('Solo'); $mf.ShowSingleIcon = $true; $mf.Items.Add([Activator]::CreateInstance($itemT))
$exitSingle = [bool](Call $whenClosed $null @($singleCfg)); $exitMix = [bool](Call $whenClosed $null @($mixCfg))
Set-Config $singleCfg; $note3 = Call (M $mgrT 'NoFolderIconNote') $null @(); Set-Config $mixCfg; $note4 = Call (M $mgrT 'NoFolderIconNote') $null @(); Set-Config $cfg
Check "only a folder that shows its single icon itself: closing the window exits $exitSingle, and the window says '$note3'; with a hidden folder too: exits $exitMix, says '$note4'" `
  ($exitSingle -and -not $exitMix -and $note3 -eq 'No folder has an icon of its own in the tray now: each shows its single icon itself. Tray Folders has nothing to do in the tray, so closing this window closes it too.' -and
   $note4 -like 'No folder has an icon of its own in the tray now, so nothing of Tray Folders is in the tray. It keeps running:*')
# every folder hidden: the app keeps running (closing the window does not end it), and the window says how to stop it
$B.Hidden = $true; $C.Hidden = $true
$cardA = @($folderList.ItemsSource) | Where-Object Name -eq 'A'
$eyeA = @(Find-All $folderList ([System.Windows.Controls.Button])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $cardA) -and $_.ToolTip -like 'Shown in the tray*' } | Select-Object -First 1
Raise0 $eyeA; Pump 1500
$said = $win.FindName('StatusLine').Text; $stays = -not (Call $whenClosed $null @($cfg))
$B.Hidden = $false; $C.Hidden = $false
$cardA = @($folderList.ItemsSource) | Where-Object Name -eq 'A'
$eyeA = @(Find-All $folderList ([System.Windows.Controls.Button])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $cardA) -and $_.ToolTip -like 'Hidden:*' } | Select-Object -First 1
Raise0 $eyeA; Pump 1200
$shownAgain = ($cfg.Folders | Where-Object { -not $_.Hidden } | ForEach-Object Name) -join ' '
Check "every folder hidden: the window says '$said'; closing it would leave the app running: $stays. All shown again: $shownAgain, the line is cleared: '$($win.FindName('StatusLine').Text)'" `
  ($said -like 'Every folder is hidden now, so nothing of Tray Folders is in the tray. It keeps running:*Exit Tray Folders* above to stop it.' -and $stays -and $shownAgain -eq 'B A C' -and
   $win.FindName('StatusLine').Text -eq '' -and $script:exitAsked -eq 2)

# the folder cards are drawn anew only when something on them changed, and not while a folder's name is typed
$reload = M $mgrT 'Reload'
function Card-Names { (@($folderList.ItemsSource) | ForEach-Object Name) -join ' ' }
$list0 = $folderList.ItemsSource
Call $reload $win @() | Out-Null; Pump 1200
$same = [object]::ReferenceEquals($folderList.ItemsSource, $list0)
$C.Name = 'C2'; Call $reload $win @() | Out-Null; Pump 1200
$list1 = $folderList.ItemsSource; $renamed = "$(-not [object]::ReferenceEquals($list1, $list0)), $(Card-Names)"
Check "the window reads everything again with nothing changed: the same cards ($same); a folder renamed elsewhere: drawn anew ($renamed)" ($same -and $renamed -eq 'True, B A C2')
$cardB = @($folderList.ItemsSource) | Where-Object Name -eq 'B'
$boxB = @(Find-All $folderList ([System.Windows.Controls.TextBox])) | Where-Object { [object]::ReferenceEquals($_.DataContext, $cardB) -and $_.Text -eq 'B' } | Select-Object -First 1
$boxB.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.UIElement]::GotFocusEvent)); $boxB.Text = 'Half typ'
$C.Name = 'C3'; Call $reload $win @() | Out-Null; Pump 1200
$held = "$([object]::ReferenceEquals($folderList.ItemsSource, $list1)), box still there $($boxB.IsLoaded) with '$($boxB.Text)'"
$boxB.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.UIElement]::LostFocusEvent)); Pump 1500
$savedNames = ((Get-Content $settings -Raw | ConvertFrom-Json).Folders | ForEach-Object Name) -join ' '
Check "a name half typed while a folder is renamed elsewhere: the same cards ($held); the box left: B is now '$($B.Name)', the cards drawn anew ($(-not [object]::ReferenceEquals($folderList.ItemsSource, $list1))): $(Card-Names); saved: $savedNames" `
  ($held -eq "True, box still there True with 'Half typ'" -and $B.Name -eq 'Half typ' -and -not [object]::ReferenceEquals($folderList.ItemsSource, $list1) -and
   (Card-Names) -eq 'Half typ A C3' -and $savedNames -eq 'Half typ A C3')
$B.Name = 'B'; $C.Name = 'C'; Call (M $mgrT 'Changed') $win @() | Out-Null; Pump 1500

# the eye on a chip: leave this icon out of the folder while its app is not running
function Chip-Grids { @(Find-All $folderList ([System.Windows.Controls.Grid])) | Where-Object { $_.AllowDrop -and $chipT2.IsInstanceOfType($_.DataContext) } }
$first = (Chip-Grids)[0]; $item = $first.DataContext.Item
$eye = @(Find-All $first ([System.Windows.Controls.Button]) | Where-Object { $_.Tag -ne 'rename' })[0]   # the pencil comes first (part S)
$before = "$($first.DataContext.Hides)/$($first.DataContext.EyeEnabled)"
$eye.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)); Pump 1500
$chipNow = ((Chip-Grids) | Where-Object { [object]::ReferenceEquals($_.DataContext.Item, $item) }).DataContext
$savedHides = @((Get-Content $settings -Raw | ConvertFrom-Json).Folders | ForEach-Object { $_.Items } | Where-Object HideWhenClosed).Count
Check "the eye on a chip (was hides/enabled $before): the icon's switch is $($item.HideWhenClosed), the chip shows it ($($chipNow.Hides)), saved for $savedHides icon" `
  ($before -eq 'False/True' -and $item.HideWhenClosed -and $chipNow.Hides -and $savedHides -eq 1)
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-chip-eye.png')

# settings controls
Call $select $win @($null, $true) | Out-Null; Pump 800
$hb = $win.FindName('HideClosedBox'); $wasAll = $hb.IsChecked
$hb.IsChecked = $true; $hb.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)); Pump 1500
$chips = @((Chip-Grids) | ForEach-Object DataContext)
Check "'Hide icons of apps that are not running' (was $wasAll): setting=$($cfg.HideClosedApps); all $($chips.Count) chips show it and their eyes are not to be pressed: $(@($chips | Where-Object { $_.Hides -and -not $_.EyeEnabled }).Count)" `
  ($wasAll -eq $false -and $cfg.HideClosedApps -and $chips.Count -eq 5 -and @($chips | Where-Object { $_.Hides -and -not $_.EyeEnabled }).Count -eq 5)
$hb.IsChecked = $false; $hb.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)); Pump 1200
function Pick($panelName, $tag) { ($win.FindName($panelName).Children | Where-Object { $_.Tag -eq $tag }).IsChecked = $true }
function Picked($panelName) { ($win.FindName($panelName).Children | Where-Object IsChecked | ForEach-Object Tag) -join ',' }
Check "controls show the settings: icon=$(Picked 'IconSizeSeg') columns=$(Picked 'ColumnsSeg') style=$(Picked 'IconStyleSeg') hover=$(Picked 'HoverSeg') names=$($win.FindName('NamesBox').IsChecked) close=$($win.FindName('CloseBox').IsChecked) restore=$($win.FindName('RestoreBox').IsChecked)" `
  ((Picked 'IconSizeSeg') -eq '16' -and (Picked 'ColumnsSeg') -eq '0' -and (Picked 'IconStyleSeg') -eq 'tile' -and (Picked 'HoverSeg') -eq '170' -and -not $win.FindName('NamesBox').IsChecked -and $win.FindName('CloseBox').IsChecked -and $win.FindName('RestoreBox').IsChecked)
Pick 'IconSizeSeg' '24'; Pick 'ColumnsSeg' '5'; Pick 'IconStyleSeg' 'plain'; Pick 'HoverSeg' '400'
Check "picking choices sets them: icon=$($cfg.IconSize) columns=$($cfg.Columns) style=$($cfg.FolderIconStyle) hover=$($cfg.HoverDelayMs)" ($cfg.IconSize -eq 24 -and $cfg.Columns -eq 5 -and $cfg.FolderIconStyle -eq 'plain' -and $cfg.HoverDelayMs -eq 400)
$click = [System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)
foreach ($box in 'NamesBox', 'CloseBox', 'RestoreBox') { $b = $win.FindName($box); $b.IsChecked = -not $b.IsChecked; $b.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)) }
Check "ticking boxes sets them: names=$($cfg.ShowNames) closeAfterClick=$($cfg.CloseAfterClick) restoreOnExit=$($cfg.RestoreOnExit)" ($cfg.ShowNames -and -not $cfg.CloseAfterClick -and -not $cfg.RestoreOnExit)
function Find-Buttons($el) {
  $n = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($el)
  for ($i = 0; $i -lt $n; $i++) { $ch = [System.Windows.Media.VisualTreeHelper]::GetChild($el, $i); if ($ch -is [System.Windows.Controls.Button]) { $ch }; Find-Buttons $ch }
}
$themeButtons = @(Find-Buttons $win.FindName('ThemeChoices'))
($themeButtons | Where-Object { $_.DataContext.Key -eq 'forest' }).RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$current = $themesT.GetProperty('Current', $BF).GetValue($null)
Check "clicking the Forest theme: setting=$($cfg.Theme), in use=$($current.Key), window colour $((Brush 'WinBg').Color), its picture is framed: $((@($win.FindName('ThemeChoices').ItemsSource) | Where-Object { $_.Ring.Color -eq (Brush 'Accent').Color } | ForEach-Object Key) -join ',')" `
  ($cfg.Theme -eq 'forest' -and $current.Key -eq 'forest' -and "$((Brush 'WinBg').Color)" -eq '#FF16201A')
Pump 300   # the choices were drawn anew for the new theme
$accentButtons = @(Find-Buttons $win.FindName('AccentChoices'))
($accentButtons | Where-Object { $_.DataContext.Name -eq 'Orange' }).RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
Check "clicking the Orange highlight: setting=$($cfg.Accent), in use $((Brush 'Accent').Color)" ($cfg.Accent -eq '#E0632B' -and "$((Brush 'Accent').Color)" -eq '#FFE0632B')
Pump 300
# the colour picker (its content is out of the pop-up here, so nothing shows): the last highlight colour opens it
$pickAt = M $mgrT 'PickAt'; $typed = M $mgrT 'UseTypedColor'; $hexBox = $win.FindName('ColorHex'); $title = $win.FindName('ColorTitle')
$accentButtons = @(Find-Buttons $win.FindName('AccentChoices'))
($accentButtons | Where-Object { $_.DataContext.Hex -eq 'pick' }).RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$opened = "$($picker.IsOpen) '$($title.Text)' starts at $($hexBox.Text)"
Call $pickAt $win @([double](210 / 360), [double]0.8, [double]0.0, $false) | Out-Null; $during = "$($hexBox.Text), setting still $($cfg.Accent)"
Call $pickAt $win @($null, $null, $null, $true) | Out-Null; Pump 300
$last = @($win.FindName('AccentChoices').ItemsSource)[-1]
Check "the picker for the highlight colour: open $opened; while dragging $during; let go: setting=$($cfg.Accent), in use $((Brush 'Accent').Color); the last dot shows it ($($last.Fill.Color)) and is ringed ($($last.Ring -ne [System.Windows.Media.Brushes]::Transparent))" `
  ($opened -eq "True 'Highlight colour' starts at #E0632B" -and $during -eq '#3399FF, setting still #E0632B' -and $cfg.Accent -eq '#3399FF' -and "$($last.Fill.Color)" -eq '#FF3399FF' -and $last.Ring -ne [System.Windows.Media.Brushes]::Transparent)
$hexBox.Text = '33aaff'; Call $typed $win @() | Out-Null
Check "typing 33aaff in the picker's box: setting=$($cfg.Accent)" ($cfg.Accent -eq '#33AAFF')
$hexBox.Text = 'not a colour'; Call $typed $win @() | Out-Null
Check "typing nonsense leaves it: setting=$($cfg.Accent), box shows '$($hexBox.Text)'" ($cfg.Accent -eq '#33AAFF' -and $hexBox.Text -eq '#33AAFF')
# what the picker looks like, drawn by itself
$pickerBody.Measure([System.Windows.Size]::new(400, 600)); $pickerBody.Arrange([System.Windows.Rect]::new(0, 0, $pickerBody.DesiredSize.Width, $pickerBody.DesiredSize.Height)); $pickerBody.UpdateLayout()
Call $pickAt $win @($null, $null, $null, $false) | Out-Null; $pickerBody.UpdateLayout()
Render $pickerBody $pickerBody.DesiredSize.Width $pickerBody.DesiredSize.Height 2 (Join-Path $OutDir 'colour-picker.png') (Brush 'WinBg')
$picker.IsOpen = $false; Pump 200
$accentButtons = @(Find-Buttons $win.FindName('AccentChoices'))
($accentButtons | Where-Object { $_.DataContext.Hex -eq '' }).RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
Check "the first dot (A) goes back to the theme's own: setting='$($cfg.Accent)', in use $((Brush 'Accent').Color)" ($cfg.Accent -eq '' -and "$((Brush 'Accent').Color)" -eq '#FF6FCF8E')
$saved = Get-Content $settings -Raw | ConvertFrom-Json
Check "all of it is in the saved file: theme=$($saved.Theme) icon=$($saved.IconSize) columns=$($saved.Columns) style=$($saved.FolderIconStyle) hover=$($saved.HoverDelayMs) names=$($saved.ShowNames)" `
  ($saved.Theme -eq 'forest' -and $saved.IconSize -eq 24 -and $saved.Columns -eq 5 -and $saved.FolderIconStyle -eq 'plain' -and $saved.HoverDelayMs -eq 400 -and $saved.ShowNames)
# the preview
function Raise($el) { $el.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)) }
function Pixel($bmp, [double]$x, [double]$y) {   # at a place given in the picture's own units (1/96 inch)
  $px = [byte[]]::new(4); $bmp.CopyPixels([System.Windows.Int32Rect]::new([int]($x * $bmp.DpiX / 96), [int]($y * $bmp.DpiY / 96), 1, 1), $px, 4, 0)
  '#{0:X2}{1:X2}{2:X2}' -f $px[2], $px[1], $px[0]
}
$popNew = $win.FindName('PrevPopNew'); $popBox = $win.FindName('PrevPopBox'); $pointer = $win.FindName('PrevPointer'); $note = $win.FindName('PreviewNote')
$pane = $win.FindName('PreviewPane'); $loose = $win.FindName('PrevLoose'); $folderIcon = $win.FindName('PrevFolderIcon')
Pump 600
Check ("the preview: a folder {0}x{1}, its tray icon {2} px, the grouped icons beside it (they are not hidden here): {3}; motion is {4}" -f [int]$popNew.Source.Width, [int]$popNew.Source.Height, $folderIcon.Source.PixelWidth, @($loose.ItemsSource).Count, [System.Windows.SystemParameters]::ClientAreaAnimation) `
  ($pane.Visibility -eq 'Visible' -and $popNew.Source -ne $null -and $folderIcon.Source -ne $null -and @($loose.ItemsSource).Count -gt 0)
$h0 = $popNew.Source.Height
$nb = $win.FindName('NamesBox'); $nb.IsChecked = $false; Raise $nb; Pump 700; $h1 = $popNew.Source.Height
Check "names off: the preview's folder gets lower ($([int]$h0) -> $([int]$h1))" ($h1 -lt $h0)
$xl = @(Find-All $win.FindName('IconSizeSeg') ([System.Windows.Controls.RadioButton])) | Where-Object Tag -eq '32'; $xl.IsChecked = $true; Pump 700; $h2 = $popNew.Source.Height
Check "extra large icons: it grows ($([int]$h1) -> $([int]$h2)); setting $($cfg.IconSize)" ($h2 -gt $h1 -and $cfg.IconSize -eq 32)
$hc = $win.FindName('HideClosedBox'); $hc.IsChecked = $true; Raise $hc; Pump 700; $h3 = $popNew.Source.Height; $w3 = $popNew.Source.Width
Check "hide icons of apps that are not running: the example's stopped app is gone (6 icons in rows of 5 -> 5: height $([int]$h2) -> $([int]$h3)); note: '$($note.Text)'" ($h3 -lt $h2 -and $note.Text -like '*left out*')
$hc.IsChecked = $false; Raise $hc; Pump 700
Check "and back: height $([int]$popNew.Source.Height); note: '$($note.Text)'" ($popNew.Source.Height -eq $h2 -and $note.Text -like '*faded*')
$flyButtons = @(Find-Buttons $win.FindName('FlyThemeChoices'))
Raise ($flyButtons | Where-Object { $_.DataContext.Key -eq 'rose' }); Pump 700
$inside = Pixel $popNew.Source 24 24
$ringed = (@($win.FindName('FlyThemeChoices').ItemsSource) | Where-Object { $_.Ring.Color -eq (Brush 'Accent').Color } | ForEach-Object Name) -join ','
Check "the Rose pop-up theme ($($flyButtons.Count) cards): setting=$($cfg.FlyoutTheme), pop-up $((Brush 'FlyBg').Color), window still $((Brush 'WinBg').Color), framed card: $ringed, preview's folder is $inside there, saved: $((Get-Content $settings -Raw | ConvertFrom-Json).FlyoutTheme)" `
  ($flyButtons.Count -eq 12 -and $cfg.FlyoutTheme -eq 'rose' -and "$((Brush 'FlyBg').Color)" -eq '#F7FCF3F5' -and "$((Brush 'WinBg').Color)" -eq '#FF16201A' -and $ringed -eq 'Rose' -and $inside -match '^#[EF][0-9A-F][EF][0-9A-F][EF][0-9A-F]$' -and (Get-Content $settings -Raw | ConvertFrom-Json).FlyoutTheme -eq 'rose')
# both rows of theme cards are drawn the same size
$tb = @(Find-Buttons $win.FindName('ThemeChoices'))[0]; $fb = @(Find-Buttons $win.FindName('FlyThemeChoices'))[0]
Check ("theme cards, window and pop-up alike: {0:0}x{1:0} and {2:0}x{3:0}" -f $tb.ActualWidth, $tb.ActualHeight, $fb.ActualWidth, $fb.ActualHeight) ($tb.ActualWidth -eq $fb.ActualWidth -and $tb.ActualHeight -eq $fb.ActualHeight -and $tb.ActualWidth -gt 80)
# what is behind each icon
function Seg($panel, $tag) { $win.FindName($panel).Children | Where-Object { $_.Tag -eq $tag } }
(Seg 'IconBgSeg' 'none').IsChecked = $true; Pump 500
$none = "$($cfg.IconBackground) $((Brush 'TileBackdrop').Color) '$($note.Text)'"
$colourChoice = Seg 'IconBgSeg' 'color'; $colourChoice.IsChecked = $true; Raise $colourChoice; Pump 500
$first = "$($cfg.IconBackground) open=$($picker.IsOpen) sample=$($win.FindName('IconBgFill').Visibility)"
Call $pickAt $win @([double](120 / 360), [double]0.5, [double]0.2, $true) | Out-Null; Pump 500
$behind = Pixel $popNew.Source 22 54
$own = "$($cfg.IconBackground) $((Brush 'TileBackdrop').Color) sample $($win.FindName('IconBgFill').Background.Color)"
$picker.IsOpen = $false
Check "icon background: none -> [$none]; a colour -> at once [$first], then picked [$own], in the preview behind the first icon: $behind; saved: $((Get-Content $settings -Raw | ConvertFrom-Json).IconBackground)" `
  ($none -like "none #00FFFFFF 'Nothing is behind*" -and $first -eq '#D9DDE6 open=True sample=Visible' -and $own -eq '#66CC66 #FF66CC66 sample #FF66CC66' -and (Get-Content $settings -Raw | ConvertFrom-Json).IconBackground -eq '#66CC66')
$iconSwatch = $win.FindName('IconBgFill')
Raise $iconSwatch; Pump 400
Check "the pop-up swatch reopens its colour" ($picker.IsOpen -and $picker.PlacementTarget -eq $iconSwatch -and $hexBox.Text -eq '#66CC66')
$picker.IsOpen = $false
(Seg 'IconBgSeg' '').IsChecked = $true; Pump 500
Check "icon background back to automatic: '$($cfg.IconBackground)', sample $($win.FindName('IconBgFill').Visibility), choice shown: '$(Picked 'IconBgSeg')'" ($cfg.IconBackground -eq '' -and $win.FindName('IconBgFill').Visibility -eq 'Collapsed' -and (Picked 'IconBgSeg') -eq '')
# ---- what is behind the folder icons in the taskbar: automatic, none, a colour
function Px($bmp, [int]$ix, [int]$iy) {
  $c = [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($bmp, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $buf = [byte[]]::new(4); $c.CopyPixels([System.Windows.Int32Rect]::new($ix, $iy, 1, 1), $buf, 4, 0)
  '#{0:X2}{1:X2}{2:X2}{3:X2}' -f $buf[3], $buf[2], $buf[1], $buf[0]
}
$prevIcon = $win.FindName('PrevFolderIcon'); $fbFill = $win.FindName('FolderBgFill')
function TileTop { $s = $prevIcon.Source; Px $s ([int]($s.PixelWidth / 2)) 1 }   # the tile's upper edge, above the icons
$t0 = "$(Picked 'IconStyleSeg') sample=$($fbFill.Visibility) edge=$((TileTop).Substring(0, 3))"
$fc = Seg 'IconStyleSeg' 'color'; $fc.IsChecked = $true; Raise $fc; Pump 700
$accentNow = '#{0:X2}{1:X2}{2:X2}' -f (Brush 'Accent').Color.R, (Brush 'Accent').Color.G, (Brush 'Accent').Color.B
$t1 = "$($cfg.FolderIconStyle) $($cfg.FolderIconColor) open=$($picker.IsOpen) '$($title.Text)' sample=$($fbFill.Visibility) edge=$(TileTop)"
Check "folder icon background: at first [$t0]; 'A colour…' puts the highlight colour ($accentNow) there at once and opens the picker: [$t1]" `
  ($t0 -match '^(tile sample=Collapsed edge=#FF|plain sample=Collapsed edge=#00)$' -and $t1 -eq "color $accentNow open=True 'Colour behind folder icons' sample=Visible edge=#FF$($accentNow.Substring(1))")
$hexBox.Text = 'C2416B'; Call $typed $win @() | Out-Null; Pump 900
$cards = @($win.FindName('FolderList').ItemsSource)
$cardEdge = ($cards | ForEach-Object { $p = $_.Preview; Px $p ([int]($p.PixelWidth / 2)) 1 }) -join ','
$savedNow = Get-Content $settings -Raw | ConvertFrom-Json
Check "typed C2416B: setting $($cfg.FolderIconColor), preview edge $(TileTop), sample $($fbFill.Background.Color), the $($cards.Count) folder cards' icons: $cardEdge; saved: $($savedNow.FolderIconStyle) $($savedNow.FolderIconColor); note: '$($note.Text)'" `
  ($cfg.FolderIconColor -eq '#C2416B' -and (TileTop) -eq '#FFC2416B' -and "$($fbFill.Background.Color)" -eq '#FFC2416B' -and $cards.Count -ge 2 -and
   @($cardEdge -split ',' | Where-Object { $_ -ne '#FFC2416B' }).Count -eq 0 -and $savedNow.FolderIconStyle -eq 'color' -and $savedNow.FolderIconColor -eq '#C2416B' -and $note.Text -like '*tile in your colour*')
$picker.IsOpen = $false
# a folder with a symbol of its own gets the tile too, with the symbol in black or white
$symbols = (T 'FolderIcons').GetField('List', $BF).GetValue($null)
$sym = $symbols[3]; $spec = "builtin:$($sym.Key)"
$ownM = M (T 'FolderIcons') 'Own'
$plainSym = Call $ownM $null @($spec, 32, $false, $null, $false)
$onTile = Call $ownM $null @($spec, 32, $false, [System.Windows.Media.Color]::FromRgb(0xC2, 0x41, 0x6B), $false)
$onPale = Call $ownM $null @($spec, 32, $false, [System.Windows.Media.Color]::FromRgb(0xFF, 0xE9, 0xD6), $false)
function Inks($bmp) {   # the opaque colours in a picture, most frequent first
  $c = [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($bmp, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $buf = [byte[]]::new($c.PixelWidth * $c.PixelHeight * 4); $c.CopyPixels($buf, $c.PixelWidth * 4, 0); $n = @{}
  for ($i = 0; $i -lt $buf.Length; $i += 4) { if ($buf[$i + 3] -eq 255) { $k = '#{0:X2}{1:X2}{2:X2}' -f $buf[$i + 2], $buf[$i + 1], $buf[$i]; $n[$k] = 1 + [int]$n[$k] } }
  ($n.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 2 | ForEach-Object { "$($_.Key)x$($_.Value)" }) -join ' '
}
$i1 = Inks $plainSym; $i2 = Inks $onTile; $i3 = Inks $onPale
Check "symbol '$($sym.Key)' at 32 px: alone [$i1]; on the #C2416B tile [$i2]; on a pale #FFE9D6 tile [$i3]" `
  ($i1 -like '#FFFFFFx*' -and $i2 -like '#C2416Bx* #FFFFFFx*' -and $i3 -like '#FFE9D6x* #000000x*')
(Seg 'IconStyleSeg' 'plain').IsChecked = $true; Pump 700
$t2 = "$($cfg.FolderIconStyle) colour kept: $($cfg.FolderIconColor) sample=$($fbFill.Visibility) edge=$(TileTop) '$($note.Text)'"
(Seg 'IconStyleSeg' 'tile').IsChecked = $true; Pump 700
$t3 = "$($cfg.FolderIconStyle) sample=$($fbFill.Visibility) edge=$((TileTop).Substring(0, 3)) '$($note.Text)'"
Check "folder icon background 'None': [$t2]; 'Automatic': [$t3]" `
  ($t2 -like "plain colour kept: #C2416B sample=Collapsed edge=#00* 'Nothing is behind*" -and $t3 -like "tile sample=Collapsed edge=#FF 'The app icons sit on a soft blue tile*")
$fc = Seg 'IconStyleSeg' 'color'; $fc.IsChecked = $true; Raise $fc; Pump 700; $picker.IsOpen = $false
Check "'A colour…' again uses the colour picked before at once: $($cfg.FolderIconStyle) $($cfg.FolderIconColor), edge $(TileTop), choice shown '$(Picked 'IconStyleSeg')'" ($cfg.FolderIconStyle -eq 'color' -and (TileTop) -eq '#FFC2416B' -and (Picked 'IconStyleSeg') -eq 'color')
$t4 = [Activator]::CreateInstance($cfgT); $t4.FolderIconStyle = 'color'; [void]$t4.Tidy(); $a = "$($t4.FolderIconStyle)"
$t4.FolderIconStyle = 'color'; $t4.FolderIconColor = 'zzz'; [void]$t4.Tidy(); $b = "$($t4.FolderIconStyle)/'$($t4.FolderIconColor)'"
$t4.FolderIconStyle = 'color'; $t4.FolderIconColor = '#123456'; [void]$t4.Tidy(); $c = "$($t4.FolderIconStyle)/$($t4.FolderIconColor)"
$t4.FolderIconStyle = 'plain'; [void]$t4.Tidy(); $d = "$($t4.FolderIconStyle)/$($t4.FolderIconColor)"
Check "a settings file edited by hand: 'color' without a colour -> $a; with nonsense -> $b; with one -> $c; plain keeps the colour -> $d" ($a -eq 'tile' -and $b -eq "tile/''" -and $c -eq 'color/#123456' -and $d -eq 'plain/#123456')

Raise $fbFill; Pump 400
Check "the tray swatch reopens its colour" ($picker.IsOpen -and $picker.PlacementTarget -eq $fbFill -and $hexBox.Text -eq '#C2416B')
$picker.IsOpen = $false
$padBox = $win.FindName('FolderPaddingBox')
$startedUnpadded = $padBox.IsChecked -eq $false
$padBox.IsChecked = $true; Raise $padBox; Pump 500
$transparency = $win.FindName('FolderTransparency')
$transparency.Value = 50; Pump 600
$halfAlpha = (TileTop).Substring(0, 3)
$savedTransparency = (Get-Content $settings -Raw | ConvertFrom-Json).FolderIconTransparency
(Seg 'IconStyleSeg' 'plain').IsChecked = $true; Pump 500
$disabled = -not $transparency.IsEnabled -and $transparency.Value -eq 100
(Seg 'IconStyleSeg' 'tile').IsChecked = $true; Pump 500
Check "the slider saves 50% transparency and remembers it across None and Automatic" `
  ($savedTransparency -eq 50 -and $halfAlpha -in @('#7F', '#80') -and $disabled -and $transparency.IsEnabled -and
   $transparency.Value -eq 50 -and (TileTop).Substring(0, 3) -in @('#7F', '#80'))
$transparency.Value = 100; Pump 500
Check "100% transparency removes the background" ((TileTop) -like '#00*')
$transparency.Value = 0; Pump 500
Check "padding starts off and stays on across colour, transparency and background changes" `
  ($startedUnpadded -and $padBox.IsChecked -and $cfg.FolderIconPadding -and (Get-Content $settings -Raw | ConvertFrom-Json).FolderIconPadding)
$padBox.IsChecked = $false; Raise $padBox; Pump 500

# ---- Windows' ^ arrow (the registry value is the test key set at the top: the real tray is not touched)
$tcT = T 'TrayChevron'; $isHidden = $tcT.GetProperty('IsHidden', $BF); $setArrow = M $tcT 'Set'
[void]$setArrow.Invoke($null, @($false, 'test start', $false))
[void](M $mgrT 'ShowChevron').Invoke($win, @())
$cbx = $win.FindName('ChevronBox'); $cnote = $win.FindName('ChevronNote'); $prevCh = $win.FindName('PrevChevron')
$behind = @(F $win '_behindArrow')
"      icons behind the arrow that are in no folder, as the window sees them: $($behind.Count)"
$a0 = "box=$($cbx.IsChecked) setting=$($cfg.HideChevron) preview arrow=$($prevCh.Visibility)"
$n0 = $cnote.Text
$cbx.IsChecked = $true; Raise $cbx; Pump 900
$savedNow = Get-Content $settings -Raw | ConvertFrom-Json
$a1 = "Windows' switch off=$($isHidden.GetValue($null)) box=$($cbx.IsChecked) setting=$($cfg.HideChevron) saved=$($savedNow.HideChevron) preview arrow=$($prevCh.Visibility)"
$n1 = $cnote.Text; $p1 = $note.Text
Check "the ^ arrow box: at first [$a0]; ticked [$a1]; preview note '$p1'" `
  ($a0 -eq 'box=False setting=False preview arrow=Visible' -and $a1 -eq "Windows' switch off=True box=True setting=True saved=True preview arrow=Collapsed" -and $p1 -like '*gone from the tray*')
Check "its note, arrow shown: '$($n0.Substring(0, [Math]::Min(96, $n0.Length)))…'; arrow off: '$($n1.Substring(0, [Math]::Min(70, $n1.Length)))…'; both name the loose icons when there are any ($($behind.Count))" `
  ($n0 -like 'Grouped icons sit behind this arrow*' -and $n1 -like 'The arrow is off while Tray Folders runs*' -and
   ($behind.Count -eq 0 -or ($n0 -like '*could not be reached then:*' -and $n1 -like '*cannot be reached now:*')))
$win.FindName('SettingsScroll').ScrollToVerticalOffset(520); Pump 500
Render $win $win.ActualWidth 900 1.5 (Join-Path $OutDir 'window-settings-arrow-and-tile.png')
$win.FindName('SettingsScroll').ScrollToVerticalOffset(0); Pump 300
$cbx.IsChecked = $false; Raise $cbx; Pump 900
$savedNow = Get-Content $settings -Raw | ConvertFrom-Json
Check "unticked: Windows' switch off=$($isHidden.GetValue($null)), setting=$($cfg.HideChevron), saved=$($savedNow.HideChevron), preview arrow $($prevCh.Visibility)" `
  (-not $isHidden.GetValue($null) -and -not $cfg.HideChevron -and -not $savedNow.HideChevron -and $prevCh.Visibility -eq 'Visible')
# switched off in Windows' own settings, not by the app: the box shows it, and the app would leave it alone
[void]$setArrow.Invoke($null, @($true, 'as if in Windows settings', $false))
[void](M $mgrT 'ShowChevron').Invoke($win, @())
$n2 = $cnote.Text; $a2 = "box=$($cbx.IsChecked) setting=$($cfg.HideChevron)"
[void]$setArrow.Invoke($null, @($false, 'test end', $false))
[void](M $mgrT 'ShowChevron').Invoke($win, @())
Check "switched off in Windows itself: [$a2] '$($n2.Substring(0, [Math]::Min(60, $n2.Length)))…'; on again: box=$($cbx.IsChecked)" ($a2 -eq 'box=True setting=False' -and $n2 -like 'The arrow is switched off in Windows.*' -and -not $cbx.IsChecked)
# the setting is on but the arrow shows (switched on in Windows, or lent to a click): the box stays ticked
$cfg.HideChevron = $true
[void](M $mgrT 'ShowChevron').Invoke($win, @())
$a3 = "box=$($cbx.IsChecked) arrow off=$($isHidden.GetValue($null))"; $n3 = $cnote.Text
$cbx.IsChecked = $false; Raise $cbx; Pump 700
$savedNow = Get-Content $settings -Raw | ConvertFrom-Json
Check "setting on while the arrow shows: [$a3] '$($n3.Substring(0, [Math]::Min(64, $n3.Length)))…'; unticked: setting=$($cfg.HideChevron), saved=$($savedNow.HideChevron), box=$($cbx.IsChecked)" `
  ($a3 -eq 'box=True arrow off=False' -and $n3 -like 'The arrow is showing right now*' -and -not $cfg.HideChevron -and -not $savedNow.HideChevron -and -not $cbx.IsChecked)
# leave the folder icons as the later checks expect them
(Seg 'IconStyleSeg' 'tile').IsChecked = $true; Pump 700
# a pop-up colour of one's own
$flyButtons = @(Find-Buttons $win.FindName('FlyThemeChoices'))
Raise ($flyButtons | Where-Object { $_.DataContext.Key -eq 'custom' }); Pump 300
$before = "$($cfg.FlyoutTheme) open=$($picker.IsOpen) '$($title.Text)'"
$hexBox.Text = '#1B4D5C'; Call $typed $win @() | Out-Null; Pump 700
$inside = Pixel $popNew.Source 24 24
$picker.IsOpen = $false
Check "a pop-up colour of one's own: the card opens the picker without changing anything [$before]; typed #1B4D5C: theme=$($cfg.FlyoutTheme) colour=$($cfg.FlyoutColor), pop-up $((Brush 'FlyBg').Color), preview's folder is $inside there" `
  ($before -eq "rose open=True 'Your own pop-up colour'" -and $cfg.FlyoutTheme -eq 'custom' -and $cfg.FlyoutColor -eq '#1B4D5C' -and "$((Brush 'FlyBg').Color)" -eq '#F51B4D5C' -and $inside -match '^#1[0-9A-F]4[0-9A-F]5[0-9A-F]$')
# a window theme of one's own
$themeButtons = @(Find-Buttons $win.FindName('ThemeChoices'))
Raise ($themeButtons | Where-Object { $_.DataContext.Key -eq 'custom' }); Pump 300
$before = "$($cfg.Theme) open=$($picker.IsOpen)"
$hexBox.Text = '#3B2A55'; Call $typed $win @() | Out-Null; Pump 700
$cur = $themesT.GetProperty('Current', $BF).GetValue($null)
$picker.IsOpen = $false
$ringed = (@($win.FindName('ThemeChoices').ItemsSource) | Where-Object { $_.Ring.Color -eq (Brush 'Accent').Color } | ForEach-Object Name) -join ','
Check "a window theme of one's own: [$before]; typed #3B2A55: theme=$($cfg.Theme), window $((Brush 'WinBg').Color), panels $((Brush 'PanelBg').Color), text $((Brush 'Ink').Color), dark=$($cur.Dark), framed card: $ringed; the pop-up keeps its own ($((Brush 'FlyBg').Color))" `
  ($before -eq 'forest open=True' -and $cfg.Theme -eq 'custom' -and "$((Brush 'WinBg').Color)" -eq '#FF3B2A55' -and $cur.Dark -and $ringed -eq 'Your own' -and "$((Brush 'FlyBg').Color)" -eq '#F51B4D5C')
Pump 400
Render $win $win.ActualWidth 900 1.5 (Join-Path $OutDir 'window-settings-own-colours.png')
$themeButtons = @(Find-Buttons $win.FindName('ThemeChoices'))
Raise ($themeButtons | Where-Object { $_.DataContext.Key -eq 'forest' }); Pump 500
$back = "$($cfg.Theme)/$($cfg.ThemeColor)"
$themeButtons = @(Find-Buttons $win.FindName('ThemeChoices'))
Raise ($themeButtons | Where-Object { $_.DataContext.Key -eq 'custom' }); Pump 500
Check "back to Forest keeps the colour [$back]; 'Your own' again uses it at once: theme=$($cfg.Theme), window $((Brush 'WinBg').Color)" ($back -eq 'forest/#3B2A55' -and $cfg.Theme -eq 'custom' -and "$((Brush 'WinBg').Color)" -eq '#FF3B2A55')
$picker.IsOpen = $false
$themeButtons = @(Find-Buttons $win.FindName('ThemeChoices'))
Raise ($themeButtons | Where-Object { $_.DataContext.Key -eq 'forest' }); Pump 500
$flyButtons = @(Find-Buttons $win.FindName('FlyThemeChoices'))
Raise ($flyButtons | Where-Object { $_.DataContext.Key -eq 'rose' }); Pump 700
Pump 400
Render $win $win.ActualWidth 760 1.5 (Join-Path $OutDir 'window-settings-preview.png')
# the demonstrations
$play = M $mgrT 'PlayDemo'
Call $play $win @('open') | Out-Null; Pump 350; $mid = "pointer $($pointer.Opacity), folder $($popBox.Opacity)"
Render $win $win.ActualWidth 760 1.5 (Join-Path $OutDir 'window-settings-demo-open.png')
Pump 3400
Check "acting out 'opens on hover after half a second': on the way [$mid]; at the end folder $($popBox.Opacity), pointer $([math]::Round($pointer.Opacity, 2)); note: '$($note.Text)'" `
  ($mid -eq 'pointer 1, folder 0' -and $popBox.Opacity -eq 1 -and $pointer.Opacity -lt 0.05 -and $note.Text -like '*rests on its icon for half a second*')
$cb = $win.FindName('CloseBox'); $cb.IsChecked = $true; Raise $cb; Pump 1750; $midFolder = $popBox.Opacity
Render $win $win.ActualWidth 760 1.5 (Join-Path $OutDir 'window-settings-demo-click.png')
Pump 1900
Check "ticking 'close the folder after a click' acts it out: folder after the click $([math]::Round($midFolder, 2)), then back to $($popBox.Opacity); note: '$($note.Text)'" `
  ($midFolder -lt 0.05 -and $popBox.Opacity -eq 1 -and $note.Text -like '*closes the folder*')
Call $play $win @('open') | Out-Null; Pump 200
[void](M $mgrT 'ShowPreview').Invoke($win, @($true))
Check "a change of look during a demonstration ends it: folder $($popBox.Opacity), pointer $($pointer.Opacity)" ($popBox.Opacity -eq 1 -and $pointer.Opacity -eq 0)
$win.Width = 900; Pump 400; $narrow = $pane.Visibility; $win.Width = 1080; Pump 400
Check "a narrow window (900) has no preview pane: $narrow; wide again: $($pane.Visibility)" ($narrow -eq 'Collapsed' -and $pane.Visibility -eq 'Visible')
Pump 500
Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-settings-after-clicks.png')
# an icon moved to another folder with "Add selected icons" (or by dragging its row there) keeps what was set for it
if (-not $b1.RegKey) { $b1.RegKey = 'offscreen-b1' }
$b1.HideWhenClosed = $true
$rowT = T 'IconRow'; $row = [Activator]::CreateInstance($rowT); $rowT.GetProperty('Entry').SetValue($row, (Reg-Entry $b1.RegKey $b1.ExePath $b1.Title))
$rowsToAdd = New-List $rowT; $rowsToAdd.Add($row)
$folderC = @($cfg.Folders | Where-Object Name -eq 'C')[0]   # not $C: PowerShell names ignore case, and $c was used above
Call (M $mgrT 'AddToFolder') $win @($folderC, $rowsToAdd) | Out-Null; Pump 1500
$savedB1 = @((Get-Content $settings -Raw | ConvertFrom-Json).Folders | Where-Object Name -eq 'C' | ForEach-Object { $_.Items } | Where-Object RegKey -eq $b1.RegKey)
$lastInC = [object]::ReferenceEquals($folderC.Items[$folderC.Items.Count - 1], $b1)
Check "b1, set to be left out while its app is closed, added to folder C from the list: $(State); the same icon at the end of C: $lastInC; still left out while closed: $($b1.HideWhenClosed); saved so under C: $($savedB1.HideWhenClosed)" `
  ((State) -eq 'B[a2] A[a3 a1] C[b2 b1]' -and $lastInC -and $b1.HideWhenClosed -and $savedB1.Count -eq 1 -and $savedB1[0].HideWhenClosed -eq $true)
$win.Close()

# ---------- H. changes that Windows refuses ----------
"== H. changes that Windows refuses"
# A tray icon's switch is a registry value. For this part the app is pointed at made-up icon records under the test
# key (TrayRegistry.Root), and TrayRegistry.RefuseWrite makes chosen writes fail the way a write fails that Windows
# refuses (as it does when security software blocks it). No access right is changed anywhere, and the real
# records under Control Panel\NotifyIconSettings are out of the app's reach until this part is over.
$regT = T 'TrayRegistry'; $rootF = $regT.GetField('Root', $BF); $refuseF = $regT.GetField('RefuseWrite', $BF)
$realRoot = $rootF.GetValue($null); $fakeRoot = "$testKey\NotifyIconSettings"
$script:refuse = $null   # writes to the registry keys whose path is like this are refused
$refuser = [Func[string, Exception]] { param($path) if ($script:refuse -and $path -like $script:refuse) { [UnauthorizedAccessException]::new("Access to the registry key 'HKEY_CURRENT_USER\$path' is denied.") } }
function New-Record($name, $tip, [int]$uid) {
  $k = "HKCU:\$fakeRoot\$name"; New-Item -Path $k -Force | Out-Null
  New-ItemProperty -Path $k -Name ExecutablePath -Value "C:\TrayFoldersTest\$($name -replace '\d+$').exe" | Out-Null
  New-ItemProperty -Path $k -Name InitialTooltip -Value $tip | Out-Null
  New-ItemProperty -Path $k -Name UID -Value $uid -PropertyType DWord | Out-Null
  New-ItemProperty -Path $k -Name IsPromoted -Value 1 -PropertyType DWord | Out-Null
}
function Example-Item($name) { $it = [Activator]::CreateInstance($itemT); $it.RegKey = $name; $it.ExePath = "C:\TrayFoldersTest\$name.exe"; $it.Title = "Example $((Get-Culture).TextInfo.ToTitleCase($name))"; $it }
function Switches { (Get-ChildItem "HKCU:\$fakeRoot" | Sort-Object PSChildName | ForEach-Object { "$($_.PSChildName)=$($_.GetValue('IsPromoted'))" }) -join ' ' }   # 1: shown in the tray, 0: hidden
function Problem { $appT.GetProperty('TrayProblem', $BF).GetValue($null) }
function Kept($cfg) { (@($cfg.HiddenKeys) | Sort-Object) -join ' ' }   # what the app remembers as hidden by it
New-Record 'mail' 'Example Mail' 1; New-Record 'mail2' 'Example Mail' 2   # Windows can keep two records for one icon
New-Record 'chat' 'Example Chat' 1; New-Record 'sync' 'Example Sync' 1; New-Record 'other' 'Example Other' 1   # 'other' is in no folder
$rootF.SetValue($null, $fakeRoot); $refuseF.SetValue($null, $refuser)
$win = $null
try {
  if ($rootF.GetValue($null) -ne $fakeRoot) { throw 'the icon records could not be pointed at the test key: stopping before anything is written' }
  $recs = (Call (M $regT 'ReadAll') $null @())
  Check "icon records are read from the test key (HKCU\$fakeRoot): $($recs.Count), all set to show: $(Switches)" ($recs.Count -eq 5 -and (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1')
  $cfg = [Activator]::CreateInstance($cfgT); $cfg.Theme = 'light'   # "Hide grouped icons from the tray" is on, as it is in the app
  $fo = (Call (M $cfgT 'AddFolder') $cfg @('Examples')); foreach ($n in 'mail', 'chat', 'sync') { $fo.Items.Add((Example-Item $n)) }
  Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
  $hide = M $appT 'ApplyHiding'; $lastError = $regT.GetProperty('LastError', $BF)

  # the pass over the tray icons (the app's start, and every change made in the window)
  $script:refuse = '*'; Call $hide $null @() | Out-Null
  Check "every change refused: '$(Problem)'; last error '$($lastError.GetValue($null))'; nothing changed: $(Switches); remembered as hidden: [$(Kept $cfg)]" `
    ((Problem) -eq 'Windows refused 4 of 4 changes to the tray icons (access denied), so grouped icons are not hidden.' -and
     "$($lastError.GetValue($null))" -like "UnauthorizedAccessException: Access to the registry key '*' is denied." -and (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and (Kept $cfg) -eq '')
  $passT = $appT.GetNestedType('Pass', $BF); $pass = [Activator]::CreateInstance($passT)
  $h1 = Call (M $passT 'Hide') $pass @('chat'); $h2 = Call (M $passT 'Hide') $pass @('sync'); $line = Call (M $passT 'Done') $pass @($false)
  Check "what such a pass gives the log, in one line with the count and the first error: '$line'" `
    (-not $h1 -and -not $h2 -and $line -like "Windows refused 2 of 2 change(s) to the tray icons; first error: UnauthorizedAccessException: Access to the registry key '*\chat' is denied.")
  $script:refuse = '*\chat'; Call $hide $null @() | Out-Null
  Check "one change refused: '$(Problem)'; switches: $(Switches); remembered as hidden: [$(Kept $cfg)]" `
    ((Problem) -eq 'Windows refused 1 of 4 changes to the tray icons (access denied), so some grouped icons are not hidden.' -and (Switches) -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and (Kept $cfg) -eq 'mail mail2 sync')
  $script:refuse = $null; Call $hide $null @() | Out-Null
  $savedKeys = (@((Get-Content $settings -Raw | ConvertFrom-Json).HiddenKeys) | Sort-Object) -join ' '
  Check "a later pass gets through and the problem is forgotten: problem '$(Problem)'; switches: $(Switches); remembered [$(Kept $cfg)], saved [$savedKeys]" `
    ($null -eq (Problem) -and (Switches) -eq 'chat=0 mail=0 mail2=0 other=1 sync=0' -and (Kept $cfg) -eq 'chat mail mail2 sync' -and $savedKeys -eq 'chat mail mail2 sync')
  # an icon leaves its folder and Windows refuses to put it back: it has to stay remembered, or nothing would ever put it back
  $fo.Items.RemoveAt(1); $script:refuse = '*'; Call $hide $null @() | Out-Null
  Check "an icon taken out of its folder, putting it back refused: '$(Problem)'; it is still hidden ($(Switches)) and still remembered [$(Kept $cfg)]" `
    ((Problem) -eq 'Windows refused 1 of 1 change to the tray icons (access denied), so icons could not be put back in the tray.' -and (Switches) -eq 'chat=0 mail=0 mail2=0 other=1 sync=0' -and (Kept $cfg) -eq 'chat mail mail2 sync')
  $script:refuse = $null; Call $hide $null @() | Out-Null
  Check "the next pass puts it back: problem '$(Problem)'; switches: $(Switches); remembered [$(Kept $cfg)]" ($null -eq (Problem) -and (Switches) -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and (Kept $cfg) -eq 'mail mail2 sync')
  # a folder that holds one icon and shows that icon itself: the icon stays in the tray; shown as a folder, it is hidden
  $solo = (Call (M $cfgT 'AddFolder') $cfg @('Solo')); $solo.Items.Add((Example-Item 'other')); $solo.ShowSingleIcon = $true
  Call $hide $null @() | Out-Null; $s8 = Switches; $k8 = Kept $cfg
  $solo.ShowSingleIcon = $false; Call $hide $null @() | Out-Null; $s9 = Switches; $k9 = Kept $cfg
  [void]$cfg.Folders.Remove($solo); Call $hide $null @() | Out-Null
  Check "a folder whose one icon shows itself: [$s8], remembered [$k8]; shown as a folder: [$s9], remembered [$k9]; the folder gone: [$(Switches)], remembered [$(Kept $cfg)]" `
    ($s8 -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and $k8 -eq 'mail mail2 sync' -and $s9 -eq 'chat=1 mail=0 mail2=0 other=0 sync=0' -and $k9 -eq 'mail mail2 other sync' -and
     (Switches) -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and (Kept $cfg) -eq 'mail mail2 sync')
  # "Hide grouped icons" unticked with one icon refused; then that icon's record is gone (its program was removed)
  $cfg.HideGrouped = $false; $script:refuse = '*\sync'; Call $hide $null @() | Out-Null
  $p5 = Problem; $s5 = Switches; $k5 = Kept $cfg
  Remove-Item -LiteralPath "HKCU:\$fakeRoot\sync"; $script:refuse = '*'; Call $hide $null @() | Out-Null
  Check "hiding switched off, one icon refused: '$p5' ($s5), remembered [$k5]; its record gone: problem '$(Problem)', remembered [$(Kept $cfg)]" `
    ($p5 -eq 'Windows refused 1 of 3 changes to the tray icons (access denied), so some icons could not be put back in the tray.' -and $s5 -eq 'chat=1 mail=1 mail2=1 other=1 sync=0' -and $k5 -eq 'sync' -and $null -eq (Problem) -and (Kept $cfg) -eq '')
  New-Record 'sync' 'Example Sync' 1

  # the app's exit, which puts the icons back
  $cfg.HideGrouped = $true; $script:refuse = $null; Call $hide $null @() | Out-Null; $s6 = Switches
  $restore = M $appT 'RestoreIcons'
  $script:refuse = '*'; Call $restore $null @('a test') | Out-Null
  $p6 = Problem; $k6 = Kept $cfg; $s6b = Switches
  $script:refuse = $null; Call $restore $null @('a test') | Out-Null
  Check "exit with [$s6]: putting back refused: '$p6', still [$s6b], remembered [$k6]; an exit that gets through: $(Switches), remembered [$(Kept $cfg)], problem '$(Problem)'" `
    ($s6 -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and $p6 -eq 'Windows refused 3 of 3 changes to the tray icons (access denied), so icons could not be put back in the tray.' -and $s6b -eq $s6 -and $k6 -eq 'mail mail2 sync' -and
     (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and (Kept $cfg) -eq '' -and $null -eq (Problem))
  # what Exit says before the app goes when Windows refused to put something back: no app is left to try again
  $leftBehind = M $appT 'LeftBehind'
  Call $hide $null @() | Out-Null
  $script:refuse = '*'; Call $restore $null @('a test') | Out-Null; $l1 = Call $leftBehind $null @()
  $cfg.RestoreOnExit = $false; $l2 = Call $leftBehind $null @(); $cfg.RestoreOnExit = $true
  $script:refuse = $null; Call $restore $null @('a test') | Out-Null; $l3 = Call $leftBehind $null @()
  $cfg.HideChevron = $true; [void]$setArrow.Invoke($null, @($true, 'as the app keeps it', $false))
  $script:refuse = '*\TrayNotify'; [void]$setArrow.Invoke($null, @($false, 'the app is leaving', $false)); $l4 = Call $leftBehind $null @()
  $script:refuse = $null; [void]$setArrow.Invoke($null, @($false, 'the app is leaving', $false)); $l5 = Call $leftBehind $null @(); $cfg.HideChevron = $false
  $advice = "`n`nSecurity software can block these changes: see *Antivirus* on the project's Troubleshooting page. You can also switch them on yourself in Windows: Settings * Other system tray icons."
  Check "Exit with putting back refused says: '$($l1 -replace "`n", ' / ')'; the same with 'Put the icons back' unticked says nothing: '$l2'; once all is back: '$l3'" `
    ($l1 -like "Tray Folders is closing, but not everything is back. Windows refused 3 of 3 changes to the tray icons (access denied), so icons could not be put back in the tray.$advice" -and
     [string]::IsNullOrEmpty($l2) -and [string]::IsNullOrEmpty($l3) -and (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and (Kept $cfg) -eq '')
  Check "Exit with the ^ arrow refused says: '$($l4 -replace "`n", ' / ')'; once it is switched on: '$l5'" `
    ($l4 -like "Tray Folders is closing, but not everything is back. Windows refused to switch its ^ arrow on (access denied), so the arrow is still hidden.$advice" -and
     [string]::IsNullOrEmpty($l5) -and -not $isHidden.GetValue($null))

  # --restore: the icons back and the arrow on, or a message that says what Windows refused
  $cfg.HideChevron = $true; [void]$setArrow.Invoke($null, @($true, 'as the app keeps it', $false)); Call $hide $null @() | Out-Null
  $restoreAll = M $appT 'RestoreAll'; $exitCode = M $appT 'RestoreExitCode'
  $script:refuse = '*'; $said = Call $restoreAll $null @('--restore'); $code7 = Call $exitCode $null @()
  $r7 = "arrow off=$($isHidden.GetValue($null)) setting=$($cfg.HideChevron) remembered [$(Kept $cfg)]"
  Check "--restore, refused, says: '$($said -replace "`n", ' / ')'; $r7" `
    ($said -like "Windows refused 3 of 3 changes to the tray icons (access denied), so icons could not be put back in the tray. Windows refused to switch its ^ arrow on (access denied), so the arrow is still hidden.`n`nSecurity software can block these changes: see *Antivirus* on the project's Troubleshooting page. You can also switch them on yourself in Windows: Settings * Other system tray icons." -and
     $r7 -eq 'arrow off=True setting=True remembered [mail mail2 sync]')
  $script:refuse = $null; $said = Call $restoreAll $null @('--restore')
  Check "--restore that gets through says: '$($said -replace "`n", ' / ')'; arrow off=$($isHidden.GetValue($null)) setting=$($cfg.HideChevron); switches: $(Switches); remembered [$(Kept $cfg)]" `
    ($said -like "All grouped icons are set to show in the tray again. Windows' ^ arrow is switched on again.`n`nThey normally reappear*" -and -not $isHidden.GetValue($null) -and -not $cfg.HideChevron -and (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and (Kept $cfg) -eq '')
  $code9 = Call $exitCode $null @()
  # the icons get through and only the arrow is refused: that is not everything back either
  $cfg.HideGrouped = $true; $cfg.HideChevron = $true; [void]$setArrow.Invoke($null, @($true, 'as the app keeps it', $false)); Call $hide $null @() | Out-Null
  $script:refuse = '*\TrayNotify'; [void](Call $restoreAll $null @('--restore')); $code8 = Call $exitCode $null @()
  $r8 = "$(Switches), remembered [$(Kept $cfg)], arrow off=$($isHidden.GetValue($null))"
  $script:refuse = $null; [void](Call $restoreAll $null @('--restore'))
  Check "the exit code --restore gives a script: $code7 when Windows refused everything, $code9 when it all got through, $code8 when only the arrow was refused ($r8)" `
    ($code7 -eq 1 -and $code9 -eq 0 -and $code8 -eq 1 -and $r8 -eq 'chat=1 mail=1 mail2=1 other=1 sync=1, remembered [], arrow off=True' -and
     (Call $exitCode $null @()) -eq 0 -and -not $isHidden.GetValue($null) -and -not $cfg.HideChevron)
  # the icons get back, but "Hide grouped icons" off cannot be saved: the next start would hide them again
  $cfg.HideGrouped = $true; Call $hide $null @() | Out-Null
  $notAFolder = Join-Path $dataDir 'not-a-folder.txt'; Set-Content $notAFolder 'a file where the settings folder should be'
  $cfgT.GetField('DirOverride', $BF).SetValue($null, (Join-Path $notAFolder 'TrayFolders'))
  $said = Call $restoreAll $null @('--restore'); $code10 = Call $exitCode $null @()
  $cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
  $onDisk = Get-Content $settings -Raw | ConvertFrom-Json
  $r10 = "switches $(Switches), remembered [$(Kept $cfg)], in the file: hide grouped=$($onDisk.HideGrouped) hidden [$((@($onDisk.HiddenKeys) | Sort-Object) -join ' ')]"
  $cfg.Save(); $code11 = Call $exitCode $null @()
  Check "--restore when the settings cannot be saved says: '$($said -replace "`n", ' / ')'; exit code $code10; $r10; saved again, the code is $code11" `
    ($said -like "All grouped icons are set to show in the tray again.`n`nThey normally reappear within a few seconds. If one does not, sign out and in again.`n`nThe settings could not be saved, so the next start of Tray Folders hides the icons again: *not-a-folder.txt*" -and
     $code10 -eq 1 -and $r10 -eq 'switches chat=1 mail=1 mail2=1 other=1 sync=1, remembered [], in the file: hide grouped=True hidden [mail mail2 sync]' -and $code11 -eq 0)

  # the window says it in a strip above both pages, until a later try gets through
  $cfg.HideGrouped = $true; $fo.Items.Insert(1, (Example-Item 'chat'))
  $script:refuse = '*'; Call $hide $null @() | Out-Null   # as the app's start does
  $win = [Activator]::CreateInstance($mgrT)
  $win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000
  $win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
  $win.Show(); Pump 2000
  $strip = $win.FindName('ProblemStrip'); $ptext = $win.FindName('ProblemText'); $retry = $win.FindName('ProblemRetry')
  $foldersPage = $win.FindName('FoldersPage'); $settingsPage = $win.FindName('SettingsPage')
  function Strip { if ($strip.Visibility -ne 'Visible') { 'hidden' } else { $ptext.Text -replace "`n", ' / ' } }
  $onFolders = Strip
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-refused-folders.png')
  Call $select $win @($null, $true) | Out-Null; Pump 600
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-refused-settings.png')
  Check "the window, on the Folders page: '$onFolders'; on the Settings page ($($settingsPage.Visibility)) the same strip is in view: $($strip.IsVisible), $([int]$strip.ActualHeight) high" `
    ($onFolders -like 'Windows refused 4 of 4 changes to the tray icons (access denied), so grouped icons are not hidden. / Security software can block these changes: see *Antivirus* on the Troubleshooting page.' -and
     $settingsPage.Visibility -eq 'Visible' -and $strip.IsVisible -and $strip.ActualHeight -gt 20 -and (Strip) -eq $onFolders)
  $url = (T 'AppInfo').GetField('TroubleshootingUrl', $BF).GetValue($null)
  Check "its buttons: '$($retry.Content)' and '$($win.FindName('ProblemPage').Content)', which opens $url (not pressed here: that starts the browser)" `
    ($retry.Content -eq 'Try again' -and $win.FindName('ProblemPage').Content -eq 'Troubleshooting page' -and $url -like 'https://github.com/*/blob/main/docs/troubleshooting.md#antivirus')
  Raise $retry; Pump 1200; $again = Strip
  $script:refuse = $null; Raise $retry; Pump 1500
  Check "'Try again' while Windows still refuses leaves the strip as it is ($($again -eq $onFolders)); once Windows lets the changes through it is gone: '$(Strip)'; switches: $(Switches)" `
    ($again -eq $onFolders -and (Strip) -eq 'hidden' -and (Switches) -eq 'chat=0 mail=0 mail2=0 other=1 sync=0')
  # not only the button: any later pass that gets through clears it
  $fo.Items.RemoveAt(1); $script:refuse = '*'; Call (M $mgrT 'Changed') $win @() | Out-Null; Pump 900; $back = Strip
  $script:refuse = $null; $nb = $win.FindName('NamesBox'); $nb.IsChecked = -not $nb.IsChecked; Raise $nb; Pump 1200
  Check "an icon leaves its folder and Windows refuses: '$back'; after the next change made in the window: '$(Strip)'; switches: $(Switches)" `
    ($back -like 'Windows refused 1 of 1 change to the tray icons (access denied), so icons could not be put back in the tray. / Security software*' -and (Strip) -eq 'hidden' -and (Switches) -eq 'chat=1 mail=0 mail2=0 other=1 sync=0')

  # the arrow's box: refused, it goes back to how Windows has the arrow, and the strip says why
  $cbx = $win.FindName('ChevronBox'); $status = $win.FindName('StatusLine')
  $script:refuse = '*\TrayNotify'; $cbx.IsChecked = $true; Raise $cbx; Pump 900
  $a1 = "box=$($cbx.IsChecked) arrow off=$($isHidden.GetValue($null)) setting=$($cfg.HideChevron)"; $t1 = Strip
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-refused-arrow.png')
  $script:refuse = $null; Raise $retry; Pump 1200
  $a2 = "box=$($cbx.IsChecked) arrow off=$($isHidden.GetValue($null)) setting=$($cfg.HideChevron) saved=$((Get-Content $settings -Raw | ConvertFrom-Json).HideChevron)"
  Check "the ^ arrow box ticked and refused: [$a1] '$t1' (status line: '$($status.Text)'); 'Try again' once Windows lets it through: [$a2], strip '$(Strip)'" `
    ($a1 -eq 'box=False arrow off=False setting=False' -and $t1 -like 'Windows refused to switch its ^ arrow off (access denied), so the arrow still shows. / Security software*' -and $status.Text -eq '' -and
     $a2 -eq 'box=True arrow off=True setting=True saved=True' -and (Strip) -eq 'hidden')
  $script:refuse = '*\TrayNotify'; $cbx.IsChecked = $false; Raise $cbx; Pump 900
  $a3 = "box=$($cbx.IsChecked) arrow off=$($isHidden.GetValue($null)) setting=$($cfg.HideChevron)"; $t3 = Strip
  # switched on in Windows' own settings meanwhile: what was asked for has happened, so there is nothing left to say
  Set-ItemProperty -Path "HKCU:\$testKey\TrayNotify" -Name SystemTrayChevronVisibility -Value 1
  [void](M $mgrT 'ShowProblems').Invoke($win, @()); [void](M $mgrT 'ShowChevron').Invoke($win, @())
  Check "unticked and refused: [$a3] '$t3'; the arrow switched on in Windows itself meanwhile: strip '$(Strip)', arrow off=$($isHidden.GetValue($null))" `
    ($a3 -eq 'box=True arrow off=True setting=True' -and $t3 -like 'Windows refused to switch its ^ arrow on (access denied), so the arrow is still hidden. / Security software*' -and (Strip) -eq 'hidden' -and -not $isHidden.GetValue($null))
  $script:refuse = $null; $cbx.IsChecked = $false; Raise $cbx; Pump 700

  # a save that fails is said in the same strip, also while the Settings page is the one showing
  $notAFolder = Join-Path $dataDir 'not-a-folder.txt'; Set-Content $notAFolder 'a file where the settings folder should be'
  $cfgT.GetField('DirOverride', $BF).SetValue($null, (Join-Path $notAFolder 'TrayFolders'))
  $nb.IsChecked = -not $nb.IsChecked; Raise $nb; Pump 1200
  $t4 = Strip; $shown4 = "$($settingsPage.Visibility)/$($foldersPage.Visibility)"
  $cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
  Raise $retry; Pump 1200
  $savedNames = (Get-Content $settings -Raw | ConvertFrom-Json).ShowNames
  Check "a save that fails, seen from the Settings page ($shown4): '$t4'; 'Try again' with the folder back: strip '$(Strip)', saved names=$savedNames (setting $($cfg.ShowNames))" `
    ($shown4 -eq 'Visible/Collapsed' -and $t4 -like 'Your folders and settings could not be saved to *settings.json and will be lost when the app closes: * / Security software*' -and (Strip) -eq 'hidden' -and $savedNames -eq $cfg.ShowNames)
}
finally {
  # nothing of the app may write a tray switch once the real records are within its reach again
  if ($win) { $win.Close() }
  $script:refuse = $null; $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
  $cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
  $refuseF.SetValue($null, $guard); $rootF.SetValue($null, $realRoot)
}

# ---------- I. the settings file: an older version of the app rewrote it, or it is damaged ----------
"== I. the settings file after an older version, and a damaged one"
# All of it happens in the test settings folder. Files are put there as this version, version 0.1.0 or a newer one
# would have written them, and AppConfig.Load reads them the way the app's start does. The folders hold made-up
# apps and nothing here goes over the tray icons, so no tray switch is touched.
$backupFile = Join-Path $dataDir 'settings.backup.json'
$load = M $cfgT 'Load'; $noticeP = $cfgT.GetProperty('LoadNotice', $BF); $saveErrorP = $cfgT.GetProperty('SaveError', $BF)
function Put-Files($main, $backup) {   # the settings folder with just these two files in it ($null: no such file), and nothing said yet
  Get-ChildItem $dataDir -Filter 'settings*' | Remove-Item -Force
  if ($null -ne $main) { [IO.File]::WriteAllText($settings, $main) }
  if ($null -ne $backup) { [IO.File]::WriteAllText($backupFile, $backup) }
  $noticeP.SetValue($null, $null); $cfgT.GetField('_unreadInPlace', $BF).SetValue($null, $false)
}
function Files { (Get-ChildItem $dataDir -Filter 'settings*' | ForEach-Object { $_.Name -replace '\d{8}-\d{6}', 'DATE-TIME' } | Sort-Object) -join ' ' }
function Said { "$($noticeP.GetValue($null))" -replace [regex]::Escape($dataDir), '<test folder>' -replace '\d{8}-\d{6}', 'DATE-TIME' }
function As-Json($c) { [System.Text.Json.JsonSerializer]::Serialize($c, $cfgT) }
function Old-Load($text) { Call (M $cfgT 'Tidy') ([System.Text.Json.JsonSerializer]::Deserialize($text, $cfgT)) @() }   # how the app read a settings file until now
function Example-App($key, $name, $hide = $false) {
  $it = [Activator]::CreateInstance($itemT); $it.RegKey = $key; $it.ExePath = "C:\Apps\Example $name\$($name.ToLower()).exe"; $it.Title = "Example $name"; $it.HideWhenClosed = $hide; $it
}
# the folders with their icons, then the options. '(hidden)', '*' (left out while its app is closed) and the options from 'style' on are not known to version 0.1.0
function Describe($c) {
  $fs = (@($c.Folders) | ForEach-Object { "$($_.Name)$(if ($_.Hidden) { '(hidden)' })[" + ((@($_.Items) | ForEach-Object { "$($_.RegKey)$(if ($_.HideWhenClosed) { '*' })" }) -join ' ') + ']' }) -join ' '
  "$fs | hover=$($c.OpenOnHover) size=$($c.IconSize) style=$($c.FolderIconStyle)/$($c.FolderIconColor) popup=$($c.FlyoutTheme) own=$($c.ThemeColor) behind=$($c.IconBackground) arrow=$($c.HideChevron) closed=$($c.HideClosedApps) number=$($c.SchemaVersion)"
}

# what this version saves: three folders, and options that version 0.1.0 does not have
Put-Files $null $null
$mine = [Activator]::CreateInstance($cfgT)
$mine.Theme = 'forest'; $mine.FlyoutTheme = 'rose'; $mine.ThemeColor = '#16324F'; $mine.IconBackground = 'none'; $mine.FolderIconStyle = 'color'; $mine.FolderIconColor = '#336699'
$mine.HideChevron = $true; $mine.HideClosedApps = $true
$f = (Call (M $cfgT 'AddFolder') $mine @('Chat')); $f.Id = 'f1'; $f.Hidden = $true; $f.Items.Add((Example-App 'k1' 'Chat')); $f.Items.Add((Example-App 'k2' 'Mail' $true))
$f = (Call (M $cfgT 'AddFolder') $mine @('Tools')); $f.Id = 'f2'; $f.Icon = 'builtin:star'; $f.Items.Add((Example-App 'k3' 'Sync' $true))
$f = (Call (M $cfgT 'AddFolder') $mine @('Gone')); $f.Id = 'f3'; $f.Items.Add((Example-App 'k4' 'Notes'))
$mine.Save()
$mineText = Get-Content $settings -Raw; $mineIs = Describe $mine
Check "a save writes the settings and a second copy of them: [$(Files)], the two the same: $($mineText -ceq (Get-Content $backupFile -Raw)); the file carries the number $(($mineText | ConvertFrom-Json).SchemaVersion)" `
  ((Files) -eq 'settings.backup.json settings.json' -and $mineText -ceq (Get-Content $backupFile -Raw) -and ($mineText | ConvertFrom-Json).SchemaVersion -eq 2 -and
   $mineIs -eq 'Chat(hidden)[k1 k2*] Tools[k3*] Gone[k4] | hover=True size=16 style=color/#336699 popup=rose own=#16324F behind=none arrow=True closed=True number=2')

# The same settings after version 0.1.0 ran: there the user renamed a folder, moved two icons to other folders,
# removed a folder, made a new one and changed two options. It saved only what it knows.
$v010 = @'
{
  "Folders": [
    { "Id": "f1", "Name": "Messages", "Uid": 100, "Icon": "", "Items": [
        { "RegKey": "k1", "ExePath": "C:\\Apps\\Example Chat\\chat.exe", "Title": "Example Chat" },
        { "RegKey": "k3", "ExePath": "C:\\Apps\\Example Sync\\sync.exe", "Title": "Example Sync" } ] },
    { "Id": "f2", "Name": "Tools", "Uid": 101, "Icon": "builtin:star", "Items": [
        { "RegKey": "k2", "ExePath": "C:\\Apps\\Example Mail\\mail.exe", "Title": "Example Mail" } ] },
    { "Id": "f9", "Name": "New", "Uid": 103, "Icon": "", "Items": [
        { "RegKey": "k5", "ExePath": "C:\\Apps\\Example Radio\\radio.exe", "Title": "Example Radio" } ] }
  ],
  "OpenOnHover": false, "HideGrouped": true, "RestoreOnExit": true, "NextUid": 104,
  "Theme": "forest", "Accent": "", "IconSize": 24, "Columns": 0, "ShowNames": false, "FolderIconStyle": "tile",
  "HoverDelayMs": 170, "CloseAfterClick": true,
  "LearnedNames": { "k1": [ "Example Chat*" ] }, "HiddenKeys": [ "k1", "k2", "k3", "k5" ], "ClickLayouts": {}
}
'@

# files that need nothing: they load as they always did, nothing is said, nothing in the folder changes
$unnumbered = $mineText -replace '(?m)^ *"SchemaVersion": \d+,\r?\n', ''
$same = foreach ($case in @(@('version 0.1.0, no backup', $v010, $null), @('this version from before files carried a number, no backup', $unnumbered, $null), @('this version, with its backup', $mineText, $mineText))) {
  Put-Files $case[1] $case[2]; $before = Files
  $got = Call $load $null @()
  $ok = (As-Json $got) -ceq (As-Json (Old-Load $case[1])) -and (Said) -eq '' -and (Files) -eq $before -and (Get-Content $settings -Raw) -ceq $case[1]
  "$($case[0]): $(if ($ok) { 'the same' } else { 'DIFFERENT' })"
}
Check "settings files that need nothing load as they did until now, with nothing said and nothing changed in the folder: $($same -join '; ')" `
  (@($same | Where-Object { $_ -like '*: the same' }).Count -eq 3 -and $unnumbered -notmatch 'SchemaVersion' -and $unnumbered -match '"FlyoutTheme": "rose"')

# a file from a newer version: what this one does not know goes through a load, a change and a save
$newer = @'
{ "SchemaVersion": 3, "Sounds": { "Open": "pop", "Volume": 0.5 }, "Pinned": [ "k1", "k2" ], "OpenOnHover": false, "IconSize": 24,
  "Folders": [ { "Id": "f1", "Name": "Chat", "Uid": 100, "Hidden": true, "Glow": "soft",
      "Items": [ { "RegKey": "k1", "ExePath": "C:\\Apps\\Example Chat\\chat.exe", "Title": "Example Chat", "HideWhenClosed": true, "Badge": { "Count": 3 } } ] } ] }
'@
Put-Files $newer $null
$c = Call $load $null @(); $c.ShowNames = $true; $c.Folders[0].Name = 'Talk'; $c.Save()
$w = Get-Content $settings -Raw | ConvertFrom-Json; $b = Get-Content $backupFile -Raw | ConvertFrom-Json
Check "settings a newer version wrote are kept: Sounds=$($w.Sounds.Open)/$($w.Sounds.Volume), Pinned=$($w.Pinned -join ','), the folder's Glow=$($w.Folders[0].Glow), the icon's Badge=$($w.Folders[0].Items[0].Badge.Count), the file's number $($w.SchemaVersion); in the backup too: $($b.Sounds.Open), $($b.Folders[0].Glow)" `
  ($w.Sounds.Open -eq 'pop' -and $w.Sounds.Volume -eq 0.5 -and ($w.Pinned -join ',') -eq 'k1,k2' -and $w.Folders[0].Glow -eq 'soft' -and $w.Folders[0].Items[0].Badge.Count -eq 3 -and $w.SchemaVersion -eq 3 -and
   $b.Sounds.Open -eq 'pop' -and $b.Folders[0].Glow -eq 'soft' -and $b.Folders[0].Items[0].Badge.Count -eq 3)
Check "what this version does know in that file is read and changed as usual: hover=$($w.OpenOnHover) size=$($w.IconSize) hidden=$($w.Folders[0].Hidden) left out when closed=$($w.Folders[0].Items[0].HideWhenClosed); changed here: names=$($w.ShowNames), folder '$($w.Folders[0].Name)'; nothing said: '$(Said)'" `
  ($w.OpenOnHover -eq $false -and $w.IconSize -eq 24 -and $w.Folders[0].Hidden -eq $true -and $w.Folders[0].Items[0].HideWhenClosed -eq $true -and $w.ShowNames -eq $true -and $w.Folders[0].Name -eq 'Talk' -and (Said) -eq '')

# version 0.1.0 rewrote the settings, and this version's last save is in the backup
Put-Files $v010 $mineText
$alone = Describe (Old-Load $v010)
$c = Call $load $null @(); $merged = Describe $c; $said = Said
Check "version 0.1.0 rewrote the settings. Read alone they are: $alone. With the backup: $merged" `
  ($alone -eq 'Messages[k1 k3] Tools[k2] New[k5] | hover=False size=24 style=tile/ popup= own= behind= arrow=False closed=False number=2' -and
   $merged -eq 'Messages(hidden)[k1 k3*] Tools[k2*] New[k5] | hover=False size=24 style=tile/#336699 popup=rose own=#16324F behind=none arrow=True closed=True number=2')
Check "the window is given this to say: '$said'; reading wrote nothing: [$(Files)], settings.json still as version 0.1.0 left it: $((Get-Content $settings -Raw) -ceq $v010)" `
  ($said -eq 'An older version of Tray Folders rewrote the settings. Options it does not know were put back from the backup.' -and (Files) -eq 'settings.backup.json settings.json' -and (Get-Content $settings -Raw) -ceq $v010)
$c.Save(); $noticeP.SetValue($null, $null)
$twins = (Get-Content $settings -Raw) -ceq (Get-Content $backupFile -Raw)
$again = Call $load $null @()
Check "the next save puts the result into both files (the same: $twins), and the start after that has nothing to put back and nothing to say: $(if ((Describe $again) -eq $merged) { 'the same settings' } else { Describe $again }), '$(Said)'" `
  ($twins -and (Describe $again) -eq $merged -and (Said) -eq '' -and (As-Json $again) -ceq (As-Json $c))

# a folder without an id is matched by its name; what comes from the backup is tidied like any settings file
$noIds = '{ "Folders": [ { "Name": "Tools", "Uid": 101, "Items": [ { "RegKey": "k3", "ExePath": "C:\\Apps\\Example Sync\\sync.exe", "Title": "Example Sync" } ] }, { "Name": "Other", "Uid": 102, "Items": [] } ], "IconSize": 20 }'
$byHand = '{ "SchemaVersion": 2, "IconSize": 32, "FlyoutTheme": "no such theme", "IconBackground": "zzz", "HideClosedApps": true, "Folders": [ { "Id": "t1", "Name": "Tools", "Hidden": true, "Items": [ { "RegKey": "k3", "HideWhenClosed": true } ] } ] }'
Put-Files $noIds $byHand; $c = Call $load $null @()
Check "folders without an id are matched by name, and nonsense in the backup is brought back as in any settings file: $(Describe $c); the folder has its id again: '$($c.Folders[0].Id)'" `
  ((Describe $c) -eq 'Tools(hidden)[k3*] Other[] | hover=True size=20 style=tile/ popup= own= behind= arrow=False closed=True number=2' -and $c.Folders[0].Id -eq 't1')
# a backup that is of no use (cut short, a value of the wrong kind, not settings at all, no higher number) changes nothing
$r = foreach ($bad in '{ "SchemaVersion": 2, "HideChevron": tru', '{ "SchemaVersion": 2, "HideChevron": "yes" }', '[ 2 ]', '{ "HideChevron": true }') {
  Put-Files $v010 $bad; $c = Call $load $null @(); "$((As-Json $c) -ceq (As-Json (Old-Load $v010)))/'$(Said)'"
}
Check "a backup that cannot be used, or is no newer than the settings file, leaves the settings as the file has them, with nothing said: $($r -join ' ')" (($r -join ' ') -eq "True/'' True/'' True/'' True/''")

# a damaged settings file is moved aside and never written over; the backup is used
$typo = "{`n  `"Folders`": [],`n  `"IconSize`": big`n}`n"
Put-Files $typo $mineText
$c = Call $load $null @(); $said = Said; $files = Files
$kept = Get-ChildItem $dataDir -Filter 'settings.broken-*' | Select-Object -First 1
Check "a settings file with a mistake in line 3, and a good backup: '$said'; in the folder: [$files]; loaded: $(if ((Describe $c) -eq $mineIs) { 'what the backup holds' } else { Describe $c })" `
  ($said -eq 'The settings file is damaged (line 3) and could not be read. Your folders and options were loaded from the backup. The file was kept as <test folder>\settings.broken-DATE-TIME.json.' -and
   $files -eq 'settings.backup.json settings.broken-DATE-TIME.json' -and (As-Json $c) -ceq (As-Json (Old-Load $mineText)))
$c.Save()
Check "the next save writes a new settings.json and leaves the damaged file as it was: [$(Files)], untouched: $((Get-Content $kept.FullName -Raw) -ceq $typo)" `
  ((Files) -eq 'settings.backup.json settings.broken-DATE-TIME.json settings.json' -and (Get-Content $kept.FullName -Raw) -ceq $typo -and $null -eq $saveErrorP.GetValue($null))
$kinds = [ordered]@{ 'empty' = ''; 'cut short' = $mineText.Substring(0, 200); 'no settings in it' = 'null'; 'a value of the wrong kind' = '{ "Folders": 5 }' }
$r = foreach ($k in $kinds.Keys) {
  Put-Files $kinds[$k] $null; $c = Call $load $null @()
  $ok = $c.Folders.Count -eq 0 -and (Files) -eq 'settings.broken-DATE-TIME.json' -and
        (Said) -like 'The settings file is damaged* and could not be read. There is no backup to use, so the app starts with no folders. The file was kept as <test folder>\settings.broken-DATE-TIME.json.'
  "$k`: $(if ($ok) { 'kept' } else { "NOT as expected ($($c.Folders.Count) folders, [$(Files)], '$(Said)')" })"
}
Check "damaged without a backup: the app starts with no folders, the file is kept, and the window is told ('$(Said)'): $($r -join '; ')" (@($r | Where-Object { $_ -like '*: kept' }).Count -eq 4)
Put-Files '' $null; [void](Call $load $null @()); [IO.File]::WriteAllText($settings, 'null'); [void](Call $load $null @())
Check "two damaged files within the same second are both kept: [$(Files)]" (@(Get-ChildItem $dataDir -Filter 'settings.broken-*').Count -eq 2 -and -not (Test-Path $settings))

# the settings file is gone and the backup is not; and neither is there (a first start)
Put-Files $null $mineText; $c = Call $load $null @()
Check "no settings file, but a backup: '$(Said)'; loaded: $(if ((Describe $c) -eq $mineIs) { 'what the backup holds' } else { Describe $c }); in the folder: [$(Files)]" `
  ((Said) -eq 'The settings file was missing. Your folders and options were loaded from the backup.' -and (As-Json $c) -ceq (As-Json (Old-Load $mineText)) -and (Files) -eq 'settings.backup.json')
Put-Files $null $null; $c = Call $load $null @()
Check "neither file, as at a first start: $($c.Folders.Count) folders, nothing said: '$(Said)', nothing written: [$(Files)]" ($c.Folders.Count -eq 0 -and (Said) -eq '' -and (Files) -eq '')

# the backup is needed and cannot be read: it may be the last copy of the folders, so it is moved aside, never written over
$cut = $mineText.Substring(0, 200)
Put-Files $null $cut; $c = Call $load $null @(); $said = Said; $files = Files
$c.Save(); $kept = Get-ChildItem $dataDir -Filter 'settings.backup.broken-*' | Select-Object -First 1
Check "no settings file, and a backup cut short: '$said'; $($c.Folders.Count) folders, card seen=$($c.SeenIntro); in the folder: [$files]; after the next save: [$(Files)], the backup kept as it was: $($kept -and (Get-Content $kept.FullName -Raw) -ceq $cut)" `
  ($said -eq 'The settings file was missing, and its backup could not be read, so the app starts with no folders. The backup was kept as <test folder>\settings.backup.broken-DATE-TIME.json.' -and
   $c.Folders.Count -eq 0 -and $c.SeenIntro -and $files -eq 'settings.backup.broken-DATE-TIME.json' -and
   (Files) -eq 'settings.backup.broken-DATE-TIME.json settings.backup.json settings.json' -and (Get-Content $kept.FullName -Raw) -ceq $cut)
Put-Files $typo '{ "SchemaVersion": 2, "Folders": 5 }'; $c = Call $load $null @()
Check "a damaged settings file, and a backup that cannot be used either: '$(Said)'; $($c.Folders.Count) folders; in the folder: [$(Files)]" `
  ((Said) -eq 'The settings file is damaged (line 3) and could not be read. Its backup could not be read either, so the app starts with no folders. The file was kept as <test folder>\settings.broken-DATE-TIME.json. The backup was kept as <test folder>\settings.backup.broken-DATE-TIME.json.' -and
   $c.Folders.Count -eq 0 -and (Files) -eq 'settings.backup.broken-DATE-TIME.json settings.broken-DATE-TIME.json')

# a settings file that can be neither read nor moved aside (another program holds it): no save may write over it
Put-Files $v010 $mineText
$hold = [IO.File]::Open($settings, 'Open', 'ReadWrite', 'None')
try {
  $c = Call $load $null @(); $said = Said
  $c.ShowNames = $true; $c.Save(); $err = $saveErrorP.GetValue($null); $files = Files
} finally { $hold.Close() }
$untouched = (Get-Content $settings -Raw) -ceq $v010 -and (Get-Content $backupFile -Raw) -ceq $mineText
Check "a settings file held by another program: '$said'; a save then fails with: '$err'; in the folder: [$files], both files untouched: $untouched" `
  ($said -like 'The settings file could not be read: * Your folders and options were loaded from the backup. Windows refused to move the file out of the way, so it is left as it is and changes made now are not saved.' -and
   $err -eq 'the settings file that is there could not be read, and Windows refuses to move it out of the way.' -and $files -eq 'settings.backup.json settings.json' -and $untouched)
$c.Save(); $kept = Get-ChildItem $dataDir -Filter 'settings.broken-*' | Select-Object -First 1
Check "once the file is let go, the next save moves it aside whole and then saves: [$(Files)], the file kept as it was: $((Get-Content $kept.FullName -Raw) -ceq $v010), error '$($saveErrorP.GetValue($null))', saved names=$((Get-Content $settings -Raw | ConvertFrom-Json).ShowNames); said: '$(Said)'" `
  ((Files) -eq 'settings.backup.json settings.broken-DATE-TIME.json settings.json' -and (Get-Content $kept.FullName -Raw) -ceq $v010 -and $null -eq $saveErrorP.GetValue($null) -and (Get-Content $settings -Raw | ConvertFrom-Json).ShowNames -eq $true -and
   (Said) -eq 'The settings file could not be read when the app started. It was kept as <test folder>\settings.broken-DATE-TIME.json, and changes are saved again.')

# another program holds a file for a moment while the app saves (a scan, a sync): the save waits for it and gets through.
# The file is let go by a timer of .NET's own, after 120 ms, while the save is under way.
$r = foreach ($what in 'settings.json.tmp', 'settings.json') {
  Put-Files $null $null; $c = [Activator]::CreateInstance($cfgT); $c.Save(); $c.ShowNames = $true
  $held = [IO.File]::Open((Join-Path $dataDir $what), 'OpenOrCreate', 'ReadWrite', 'Read')
  $cts = [System.Threading.CancellationTokenSource]::new()
  [void]$cts.Token.Register([Delegate]::CreateDelegate([Action], $held, $held.GetType().GetMethod('Close', [Type[]]@())))
  $sw = [System.Diagnostics.Stopwatch]::StartNew(); $cts.CancelAfter(120); $c.Save(); $ms = $sw.ElapsedMilliseconds
  $cts.Dispose(); $held.Dispose()
  "$what held: saved after $ms ms, error '$($saveErrorP.GetValue($null))', names saved=$((Get-Content $settings -Raw | ConvertFrom-Json).ShowNames), backup the same=$((Get-Content $settings -Raw) -ceq (Get-Content $backupFile -Raw)), in the folder: [$(Files)]"
}
Check "a file held by another program for a moment: $($r -join '; ')" `
  (@($r | Where-Object { $_ -match "held: saved after (\d+) ms, error '', names saved=True, backup the same=True, in the folder: \[settings\.backup\.json settings\.json\]$" -and [int]$Matches[1] -ge 100 }).Count -eq 2)
Put-Files $null $null

# the window says it in a strip of its own, above both pages, until OK is pressed
Put-Files $v010 $mineText
$c = Call $load $null @(); $c.HideGrouped = $false; $c.HideChevron = $false; $c.HiddenKeys.Clear(); $c.Theme = 'light'   # made-up apps, and nothing to hide or put back
Set-Config $c; Call $apply $null @($c) | Out-Null
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
try {
  $win.Show(); Pump 2000
  $strip = $win.FindName('NoticeStrip'); $ntext = $win.FindName('NoticeText'); $okButton = $win.FindName('NoticeOk')
  $onFolders = "$($strip.Visibility): $($ntext.Text)"
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-notice-folders.png')
  Call $select $win @($null, $true) | Out-Null; Pump 600
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-notice-settings.png')
  Check "the window after version 0.1.0 rewrote the settings, on the Folders page: '$onFolders'; on the Settings page ($($win.FindName('SettingsPage').Visibility)) the strip is in view: $($strip.IsVisible), $([int]$strip.ActualHeight) high, with the button '$($okButton.Content)'" `
    ($onFolders -eq 'Visible: An older version of Tray Folders rewrote the settings. Options it does not know were put back from the backup.' -and
     $win.FindName('SettingsPage').Visibility -eq 'Visible' -and $strip.IsVisible -and $strip.ActualHeight -gt 20 -and $okButton.Content -eq 'OK')
  Raise $okButton; Pump 300; $gone = "$($strip.Visibility), '$(Said)'"
  Call (M $mgrT 'Reload') $win @() | Out-Null; Pump 1200
  Check "OK puts it away: $gone; it stays away when the window reads everything again: $($strip.Visibility)" ($gone -eq "Collapsed, ''" -and $strip.Visibility -eq 'Collapsed')
}
finally {
  $win.Close(); $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
  Put-Files $null $null
}

# ---------- J. a first start, a run that was killed, and the way back ----------
"== J. a first start, a run that was killed, and the way back"
# Made-up icon records under the test key again, as in part H, and the settings in the test folder. A kill itself
# cannot be staged (the app never runs here). What is checked is what the settings file and the switches hold at the
# moment a kill would strike, and what the next start and "Put all icons back now" make of that.
$noteExit = M $appT 'NoteLastExit'; $markClean = M $appT 'MarkCleanExit'; $startNoticeP = $appT.GetProperty('StartNotice', $BF)
function Saved { Get-Content $settings -Raw | ConvertFrom-Json }
function Saved-Keys { (@((Saved).HiddenKeys) | Sort-Object) -join ' ' }
# the first steps of the app's start: the settings are in place, and the last exit is looked at
function Started($c) { Set-Config $c; Call $apply $null @($c) | Out-Null; $startNoticeP.SetValue($null, $null); Call $noteExit $null @() | Out-Null }
function New-Window {
  $w = [Activator]::CreateInstance($mgrT); $w.WindowStartupLocation = 'Manual'; $w.Left = -30000; $w.Top = -30000
  $w.ShowInTaskbar = $false; $w.ShowActivated = $false; $w.WindowStyle = 'ToolWindow'; $w.Show(); Pump 2000; $w
}
Remove-Item -LiteralPath "HKCU:\$fakeRoot" -Recurse -Force -ErrorAction SilentlyContinue
New-Record 'mail' 'Example Mail' 1; New-Record 'mail2' 'Example Mail' 2; New-Record 'chat' 'Example Chat' 1; New-Record 'sync' 'Example Sync' 1; New-Record 'other' 'Example Other' 1
[void]$setArrow.Invoke($null, @($false, 'test start', $false))
$rootF.SetValue($null, $fakeRoot); $refuseF.SetValue($null, $refuser); $script:refuse = $null
$win = $null
try {
  if ($rootF.GetValue($null) -ne $fakeRoot) { throw 'the icon records could not be pointed at the test key: stopping before anything is written' }

  # a first start: no settings file yet. The Folders page has a card that says what the app changes in Windows
  Put-Files $null $null
  $c = Call $load $null @(); $c.Theme = 'light'
  $c.Language = 'en'   # make visible label checks independent of the test PC
  $fresh = "card seen=$($c.SeenIntro) left properly=$($c.CleanExit)"
  Started $c
  $win = New-Window
  $tour = $win.FindName('Tour')
  Check "new settings open the tour and enable only the update check" ($tour.IsVisible -and $c.CheckUpdates -and -not $c.AutoGroupNew)
  Raise $win.FindName('TourNext'); Pump 250
  Check "the tour points to New folder without creating one" ($win.FindName('TourRing').Data -and $c.Folders.Count -eq 0)
  Raise $win.FindName('TourSkip'); Pump 250
  Check "skipping persists and keeps the tray unchanged" (-not $tour.IsVisible -and (Saved).SeenIntro -and $c.Folders.Count -eq 0)
  Raise $win.FindName('ReplayTour'); Pump 250
  Check "the tour can be replayed" ($tour.IsVisible)
  Raise $win.FindName('TourSkip')
  Raise $win.FindName('WindowsChanges'); Pump 300
  $card = $win.FindName('IntroCard'); $lines = @($win.FindName('IntroText').Text -split "`n"); $undo = $win.FindName('IntroUndo').Text
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-first-start.png')
  Check "a first start (no settings file): [$fresh]; the Folders page ($($win.FindName('FoldersPage').Visibility)) has the card in view ($($card.IsVisible), $([int]$card.ActualHeight) high) with $($lines.Count) lines on what the app changes: $(($lines | ForEach-Object { "'$_'" }) -join ' ')" `
    ($fresh -eq 'card seen=False left properly=True' -and $card.IsVisible -and $card.ActualHeight -gt 60 -and $lines.Count -eq 4 -and
     $lines[0] -like '*icons you put in a folder are switched to hidden and each folder''s own icon is switched to shown.' -and
     $lines[1] -like '*a hidden stand-in for the taskbar''s window stays in front of the taskbar*untick *Show icons as their apps draw them now* on the Settings page.' -and
     $lines[2] -like '*Windows'' ^ arrow is switched off while the app runs.' -and $lines[3] -like '*the app is added to the programs that start with Windows.')
  # Exit switches the arrow on whatever that box says (App.ExitApp); the card names the box as the Settings page does
  $boxName = $win.FindName('RestoreBox').Content; $named = $undo.Contains([string][char]0x201C + $boxName + [char]0x201D)
  Check "the card says how that is undone: '$undo'; it names the box '$boxName' as the Settings page has it: $named" `
    ($undo -like 'To undo: Exit Tray Folders (the button at the top right of this window, or in a folder icon''s menu). That switches the arrow back on, takes the stand-in away, and puts the icons back too unless you unticked *Put the icons back in the tray when Tray Folders exits* on the Settings page. *Put all icons back now* on the Settings page puts both back without exiting. Last resort, if the app is gone while icons are still hidden: switch them on yourself in Windows under Settings * Personalization * Taskbar * Other system tray icons.' -and $named)
  $ok = $win.FindName('IntroOk'); Raise $ok; Pump 300
  $gone = "$($card.Visibility), saved as seen=$((Saved).SeenIntro)"
  Call (M $mgrT 'Reload') $win @() | Out-Null; Pump 1200; $again = "$($card.Visibility)"
  $win.Close(); $win = $null
  $c2 = Call $load $null @(); Started $c2
  $win = New-Window
  Check "'$($ok.Content)' puts the card away: $gone; it stays away when the window reads everything again ($again) and at the next start (seen=$($c2.SeenIntro), card $($win.FindName('IntroCard').Visibility))" `
    ($ok.Content -eq 'Got it' -and $gone -eq 'Collapsed, saved as seen=True' -and $again -eq 'Collapsed' -and $c2.SeenIntro -and $win.FindName('IntroCard').Visibility -eq 'Collapsed')
  $win.Close(); $win = $null
  Put-Files $v010 $null; $old = Call $load $null @()
  Check "settings from before the card existed (the file of version 0.1.0) count as having seen it and as left properly: seen=$($old.SeenIntro) left properly=$($old.CleanExit), nothing said: '$(Said)'" ($old.SeenIntro -and $old.CleanExit -and (Said) -eq '')

  # the mark for "left properly": off in the settings file while the app runs, on once it left the normal way
  Put-Files $null $null
  $c = Call $load $null @(); $c.Theme = 'light'; $c.SeenIntro = $true   # "Hide grouped icons from the tray" is on, as it is in the app
  $fo = (Call (M $cfgT 'AddFolder') $c @('Examples')); foreach ($n in 'mail', 'chat', 'sync') { $fo.Items.Add((Example-Item $n)) }
  Started $c; $m1 = "$((Saved).CleanExit)"
  Call $markClean $null @() | Out-Null; $m2 = "$((Saved).CleanExit)"
  Started $c; $m3 = "$((Saved).CleanExit), said '$($startNoticeP.GetValue($null))'"
  Check "the mark in the settings file: while the app runs, left properly=$m1; after Exit or the end of the Windows session, $m2; at the start after that, $m3" `
    ($m1 -eq 'False' -and $m2 -eq 'True' -and $m3 -eq "False, said ''")
  # what a start says after a run that did not end properly and left this behind
  function Start-Says([string[]]$hidden, [bool]$arrowOff) {
    $t = [Activator]::CreateInstance($cfgT); $t.CleanExit = $false; $t.HideChevron = $arrowOff
    foreach ($h in $hidden) { $t.HiddenKeys.Add($h) }
    [void]$setArrow.Invoke($null, @($arrowOff, 'as the last run left it', $false))
    Started $t; "$($startNoticeP.GetValue($null))"
  }
  $v1 = Start-Says @('mail', 'chat') $true; $v2 = Start-Says @() $true; $v3 = Start-Says @() $false
  Check "a start after a run that did not end properly. It left icons hidden and the arrow off: '$v1'; only the arrow off: '$v2'; nothing: '$v3'" `
    ($v1 -like 'Last time Tray Folders did not close properly, so the grouped icons stayed hidden and Windows'' ^ arrow stayed off. It runs again now and your folders work as before. To put everything back in the tray instead, press *Put all icons back now* on the Settings page.' -and
     $v2 -like 'Last time Tray Folders did not close properly, so Windows'' ^ arrow stayed off. It runs again now*' -and $v3 -eq '')

  # The list of what the app hid goes into the settings file before any switch is flipped.
  # If it cannot be saved, nothing is hidden: no icon is hidden without a record of it.
  Started $c
  $notAFolder = Join-Path $dataDir 'not-a-folder.txt'; Set-Content $notAFolder 'a file where the settings folder should be'
  $cfgT.GetField('DirOverride', $BF).SetValue($null, (Join-Path $notAFolder 'TrayFolders'))
  Call $hide $null @() | Out-Null
  $p1 = Problem; $s1 = Switches; $k1 = Kept $c
  $cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
  Check "the list of hidden icons cannot be saved: '$p1'; nothing was hidden ($s1), nothing is remembered [$k1]" `
    ($p1 -eq '4 grouped icons were not hidden, because the list of hidden icons could not be saved first.' -and $s1 -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and $k1 -eq '')
  # an icon that Windows refuses to hide comes off the list again, in the file too
  $script:refuse = '*\chat'; Call $hide $null @() | Out-Null
  $p2 = Problem; $s2 = Switches; $k2 = "remembered [$(Kept $c)], saved [$(Saved-Keys)]"
  $script:refuse = $null; Call (M $appT 'RestoreIcons') $null @('a test') | Out-Null
  Check "one icon refused: '$p2' ($s2): $k2; put back for the next check: $(Switches), saved [$(Saved-Keys)]" `
    ($p2 -eq 'Windows refused 1 of 4 changes to the tray icons (access denied), so some grouped icons are not hidden.' -and $s2 -eq 'chat=1 mail=0 mail2=0 other=1 sync=0' -and
     $k2 -eq 'remembered [mail mail2 sync], saved [mail mail2 sync]' -and (Switches) -eq 'chat=1 mail=1 mail2=1 other=1 sync=1' -and (Saved-Keys) -eq '')
  # RefuseWrite is asked before each write of a switch: here it refuses nothing and notes what the saved file and the switches hold
  $script:seen = [System.Collections.ArrayList]::new(); $script:halfway = ''
  $killed = Join-Path $dataDir 'as-a-kill-leaves-it.json'
  $watcher = [Func[string, Exception]] { param($path)
    [void]$script:seen.Add("before the switch of '$(Split-Path $path -Leaf)': saved [$(Saved-Keys)], switches $(Switches)")
    # two icons are hidden, two are not yet: the settings file and the switches as a kill at this moment would leave them
    if ($script:seen.Count -eq 3) { Copy-Item -LiteralPath $settings -Destination $killed; $script:halfway = Switches }
  }
  $refuseF.SetValue($null, $watcher)
  Call $hide $null @() | Out-Null
  $refuseF.SetValue($null, $refuser)
  Check "the list is saved before the first switch is flipped: $($script:seen[0]); after all $($script:seen.Count) writes: $(Switches), remembered [$(Kept $c)], saved [$(Saved-Keys)], problem '$(Problem)'" `
    ("$($script:seen[0])".EndsWith(': saved [chat mail mail2 sync], switches chat=1 mail=1 mail2=1 other=1 sync=1') -and $script:seen.Count -eq 4 -and
     (Switches) -eq 'chat=0 mail=0 mail2=0 other=1 sync=0' -and (Kept $c) -eq 'chat mail mail2 sync' -and (Saved-Keys) -eq 'chat mail mail2 sync' -and $null -eq (Problem))

  # as if the app had been killed after the second of the four icons: the file and the switches as they were then
  foreach ($pair in $script:halfway -split ' ') { $name, $value = $pair -split '='; Set-ItemProperty -Path "HKCU:\$fakeRoot\$name" -Name IsPromoted -Value ([int]$value) }
  Put-Files (Get-Content $killed -Raw) $null
  $k = Call $load $null @()
  $found = "left properly=$($k.CleanExit), remembered [$(Kept $k)], switches $(Switches)"
  Started $k; $said = "$($startNoticeP.GetValue($null))"
  Check "killed with two of the four icons hidden. The next start finds: $found; and has this for the window: '$said'" `
    ($found -eq "left properly=False, remembered [chat mail mail2 sync], switches $script:halfway" -and @($script:halfway -split ' ' | Where-Object { $_ -like '*=0' }).Count -eq 2 -and
     $said -like 'Last time Tray Folders did not close properly, so the grouped icons stayed hidden. It runs again now and your folders work as before. To put everything back in the tray instead, press *Put all icons back now* on the Settings page.')
  Call $hide $null @() | Out-Null   # the start goes on: the folders work as before
  $noticeP.SetValue($null, 'A word about the settings file.')
  $win = New-Window
  $nstrip = $win.FindName('NoticeStrip'); $ntext = $win.FindName('NoticeText')
  $shown = "$($nstrip.Visibility): $($ntext.Text -replace "`n", ' / ')"
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-after-kill.png')
  Raise $win.FindName('NoticeOk'); Pump 300
  Check "the start goes on and hides the rest ($(Switches)); the window says it in its strip, after what there is to say about the settings file: $($shown -eq "Visible: A word about the settings file. / $said"); OK puts both away: $($nstrip.Visibility), '$($startNoticeP.GetValue($null))', '$(Said)'" `
    ((Switches) -eq 'chat=0 mail=0 mail2=0 other=1 sync=0' -and $shown -eq "Visible: A word about the settings file. / $said" -and $nstrip.Visibility -eq 'Collapsed' -and $null -eq $startNoticeP.GetValue($null) -and (Said) -eq '')

  # "Put all icons back now" on the Settings page: what --restore does, without leaving the app
  $k.HideChevron = $true; [void]$setArrow.Invoke($null, @($true, 'as the app keeps it', $false))
  [void](M $mgrT 'SyncOptions').Invoke($win, @())
  Call $select $win @($null, $true) | Out-Null; Pump 600
  $button = $win.FindName('PutBackButton'); $status = $win.FindName('PutBackStatus'); $hideBox = $win.FindName('HideBox'); $cbx = $win.FindName('ChevronBox')
  $strip = $win.FindName('ProblemStrip'); $ptext = $win.FindName('ProblemText')
  function Boxes { "hide box=$($hideBox.IsChecked) setting=$($k.HideGrouped), arrow off=$($isHidden.GetValue($null)) arrow box=$($cbx.IsChecked) setting=$($k.HideChevron)" }
  $b0 = "$(Switches), remembered [$(Kept $k)], $(Boxes), said: $($status.Visibility)"
  Raise $button; Pump 1500
  $b1 = "$(Switches), remembered [$(Kept $k)], $(Boxes)"; $t1 = $status.Text; $sv = Saved
  $status.BringIntoView(); Pump 400
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-settings-put-back.png')
  Check "'$($button.Content)' with [$b0]: afterwards [$b1]; saved: hide grouped=$($sv.HideGrouped) arrow=$($sv.HideChevron) hidden [$(Saved-Keys)]; the folder is kept ($($k.Folders[0].Items.Count) icons in '$($k.Folders[0].Name)'); strip '$(Strip)'" `
    ($button.Content -eq 'Put all icons back now' -and
     $b0 -eq 'chat=0 mail=0 mail2=0 other=1 sync=0, remembered [chat mail mail2 sync], hide box=True setting=True, arrow off=True arrow box=True setting=True, said: Collapsed' -and
     $b1 -eq 'chat=1 mail=1 mail2=1 other=1 sync=1, remembered [], hide box=False setting=False, arrow off=False arrow box=False setting=False' -and
     $sv.HideGrouped -eq $false -and $sv.HideChevron -eq $false -and (Saved-Keys) -eq '' -and $k.Folders[0].Items.Count -eq 3 -and (Strip) -eq 'hidden')
  Check "it says what it did, under the button ($($status.Visibility)): '$t1'" `
    ($status.IsVisible -and $t1 -like 'All grouped icons are set to show in the tray again. Windows'' ^ arrow is switched on again. They normally reappear within a few seconds. If one does not, sign out and in again. *Hide grouped icons from the tray* is unticked now, so they stay there. Tick it to hide them again.')
  # ticked again, the icons are hidden again; then the button while Windows refuses the changes
  $hideBox.IsChecked = $true; Raise $hideBox; Pump 1200; $cbx.IsChecked = $true; Raise $cbx; Pump 900
  $b2 = "$(Switches), remembered [$(Kept $k)], $(Boxes)"
  $script:refuse = '*'; Raise $button; Pump 1500
  $b3 = "$(Switches), remembered [$(Kept $k)], $(Boxes)"; $t3 = $status.Text; $strip3 = Strip
  Check "'Hide grouped icons' and the arrow's box ticked again: [$b2]. The button while Windows refuses: [$b3]; it says: '$t3'; the strip above the page: '$strip3'" `
    ($b2 -eq 'chat=0 mail=0 mail2=0 other=1 sync=0, remembered [chat mail mail2 sync], hide box=True setting=True, arrow off=True arrow box=True setting=True' -and
     $b3 -eq 'chat=0 mail=0 mail2=0 other=1 sync=0, remembered [chat mail mail2 sync], hide box=False setting=False, arrow off=True arrow box=True setting=True' -and
     $t3 -like 'Windows refused 4 of 4 changes to the tray icons (access denied), so icons could not be put back in the tray. Windows refused to switch its ^ arrow on (access denied), so the arrow is still hidden. Security software can block these changes: see *Antivirus* on the project''s Troubleshooting page. You can also switch them on yourself in Windows: Settings * Other system tray icons. *Hide grouped icons from the tray* is unticked now. *Try again* in the strip at the top tries once more.' -and
     $strip3 -like 'Windows refused 4 of 4 changes to the tray icons (access denied), so icons could not be put back in the tray. / Windows refused to switch its ^ arrow on (access denied), so the arrow is still hidden. / Security software*')
  $script:refuse = $null; Raise $win.FindName('ProblemRetry'); Pump 1500
  Check "'Try again' once Windows lets the changes through: [$(Switches), remembered [$(Kept $k)], $(Boxes)], strip '$(Strip)'" `
    ("$(Switches), remembered [$(Kept $k)], $(Boxes)" -eq 'chat=1 mail=1 mail2=1 other=1 sync=1, remembered [], hide box=False setting=False, arrow off=False arrow box=False setting=False' -and (Strip) -eq 'hidden')
}
finally {
  # nothing of the app may write a tray switch once the real records are within its reach again
  if ($win) { $win.Close() }
  $script:refuse = $null; $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
  $cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
  $refuseF.SetValue($null, $guard); $rootF.SetValue($null, $realRoot)
  $startNoticeP.SetValue($null, $null); $noticeP.SetValue($null, $null)
}

# ---------- K. security software is left alone ----------
"== K. security software is left alone"
# A fixed list of product names in the app (Categorizer.SecuritySoftware) says which icons these are. The paths are
# made up and do not exist, so only the file name, its two folders and the icon's title are compared.
$isSec = $catzT.GetMethod('IsSecuritySoftware', $BF, $null, [Type[]]@([string], [string]), $null)
$secYes = [ordered]@{ 'ESET' = 'C:\TrayFoldersTest\ESET\ESET Security\ecmds.exe|ESET Security'; 'AVG' = 'C:\TrayFoldersTest\AVG\Antivirus\AVGUI.exe|AVG Antivirus'
  'Kaspersky' = 'C:\TrayFoldersTest\Kaspersky Lab\Kaspersky 21\avpui.exe|'; 'Sophos' = 'C:\TrayFoldersTest\Sophos\Endpoint\SophosUI.exe|'
  'Windows Security' = 'C:\TrayFoldersTest\SecurityHealthSystray.exe|Windows Security notification icon'; 'Defender' = 'C:\TrayFoldersTest\Windows Defender\MSASCuiL.exe|' }
$secNo = [ordered]@{ 'preset' = 'C:\TrayFoldersTest\Presets\presetmanager.exe|Preset Manager'; 'avgas' = 'C:\TrayFoldersTest\Avgas\avgas.exe|Avgas Fuel Log'
  'reset' = 'C:\TrayFoldersTest\Tools\netreset.exe|Network Reset'; 'a password manager' = 'C:\TrayFoldersTest\1Password\1Password.exe|1Password'
  'a game launcher' = 'C:\TrayFoldersTest\Steam\steam.exe|Steam' }
function Sec($pair) { $p, $t = $pair -split '\|'; [bool](Call $isSec $null @($p, $t)) }
$found = @($secYes.Keys | Where-Object { Sec $secYes[$_] }); $wrong = @($secNo.Keys | Where-Object { Sec $secNo[$_] })
Check "security software found by name, at the start of a word or as a whole word: $($found -join ', ') ($($found.Count) of $($secYes.Count)); look-alikes and other apps taken for it: [$($wrong -join ', ')] (tried: $($secNo.Keys -join ', '))" `
  ($found.Count -eq $secYes.Count -and $wrong.Count -eq 0)

# Auto-group leaves it in the tray, also when the user's own list or a downloaded one puts it in a category
$icons = [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($entT))
foreach ($x in @(@('k1', 'C:\TrayFoldersTest\Steam\steam.exe', 'Steam'), @('k2', 'C:\TrayFoldersTest\Epic Games\EpicGamesLauncher.exe', 'Epic Games Launcher'),
                 @('k3', 'C:\TrayFoldersTest\ESET\ESET Security\ecmds.exe', 'ESET Security'), @('k4', 'C:\TrayFoldersTest\Sophos\Endpoint\SophosUI.exe', 'Sophos Endpoint'),
                 @('k5', 'C:\TrayFoldersTest\Kaspersky Lab\avpui.exe', 'Kaspersky'), @('k6', 'C:\TrayFoldersTest\1Password\1Password.exe', '1Password'),
                 @('k7', 'C:\TrayFoldersTest\Bitwarden\Bitwarden.exe', 'Bitwarden'))) { $icons.Add((Reg-Entry $x[0] $x[1] $x[2])) }
$noFolders = [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($folderT))
$planM = M $catzT 'Plan'
function Plan-Text { $p = Call $planM $null @($icons, $noFolders)
  ((@($p.Folders) | ForEach-Object { "$($_.Folder)[" + ((@($_.Icons) | ForEach-Object Title) -join ', ') + ']' }) -join ' ') + ' left[' + ((@($p.Left) | ForEach-Object Title) -join ', ') + ']' }
$wantPlan = 'Security[1Password, Bitwarden] Games[Steam, Epic Games Launcher] left[ESET Security, Sophos Endpoint, Kaspersky]'
$plain = Plan-Text
Check "Auto-group with three antivirus icons, two password managers and two game launchers: $plain" ($plain -eq $wantPlan)
$downloaded = Join-Path $dataDir 'categories.json'
$fetched = Get-Content (Join-Path $PSScriptRoot '..\TrayFolders\categories.json') -Raw | ConvertFrom-Json
$fetched.updated = '2099-01-01'; $fetched.categories[0].apps += @('eset', 'sophos', 'kaspersky'); $fetched.leaveAlone = @($fetched.leaveAlone | Where-Object { $_ -notin 'eset', '=eset', 'sophos', 'kaspersky' })
$fetched | ConvertTo-Json -Depth 6 | Set-Content $downloaded
Set-Content $ownList '{ "categories": [ { "name": "Antivirus", "apps": ["=eset", "sophos", "kaspersky"] } ], "leaveAlone": ["=acme"] }'
$withLists = Plan-Text; $t5 = $catsT.GetProperty('Current', $BF).GetValue($null)
$leave = M $catzT 'ShouldLeaveAlone'
$acme = Call $leave $null @((Reg-Entry 'k8' 'C:\TrayFoldersTest\Acme\timesheet.exe' 'Acme Timesheet')); $acmeplex = Call $leave $null @((Reg-Entry 'k9' 'C:\TrayFoldersTest\Acmeplex\acmeplex.exe' 'Acmeplex'))
Remove-Item -LiteralPath $downloaded, $ownList; Call (M $catsT 'Reload') $null @() | Out-Null
Check "a downloaded list (dated $($t5.Updated), in use: $($t5.Downloaded)) with them under 'Security' again, and the user's own list with a category 'Antivirus': still $withLists" `
  ($t5.Downloaded -and $t5.Updated -eq '2099-01-01' -and $t5.OwnNames -eq 3 -and $withLists -eq $wantPlan)
Check "'=word' on the user's own leave-alone list is a whole word: '=acme' leaves Acme Timesheet alone ($acme), Acmeplex not ($acmeplex)" ($acme -and -not $acmeplex)

# a kind of app with a single icon gets a folder too, made to show that icon itself until a second one joins it
$mixed = New-List $entT
foreach ($x in @(@('m1', 'C:\TrayFoldersTest\Steam\steam.exe', 'Steam'), @('m2', 'C:\TrayFoldersTest\Epic Games\EpicGamesLauncher.exe', 'Epic Games Launcher'),
                 @('m3', 'C:\TrayFoldersTest\Discord\Discord.exe', 'Discord'), @('m4', 'C:\TrayFoldersTest\Kaspersky Lab\avpui.exe', 'Kaspersky'))) { $mixed.Add((Reg-Entry $x[0] $x[1] $x[2])) }
$pm = Call $planM $null @($mixed, $noFolders)
$pmText = ((@($pm.Folders) | ForEach-Object { "$($_.Folder)[" + ((@($_.Icons) | ForEach-Object Title) -join ', ') + ']' }) -join ' ') + ' left[' + ((@($pm.Left) | ForEach-Object Title) -join ', ') + ']'
$preview = (Call (M $mgrT 'PlanPreview') $null @($pm)) -replace "(`r?`n)+", ' / '
$pcfg = [Activator]::CreateInstance($cfgT); Call (M $mgrT 'ApplyPlan') $null @($pm, $pcfg) | Out-Null
$made = ($pcfg.Folders | ForEach-Object { "$($_.Name)[$($_.Items.Count)] single=$($_.ShowSingleIcon) itself=$($_.ShowsItsIcon) icon=$($_.HasTrayIcon)" }) -join '; '
$inTray = ($pcfg.FoldersInTray | ForEach-Object Name) -join ' '; $grouped = (@($pcfg.GroupedItems) | ForEach-Object Title) -join ', '
$pjson = [System.Text.Json.JsonSerializer]::Serialize($pcfg, $cfgT)
Check "Auto-group with two game launchers, one chat app and an antivirus: $pmText; made: $made; folder icons in the tray: $inTray; kept out of the tray: $grouped" `
  ($pmText -eq 'Chat[Discord] Games[Steam, Epic Games Launcher] left[Kaspersky]' -and
   $made -eq 'Chat[1] single=True itself=True icon=False; Games[2] single=False itself=False icon=True' -and $inTray -eq 'Games' -and $grouped -eq 'Steam, Epic Games Launcher' -and
   $pjson -match '"ShowSingleIcon":true' -and $pjson -notmatch 'ShowsItsIcon|HasTrayIcon|GroupedItems|FoldersInTray')
Check "its preview: '$preview'" `
  ($preview -like 'Auto-group would put 3 icons into 2 folders: / Chat (new, one icon):  Discord / Games:  Steam, Epic Games Launcher / A new folder with one icon shows that icon itself in the tray, as it is now, until a second icon joins it. To see it as a folder anyway, untick *Show the icon itself* on its card. / Left in the tray:  Kaspersky / Go ahead?*')
# the user's folder "Games" shows its one icon (Steam) itself; Auto-group adds Epic to it, and it is a folder again
$own = [Activator]::CreateInstance($cfgT); $ownG = Call (M $cfgT 'AddFolder') $own @('Games'); $ownG.ShowSingleIcon = $true
$st = [Activator]::CreateInstance($itemT); $st.ExePath = 'C:\TrayFoldersTest\Steam\steam.exe'; $st.Title = 'Steam'; $ownG.Items.Add($st)
$was = "itself=$($ownG.ShowsItsIcon) icon=$($ownG.HasTrayIcon)"
$epic = New-List $entT; $epic.Add((Reg-Entry 'm5' 'C:\TrayFoldersTest\Epic Games\EpicGamesLauncher.exe' 'Epic Games Launcher'))
$pe = Call $planM $null @($epic, $own.Folders); $pvE = (Call (M $mgrT 'PlanPreview') $null @($pe)) -replace "(`r?`n)+", ' / '
Call (M $mgrT 'ApplyPlan') $null @($pe, $own) | Out-Null
$now = "Games[$($ownG.Items.Count)] itself=$($ownG.ShowsItsIcon) icon=$($ownG.HasTrayIcon)"
$ownG.Hidden = $true; $hid = "itself=$($ownG.ShowsItsIcon) icon=$($ownG.HasTrayIcon)"; $ownG.Hidden = $false
Check "the user's 'Games' showing Steam itself ($was) takes Epic: '$pvE'; then $($own.Folders.Count) folder, $now; hidden: $hid" `
  ($was -eq 'itself=True icon=False' -and $pe.Folders.Count -eq 1 -and [object]::ReferenceEquals($pe.Folders[0].Target, $ownG) -and
   $pvE -like 'Auto-group would put 1 icon into 1 folder: / Games (your existing folder):  Epic Games Launcher / Go ahead?*' -and
   $own.Folders.Count -eq 1 -and $now -eq 'Games[2] itself=False icon=True' -and $hid -eq 'itself=False icon=False')
# the one-icon folder emptied (its icon moved elsewhere) gets no empty folder icon; a folder of two is an ordinary
# folder from then on, the setting ends (as every change in the window settles it, and as a file is loaded)
$chatF = $pcfg.Folders[0]; $chatItem = $chatF.Items[0]; [void]$chatF.Items.Remove($chatItem)
$emptyCardT = T 'FolderCard'; $emptyCard = [Activator]::CreateInstance($emptyCardT); $emptyCardT.GetProperty('Folder').SetValue($emptyCard, $chatF)
$emptied = "itself=$($chatF.ShowsItsIcon) icon=$($chatF.HasTrayIcon) work=$($pcfg.HasTrayWork) emptyNote='$($emptyCard.EmptyText)'"
$emptyEye = $emptyCard.EyeTip -replace "`n", ' / '
$chatF.Items.Add($chatItem)
$flagBefore = $ownG.ShowSingleIcon; Call (M $cfgT 'SettleSingleIcons') $own @() | Out-Null; $flagAfter = $ownG.ShowSingleIcon
$loadedS = Call (M $cfgT 'Tidy') ([System.Text.Json.JsonSerializer]::Deserialize('{"Folders":[{"Name":"Two","ShowSingleIcon":true,"Items":[{"Title":"a"},{"Title":"b"}]},{"Name":"One","ShowSingleIcon":true,"Items":[{"Title":"c"}]}]}', $cfgT)) @()
$tidied = ($loadedS.Folders | ForEach-Object { "$($_.Name)=$($_.ShowSingleIcon)" }) -join ' '
try { $nullsCfg = Call (M $cfgT 'Tidy') ([System.Text.Json.JsonSerializer]::Deserialize('{"Folders":[null,{"Name":"x","Items":null}]}', $cfgT)) @(); $nulls = "loaded, $($nullsCfg.Folders.Count) entries" }
catch { $nulls = "failed: $($_.Exception.InnerException.Message)" }
Check "the one-icon folder emptied: $emptied, its eye says '$emptyEye'; the user's 'Games' with two icons: setting $flagBefore, settled $flagAfter; a settings file with it on a folder of two and a folder of one, as loaded: $tidied; one edited by hand with a null folder and a null list of icons: $nulls" `
  ($emptied -eq "itself=False icon=False work=True emptyNote='Empty, so it has no icon in the tray. Add icons from the list on the left.'" -and $emptyEye -like 'Empty, so it has no icon in the tray: *' -and
   $flagBefore -and -not $flagAfter -and $tidied -eq 'Two=False One=True' -and $nulls -eq 'loaded, 2 entries')

# the message-number probe of programs with higher rights is gone with its own way of posting messages
$chT = T 'TrayChannels'
Check "the learning code has no PostMessage and no access-denied test of its own: $($null -eq $chT.GetMethod('PostMessage', $BF)), $($null -eq $chT.GetField('ERROR_ACCESS_DENIED', $BF))" `
  ($null -eq $chT.GetMethod('PostMessage', $BF) -and $null -eq $chT.GetField('ERROR_ACCESS_DENIED', $BF))

# Hiding and clicks, with made-up icon records under the test key as in parts H and J. The folder holds an
# ordinary icon and the icon of a security program that the user put there by hand.
Remove-Item -LiteralPath "HKCU:\$fakeRoot" -Recurse -Force -ErrorAction SilentlyContinue
New-Record 'mail' 'Example Mail' 1; New-Record 'sophos' 'Sophos Endpoint' 1; New-Record 'other' 'Example Other' 1
$rootF.SetValue($null, $fakeRoot); $refuseF.SetValue($null, $refuser); $script:refuse = $null
$win = $null
try {
  if ($rootF.GetValue($null) -ne $fakeRoot) { throw 'the icon records could not be pointed at the test key: stopping before anything is written' }
  $c = [Activator]::CreateInstance($cfgT); $c.Theme = 'light'; $c.SeenIntro = $true   # "Hide grouped icons from the tray" is on, as it is in the app
  $fo = (Call (M $cfgT 'AddFolder') $c @('Examples')); foreach ($n in 'mail', 'sophos') { $fo.Items.Add((Example-Item $n)) }
  $fo2 = (Call (M $cfgT 'AddFolder') $c @('Plain')); $fo2.Items.Add((Example-Item 'other'))
  Set-Config $c; Call $apply $null @($c) | Out-Null
  Call $hide $null @() | Out-Null
  Check "folders with Example Mail and a security program's icon, and with Example Other; hiding on: switches $(Switches), remembered as hidden [$(Kept $c)], problem '$(Problem)'" `
    ((Switches) -eq 'mail=0 other=0 sophos=1' -and (Kept $c) -eq 'mail other' -and $null -eq (Problem))
  # as an earlier version would have left it: hidden, and on the list of what the app hid
  Set-ItemProperty -Path "HKCU:\$fakeRoot\sophos" -Name IsPromoted -Value 0; $c.HiddenKeys.Add('sophos'); $c.Save()
  $before = "$(Switches), remembered [$(Kept $c)]"
  Call $hide $null @() | Out-Null
  Check "the security program's icon hidden by an earlier version [$before]: put back, $(Switches), remembered [$(Kept $c)], saved [$(Saved-Keys)]" `
    ($before -eq 'mail=0 other=0 sophos=0, remembered [mail other sophos]' -and (Switches) -eq 'mail=0 other=0 sophos=1' -and (Kept $c) -eq 'mail other' -and (Saved-Keys) -eq 'mail other')

  # learning asks only the ordinary program; a click channel heard for the security program is never used
  $ask = Call (M $chT 'Askable') $null @(, $fo.Items)
  Check "programs the learning pass may ask: [$(@($ask) -join ', ')]" ((@($ask) -join ',') -eq 'C:\TrayFoldersTest\mail.exe')

  $win = New-Window
  $hwnd = [System.Windows.Interop.WindowInteropHelper]::new($win).Handle
  # made-up channels on this test's own window: For only picks one, nothing is sent here
  $icT = T 'IconChannel'; $channels = $chT.GetField('Channels', $BF).GetValue($null); $sync = $chT.GetField('Sync', $BF).GetValue($null).psobject.BaseObject
  function Fake-Channel($exe, [uint32]$msg) { $ch = [Activator]::CreateInstance($icT); $ch.Hwnd = $hwnd; $ch.Uid = 1; $ch.Callback = $msg; $ch.Version = 4
    $ch.Pid = [uint32]$PID; $ch.ExePath = $exe; $ch.Announced = $true; $ch.Seen = [Environment]::TickCount64; $ch }
  $chMail = Fake-Channel 'C:\TrayFoldersTest\mail.exe' 0x8123; $chSec = Fake-Channel 'C:\TrayFoldersTest\sophos.exe' 0x8124
  [System.Threading.Monitor]::Enter($sync); try { $channels.Add($chMail); $channels.Add($chSec) } finally { [System.Threading.Monitor]::Exit($sync) }
  try { $forM = M $chT 'For'; $gotMail = Call $forM $null @($fo.Items[0]); $gotSec = Call $forM $null @($fo.Items[1]) }
  finally { [System.Threading.Monitor]::Enter($sync); try { [void]$channels.Remove($chMail); [void]$channels.Remove($chSec) } finally { [System.Threading.Monitor]::Exit($sync) } }
  Check "with a channel known for both programs, a click on Example Mail goes direct: $([object]::ReferenceEquals($gotMail, $chMail)); on the security program's icon it goes through Explorer: $($null -eq $gotSec)" `
    ([object]::ReferenceEquals($gotMail, $chMail) -and $null -eq $gotSec)

  # the window says it, in one line on the folder's card and in the icon's tooltip
  $card = @($win.FindName('FolderList').ItemsSource) | Where-Object Name -eq 'Examples'
  $secChip = @($card.Items) | Where-Object { $_.Item.ExePath -like '*\sophos.exe' }; $mailChip = @($card.Items) | Where-Object { $_.Item.ExePath -like '*\mail.exe' }
  $line = @(Find-All $win.FindName('FolderList') ([System.Windows.Controls.TextBlock])) | Where-Object { $_.Text -eq $card.SecurityNote -and $_.IsVisible }
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-security-note.png')
  Check "the folder's card: '$($card.SecurityNote)', shown: $(@($line).Count -eq 1); the icon's tooltip ends with it: $($secChip.Tip.EndsWith("`nSecurity software always stays in the tray.")); Example Mail's does not: $(-not $mailChip.Tip.Contains('Security software'))" `
    ($card.SecurityNote -eq 'Example Sophos: Security software always stays in the tray.' -and @($line).Count -eq 1 -and
     $secChip.Tip.EndsWith("`nSecurity software always stays in the tray.") -and -not $mailChip.Tip.Contains('Security software'))
  $other = @($win.FindName('FolderList').ItemsSource) | Where-Object Name -ne 'Examples'
  Check "a card without such an icon has no such line: $(@($other | Where-Object { $_.SecurityVisibility -ne 'Collapsed' }).Count) of $(@($other).Count)" (@($other | Where-Object { $_.SecurityVisibility -ne 'Collapsed' }).Count -eq 0)
}
finally {
  # nothing of the app may write a tray switch once the real records are within its reach again
  if ($win) { $win.Close() }
  $script:refuse = $null; $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
  $refuseF.SetValue($null, $guard); $rootF.SetValue($null, $realRoot)
}

# ---------- L. what the app's files say about themselves ----------
"== L. version and identity"
[xml]$manifest = Get-Content (Join-Path $PSScriptRoot '..\TrayFolders\app.manifest') -Raw
$mv = "$($manifest.assembly.assemblyIdentity.version)"; $av = "$($asm.GetName().Version)"
Check "the manifest's version follows the project's: manifest $mv, assembly $av" ($mv -eq $av -and $av -ne '0.0.0.0')
$title = @($asm.GetCustomAttributes([System.Reflection.AssemblyTitleAttribute], $false) | ForEach-Object Title) -join ','
$desc = @($asm.GetCustomAttributes([System.Reflection.AssemblyDescriptionAttribute], $false) | ForEach-Object Description) -join ','
$repo = @($asm.GetCustomAttributes([System.Reflection.AssemblyMetadataAttribute], $false) | Where-Object Key -eq 'RepositoryUrl' | ForEach-Object Value) -join ','
$fileDesc = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($Dll).FileDescription
$repoInApp = (T 'AppInfo').GetField('RepoUrl', $BF).GetValue($null)
Check "title '$title' (the file description Windows shows: '$fileDesc'), description '$desc', repository '$repo' (the app's links go to '$repoInApp')" `
  ($title -eq 'Tray Folders' -and $fileDesc -eq 'Tray Folders' -and $desc -eq 'Group Windows 11 system tray icons into folders' -and $repo -and $repo -eq $repoInApp)
# the windows of this run were closed many times; only the two asks made on purpose in part G may have reached the app
Check "the app was asked to exit $($script:exitAsked) times in the whole run: by the Exit button and by closing the window with no folder, nothing else" ($script:exitAsked -eq 2)
# the guard set at the top: while the app could reach Windows' real icon records, no check tried to write one of them
Check "writes of a real tray switch tried in the whole run (all refused by the guard): $($script:realWrites.Count) [$($script:realWrites -join ', ')]" ($script:realWrites.Count -eq 0)

# ---------- M. a second start ----------
"== M. a second start"
# A second start rings the copy that runs through a named event. A copy that is still starting may not have made it
# yet, so the second start tries again for a while. The events here have a name of this test's own: the app's real
# names would reach a copy of the app that may be running.
$signal = M $appT 'Signal'; $evName = "TrayFoldersTest.Signal.$PID"; $sw = [System.Diagnostics.Stopwatch]::StartNew()
$s1 = Call $signal $null @($evName, 300); $t1 = $sw.ElapsedMilliseconds
$sw.Restart(); $s2 = Call $signal $null @($evName, 0); $t2 = $sw.ElapsedMilliseconds
Check "no copy to ring: given 300 ms it gives up after $t1 ms ($s1); given none, after $t2 ms ($s2)" (-not $s1 -and $t1 -ge 250 -and $t1 -lt 3000 -and -not $s2 -and $t2 -lt 200)
$ev = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::AutoReset, $evName)
try { $s3 = Call $signal $null @($evName, 0); $heard = $ev.WaitOne(0) } finally { $ev.Dispose() }
Check "a copy that listens: rung $s3, and it heard it: $heard" ($s3 -and $heard)
# a copy that is still starting: another process (no window) makes the event only after the ringing began
$psi = [System.Diagnostics.ProcessStartInfo]::new((Get-Process -Id $PID).Path); $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
foreach ($a in '-NoProfile', '-NonInteractive', '-Command', "`$e = [System.Threading.EventWaitHandle]::new(`$false, 'AutoReset', '$evName'); exit (6 + [int]`$e.WaitOne(15000))") { $psi.ArgumentList.Add($a) }
$late = [System.Diagnostics.Process]::Start($psi)
try {
  $sw.Restart(); $s4 = Call $signal $null @($evName, 10000); $t4 = $sw.ElapsedMilliseconds
  $done = $late.WaitForExit(20000)
  Check "a copy that makes its event later: rung $s4 after $t4 ms, and it heard it: $($done -and $late.ExitCode -eq 7)" ($s4 -and $done -and $late.ExitCode -eq 7)
} finally { if (-not $late.HasExited) { $late.Kill() }; $late.Dispose() }

# ---------- N. the folder icons in the tray ----------
"== N. the folder icons in the tray"
# The real tray is out of reach here. Every call the app makes to Explorer's tray goes to a stand-in for Explorer
# (TrayHost.ShellOverride) that keeps a list of the folder icons it holds and, while it is "down", refuses every call,
# the way Explorer does while it is not ready (at sign-in) or restarts. No real tray icon is made. The troubleshooting
# log goes to a file in the test folder (Log.PathOverride).
$hostT = T 'TrayHost'; $shellF = $hostT.GetField('ShellOverride', $BF); $logF = (T 'Log').GetField('PathOverride', $BF)
$trayLog = Join-Path $dataDir 'tray.log'
$script:tray = [System.Collections.Generic.HashSet[uint32]]::new(); $script:trayDown = $false; $script:shellCalls = [System.Collections.ArrayList]::new()
$standIn = [Func[int, uint32, IntPtr, bool]] { param($m, $uid, $icon)
  # what it was asked, with the size of the picture it was given: "add 100 @20"
  $px = if ($m -le 1 -and $icon -ne [IntPtr]::Zero) { [System.Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon($icon, [System.Windows.Int32Rect]::Empty, [System.Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions()).PixelWidth } else { 0 }
  [void]$script:shellCalls.Add("$(@('add', 'change', 'delete', '', 'version')[$m]) $uid$(if ($px) { " @$px" })")
  if ($script:trayDown) { return $false }
  switch ($m) { 0 { return $script:tray.Add($uid) } 2 { return $script:tray.Remove($uid) } default { return $script:tray.Contains($uid) } }
}
function Calls { $s = $script:shellCalls -join ', '; $script:shellCalls.Clear(); $s }
function Held { (@($script:tray) | Sort-Object) -join ' ' }
function Tray-Lines { if (Test-Path $trayLog) { @(Get-Content $trayLog | ForEach-Object { $_.Substring(13) }) } else { @() } }   # without the time of day
# folder icons drawn at 20 px, as the app draws them (Gfx.RenderFolderIcon)
$drawM = $gfx.GetMethod('RenderFolderIcon', $BF); $noPics = [System.Collections.Generic.List[System.Windows.Media.ImageSource]]::new(); $script:drawPx = 20
$script:drawCfg = Tile-Settings $true
$render = [System.Management.Automation.LanguagePrimitives]::ConvertTo({ param($f) Call $script:drawM $null @($script:noPics, $script:drawPx, $false, $script:drawCfg) }, [Func`2].MakeGenericType($folderT, [IntPtr]))
$ncfg = [Activator]::CreateInstance($cfgT); $ncfg.HideGrouped = $false
foreach ($n in 'Chat', 'Games') { [void](Call (M $cfgT 'AddFolder') $ncfg @($n)) }   # folder icons 100 and 101
Set-Config $ncfg
$syncM = M $hostT 'Sync'; $retryM = M $hostT 'Retry'
$th = $null
try {
  $shellF.SetValue($null, $standIn); $logF.SetValue($null, $trayLog)
  if ($null -eq $shellF.GetValue($null)) { throw 'the stand-in for Explorer could not be put in place: stopping before a folder icon is made' }
  $th = [Activator]::CreateInstance($hostT)
  function Sync-Icons { Call $syncM $th @($ncfg.Folders, $render) | Out-Null }
  function In-Tray { (@(F $th '_inTray') | Sort-Object) -join ' ' }
  $retry = F $th '_retry'

  # the app starts while Explorer is not ready for icons (Start with Windows, or Explorer is restarting)
  $script:trayDown = $true; Sync-Icons; $c1 = Calls
  Check "Explorer not ready: both folder icons refused [$c1]; in the tray [$(In-Tray)]; tried again every $($retry.Interval.TotalSeconds) s: $($retry.IsEnabled)" `
    ($c1 -eq 'add 100 @20, change 100 @20, add 101 @20, change 101 @20' -and (In-Tray) -eq '' -and $retry.IsEnabled -and $retry.Interval.TotalSeconds -eq 2)
  $script:trayDown = $false; Pump 2300; $c2 = Calls
  Check "Explorer ready: the next try 2 s later puts both in [$c2]; in the tray [$(In-Tray)], held by Explorer [$(Held)]; trying stops: $(-not $retry.IsEnabled)" `
    ($c2 -eq 'add 100 @20, version 100, add 101 @20, version 101' -and (In-Tray) -eq '100 101' -and (Held) -eq '100 101' -and -not $retry.IsEnabled)
  $lines = Tray-Lines
  Check "the troubleshooting log says so: [$($lines -join ' / ')]" `
    ($lines.Count -eq 4 -and $lines[0] -eq "folder icon 'Chat': Explorer did not take it (not ready yet?), trying again" -and
     $lines[1] -eq "folder icon 'Games': Explorer did not take it (not ready yet?), trying again" -and
     $lines[2] -match "^folder icon 'Chat': in the tray now, [23] s after Explorer first refused it$" -and $lines[3] -match "^folder icon 'Games': in the tray now, [23] s after Explorer first refused it$")

  # Explorer has dropped one of them meanwhile: changing it fails, so it is added instead
  [void]$script:tray.Remove([uint32]101); Remove-Item -LiteralPath $trayLog; Sync-Icons; $c3 = Calls
  Check "an icon Explorer no longer has is added again when its picture changes [$c3]; held by Explorer [$(Held)]; log [$((Tray-Lines) -join ' / ')]" `
    ($c3 -eq 'change 100 @20, change 101 @20, add 101 @20, version 101' -and (Held) -eq '100 101' -and (In-Tray) -eq '100 101' -and
     ((Tray-Lines) -join '/') -eq "folder icon 'Games': Explorer no longer had it, adding it again")

  # how often it tries: every 2 s for two minutes, then every 30 s
  $delayM = M $hostT 'RetryDelay'
  $waits = @(0, 119999, 120000, 3600000 | ForEach-Object { (Call $delayM $null @([long]$_)).TotalSeconds }) -join '/'
  Check "the wait before the next try after 0 s, 2 min less 1 ms, 2 min and an hour of refusals: $waits s" ($waits -eq '2/2/30/30')
  # Explorer stops answering for a while (busy) but keeps its icons, and a third folder comes along
  [void](Call (M $cfgT 'AddFolder') $ncfg @('Tools')); $script:trayDown = $true; Sync-Icons; [void](Calls)
  $missing = F $th '_missing'; foreach ($k in @($missing.Keys)) { $missing[$k] = [Environment]::TickCount64 - 121000 }   # as if since two minutes
  Call $retryM $th @() | Out-Null; $c4 = Calls
  Check "refused for more than two minutes: tried again [$c4], next try in $($retry.Interval.TotalSeconds) s" `
    ($c4 -eq 'add 100 @20, change 100 @20, add 101 @20, change 101 @20, add 102 @20, change 102 @20' -and $retry.IsEnabled -and $retry.Interval.TotalSeconds -eq 30)
  $script:trayDown = $false; Call $retryM $th @() | Out-Null; $c5 = Calls
  Check "Explorer answers again: an icon it still has is changed instead of added [$c5]; in the tray [$(In-Tray)], held [$(Held)]; trying stops: $(-not $retry.IsEnabled)" `
    ($c5 -eq 'add 100 @20, change 100 @20, version 100, add 101 @20, change 101 @20, version 101, add 102 @20, version 102' -and (In-Tray) -eq '100 101 102' -and (Held) -eq '100 101 102' -and -not $retry.IsEnabled)

  # leaving the app while an icon is still refused: the tries stop with it
  [void](Call (M $cfgT 'AddFolder') $ncfg @('Music')); $script:trayDown = $true; Sync-Icons; $script:trayDown = $false; [void](Calls)
  $wasTrying = $retry.IsEnabled; Call (M $hostT 'Dispose') $th @() | Out-Null; $c6 = Calls; Pump 2300; $c7 = Calls
  Check "the host goes while one icon is refused (trying: $wasTrying): its icons are taken out [$c6], trying stops: $(-not $retry.IsEnabled), nothing is tried later: [$c7]" `
    ($wasTrying -and $c6 -eq 'delete 100, delete 101, delete 102, delete 103' -and -not $retry.IsEnabled -and $c7 -eq '' -and (Held) -eq '')
  $th = $null

  # Drawn again at the size the taskbar wants now (TrayHost.IconSize): after a change of display, scale or icon size,
  # and after an Explorer restart. The host is attached to the app as at its start, so the app draws them. The
  # messages are sent to the host's own window only, never broadcast.
  Add-Type -Namespace T -Name W -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
[DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
[DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
[DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
'@
  function Send($m, $w) { [void][T.W]::SendMessage($script:hwnd, $m, [IntPtr]$w, [IntPtr]::Zero) }
  $size = Call (M $hostT 'IconSize') $null @()
  $rcfg = [Activator]::CreateInstance($cfgT); $rcfg.HideGrouped = $false
  foreach ($n in 'Chat', 'Games') { [void](Call (M $cfgT 'AddFolder') $rcfg @($n)) }   # folder icons 100 and 101
  Set-Config $rcfg; $script:tray.Clear(); [void](Calls); Remove-Item -LiteralPath $trayLog -ErrorAction SilentlyContinue
  $th = [Activator]::CreateInstance($hostT); Call (M $appT 'Attach') $app @($th) | Out-Null
  $script:hwnd = $hostT.GetProperty('Handle').GetValue($th)
  $script:recreated = 0; $script:redrawn = 0
  $hostT.GetEvent('TaskbarRecreated').GetAddMethod().Invoke($th, @([Action] { $script:recreated++ })) | Out-Null
  $hostT.GetEvent('RedrawNeeded').GetAddMethod().Invoke($th, @([Action] { $script:redrawn++ })) | Out-Null
  # Windows sends WM_DISPLAYCHANGE and WM_SETTINGCHANGE to every top-level window, hidden pop-ups that nothing owns
  # included; a child or a message-only window gets none of them
  $style = (T 'Native').GetMethod('GetWindowLongPtr', $BF).Invoke($null, @($script:hwnd, -16)).ToInt64()
  $top = [T.W]::GetAncestor($script:hwnd, 1) -eq [T.W]::GetDesktopWindow(); $owner = [T.W]::GetWindow($script:hwnd, 4)
  Check ("the folder icons' window can hear Windows' broadcasts: top-level $top, owner $owner, pop-up $(($style -band 0x80000000L) -ne 0), " +
         "child $(($style -band 0x40000000L) -ne 0), visible $([T.W]::IsWindowVisible($script:hwnd))") `
    ($top -and $owner -eq [IntPtr]::Zero -and ($style -band 0x80000000L) -ne 0 -and ($style -band 0x40000000L) -eq 0 -and -not [T.W]::IsWindowVisible($script:hwnd))

  $script:drawPx = 40; Call $syncM $th @($rcfg.Folders, $render) | Out-Null; $c8 = Calls   # pictures drawn for another size
  Send 0x7E 32; $c9 = Calls; Pump 800; $c10 = Calls   # WM_DISPLAYCHANGE
  Check "icons drawn for 40 px [$c8]; the display changes: nothing at once [$c9], half a second later drawn again at the $size px the taskbar wants now [$c10]" `
    ($c8 -eq 'add 100 @40, version 100, add 101 @40, version 101' -and $c9 -eq '' -and $c10 -eq "change 100 @$size, change 101 @$size" -and $size -ne 40)
  # a burst: icon sizes, window metrics, the work area, the display and the scale, 100 ms apart. WM_DPICHANGED goes to
  # the host's handler itself: WPF's own handling of it, for a window it draws nothing in, is not what is checked here.
  $script:redrawn = 0
  foreach ($w in 0x2E, 0x2A, 0x2F) { Send 0x1A $w; Pump 100 }   # WM_SETTINGCHANGE: SPI_SETICONMETRICS, SPI_SETNONCLIENTMETRICS, SPI_SETWORKAREA
  Send 0x7E 32; Pump 100
  $rect = [Runtime.InteropServices.Marshal]::AllocHGlobal(16)
  try { foreach ($i in 0..3) { [Runtime.InteropServices.Marshal]::WriteInt32($rect, $i * 4, -32000) }
    Call (M $hostT 'WndProc') $th @($script:hwnd, 0x2E0, [IntPtr](96 -bor (96 -shl 16)), $rect, $false) | Out-Null }
  finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($rect) }
  $c11 = Calls; Pump 800; $c12 = Calls; $last = @(Tray-Lines)[-1]
  Check "five messages in a burst: nothing meanwhile [$c11], then drawn again once [$c12] ($($script:redrawn) time); the log: '$last'" `
    ($c11 -eq '' -and $c12 -eq "change 100 @$size, change 101 @$size" -and $script:redrawn -eq 1 -and
     $last -eq 'folder icons drawn again: icon sizes changed, the work area changed, the display changed, the scale changed')
  Send 0x1A 0x14; Pump 800; $c13 = Calls   # SPI_SETDESKWALLPAPER
  Check "another setting (the wallpaper) draws nothing again: [$c13]" ($c13 -eq '')

  # Explorer restarts: the icons it had are gone, and the new taskbar takes its place on the screen
  $taskbarCreated = [T.W]::RegisterWindowMessage('TaskbarCreated'); $script:redrawn = 0
  $script:tray.Clear(); Send $taskbarCreated 0; Send 0x1A 0x2F; $c14 = Calls; $told = $script:recreated; Pump 800; $c15 = Calls
  Check "Explorer restarts: the app is told at once ($told), nothing goes back with the old pictures [$c14]; once drawn again they are back at $size px [$c15], held [$(Held)], drawn $($script:redrawn) time" `
    ($told -eq 1 -and $c14 -eq '' -and $c15 -eq "add 100 @$size, version 100, add 101 @$size, version 101" -and (Held) -eq '100 101' -and $script:redrawn -eq 1)
  $script:tray.Clear(); $script:trayDown = $true; $script:redrawn = 0
  Send $taskbarCreated 0; Pump 800; $c16 = Calls; $script:trayDown = $false; Pump 2300; $c17 = Calls
  Check "Explorer restarts and is not ready at first: drawn again and refused [$c16], 2 s later put in with the new pictures [$c17], held [$(Held)]; drawn $($script:redrawn) time" `
    ($c16 -eq "add 100 @$size, change 100 @$size, add 101 @$size, change 101 @$size" -and $c17 -eq "add 100 @$size, version 100, add 101 @$size, version 101" -and
     (Held) -eq '100 101' -and $script:redrawn -eq 1)
  SetF $app '_host' $null; Call (M $hostT 'Dispose') $th @() | Out-Null; $th = $null; [void](Calls)

  # a host that nobody draws for still puts its icons back after an Explorer restart, with the pictures it has
  $th = [Activator]::CreateInstance($hostT); $script:hwnd = $hostT.GetProperty('Handle').GetValue($th)
  Call $syncM $th @($rcfg.Folders, $render) | Out-Null; [void](Calls)
  $script:tray.Clear(); Send $taskbarCreated 0; Pump 800; $c18 = Calls
  Check "with no one to draw them again, the icons go back as they were after an Explorer restart: [$c18], held [$(Held)]" `
    ($c18 -eq 'add 100 @40, version 100, add 101 @40, version 101' -and (Held) -eq '100 101')

  # an app gave an icon in one folder a new picture (live icons): that folder's icon alone is drawn again, and a folder
  # the host has no icon for is left to Sync
  $one = New-List $folderT; $one.Add($rcfg.Folders[1]); Call (M $hostT 'RedrawFolders') $th @($one, $render) | Out-Null; $c19 = Calls
  $stranger = New-List $folderT; $stranger.Add([Activator]::CreateInstance($folderT)); Call (M $hostT 'RedrawFolders') $th @($stranger, $render) | Out-Null; $c20 = Calls
  Check "a picture inside 'Games' changed: drawn again [$c19]; a folder without an icon here: [$c20], held [$(Held)]" `
    ($c19 -eq 'change 101 @40' -and $c20 -eq '' -and (Held) -eq '100 101')
}
finally {
  # the stand-in goes last: no host may be left that could reach the real tray
  SetF $app '_host' $null
  if ($th) { Call (M $hostT 'Dispose') $th @() | Out-Null }
  $shellF.SetValue($null, $null); $logF.SetValue($null, $null)
}

# ---------- O. a closed app is started once ----------
"== O. a closed app is started once"
# A click on the faded icon of a closed app starts the app (TrayAutomation.Forward, once Explorer has no icon for it).
# Nothing is started here: the starts are only counted (AppStarts.StartOverride). The paths are made up.
$startsT = T 'AppStarts'; $startF = $startsT.GetField('StartOverride', $BF); $startedD = $startsT.GetField('Started', $BF).GetValue($null)
$startM = M $startsT 'Start'; $recentM = M $startsT 'Recent'; $backM = M $startsT 'IconBack'
$script:startedNow = [System.Collections.ArrayList]::new(); $script:startWorks = $true
$chatExe = 'C:\TrayFoldersTest\Chat\chat.exe'; $gameExe = 'C:\TrayFoldersTest\Games\launcher.exe'; $brokenExe = 'C:\TrayFoldersTest\broken.exe'
function Start-App($exe) { [bool](Call $startM $null @($exe)) }
function Just-Started($exe) { [bool](Call $recentM $null @($exe)) }
function Started-Now { $script:startedNow -join ', ' }
try {
  $startF.SetValue($null, [Func[string, bool]] { param($exe) [void]$script:startedNow.Add([IO.Path]::GetFileName($exe)); $script:startWorks })
  if ($null -eq $startF.GetValue($null)) { throw 'the starts could not be redirected: stopping before a program is started' }
  $logF.SetValue($null, $trayLog); Remove-Item -LiteralPath $trayLog -ErrorAction SilentlyContinue
  $a1 = Start-App $chatExe; $a2 = Start-App $chatExe; $a3 = Start-App $chatExe.ToUpper(); $r1 = Just-Started $chatExe
  Check "a click and another one at once (a double click, two quick clicks): answered $a1, $a2 and, the path in capitals, $a3; started [$(Started-Now)]; counts as just started: $r1" `
    ($a1 -and $a2 -and $a3 -and (Started-Now) -eq 'chat.exe' -and $r1)
  $b1 = Start-App $gameExe
  Check "another app is started all the same ($b1): [$(Started-Now)]; it is not the one just started: $(-not (Just-Started 'C:\TrayFoldersTest\Other\other.exe'))" `
    ($b1 -and (Started-Now) -eq 'chat.exe, launcher.exe' -and -not (Just-Started 'C:\TrayFoldersTest\Other\other.exe'))
  # a deliberate click later: the few seconds are over
  $startedD[$chatExe] = [Environment]::TickCount64 - 5001
  $r2 = Just-Started $chatExe; $a4 = Start-App $chatExe
  Check "5 s later it no longer counts as just started ($(-not $r2)), and a click starts it again ($a4): [$(Started-Now)]" (-not $r2 -and $a4 -and (Started-Now) -eq 'chat.exe, launcher.exe, chat.exe')
  # a click reached its icon (it is up), then it was closed and its faded icon clicked again, within the few seconds
  Call $backM $null @($chatExe) | Out-Null; $r3 = Just-Started $chatExe; $a5 = Start-App $chatExe
  Check "once a click has reached its icon (just started: $r3), a click on its faded icon starts it again at once ($a5): [$(Started-Now)]" `
    (-not $r3 -and $a5 -and (Started-Now) -eq 'chat.exe, launcher.exe, chat.exe, chat.exe')
  # a start that comes to nothing: the next click tries again at once
  $script:startedNow.Clear(); $script:startWorks = $false; $f1 = Start-App $brokenExe; $r4 = Just-Started $brokenExe; $script:startWorks = $true; $f2 = Start-App $brokenExe
  Check "a start that fails is answered $f1 (just started: $r4); the next click tries again: $f2, [$(Started-Now)]" (-not $f1 -and -not $r4 -and $f2 -and (Started-Now) -eq 'broken.exe, broken.exe')
  $lines = Tray-Lines
  Check "the log notes the starts that were left out: [$($lines -join ' / ')]" `
    ($lines.Count -eq 2 -and $lines[0] -match '^  chat\.exe was started \d+ ms ago: not starting it again$' -and $lines[1] -match '^  CHAT\.EXE was started \d+ ms ago: not starting it again$')
}
finally { $startF.SetValue($null, $null); $logF.SetValue($null, $null); $startedD.Clear() }

# ---------- P. text as it is drawn ----------
"== P. text as drawn"
# The window and the pop-up are drawn outside the screen in every theme and in colours of one's own, and every text in
# them is measured as it comes out. Each is drawn three times: without the text; with the box of each text filled in the
# text's own colour (so anything faded around it counts as it does on screen); and filled in a colour no theme has, which
# tells the texts in view from those scrolled away or covered. A text is measured at three places across it.
$mark = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(0xFF, 0x00, 0xFF)); $mark.Freeze()
function Snap($visual, [double]$w, [double]$h, $backdrop) {
  $bmp = [System.Windows.Media.Imaging.RenderTargetBitmap]::new([int][Math]::Ceiling($w), [int][Math]::Ceiling($h), 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
  if ($backdrop) {
    $dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen()
    $dc.DrawRectangle($backdrop, $null, [System.Windows.Rect]::new(0, 0, $w, $h)); $dc.Close(); $bmp.Render($dv)
  }
  $bmp.Render($visual)
  $px = [byte[]]::new($bmp.PixelWidth * $bmp.PixelHeight * 4); $bmp.CopyPixels($px, $bmp.PixelWidth * 4, 0)
  @{ W = $bmp.PixelWidth; H = $bmp.PixelHeight; Px = $px; Bmp = $bmp }
}
function Px-At($s, [int]$x, [int]$y) { $i = ($y * $s.W + $x) * 4; [System.Windows.Media.Color]::FromRgb($s.Px[$i + 2], $s.Px[$i + 1], $s.Px[$i]) }
$tbT = [System.Windows.Controls.TextBlock]; $boxT = [System.Windows.Controls.TextBox]
function Texts($root) {
  @(Find-All $root $tbT) + @(Find-All $root $boxT) | Where-Object {
    $_.IsVisible -and $_.ActualWidth -gt 0 -and $_.ActualHeight -gt 0 -and "$($_.Text)".Trim().Length -gt 0 -and
    $_.Foreground -is [System.Windows.Media.SolidColorBrush] -and $_.Foreground.Color.A -gt 0 }
}
$script:textWorst = @(99, ''); $script:textFails = 0; $script:textsMeasured = 0; $script:textsAway = 0
function Measure-Texts($root, [double]$w, [double]$h, $backdrop, $label) {
  $root.UpdateLayout()
  $texts = @(Texts $root); $was = @($texts | ForEach-Object { $_.Visibility })
  $vis = [System.Windows.UIElement]::VisibilityProperty
  for ($i = 0; $i -lt $texts.Count; $i++) {
    if ($texts[$i] -is $tbT) { $texts[$i].SetCurrentValue($vis, [System.Windows.Visibility]::Hidden) } else { $texts[$i].Foreground = [System.Windows.Media.Brushes]::Transparent }
  }
  $root.UpdateLayout(); $bare = Snap $root $w $h $backdrop
  for ($i = 0; $i -lt $texts.Count; $i++) {
    $t = $texts[$i]
    if ($t -is $tbT) { $t.SetCurrentValue($vis, $was[$i]) } else { $t.ClearValue([System.Windows.Controls.Control]::ForegroundProperty) }
    $t.Background = $t.Foreground
  }
  $root.UpdateLayout(); $inked = Snap $root $w $h $backdrop
  foreach ($t in $texts) { $t.Background = $mark }
  $marked = Snap $root $w $h $backdrop
  foreach ($t in $texts) { $t.ClearValue($(if ($t -is $tbT) { [System.Windows.Controls.TextBlock]::BackgroundProperty } else { [System.Windows.Controls.Control]::BackgroundProperty })) }
  $script:lastSnaps = @($bare, $inked, $root)
  foreach ($t in $texts) {
    $b = $t.TransformToAncestor($root).TransformBounds([System.Windows.Rect]::new(0, 0, $t.ActualWidth, $t.ActualHeight))
    $y = [int][Math]::Floor($b.Top + $b.Height / 2); $low = $null; $at = ''
    foreach ($f in 0.2, 0.5, 0.8) {
      $x = [int][Math]::Floor($b.Left + $b.Width * $f)
      if ($x -lt 0 -or $y -lt 0 -or $x -ge $bare.W -or $y -ge $bare.H) { continue }
      $bg = Px-At $bare $x $y
      if ((Px-At $marked $x $y) -eq $bg) { continue }   # nothing of this text is in view here
      $fg = Px-At $inked $x $y; $r = Ratio $fg $bg
      if ($null -eq $low -or $r -lt $low) { $low = $r; $at = "$fg on $bg" }
    }
    if ($null -eq $low) { $script:textsAway++; continue }
    $script:textsMeasured++
    $what = "$($t.Text)".Trim(); if ($what.Length -gt 24) { $what = $what.Substring(0, 24) + '…' }
    if ($low -lt 4.5) { $script:textFails++; if ($script:textFails -le 40) { "      below: '{0}' {1:N2} ({2}), {3}" -f $what, $low, $at, $label } }
    if ($low -lt $script:textWorst[0]) { $script:textWorst = @($low, "'$what' $at, $label") }
  }
}
# what the last drawing shows at the middle of one text: its colour as drawn, on what is behind it
function Seen($t) { $s = $script:lastSnaps; $b = $t.TransformToAncestor($s[2]).TransformBounds([System.Windows.Rect]::new(0, 0, $t.ActualWidth, $t.ActualHeight))
  $x = [int][Math]::Floor($b.Left + $b.Width / 2); $y = [int][Math]::Floor($b.Top + $b.Height / 2); "$(Px-At $s[1] $x $y) on $(Px-At $s[0] $x $y)" }

$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.ShowNames = $true
$pA = New-Folder $cfg 'Desktop tools' '' 0 4
$pB = New-Folder $cfg 'Closed apps' '' 4 3 -FakePaths       # their apps are not running: faded icons, quieter names
$pC = New-Folder $cfg 'Hidden' 'builtin:games' 7 2; $pC.Hidden = $true
$pFly = Closed-Folder $cfg @('run', 'off', 'run', 'off', 'run'); [void]$cfg.Folders.Remove($pFly)
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Height = 1280
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$iconPop = $win.FindName('IconPopup'); $iconBody = $iconPop.Child; $iconPop.Child = $null
$colorPop = $win.FindName('ColorPopup'); $colorBody = $colorPop.Child; $colorPop.Child = $null
$win.Show(); Pump 2000
# The two pickers are pop-ups, which would open on the screen: each is shown by itself in a window of its own outside
# the screen instead, with the window's styles, and in the layer Windows draws the ring round a control in (part Q).
function Host($body) {
  $deco = [System.Windows.Documents.AdornerDecorator]::new(); $deco.Child = $body
  $h = [System.Windows.Window]::new(); $h.WindowStyle = 'None'; $h.ResizeMode = 'NoResize'; $h.ShowInTaskbar = $false; $h.ShowActivated = $false
  $h.WindowStartupLocation = 'Manual'; $h.Left = -30000; $h.Top = -30000; $h.SizeToContent = 'WidthAndHeight'
  $h.Resources.MergedDictionaries.Add($win.Resources); $h.Content = $deco; $h.Show(); $deco
}
$iconHost = Host $iconBody; $colorHost = Host $colorBody
$flyP = [Activator]::CreateInstance($flyT)
$cardT = T 'FolderCard'; $inf = [System.Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity)
function Lay($el) { $el.Measure($inf); $el.Arrange([System.Windows.Rect]::new($el.DesiredSize)); $el.UpdateLayout() }
$pLooks = @($themeList | ForEach-Object { @{ Theme = $_.Key; Color = ''; Label = "theme $($_.Key)" } }) +
          @('#E8D5B5', '#808080', '#1E2A38' | ForEach-Object { @{ Theme = 'custom'; Color = $_; Label = "own colour $_" } })
$checkedMethod = $false
foreach ($l in $pLooks) {
  $cfg.Theme = $l.Theme; $cfg.ThemeColor = $l.Color; Call $apply $null @($cfg) | Out-Null; Call $look $win @() | Out-Null
  # the Folders page: a row chosen, a folder marked, one hidden, the chips of apps that are not running
  Call $select $win @($pB, $false) | Out-Null; Pump 1200
  $list = $win.FindName('IconList'); if ($list.Items.Count -gt 0) { $list.SelectedIndex = 0 }; Pump 150
  Measure-Texts $win $win.ActualWidth $win.ActualHeight $null "$($l.Label), Folders page"
  if (-not $checkedMethod) {
    $checkedMethod = $true; $heading = @(Find-All $win $tbT | Where-Object Text -eq 'Your folders')[0]
    $want = "$((Brush 'Ink').Color) on $((Brush 'WinBg').Color)"
    Check "how texts are measured, tried on the heading 'Your folders' in $($l.Label): drawn as $(Seen $heading), the theme's text on its window colour is $want" ((Seen $heading) -eq $want)
  }
  # the icon picker of a folder, drawn by itself
  $iconButton = @(Find-All $win.FindName('FolderList') ([System.Windows.Controls.Button])) | Where-Object { $cardT.IsInstanceOfType($_.DataContext) -and $_.Content -is [System.Windows.Controls.StackPanel] } | Select-Object -First 1
  Raise0 $iconButton; $iconHost.UpdateLayout()
  Measure-Texts $iconHost $iconHost.ActualWidth $iconHost.ActualHeight (Brush 'WinBg') "$($l.Label), icon picker"
  $iconPop.IsOpen = $false
  # the Settings page from top to bottom, with a button, a row of choices and a box switched off
  Call $select $win @($null, $true) | Out-Null; Pump 600
  $off = @('UpdateButton', 'HoverSeg', 'AutostartBox' | ForEach-Object { $win.FindName($_) }); foreach ($o in $off) { $o.IsEnabled = $false }
  $scroll = $win.FindName('SettingsScroll'); $at = 0.0
  while ($true) {
    $scroll.ScrollToVerticalOffset($at); $win.UpdateLayout()
    Measure-Texts $win $win.ActualWidth $win.ActualHeight $null "$($l.Label), Settings page from $([int]$at)"
    if ($at -ge $scroll.ScrollableHeight) { break }
    $at = [Math]::Min($scroll.ScrollableHeight, $at + $scroll.ViewportHeight * 0.8)
  }
  $scroll.ScrollToVerticalOffset(0); foreach ($o in $off) { $o.IsEnabled = $true }
  # the colour picker, opened by the last highlight colour (nothing is changed by opening it), drawn by itself
  Raise0 (@(Find-Buttons $win.FindName('AccentChoices')) | Where-Object { $_.DataContext.Hex -eq 'pick' })
  $colorHost.UpdateLayout()
  Measure-Texts $colorHost $colorHost.ActualWidth $colorHost.ActualHeight (Brush 'WinBg') "$($l.Label), colour picker"
  $colorPop.IsOpen = $false
  # the folder pop-up, with names, two of its apps not running; over a black and over a white desktop
  Call $fill $flyP @($pFly, $entries, $upSet) | Out-Null; $card = $flyP.Content; Lay $card
  foreach ($desk in @(@('black', [System.Windows.Media.Brushes]::Black), @('white', [System.Windows.Media.Brushes]::White))) {
    Measure-Texts $card $card.DesiredSize.Width $card.DesiredSize.Height $desk[1] "$($l.Label), pop-up over a $($desk[0]) desktop"
  }
}
Check ("every text in the window (both pages, the icon picker, the colour picker) and in the pop-up, as drawn in {0} looks: {1} measured ({2} out of view), {3} below 4.5; lowest {4:N2}: {5}" -f `
    $pLooks.Count, $script:textsMeasured, $script:textsAway, $script:textFails, $script:textWorst[0], $script:textWorst[1]) ($script:textFails -eq 0 -and $script:textsMeasured -gt 100 * $pLooks.Count)
$flyP.Close(); foreach ($d in $iconHost, $colorHost) { [System.Windows.Window]::GetWindow($d).Close() }; $win.Close()
# ---------- Q. the keyboard and screen readers ----------
"== Q. keyboard and screen readers"
# What a screen reader is told about each control (its UI Automation name), and the ring Windows draws round the
# control the keyboard is on. Every control Tab can stop on, and every button, needs a name with a letter or a digit in
# it: its own text, or one given to it (icon-only buttons, colours, eyes, the icons in the pop-up). Each such control
# has the ring as its focus mark, and none marks the focus on IsFocused (that is a click's focus too). The rings are
# then drawn the way Windows draws one after a Tab, on all controls in view at once, and each is measured against the
# same place without it: it has to stand out 3 to 1.
$peerT = [System.Windows.Automation.Peers.UIElementAutomationPeer]
$adornerT = [System.Windows.Input.KeyboardNavigation].GetNestedType('FocusVisualAdorner', [Reflection.BindingFlags]'NonPublic')
$adornerNew = $adornerT.GetConstructor($BF, $null, [Type[]]@([System.Windows.UIElement], [System.Windows.Style]), $null)
function Says($el) { $p = $peerT::CreatePeerForElement($el); if ($p) { "$($p.GetName())" } else { '' } }
function What($el) { $t = "$(Says $el)"; if (-not $t) { $t = "$($el.ToolTip)" }; "$($el.GetType().Name) '$(if ($t.Length -gt 30) { $t.Substring(0, 30) + '…' } else { $t })'" }
# every control shown that Tab can stop on, and every button shown but the scroll bars' own
function Stops($el) {
  $n = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($el)
  for ($i = 0; $i -lt $n; $i++) {
    $ch = [System.Windows.Media.VisualTreeHelper]::GetChild($el, $i)
    if ($ch -isnot [System.Windows.UIElement] -or $ch.Visibility -ne 'Visible') { continue }
    if (($ch -is [System.Windows.Controls.Primitives.ButtonBase] -and $ch -isnot [System.Windows.Controls.Primitives.RepeatButton]) -or
        ($ch.Focusable -and ($ch -isnot [System.Windows.Controls.Control] -or $ch.IsTabStop))) { $ch }
    Stops $ch
  }
}
function Tab-Stop($el) { $el.Focusable -and ($el -isnot [System.Windows.Controls.Control] -or $el.IsTabStop) }
function Click-Marks($el) {   # triggers that would mark a control as soon as it has the focus, a click's focus too
  $sets = @(); if ($el.Style) { $sets += , $el.Style.Triggers }; if ($el -is [System.Windows.Controls.Control] -and $el.Template) { $sets += , $el.Template.Triggers }
  foreach ($ts in $sets) { foreach ($t in $ts) {
    if ($t -is [System.Windows.Trigger] -and $t.Property -eq [System.Windows.UIElement]::IsFocusedProperty) { $t }
    if ($t -is [System.Windows.MultiTrigger] -and @($t.Conditions | Where-Object Property -eq ([System.Windows.UIElement]::IsFocusedProperty)).Count) { $t }
  } }
}
$script:named = 0; $script:unnamed = @(); $script:ringless = @(); $script:clickMarks = @(); $script:stopsSeen = 0
function Look-At($root, $where) {
  foreach ($el in @(Stops $root)) {
    $script:stopsSeen++
    if ("$(Says $el)" -match '[\p{L}\p{N}]') { $script:named++ } else { $script:unnamed += "$(What $el) ($where)" }
    if (Tab-Stop $el) {
      if ($el.FocusVisualStyle -notin $rings) { $script:ringless += "$(What $el) ($where)" }
      if (@(Click-Marks $el).Count) { $script:clickMarks += "$(What $el) ($where)" }
    }
  }
}
# the rings on every control Tab can stop on that is wholly in view, measured where Windows would draw them
$script:ringsMeasured = 0; $script:ringFails = 0; $script:ringWorst = @(99, '')
function In-View($el) {   # with room round it for its ring (a row's is drawn inside it)
  $room = $(if ($el.FocusVisualStyle -eq $rings[2]) { 0 } else { 3 })
  for ($p = [System.Windows.Media.VisualTreeHelper]::GetParent($el); $p; $p = [System.Windows.Media.VisualTreeHelper]::GetParent($p)) {
    if ($p -is [System.Windows.Controls.ScrollViewer]) {
      $b = $el.TransformToAncestor($p).TransformBounds([System.Windows.Rect]::new(0, 0, $el.ActualWidth, $el.ActualHeight))
      if ($b.Left -lt $room -or $b.Top -lt $room -or $b.Right -gt $p.ViewportWidth - $room -or $b.Bottom -gt $p.ViewportHeight - $room) { return $false }
    }
  }
  $true
}
function Measure-Rings($root, [double]$w, [double]$h, $backdrop, $label) {
  $root.UpdateLayout()
  $els = @(Stops $root | Where-Object { (Tab-Stop $_) -and $_.IsEnabled -and $_.FocusVisualStyle -and $_.ActualWidth -gt 0 -and (In-View $_) })
  $bare = Snap $root $w $h $backdrop
  $added = @(foreach ($el in $els) {
    $layer = [System.Windows.Documents.AdornerLayer]::GetAdornerLayer($el)
    if (-not $layer) { continue }
    $ad = $adornerNew.Invoke([object[]]@([System.Windows.UIElement]$el, [System.Windows.Style]$el.FocusVisualStyle)); $layer.Add($ad); , @($el, $ad, $layer)
  })
  $root.UpdateLayout(); $ringed = Snap $root $w $h $backdrop
  foreach ($a in $added) {
    $el = $a[0]; $shape = @(Find-All $a[1] ([System.Windows.Shapes.Shape]))[0]
    if (-not $shape) { $script:ringFails++; "      no ring drawn: $(What $el), $label"; continue }
    $b = $shape.TransformToAncestor($root).TransformBounds([System.Windows.Rect]::new(0, 0, $shape.ActualWidth, $shape.ActualHeight))
    $low = $null; $at = ''
    foreach ($pt in @(@(($b.Left + $b.Width / 2), ($b.Top + 1)), @(($b.Left + $b.Width / 2), ($b.Bottom - 1)), @(($b.Left + 1), ($b.Top + $b.Height / 2)))) {
      $x = [int][Math]::Floor($pt[0]); $y = [int][Math]::Floor($pt[1])
      if ($x -lt 0 -or $y -lt 0 -or $x -ge $bare.W -or $y -ge $bare.H) { $low = 0; $at = 'outside the picture'; break }
      $r = Ratio (Px-At $ringed $x $y) (Px-At $bare $x $y)
      if ($null -eq $low -or $r -lt $low) { $low = $r; $at = "$(Px-At $ringed $x $y) on $(Px-At $bare $x $y)" }
    }
    $script:ringsMeasured++
    if ($low -lt 3) { $script:ringFails++; if ($script:ringFails -le 30) { "      ring below 3: {0} {1:N2} ({2}), {3}" -f (What $el), $low, $at, $label } }
    if ($low -lt $script:ringWorst[0]) { $script:ringWorst = @($low, "$(What $el) $at, $label") }
  }
  foreach ($a in $added) { $a[2].Remove($a[1]) }
  $root.UpdateLayout()
}

$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.ShowNames = $true
$qA = New-Folder $cfg 'Desktop tools' '' 0 4
$qB = New-Folder $cfg 'Closed apps' '' 4 3 -FakePaths
$qC = New-Folder $cfg 'Hidden' 'builtin:games' 7 2; $qC.Hidden = $true
$qD = Call (M $cfgT 'AddFolder') $cfg @('One app'); $qD.Items.Add((Example-Item 'solo')); $qD.ShowSingleIcon = $true   # its box is looked at too
$qFly = Closed-Folder $cfg @('run', 'off', 'run'); [void]$cfg.Folders.Remove($qFly)
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Height = 1280
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$rings = @('Focus', 'RoundFocus', 'RowFocus' | ForEach-Object { $win.Resources[$_] })
$iconPop = $win.FindName('IconPopup'); $iconBody = $iconPop.Child; $iconPop.Child = $null
$colorPop = $win.FindName('ColorPopup'); $colorBody = $colorPop.Child; $colorPop.Child = $null
$win.Show(); Pump 2000
Call (M $mgrT 'Say') $win @('A line about what was just done, with OK to put it away.') | Out-Null   # its OK button is looked at too
$iconDeco = Host $iconBody; $colorDeco = Host $colorBody   # (part P)
$flyQ = [Activator]::CreateInstance($flyT)
$first = $true
foreach ($l in @(@{ Theme = 'light'; Color = ''; Label = 'theme light' }, @{ Theme = 'black'; Color = ''; Label = 'theme black' },
                 @{ Theme = 'rose'; Color = ''; Label = 'theme rose' }, @{ Theme = 'custom'; Color = '#808080'; Label = 'own colour #808080' })) {
  $cfg.Theme = $l.Theme; $cfg.ThemeColor = $l.Color; Call $apply $null @($cfg) | Out-Null; Call $look $win @() | Out-Null
  Call $select $win @($qB, $false) | Out-Null; Pump 1200
  $list = $win.FindName('IconList'); if ($list.Items.Count -gt 0) { $list.SelectedIndex = 0 }; Pump 150
  if ($first) { Look-At $win 'Folders page' }
  Measure-Rings $win $win.ActualWidth $win.ActualHeight $null "$($l.Label), Folders page"
  $iconButton = @(Find-All $win.FindName('FolderList') ([System.Windows.Controls.Button])) | Where-Object { $cardT.IsInstanceOfType($_.DataContext) -and $_.Content -is [System.Windows.Controls.StackPanel] } | Select-Object -First 1
  Raise0 $iconButton; $iconDeco.UpdateLayout()
  if ($first) { Look-At $iconDeco 'icon picker' }
  Measure-Rings $iconDeco $iconDeco.ActualWidth $iconDeco.ActualHeight (Brush 'WinBg') "$($l.Label), icon picker"
  $iconPop.IsOpen = $false
  Call $select $win @($null, $true) | Out-Null; Pump 600
  $scroll = $win.FindName('SettingsScroll'); $at = 0.0
  while ($true) {
    $scroll.ScrollToVerticalOffset($at); $win.UpdateLayout()
    if ($first) { Look-At $win "Settings page from $([int]$at)" }
    Measure-Rings $win $win.ActualWidth $win.ActualHeight $null "$($l.Label), Settings page from $([int]$at)"
    if ($at -ge $scroll.ScrollableHeight) { break }
    $at = [Math]::Min($scroll.ScrollableHeight, $at + $scroll.ViewportHeight * 0.8)
  }
  $scroll.ScrollToVerticalOffset(0)
  Raise0 (@(Find-Buttons $win.FindName('AccentChoices')) | Where-Object { $_.DataContext.Hex -eq 'pick' }); $colorDeco.UpdateLayout()
  if ($first) { Look-At $colorDeco 'colour picker' }
  Measure-Rings $colorDeco $colorDeco.ActualWidth $colorDeco.ActualHeight (Brush 'WinBg') "$($l.Label), colour picker"
  $colorPop.IsOpen = $false
  if ($first) { Call $fill $flyQ @($qFly, $entries, $upSet) | Out-Null; Lay $flyQ.Content; Look-At $flyQ.Content 'pop-up' }
  $first = $false
}
"      controls looked at: $script:stopsSeen"
Check ("every control Tab can stop on, and every button, in the window (both pages, both pickers) and in the pop-up has a name a screen reader can say: {0} named, {1} without{2}" -f `
    $script:named, $script:unnamed.Count, $(if ($script:unnamed.Count) { ': ' + (($script:unnamed | Select-Object -First 8) -join '; ') })) ($script:unnamed.Count -eq 0 -and $script:named -gt 60)
Check ("each of them has the ring as its focus mark ({0} without{1}), and none marks the focus after a click ({2}{3})" -f `
    $script:ringless.Count, $(if ($script:ringless.Count) { ': ' + (($script:ringless | Select-Object -First 8) -join '; ') }), $script:clickMarks.Count, $(if ($script:clickMarks.Count) { ': ' + ($script:clickMarks -join '; ') })) `
  ($script:ringless.Count -eq 0 -and $script:clickMarks.Count -eq 0)
Check ("the ring, drawn as Windows draws it after a Tab on every control in view, stands out from what is there without it: {0} rings in 4 looks, {1} below 3 to 1; lowest {2:N2}: {3}" -f `
    $script:ringsMeasured, $script:ringFails, $script:ringWorst[0], $script:ringWorst[1]) ($script:ringFails -eq 0 -and $script:ringsMeasured -gt 200)
# which theme, highlight colour and pop-up theme are in use is told to a screen reader too (the item's status), not
# only drawn as a frame or a ring: exactly one of each
function In-Use($panel) { @(Find-Buttons $win.FindName($panel) | ForEach-Object { $p = $peerT::CreatePeerForElement($_); if ("$($p.GetItemStatus())") { "$($p.GetName()) ($($p.GetItemStatus()))" } }) -join ', ' }
$inUse1 = "$(In-Use 'ThemeChoices') | $(In-Use 'AccentChoices') | $(In-Use 'FlyThemeChoices')"
$cfg.Theme = 'rose'; $cfg.ThemeColor = ''; $cfg.Accent = '#E0632B'; $cfg.FlyoutTheme = 'forest'; Call $apply $null @($cfg) | Out-Null; Call $look $win @() | Out-Null; Pump 300
$inUse2 = "$(In-Use 'ThemeChoices') | $(In-Use 'AccentChoices') | $(In-Use 'FlyThemeChoices')"
$cfg.Theme = 'custom'; $cfg.ThemeColor = '#808080'; $cfg.Accent = ''; $cfg.FlyoutTheme = ''; Call $apply $null @($cfg) | Out-Null; Call $look $win @() | Out-Null
Check "a screen reader is told which theme, highlight colour and pop-up theme are in use: [$inUse1], after choosing others [$inUse2]" `
  ($inUse1 -eq 'Your own (in use) | The theme''s own (in use) | Same as window (in use)' -and $inUse2 -eq 'Rose (in use) | Orange (in use) | Forest (in use)')
$flyQ.Close(); foreach ($d in $iconDeco, $colorDeco) { [System.Windows.Window]::GetWindow($d).Close() }; $win.Close()

# ---------- R. Windows' animation setting ----------
"== R. animation effects"
# With "Animation effects" off in Windows (Settings, Accessibility, Visual effects), a folder's pop-up and the window's
# two pickers appear at once instead of fading in. Windows' setting is stood in for by Themes.MotionOverride. The
# pop-up is made and never shown; the pickers are opened with nothing in them.
$motionF = $themesT.GetField('MotionOverride', $BF); $motionP = $themesT.GetProperty('Motion', $BF)
$asWindows = $motionP.GetValue($null)
$flyR = [Activator]::CreateInstance($flyT); $appear = M $flyT 'Appear'
$win = [Activator]::CreateInstance($mgrT); $openNear = M $mgrT 'OpenNear'
$pops = @('IconPopup', 'ColorPopup' | ForEach-Object { $pp = $win.FindName($_); $pp.Child = $null; $pp })
$target = [System.Windows.Controls.Border]::new()
function Picker-Fades { (@($pops | ForEach-Object { Call $openNear $win @($_, $target, $target) | Out-Null; "$($_.PopupAnimation)"; $_.IsOpen = $false }) -join ',') }
try {
  $motionF.SetValue($null, $false)
  $flyR.Opacity = 0; Call $appear $flyR @() | Out-Null
  $offFly = "opacity $($flyR.Opacity), animated $($flyR.HasAnimatedProperties)"; $offPick = Picker-Fades
  $motionF.SetValue($null, $true)
  $flyR.Opacity = 0; Call $appear $flyR @() | Out-Null
  $onFly = "opacity $([Math]::Round($flyR.Opacity, 2)), animated $($flyR.HasAnimatedProperties)"; $onPick = Picker-Fades
} finally { $motionF.SetValue($null, $null) }
Check "animations off: the pop-up is there at once ($offFly), the pickers open without a fade ($offPick)" ($offFly -eq 'opacity 1, animated False' -and $offPick -eq 'None,None')
Check "animations on: the pop-up fades in ($onFly), the pickers fade in ($onPick)" ($onFly -eq 'opacity 0, animated True' -and $onPick -eq 'Fade,Fade')
Check "without the stand-in, Windows' own setting counts: $($motionP.GetValue($null)) (Windows: $([System.Windows.SystemParameters]::ClientAreaAnimation))" `
  ($motionP.GetValue($null) -eq [System.Windows.SystemParameters]::ClientAreaAnimation -and $asWindows -eq [System.Windows.SystemParameters]::ClientAreaAnimation)
$flyR.Close(); $win.Close()

# ---------- S. names of one's own for the icons in a folder ----------
"== S. names of one's own"
# An icon in a folder can be given a name of the user's own (FolderItem.Name). The window and the pop-up show it in
# place of the app's name; finding the icon and Auto-group still go by the app's own name. The folders hold made-up
# programs (their pictures are borrowed from real records, which are only read), and the settings go to the test
# folder. The box is typed in by setting its text, and Enter, Esc and the presses are raised on the controls: no key
# or click reaches Windows, and nothing takes the focus but in the last check of the window (Tab, see there).
Put-Files $null $null
$it = [Activator]::CreateInstance($itemT); $it.RegKey = 'k1'; $it.ExePath = 'C:\Apps\Example Chat\chat.exe'; $it.Title = 'Example Chat'
$plain = [System.Text.Json.JsonSerializer]::Serialize($it, $itemT)
$it.Name = 'Work chat'; $named = [System.Text.Json.JsonSerializer]::Serialize($it, $itemT)
$back = [System.Text.Json.JsonSerializer]::Deserialize($named, $itemT)
$noName = [System.Text.Json.JsonSerializer]::Deserialize('{ "RegKey": "k1", "ExePath": "C:\\Apps\\Example Chat\\chat.exe", "Title": "Example Chat", "HideWhenClosed": true }', $itemT)
Check "a name of one's own in the file: written as $([regex]::Match($named, '"Name":"[^"]*"').Value) (without one: $([regex]::Match($plain, '"Name":"[^"]*"').Value)), read back as '$($back.Name)', shown as '$($back.ShownName)', the app's name kept: '$($back.Title)'; what is worked out from it is not written: $($named -notmatch 'ShownName|HasOwnName'); an icon from a file without it is called '$($noName.ShownName)'" `
  ($named -match '"Name":"Work chat"' -and $plain -match '"Name":""' -and $back.Name -eq 'Work chat' -and $back.ShownName -eq 'Work chat' -and $back.Title -eq 'Example Chat' -and
   $named -notmatch 'ShownName|HasOwnName' -and $noName.Name -eq '' -and $noName.ShownName -eq 'Example Chat' -and $noName.HideWhenClosed)
$hand = [Activator]::CreateInstance($cfgT); $hf = Call (M $cfgT 'AddFolder') $hand @('By hand')
foreach ($n in @("  Two`r`nlines  ", ('x' * 70), $null, '   ', 'Fine')) { $h = [Activator]::CreateInstance($itemT); $h.Title = 'Example App'; $h.Name = $n; $hf.Items.Add($h) }
Call (M $cfgT 'Tidy') $hand @() | Out-Null
$tidied = @($hf.Items | ForEach-Object { "'$($_.Name)'" }) -join ' '
Check "names in a file edited by hand are tidied: line breaks, spaces round it, 70 letters, none, only spaces, a plain one -> $($tidied -replace 'x{60}', '<60 x>')" `
  ($tidied -eq "'Two lines' '$('x' * 60)' '' '' 'Fine'" -and $hf.Items[3].ShownName -eq 'Example App')

# finding the icon and Auto-group go by the app's own name, never by the user's
$sib = New-List $entT
foreach ($e in @(@('n1', 'Example Chat'), @('n2', 'Example Chat'), @('n3', 'Work chat'))) { $sib.Add((Reg-Entry $e[0] 'C:\TrayFoldersTest\chat.exe' $e[1])) }
$own1 = [Activator]::CreateInstance($itemT); $own1.RegKey = 'n1'; $own1.ExePath = 'C:\TrayFoldersTest\chat.exe'; $own1.Title = 'Example Chat'; $own1.Name = 'Work chat'
$sibs = Call (M (T 'TrayRegistry') 'Siblings') $null @($sib, $own1); $found = @($sibs | ForEach-Object { $_.Key }) -join ','
$ownCfg = [Activator]::CreateInstance($cfgT); $ownF = Call (M $cfgT 'AddFolder') $ownCfg @('Chat'); $ownF.Items.Add($own1)
$grouped = @(foreach ($e in $sib) { $one = New-List $entT; $one.Add($e); if ($null -ne (Call (M $mgrT 'FolderFor') $null @($one, $ownCfg))) { $e.Key } }) -join ','
$mineF = [Activator]::CreateInstance($folderT); $mineF.Name = 'Mine'
foreach ($x in @(@('C:\TrayFoldersTest\one.exe', 'Steam', 'Discord'), @('C:\TrayFoldersTest\two.exe', 'Epic Games Launcher', 'Slack'))) {
  $g = [Activator]::CreateInstance($itemT); $g.ExePath = $x[0]; $g.Title = $x[1]; $g.Name = $x[2]; $mineF.Items.Add($g) }
$fl = New-List $folderT; $fl.Add($mineF); $looseS = New-List $entT; $looseS.Add((Reg-Entry 'n9' 'C:\TrayFoldersTest\three.exe' 'Steam'))
$planS = Call (M $catzT 'Plan') $null @($looseS, $fl)
Check "an icon the app calls 'Example Chat', named 'Work chat': its records are those of 'Example Chat' ($found), not the one whose tooltip says 'Work chat'; the window and Auto-group count as in a folder: $grouped. Auto-group takes a folder of Steam and Epic Games named 'Discord' and 'Slack' by the user for games, and puts another Steam there: $(@($planS.Folders | ForEach-Object { "$($_.Folder)[$(@($_.Icons).Count)]" }) -join ' ')" `
  ($found -eq 'n1,n2' -and $grouped -eq 'n1,n2' -and $planS.Folders.Count -eq 1 -and [object]::ReferenceEquals($planS.Folders[0].Target, $mineF) -and $planS.Left.Count -eq 0)

# the window: the name on the card, the pencil and the box, and moves to other folders
$cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false
$sA = New-Folder $cfg 'Mine' '' 0 3 -FakePaths; $sB = New-Folder $cfg 'Other' '' 3 2 -FakePaths; $sC = New-Folder $cfg 'Third' '' 0 0 -FakePaths
$s1, $s2, $s3 = $sA.Items[0], $sA.Items[1], $sA.Items[2]
$s1.Title = 'Example Chat'; $s2.Title = 'Example Backup'; $s3.Title = 'Example Laptop'; $s1.Name = 'My own name'
Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Height = 1280
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$win.Show(); Pump 2000
$folderList = $win.FindName('FolderList'); $autoName = [System.Windows.Automation.AutomationProperties]
function Chip-Row($item) {   # the row of an icon's chip: its picture, its name, the box, the pencil, the eye and the ✕
  @(Find-All $folderList ([System.Windows.Controls.StackPanel])) | Where-Object { $chipT.IsInstanceOfType($_.DataContext) -and [object]::ReferenceEquals($_.DataContext.Item, $item) -and
    @($_.Children | Where-Object { $_ -is [System.Windows.Controls.TextBox] }).Count -eq 1 } | Select-Object -First 1
}
function Parts($item) { $row = Chip-Row $item
  @{ Row = $row; Name = @($row.Children | Where-Object { $_ -is [System.Windows.Controls.TextBlock] })[0]; Box = @($row.Children | Where-Object { $_ -is [System.Windows.Controls.TextBox] })[0]
     Pencil = @($row.Children | Where-Object { $_ -is [System.Windows.Controls.Button] -and $_.Tag -eq 'rename' })[0] } }
function Key($el, [System.Windows.Input.Key]$key) {
  $ka = [System.Windows.Input.KeyEventArgs]::new([System.Windows.Input.Keyboard]::PrimaryDevice, [System.Windows.PresentationSource]::FromVisual($el), 0, $key)
  $ka.RoutedEvent = [System.Windows.Input.Keyboard]::KeyDownEvent; $el.RaiseEvent($ka); $ka.Handled
}
function Saved-Item($item) { @((Get-Content $settings -Raw | ConvertFrom-Json).Folders | ForEach-Object { $f = $_; $_.Items | Where-Object RegKey -eq $item.RegKey | ForEach-Object { [pscustomobject]@{ Folder = $f.Name; Name = $_.Name } } }) }
$p1 = Parts $s1; $p2 = Parts $s2; $chip1 = $p1.Row.DataContext
Check "the card shows the name of one's own: '$($p1.Name.Text)'; the chip's tooltip starts with what the app calls it: $($chip1.Tip.StartsWith("The app calls it: $($s1.Title)`n")); its pencil says '$($p1.Pencil.ToolTip -replace [regex]::Escape($s1.Title), '<the app''s name>')' and a screen reader calls it '$($autoName::GetName($p1.Pencil))'. An icon without one shows the app's name ($($p2.Name.Text -eq $s2.Title)), its pencil says '$($p2.Pencil.ToolTip)'; the boxes are closed: $($p1.Box.Visibility)" `
  ($p1.Name.Text -eq 'My own name' -and $chip1.Tip.StartsWith("The app calls it: $($s1.Title)`n") -and $p1.Pencil.ToolTip -eq "Rename. The app calls it: $($s1.Title)" -and
   $autoName::GetName($p1.Pencil) -eq 'Rename My own name' -and $p2.Name.Text -eq $s2.Title -and $p2.Pencil.ToolTip -eq 'Give it a name of your own' -and $p1.Box.Visibility -eq 'Collapsed' -and $p2.Box.Visibility -eq 'Collapsed')
Raise0 $p2.Pencil; Pump 100
$opened = "box $($p2.Box.Visibility) with the app's name in it ($($p2.Box.Text -eq $s2.Title)), all of it selected ($($p2.Box.SelectionLength -eq $p2.Box.Text.Length)), the name $($p2.Name.Visibility), at most $($p2.Box.MaxLength) letters, called '$($autoName::GetName($p2.Box) -replace [regex]::Escape($s2.Title), '<the app''s name>')'"
$p2.Box.Text = 'Backups'; $win.UpdateLayout()
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-own-name-box.png')
$handled = Key $p2.Box 'Enter'
$right = "'$($s2.Name)', box $($p2.Box.Visibility), name $($p2.Name.Visibility) '$($p2.Name.Text)'"
Pump 1500
$sv = Saved-Item $s2; $p2 = Parts $s2
Check "the pencil opens a box in the name's place: $opened. 'Backups' and Enter (taken: $handled): $right; saved: '$($sv.Name)'; the card drawn anew shows '$($p2.Name.Text)'" `
  ($opened -eq "box Visible with the app's name in it (True), all of it selected (True), the name Collapsed, at most 60 letters, called 'Name for <the app's name>'" -and $handled -and
   $right -eq "'Backups', box Collapsed, name Visible 'Backups'" -and $sv.Count -eq 1 -and $sv[0].Name -eq 'Backups' -and $p2.Name.Text -eq 'Backups')
Render $win $win.ActualWidth 420 1.5 (Join-Path $OutDir 'window-own-name.png')
Raise0 $p2.Pencil; $p2.Box.Text = 'Something else'; $handled = Key $p2.Box 'Escape'; Pump 600
Check "Esc (taken: $handled) keeps the name as it was: '$($s2.Name)', the chip shows '$($p2.Name.Text)', box $($p2.Box.Visibility), saved '$((Saved-Item $s2)[0].Name)'" `
  ($handled -and $s2.Name -eq 'Backups' -and $p2.Name.Text -eq 'Backups' -and $p2.Box.Visibility -eq 'Collapsed' -and (Saved-Item $s2)[0].Name -eq 'Backups')
# a double click on a chip opens the box too; leaving the box saves it
$p3 = Parts $s3
$dc = [System.Windows.Input.MouseButtonEventArgs]::new([System.Windows.Input.Mouse]::PrimaryDevice, 0, [System.Windows.Input.MouseButton]::Left)
$dc.RoutedEvent = [System.Windows.UIElement]::MouseLeftButtonDownEvent
[System.Windows.Input.MouseButtonEventArgs].GetProperty('ClickCount').GetSetMethod($true).Invoke($dc, @(2)) | Out-Null
$p3.Row.Parent.RaiseEvent($dc)
$dbl = "box $($p3.Box.Visibility) with the app's name in it ($($p3.Box.Text -eq $s3.Title)), drag held $($null -ne (F $win '_pressed'))"
$p3.Box.Text = "  Spare`r`nlaptop  "
$p3.Box.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.UIElement]::LostFocusEvent)); Pump 1500
Check "a double click on a chip opens the box as well ($dbl); leaving the box saves what was typed, on one line and trimmed: '$($s3.Name)', saved '$((Saved-Item $s3)[0].Name)'" `
  ($dbl -eq "box Visible with the app's name in it (True), drag held False" -and $s3.Name -eq 'Spare laptop' -and (Saved-Item $s3)[0].Name -eq 'Spare laptop')
# a press elsewhere in the window saves it too; a press in the box itself does not
$press = M $mgrT 'Window_PreviewMouseDown'
function Press-On($el) { $md = [System.Windows.Input.MouseButtonEventArgs]::new([System.Windows.Input.Mouse]::PrimaryDevice, 0, [System.Windows.Input.MouseButton]::Left)
  $md.RoutedEvent = [System.Windows.UIElement]::PreviewMouseDownEvent; $md.Source = $el; Call $press $win @($win, $md) | Out-Null }
$p3 = Parts $s3; Raise0 $p3.Pencil; $p3.Box.Text = 'Pressed away'; $win.UpdateLayout()
$inBox = $p3.Box.Template.FindName('PART_ContentHost', $p3.Box)
Press-On $inBox; $stays = "$($null -ne $inBox) $($p3.Box.Visibility), name still '$($s3.Name)'"
Press-On (@(Find-All $win ([System.Windows.Controls.TextBlock]) | Where-Object Text -eq 'Your folders')[0]); Pump 1500
Check "a press in the box leaves it open ($stays); a press elsewhere in the window saves it: '$($s3.Name)', saved '$((Saved-Item $s3)[0].Name)'" `
  ($stays -eq "True Visible, name still 'Spare laptop'" -and $s3.Name -eq 'Pressed away' -and (Saved-Item $s3)[0].Name -eq 'Pressed away')
# the app's own name, or nothing, is no name of one's own; a long one is cut at 60 letters
$p3 = Parts $s3; Raise0 $p3.Pencil; $p3.Box.Text = $s3.Title; [void](Key $p3.Box 'Enter'); Pump 1500
$asApp = "'$($s3.Name)'"
$p2 = Parts $s2; Raise0 $p2.Pencil; $p2.Box.Text = '   '; [void](Key $p2.Box 'Enter'); Pump 1500
$p2 = Parts $s2
Check "typing the app's own name leaves no name of one's own ($asApp); an empty one goes back to the app's: '$($s2.Name)', the chip shows the app's name ($($p2.Name.Text -eq $s2.Title)), saved '$((Saved-Item $s2)[0].Name)', the pencil says '$($p2.Pencil.ToolTip)'" `
  ($asApp -eq "''" -and $s2.Name -eq '' -and $p2.Name.Text -eq $s2.Title -and (Saved-Item $s2)[0].Name -eq '' -and $p2.Pencil.ToolTip -eq 'Give it a name of your own')
Raise0 $p2.Pencil; $p2.Box.Text = 'y' * 80; [void](Key $p2.Box 'Enter'); Pump 1500
Check "a name of 80 letters is kept to 60: $($s2.Name.Length), saved $((Saved-Item $s2)[0].Name.Length)" ($s2.Name -eq 'y' * 60 -and (Saved-Item $s2)[0].Name -eq 'y' * 60)
# moved to another folder by dragging, or added to one from the list: the name goes along
Call $moveItem $win @((Chip $sA $s1), $sB, $null, $true) | Out-Null; Pump 1500
$sv = Saved-Item $s1
Check "an icon named 'My own name' dragged to the folder 'Other': there now $($sB.Items.Contains($s1)), named '$($s1.Name)', its chip there shows '$((Parts $s1).Name.Text)' ($((Parts $s1).Row.DataContext.Folder.Name)), saved so under '$($sv[0].Folder)': '$($sv[0].Name)'" `
  ($sB.Items.Contains($s1) -and -not $sA.Items.Contains($s1) -and $s1.Name -eq 'My own name' -and (Parts $s1).Name.Text -eq 'My own name' -and $sv.Count -eq 1 -and $sv[0].Folder -eq 'Other' -and $sv[0].Name -eq 'My own name')
$listRow = [Activator]::CreateInstance($rowT); $rowT.GetProperty('Entry').SetValue($listRow, (Reg-Entry $s1.RegKey $s1.ExePath 'Example Chat 2'))
$rowsToAdd = New-List $rowT; $rowsToAdd.Add($listRow)
Call (M $mgrT 'AddToFolder') $win @($sC, $rowsToAdd) | Out-Null; Pump 1500
$sv = Saved-Item $s1; $p1 = Parts $s1
Check "the same icon added to 'Third' from the list, where its app now calls it 'Example Chat 2': still one icon ($(@($cfg.AllItems | Where-Object RegKey -eq $s1.RegKey).Count)), the app's name brought up to date ('$($s1.Title)'), the name of one's own kept: '$($s1.Name)'; the chip shows '$($p1.Name.Text)', its pencil '$($p1.Pencil.ToolTip)'; saved under '$($sv[0].Folder)': '$($sv[0].Name)'" `
  (@($cfg.AllItems | Where-Object RegKey -eq $s1.RegKey).Count -eq 1 -and $sC.Items.Contains($s1) -and $s1.Title -eq 'Example Chat 2' -and $s1.Name -eq 'My own name' -and
   $p1.Name.Text -eq 'My own name' -and $p1.Pencil.ToolTip -eq 'Rename. The app calls it: Example Chat 2' -and $sv.Count -eq 1 -and $sv[0].Folder -eq 'Third' -and $sv[0].Name -eq 'My own name')
Render $win $win.ActualWidth 700 1.25 (Join-Path $OutDir 'window-own-name-moved.png')
# Tab from the open box to the pencil saves the name and draws the cards anew: the keyboard stays on that pencil, so
# the next Tab goes on from there. This check alone gives the window the keyboard (Focus(), as Tab does). The window
# is far off the screen and this process is in the background, so Windows does not bring it to the front.
$p3 = Parts $s3; Raise0 $p3.Pencil; $p3.Box.Text = 'Tabbed away'
$inBox = $p3.Box.Focus(); [void]$p3.Pencil.Focus()
$left = "box $($p3.Box.Visibility), name '$($s3.Name)'"
Pump 1500
$q3 = Parts $s3; $kb = [System.Windows.Input.Keyboard]::FocusedElement
Check "Tab from the open name box (it had the keyboard: $inBox) to the pencil: $left, saved '$((Saved-Item $s3)[0].Name)'; the card drawn anew ($(-not [object]::ReferenceEquals($q3.Pencil, $p3.Pencil))) has the keyboard on its pencil: $([object]::ReferenceEquals($kb, $q3.Pencil)) (on: $(if ($kb) { "$($kb.GetType().Name) $($kb.Tag)" } else { 'nothing' }))" `
  ($inBox -and $left -eq "box Collapsed, name 'Tabbed away'" -and (Saved-Item $s3)[0].Name -eq 'Tabbed away' -and
   -not [object]::ReferenceEquals($q3.Pencil, $p3.Pencil) -and [object]::ReferenceEquals($kb, $q3.Pencil))
$win.Close()

# the pop-up: the name under the icon, at the top while the pointer is on it, its tooltip, and what a screen reader says
$cfg.ShowNames = $true; $cfg.IconSize = 20; Call $apply $null @($cfg) | Out-Null
$pf = Closed-Folder $cfg @('run', 'off-hide', 'run'); $pf.Items[0].Name = 'Mail at work'; $pf.Items[1].Name = 'Notes'
$flyS = [Activator]::CreateInstance($flyT); SetF $flyS '<Folder>k__BackingField' $pf; Call $fill $flyS @($pf, $entries, $upSet) | Out-Null
$closedNow = (@(F $flyS '_tiles') | ForEach-Object { $_.Title }) -join ' | '
$upToo = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase); [void]$upToo.Add($me); [void]$upToo.Add($pf.Items[1].ExePath)
Call $fill $flyS @($pf, $entries, $upToo) | Out-Null; $card = $flyS.Content; Lay $card
Render $card $card.DesiredSize.Width $card.DesiredSize.Height 2 (Join-Path $OutDir 'popup-own-names.png') $taskbar
$tileButtons = @(Find-All $flyS.FindName('Tiles') ([System.Windows.Controls.Button]))
$under = (@(Find-All $flyS.FindName('Tiles') ([System.Windows.Controls.TextBlock])) | ForEach-Object Text) -join ' | '
$header = $flyS.FindName('Header')
(M $flyT 'Tile_Enter').Invoke($flyS, @($tileButtons[0], $null)) | Out-Null; $onFirst = $header.Text
(M $flyT 'Tile_Leave').Invoke($flyS, @($tileButtons[0], $null)) | Out-Null
Check "the pop-up with names: while the app named 'Notes' is closed it is left out [$closedNow]; back, it is there again with its name: under the icons [$under]; at the top with the pointer on the first: '$onFirst', then '$($header.Text)'" `
  ($closedNow -eq 'Mail at work | run2' -and $under -eq 'Mail at work | Notes | run2' -and $onFirst -eq 'Mail at work' -and $header.Text -eq 'Closed test')
Check "the tile named 'Mail at work': tooltip '$($tileButtons[0].ToolTip -replace "`n", ' / ')', a screen reader says '$($autoName::GetName($tileButtons[0]))' and '$($autoName::GetHelpText($tileButtons[0]))'; the tile with the app's own name has no tooltip ($($null -eq $tileButtons[2].ToolTip)) and says '$($autoName::GetName($tileButtons[2]))'" `
  ($tileButtons[0].ToolTip -eq "Mail at work`nThe app calls it: run0" -and $autoName::GetName($tileButtons[0]) -eq 'Mail at work' -and $autoName::GetHelpText($tileButtons[0]) -eq 'The app calls it: run0' -and
   $null -eq $tileButtons[2].ToolTip -and $autoName::GetName($tileButtons[2]) -eq 'run2' -and $autoName::GetHelpText($tileButtons[2]) -eq '')
$flyS.Close()

# version 0.1.0 rewrote the settings and dropped the names: they come back from the backup, as the other options do
Put-Files $null $null
$withNames = [Activator]::CreateInstance($cfgT)
$f = (Call (M $cfgT 'AddFolder') $withNames @('Chat')); $f.Id = 'f1'; $f.Items.Add((Example-App 'k1' 'Chat')); $f.Items.Add((Example-App 'k2' 'Mail'))
$f = (Call (M $cfgT 'AddFolder') $withNames @('Tools')); $f.Id = 'f2'; $f.Items.Add((Example-App 'k3' 'Sync'))
$withNames.Folders[0].Items[0].Name = 'Work chat'; $withNames.Folders[1].Items[0].Name = 'Backups'
$withNames.Save(); $namesText = Get-Content $settings -Raw
function Names-Of($c) { ($c.Folders | ForEach-Object { "$($_.Name)[" + ((@($_.Items) | ForEach-Object { "$($_.RegKey)=$($_.ShownName)" }) -join ' ') + ']' }) -join ' ' }
$alone = Names-Of (Old-Load $v010)
Put-Files $v010 $namesText; $c = Call $load $null @(); $merged = Names-Of $c; $said = Said
$c.Save(); $noticeP.SetValue($null, $null); $again = Names-Of (Call $load $null @())
Check "version 0.1.0 rewrote the settings (it moved Sync to Messages): read alone they are $alone; with the backup $merged; '$said'; after the next save and start: $again" `
  ($alone -eq 'Messages[k1=Example Chat k3=Example Sync] Tools[k2=Example Mail] New[k5=Example Radio]' -and
   $merged -eq 'Messages[k1=Work chat k3=Backups] Tools[k2=Example Mail] New[k5=Example Radio]' -and
   $said -eq 'An older version of Tray Folders rewrote the settings. Options it does not know were put back from the backup.' -and $again -eq $merged)
Put-Files $null $null; $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
Check "writes of a real tray switch tried since part L (all refused by the guard): $($script:realWrites.Count)" ($script:realWrites.Count -eq 0)

# ---------- T. settings in a file ----------
"== T. settings in a file"
# "Save settings to a file…" and "Load settings from a file…" on the Settings page, without their file dialogs: the
# files are in the test folder. What belongs to this PC must not travel with the folders: which icons the app hid
# here (it has to put exactly those back), and the numbers Explorer knows the folder icons by.
$stT = T 'SettingsTransfer'; $exportM = M $stT 'Export'; $importM = M $stT 'Import'; $importFromM = M $stT 'ImportFrom'
function Uints([uint32[]]$n) { $s = [System.Collections.Generic.HashSet[uint32]]::new(); foreach ($x in $n) { [void]$s.Add($x) }; , $s }
function Import-Text($text, $cfg, [uint32[]]$taken = @()) { Call $importM $null @($text, $cfg, (Uints $taken)) }
function Uids-Of($c) { "$((@($c.Folders) | ForEach-Object { "$($_.Name)=$($_.Uid)" }) -join ' '), next $($c.NextUid)" }
function This-Pc($c) { "hidden [$(Kept $c)] learned $($c.LearnedNames.Count) card seen=$($c.SeenIntro) left properly=$($c.CleanExit)" }
# this PC: two folders, three icons the app hid, a name it learned, the card at the first start not put away yet
$here = [Activator]::CreateInstance($cfgT)
$here.Theme = 'forest'; $here.FlyoutTheme = 'rose'; $here.IconSize = 24; $here.HoverDelayMs = 400; $here.HideClosedApps = $true
$f = (Call (M $cfgT 'AddFolder') $here @('Chat')); $f.Id = 'f1'; $f.Items.Add((Example-App 'k1' 'Chat')); $f.Items.Add((Example-App 'k2' 'Mail' $true)); $f.Items[0].Name = 'Work chat'
$f = (Call (M $cfgT 'AddFolder') $here @('Tools')); $f.Id = 'f2'; $f.Icon = 'builtin:star'; $f.Items.Add((Example-App 'k3' 'Sync'))
foreach ($k in 'k1', 'k2', 'k3') { $here.HiddenKeys.Add($k) }
$learned = New-List ([string]); $learned.Add('Example Chat'); $here.LearnedNames['C:\Apps\Example Chat\chat.exe'] = $learned
$here.CleanExit = $false; $here.SeenIntro = $false
$hereIs = "$(Names-Of $here) | $(Describe $here) | $(Uids-Of $here) | $(This-Pc $here)"
$text = Call $exportM $null @($here); $json = $text | ConvertFrom-Json; $keys = @($json.PSObject.Properties.Name)
$pcOnly = @('HiddenKeys', 'NextUid', 'LearnedNames', 'ClickLayouts', 'CleanExit', 'SeenIntro', 'AutoGroupSeen', 'LastReleaseCheckUtc' | Where-Object { $_ -in $keys })
$withUid = @($json.Folders | Where-Object { $_.PSObject.Properties.Name -contains 'Uid' }).Count
Check "a file of settings begins with its mark: $($keys[0])='$($json.Kind)', $($keys[1])='$($json.SavedBy)'; then $($keys.Count - 2) settings with $(@($json.Folders).Count) folders; of what belongs to this PC it has [$($pcOnly -join ', ')], folders with their icon's number: $withUid" `
  ($keys[0] -eq 'Kind' -and $json.Kind -eq 'Tray Folders settings' -and $keys[1] -eq 'SavedBy' -and $json.SavedBy -like 'Tray Folders 0.*' -and
   @($json.Folders).Count -eq 2 -and $json.Theme -eq 'forest' -and $json.IconSize -eq 24 -and $pcOnly.Count -eq 0 -and $withUid -eq 0)
$saved = Join-Path $dataDir 'my settings.json'; Call (M $stT 'ExportTo') $null @($here, $saved) | Out-Null
$back = Call $importFromM $null @($saved, $here, (Uints @()))
Check "'Save settings to a file…' writes the same text ($((Get-Content -LiteralPath $saved -Raw) -ceq $text)); the app's own settings file is left alone [$(Files)]; read back: '$($back.Text -replace "`n", ' / ')'" `
  ((Get-Content -LiteralPath $saved -Raw) -ceq $text -and (Files) -eq '' -and $null -ne $back.Config -and
   $back.Text -eq ('Replace your 2 folders and options with the 2 folders in this file?' + "`n`n" + 'The tray follows the new folders and options at once. “Start with Windows” stays as it is. If you may want yours back, press Cancel and save them to a file first.'))

# the file on another PC: one folder of its own, one icon it hid, and Explorer keeps records of two more icons of the app there
$there = [Activator]::CreateInstance($cfgT); $there.NextUid = 500
$f = (Call (M $cfgT 'AddFolder') $there @('Old')); $f.Id = 'old'; $f.Items.Add((Example-App 'x1' 'Radio')); $there.HiddenKeys.Add('x1')
$there.SeenIntro = $true; $there.CleanExit = $false
$thereIs = "$(Names-Of $there) | $(Uids-Of $there) | $(This-Pc $there)"
$r = Import-Text $text $there @(501, 502); $got = $r.Config
Check "loaded on another PC: '$($r.Text.Split("`n")[0])' [$(Names-Of $got)], the options of the file: $((Describe $got) -eq (Describe $here)); icon numbers: $(Uids-Of $got) (that PC: $(Uids-Of $there), Explorer knows 501 and 502); that PC's own: $(This-Pc $got)" `
  ($r.Text.Split("`n")[0] -eq 'Replace your 1 folder and options with the 2 folders in this file?' -and (Names-Of $got) -eq (Names-Of $here) -and (Describe $got) -eq (Describe $here) -and
   (Uids-Of $got) -eq 'Chat=503 Tools=504, next 505' -and (This-Pc $got) -eq 'hidden [x1] learned 0 card seen=True left properly=False' -and -not $r.HideArrow)
$r2 = Import-Text $text $here @(100, 101)
Check "loaded back on this PC: [$(Names-Of $r2.Config)], icon numbers as they were: $(Uids-Of $r2.Config); this PC's own as it was: $(This-Pc $r2.Config); nothing was changed before the question is answered: $("$(Names-Of $here) | $(Describe $here) | $(Uids-Of $here) | $(This-Pc $here)" -eq $hereIs), $("$(Names-Of $there) | $(Uids-Of $there) | $(This-Pc $there)" -eq $thereIs)" `
  ((Names-Of $r2.Config) -eq (Names-Of $here) -and (Uids-Of $r2.Config) -eq 'Chat=100 Tools=101, next 102' -and (This-Pc $r2.Config) -eq 'hidden [k1 k2 k3] learned 1 card seen=False left properly=False' -and
   "$(Names-Of $here) | $(Describe $here) | $(Uids-Of $here) | $(This-Pc $here)" -eq $hereIs -and "$(Names-Of $there) | $(Uids-Of $there) | $(This-Pc $there)" -eq $thereIs)
# the app's own settings file, copied from this PC: what belongs to this PC in it is left out all the same
$r3 = Import-Text (As-Json $here) $there @()
Check "the app's own settings.json is read too: [$(Names-Of $r3.Config)], $(Uids-Of $r3.Config), $(This-Pc $r3.Config)" `
  ((Names-Of $r3.Config) -eq (Names-Of $here) -and (Uids-Of $r3.Config) -eq 'Chat=501 Tools=502, next 503' -and (This-Pc $r3.Config) -eq 'hidden [x1] learned 0 card seen=True left properly=False')
# one written by version 0.1.0 (part I), which put no number in it, and one of this version from before files had one
$r5 = Import-Text $v010 $there @(); $r6 = Import-Text $unnumbered $there @()
Check "the settings.json of version 0.1.0, with no number in it, is read too: '$($r5.Text.Split("`n")[0])' [$(Names-Of $r5.Config)], hover=$($r5.Config.OpenOnHover) size=$($r5.Config.IconSize), $(Uids-Of $r5.Config), $(This-Pc $r5.Config); this version's without its number: $(@($r6.Config.Folders).Count) folders" `
  ($r5.Text.Split("`n")[0] -eq 'Replace your 1 folder and options with the 3 folders in this file?' -and
   (Names-Of $r5.Config) -eq 'Messages[k1=Example Chat k3=Example Sync] Tools[k2=Example Mail] New[k5=Example Radio]' -and -not $r5.Config.OpenOnHover -and $r5.Config.IconSize -eq 24 -and
   (Uids-Of $r5.Config) -eq 'Messages=501 Tools=502 New=503, next 504' -and (This-Pc $r5.Config) -eq 'hidden [x1] learned 0 card seen=True left properly=False' -and @($r6.Config.Folders).Count -eq 3)
# edited by hand: two folders with one id, empty places, a number written in, the arrow off
$edited = '{ "Kind": "Tray Folders settings", "HideChevron": true, "Folders": [ { "Id": "same", "Name": "A", "Uid": 500, "Items": [ null, { "RegKey": "k1" } ] }, { "Id": "same", "Name": "B" }, null, { "Name": null, "Items": null } ] }'
$r4 = Import-Text $edited $there @()
$ids = @($r4.Config.Folders | ForEach-Object Id | Select-Object -Unique).Count
Check "a file edited by hand: $(Uids-Of $r4.Config), $ids different ids, A has $(@($r4.Config.Folders[0].Items).Count) icon; the arrow: the file wants it off ($($r4.HideArrow)), the settings keep it as it is until Windows switches it ($($r4.Config.HideChevron)); '$($r4.Text.Split("`n")[0])'" `
  ((Uids-Of $r4.Config) -eq 'A=501 B=502 Folder=503, next 504' -and $ids -eq 3 -and @($r4.Config.Folders[0].Items).Count -eq 1 -and $r4.HideArrow -and -not $r4.Config.HideChevron -and
   $r4.Text.Split("`n")[0] -eq 'Replace your 1 folder and options with the 3 folders in this file?')
# files that are refused change nothing
$refused = [ordered]@{
  'cut short' = "{ `"Kind`": `"Tray Folders settings`",`n  `"Folders`": [`n"; 'not JSON' = 'Tray Folders'; 'another program''s file' = '{ "categories": [], "leaveAlone": [] }'
  'another program''s list of folders' = '{ "Folders": [ { "Name": "Photos" } ], "NextUid": 3 }'
  'a list' = '[ 1, 2 ]'; 'a value of the wrong kind' = '{ "Kind": "Tray Folders settings", "Folders": "none" }' }
$said = [ordered]@{}; foreach ($k in $refused.Keys) { $x = Import-Text $refused[$k] $there @(); $said[$k] = if ($x.Config) { 'TAKEN' } else { $x.Text } }
$big = Join-Path $dataDir 'big.json'; [IO.File]::WriteAllBytes($big, [byte[]]::new(4MB + 1))
$said['too large'] = (Call $importFromM $null @($big, $there, (Uints @()))).Text
$said['not there'] = (Call $importFromM $null @((Join-Path $dataDir 'no such file.json'), $there, (Uints @()))).Text
$held = [IO.File]::Open($saved, 'Open', 'Read', 'None')   # another program has the file open and lets no one read it
try { $said['in use'] = (Call $importFromM $null @($saved, $there, (Uints @()))).Text } finally { $held.Dispose() }
Check "refused: $(($said.Keys | ForEach-Object { "$_ -> '$($said[$_])'" }) -join '; '); the settings in use are as they were: $("$(Names-Of $there) | $(Uids-Of $there) | $(This-Pc $there)" -eq $thereIs)" `
  ($said['cut short'] -eq 'This file is damaged (line 3) and could not be read, so nothing was changed.' -and $said['not JSON'] -eq 'This file is damaged (line 1) and could not be read, so nothing was changed.' -and
   $said['another program''s file'] -eq 'This file does not hold Tray Folders settings, so nothing was changed. Choose a file made with “Save settings to a file…”.' -and
   $said['another program''s list of folders'] -eq $said['another program''s file'] -and
   $said['a list'] -eq $said['another program''s file'] -and $said['a value of the wrong kind'] -eq 'This file is damaged and could not be read, so nothing was changed.' -and
   $said['too large'] -eq 'This file is too large to hold Tray Folders settings, so nothing was changed.' -and $said['not there'] -eq 'The file is not there any more, so nothing was changed.' -and
   $said['in use'] -eq 'Another program is using the file, so nothing was changed. Close it and try again.' -and
   "$(Names-Of $there) | $(Uids-Of $there) | $(This-Pc $there)" -eq $thereIs)
# a file that cannot be saved is told in plain words too, not in the words of the error
function Save-Said($path) {
  try { Call (M $stT 'ExportTo') $null @($here, $path) | Out-Null; 'SAVED' }
  catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; Call (M $stT 'Failed') $null @($e, $true) }
}
$noFolder = Save-Said (Join-Path $dataDir 'no such folder\my settings.json')
$held = [IO.File]::Open($saved, 'Open', 'ReadWrite', 'None')
try { $inUse = Save-Said $saved } finally { $held.Dispose() }
Get-ChildItem $dataDir -Filter '*.tmp' | Remove-Item -Force
Check "saving where the folder is gone: '$noFolder'; over a file another program holds open: '$inUse'" `
  ($noFolder -eq 'The file could not be saved: its folder is not there any more. Choose another place.' -and
   $inUse -eq 'The file could not be saved there: Windows did not allow it. Close any program that has it open, or choose another place.')

# Loaded through the window: saved and applied as a change made there. Made-up icon records under the test key again
# (as in parts H and J): icons of the old folder that are in no new folder are put back, those of the new folders are
# hidden, and what the app remembers as hidden is this PC's own list.
Remove-Item -LiteralPath "HKCU:\$fakeRoot" -Recurse -Force -ErrorAction SilentlyContinue
New-Record 'mail' 'Example Mail' 1; New-Record 'chat' 'Example Chat' 1; New-Record 'sync' 'Example Sync' 1; New-Record 'other' 'Example Other' 1
[void]$setArrow.Invoke($null, @($false, 'test start', $false))
$rootF.SetValue($null, $fakeRoot); $refuseF.SetValue($null, $refuser); $script:refuse = $null
$win = $null
try {
  if ($rootF.GetValue($null) -ne $fakeRoot) { throw 'the icon records could not be pointed at the test key: stopping before anything is written' }
  Put-Files $null $null
  $c = Call $load $null @(); $c.Theme = 'light'; $c.SeenIntro = $true
  $fo = (Call (M $cfgT 'AddFolder') $c @('Examples')); foreach ($n in 'mail', 'chat') { $fo.Items.Add((Example-Item $n)) }
  Started $c; Call $hide $null @() | Out-Null
  $before = "$(Switches), remembered [$(Kept $c)]"
  $win = New-Window; Call $select $win @($null, $true) | Out-Null; Pump 600
  # from another PC: Sync and Mail in folders of their own, another theme, larger icons, the arrow off; that PC hid 'other'
  $other = [Activator]::CreateInstance($cfgT); $other.Theme = 'forest'; $other.IconSize = 24; $other.HideChevron = $true; $other.NextUid = 300
  $f = (Call (M $cfgT 'AddFolder') $other @('Sync')); $f.Items.Add((Example-Item 'sync'))
  $f = (Call (M $cfgT 'AddFolder') $other @('Mail')); $f.Items.Add((Example-Item 'mail'))
  $other.HiddenKeys.Add('other')
  $r = Import-Text (Call $exportM $null @($other)) $c @(101)
  # while the question is open, the app hides one more icon: the settings put to use remember it all the same
  Set-ItemProperty -Path "HKCU:\$fakeRoot\other" -Name IsPromoted -Value 0; $c.HiddenKeys.Add('other')
  $meanwhile = "$(Switches), remembered [$(Kept $c)], read from the file with [$(Kept $r.Config)]"
  Call (M $mgrT 'UseSettings') $win @($r, 'from another PC.json') | Out-Null; Pump 1500
  $now = $appT.GetProperty('Config', $BF).GetValue($null); $sv = Saved; $status = $win.FindName('TransferStatus')
  $after = "$(Switches), remembered [$(Kept $now)]"
  $status.BringIntoView(); Pump 400
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-settings-file.png')
  Check "loaded through the window, before [$before], while the question was open [$meanwhile]: after [$after]; in use: $([object]::ReferenceEquals($now, $r.Config)), $(Uids-Of $now); saved: [$(@($sv.Folders | ForEach-Object Name) -join ' ')] theme $($sv.Theme) size $($sv.IconSize) hidden [$(Saved-Keys)]" `
    ($before -eq 'chat=0 mail=0 other=1 sync=1, remembered [chat mail]' -and $meanwhile -eq 'chat=0 mail=0 other=0 sync=1, remembered [chat mail other], read from the file with [chat mail]' -and
     $after -eq 'chat=1 mail=0 other=1 sync=0, remembered [mail sync]' -and
     [object]::ReferenceEquals($now, $r.Config) -and (Uids-Of $now) -eq 'Sync=102 Mail=103, next 104' -and
     (@($sv.Folders | ForEach-Object Name) -join ' ') -eq 'Sync Mail' -and $sv.Theme -eq 'forest' -and $sv.IconSize -eq 24 -and (Saved-Keys) -eq 'mail sync')
  Check "the Settings page follows: icon size $(Picked 'IconSizeSeg'), the arrow's box $($win.FindName('ChevronBox').IsChecked), the arrow off in Windows $($isHidden.GetValue($null)) and in the settings $($now.HideChevron) (saved $($sv.HideChevron)); under the buttons ($($status.Visibility)): '$($status.Text)'" `
    ((Picked 'IconSizeSeg') -eq '24' -and $win.FindName('ChevronBox').IsChecked -and $isHidden.GetValue($null) -and $now.HideChevron -and $sv.HideChevron -and
     $status.IsVisible -and $status.Text -eq 'The 2 folders and options from “from another PC.json” are in use now.')
  # A pass over the tray that began with the settings of before ends only now, and learns what an icon calls itself
  # (Matcher.Match with a made-up button and record): it must not save those settings over the ones in use. What it
  # learned is kept all the same, and goes into the file with the next save of the settings in use.
  $btnT = T 'TrayButton'; $matchM = M (T 'Matcher') 'Match'
  function Pass-Learns($cfgOf, $key, $tip) {
    $b = [Activator]::CreateInstance($btnT); $btnT.GetProperty('Name').SetValue($b, $tip); $bs = New-List $btnT; $bs.Add($b)
    $es = New-List $entT; $es.Add((Reg-Entry $key 'C:\TrayFoldersTest\radio.exe' $tip)); [void](Call $matchM $null @($bs, $es, $cfgOf, $null))
  }
  Pass-Learns $c 'radio' 'Example Radio'
  $sv = Saved; $oldPass = "saved [$(@($sv.Folders | ForEach-Object Name) -join ' ')] theme $($sv.Theme) hidden [$(Saved-Keys)]; learned, in the settings in use: $($now.LearnedNames.ContainsKey('radio'))"
  Pass-Learns $now 'radio 2' 'Example Radio 2'
  $learnedNow = @((Saved).LearnedNames.PSObject.Properties.Name | Where-Object { $_ -like 'radio*' } | Sort-Object) -join ', '
  Check "a pass that began with the settings of before and learns a name: $oldPass; one with the settings in use saves them, with both names: [$learnedNow]" `
    ($oldPass -eq 'saved [Sync Mail] theme forest hidden [mail sync]; learned, in the settings in use: True' -and $learnedNow -eq 'radio, radio 2' -and
     (@((Saved).Folders | ForEach-Object Name) -join ' ') -eq 'Sync Mail')
}
finally {
  if ($win) { $win.Close() }
  $script:refuse = $null; $quiet = [Activator]::CreateInstance($cfgT); $quiet.HideGrouped = $false; Set-Config $quiet
  [void]$setArrow.Invoke($null, @($false, 'the checks of part T are over', $false))
  $refuseF.SetValue($null, $guard); $rootF.SetValue($null, $realRoot)
  Put-Files $null $null
}

# ---------- U. the command line ----------
"== U. the command line"
# What the arguments are read as, whether the window opens, and what a copy started with --exit does. The app is not
# started: a copy "that runs" is another process (no window) holding a single-instance mark and listening to signals,
# all with names of this test's own. The app's real names would reach a copy of the app that may be running.
$parse = M (T 'StartArgs') 'Parse'
function Args-Of([string[]]$a) { if (-not $a) { $a = [string[]]::new(0) }; $p = Call $parse $null @(, $a); (@('Restore', 'Exit', 'Show', 'Background', 'Quiet') | Where-Object { $p.$_ }) -join '+' }
$cases = [ordered]@{ '' = ''; '--exit' = 'Exit'; '--EXIT --Quiet' = 'Exit+Quiet'; '--show' = 'Show'; '--show --background' = 'Show+Background'
  '--background' = 'Background'; '--exit --show' = 'Exit'; '--show --restore --exit --quiet' = 'Restore+Quiet'; 'C:\some file.txt --show' = 'Show'; '-exit /show' = '' }
$read = [ordered]@{}; foreach ($k in $cases.Keys) { $read[$k] = Args-Of @(if ($k -eq 'C:\some file.txt --show') { 'C:\some file.txt', '--show' } elseif ($k) { $k -split ' ' }) }
Check "the arguments as read: $(($read.Keys | ForEach-Object { "'$_' -> $(if ($read[$_]) { $read[$_] } else { 'nothing' })" }) -join '; ')" `
  (@($cases.Keys | Where-Object { $read[$_] -ne $cases[$_] }).Count -eq 0)
$opensM = M $appT 'OpensWindow'; $withFolder = [Activator]::CreateInstance($cfgT); [void](Call (M $cfgT 'AddFolder') $withFolder @('Chat')); $noFolder = [Activator]::CreateInstance($cfgT)
function Opens([string[]]$a, $cfg) { if (-not $a) { $a = [string[]]::new(0) }; [bool](Call $opensM $null @((Call $parse $null @(, $a)), $cfg)) }
$w1 = Opens @() $withFolder; $w2 = Opens @('--background') $withFolder; $w3 = Opens @('--background') $noFolder; $w4 = Opens @('--background', '--show') $withFolder; $w5 = Opens @('--show') $noFolder
$onlySingle = [Activator]::CreateInstance($cfgT); $os = Call (M $cfgT 'AddFolder') $onlySingle @('Chat'); $os.ShowSingleIcon = $true; $os.Items.Add([Activator]::CreateInstance($itemT))
$onlyHidden = [Activator]::CreateInstance($cfgT); (Call (M $cfgT 'AddFolder') $onlyHidden @('Chat')).Hidden = $true
$w6 = Opens @('--background') $onlySingle; $w7 = Opens @('--background') $onlyHidden
Check "the window opens at a start: plain $w1; started with Windows (--background) $w2, with no folder yet $w3, with only a folder that shows its single icon itself $w6, with only a hidden folder $w7; --show --background $w4; --show $w5" `
  ($w1 -and -not $w2 -and $w3 -and $w4 -and $w5 -and $w6 -and -not $w7)
$names = @('MutexName', 'ShowEventName', 'QuitEventName', 'ExitEventName' | ForEach-Object { $appT.GetField($_, $BF).GetRawConstantValue() })
Check "the mark and the three signals have names of their own: $($names -join ', ')" (@($names | Select-Object -Unique).Count -eq 4 -and $names[3] -eq 'TrayFolders.Exit')

$askM = M $appT 'AskToExit'; $mark = "TrayFoldersTest.Mark.$PID"; $ring = "TrayFoldersTest.Exit.$PID"; $older = "TrayFoldersTest.Quit.$PID"; $readyName = "TrayFoldersTest.Ready.$PID"
function Ask([int]$waitMs, [int]$startMs) { $sw = [System.Diagnostics.Stopwatch]::StartNew(); $res = Call $askM $null @($mark, $ring, $older, $waitMs, $startMs); [pscustomobject]@{ Code = $res.Item1; Said = $res.Item2 -replace "`n+", ' / '; Ms = $sw.ElapsedMilliseconds } }
# a copy "that runs": takes the mark, says it is ready, then listens to $listen (none: it never answers) and lets go of
# the mark when rung, or ends without letting go ('drop'). Its exit code is 7 when it was rung, 6 when it was not.
function Start-Copy($listen, [switch]$Drop) {
  $body = "`$m = [System.Threading.Mutex]::new(`$true, '$mark'); `$heard = `$false; " +
    $(if ($listen) { "`$e = [System.Threading.EventWaitHandle]::new(`$false, 'AutoReset', '$listen'); " } else { '' }) +
    "[System.Threading.EventWaitHandle]::OpenExisting('$readyName').Set() | Out-Null; " +
    $(if ($listen) { "`$heard = `$e.WaitOne(15000); Start-Sleep -Milliseconds 300; " } else { 'Start-Sleep -Seconds 15; ' }) +
    $(if ($Drop) { '' } else { "`$m.ReleaseMutex(); " }) + "exit (6 + [int]`$heard)"
  $psi = [System.Diagnostics.ProcessStartInfo]::new((Get-Process -Id $PID).Path); $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
  foreach ($a in '-NoProfile', '-NonInteractive', '-Command', $body) { $psi.ArgumentList.Add($a) }
  $ready = [System.Threading.EventWaitHandle]::new($false, [System.Threading.EventResetMode]::AutoReset, $readyName)
  try { $p = [System.Diagnostics.Process]::Start($psi); if (-not $ready.WaitOne(20000)) { $p.Kill(); throw 'the stand-in copy did not start' } } finally { $ready.Dispose() }
  $p
}
function Ended($p) { $done = $p.WaitForExit(20000); if (-not $done) { $p.Kill() }; $code = if ($done) { $p.ExitCode } else { 'still running' }; $p.Dispose(); $code }
Put-Files $null $null
$none = Ask 2000 300
Check "--exit with no copy running: exit code $($none.Code) after $($none.Ms) ms, '$($none.Said)'" ($none.Code -eq 0 -and $none.Ms -lt 1000 -and $none.Said -eq 'Tray Folders is not running.')
$p = Start-Copy $ring; $answers = Ask 10000 3000; $heard = Ended $p
Check "a copy that answers: exit code $($answers.Code) after $($answers.Ms) ms, '$($answers.Said)'; it was rung ($heard)" ($answers.Code -eq 0 -and $answers.Ms -ge 250 -and $answers.Ms -lt 8000 -and $answers.Said -eq 'Tray Folders has closed.' -and $heard -eq 7)
$p = Start-Copy $older; $oldCopy = Ask 10000 500; $heard = Ended $p
Check "a copy of an older version, which listens only to ""quit"": rung that way after $($oldCopy.Ms) ms, exit code $($oldCopy.Code), '$($oldCopy.Said)'; it was rung ($heard)" ($oldCopy.Code -eq 0 -and $oldCopy.Ms -ge 500 -and $oldCopy.Said -eq 'Tray Folders has closed.' -and $heard -eq 7)
$p = Start-Copy $ring -Drop; $dropped = Ask 10000 3000; $heard = Ended $p
Check "a copy that ends without letting go of the mark (as a copy that is killed): exit code $($dropped.Code), '$($dropped.Said)'; it was rung ($heard)" ($dropped.Code -eq 0 -and $dropped.Said -eq 'Tray Folders has closed.' -and $heard -eq 7)
$p = Start-Copy $null; $deaf = Ask 1500 300; $p.Kill(); [void](Ended $p)
Check "a copy that does not answer: exit code $($deaf.Code) after $($deaf.Ms) ms, '$($deaf.Said)'" `
  ($deaf.Code -eq 1 -and $deaf.Ms -ge 1400 -and $deaf.Ms -lt 4000 -and $deaf.Said -eq 'Tray Folders is running and did not close when asked. / If it does not answer, stop it: in Task Manager, on the Details tab, end TrayFolders.exe.')
Check "asking to exit read and wrote no settings [$(Files)] and left the settings in use as they were ($($appT.GetProperty('Config', $BF).GetValue($null).Folders.Count) folders)" ((Files) -eq '' -and $appT.GetProperty('Config', $BF).GetValue($null).Folders.Count -eq 0)

# ---------- V. the buttons that go online ----------
"== V. the buttons that go online"
# Nothing goes online here: Categories.FetchOverride answers in GitHub's place, with what a request can meet (no
# connection, no answer in time, an error from GitHub, an answer that cannot be read). The troubleshooting log is a
# file in the test folder (Log.PathOverride). No newer list is ever answered, so nothing is saved.
$infoT = T 'AppInfo'; $ver = $infoT.GetProperty('Version', $BF).GetValue($null)
$listUrl = $infoT.GetField('CategoriesUrl', $BF).GetRawConstantValue(); $releaseApi = $infoT.GetField('LatestReleaseApi', $BF).GetRawConstantValue()
$fetchF = $catsT.GetField('FetchOverride', $BF); $netLog = Join-Path $dataDir 'online.log'
$updateM = M $catsT 'UpdateFromGitHub'; $checkM = M $catsT 'CheckForUpdate'
$script:asked = [System.Collections.ArrayList]::new(); $script:answer = $null
function Failing($ex) { [System.Threading.Tasks.Task]::FromException[string]($ex) }
function Answering([string]$text) { [System.Threading.Tasks.Task]::FromResult[string]($text) }
function Both($answer) { $script:answer = $answer; "$((Call $updateM $null @()).Result) | $((Call $checkM $null @()).Result.Item1)" }
$win = $null
try {
  $fetchF.SetValue($null, [Func[string, System.Threading.Tasks.Task[string]]] { param($url) [void]$script:asked.Add($url); & $script:answer })
  $logF.SetValue($null, $netLog); Remove-Item -LiteralPath $netLog -ErrorAction SilentlyContinue
  $unreach = 'Could not reach GitHub. Check the connection and try again.'
  $said = [ordered]@{
    'no connection' = Both { Failing ([System.Net.Http.HttpRequestException]::new('No such host is known. (raw.githubusercontent.com:443)', [System.Net.Sockets.SocketException]::new(11001))) }
    'no answer in time' = Both { Failing ([System.Threading.Tasks.TaskCanceledException]::new('The request was canceled due to the configured HttpClient.Timeout of 12 seconds elapsing.')) }
    'an error from GitHub' = Both { Failing ([System.Net.Http.HttpRequestException]::new('Response status code does not indicate success: 503 (Service Unavailable).', $null, [System.Net.HttpStatusCode]::ServiceUnavailable)) }
    'not found' = Both { Failing ([System.Net.Http.HttpRequestException]::new('Response status code does not indicate success: 404 (Not Found).', $null, [System.Net.HttpStatusCode]::NotFound)) }
    'a page instead of an answer' = Both { Answering '<html>a sign-in page of a hotel network</html>' }
    'an answer without a number' = Both { Answering '{ "message": "API rate limit exceeded" }' }
  }
  $errorText = @($said.Values | Where-Object { $_ -match 'No such host|Timeout|status code|SocketException|<html>|rate limit' })
  Check "what the two buttons say (the list | a newer version): $(($said.Keys | ForEach-Object { "$_ -> '$($said[$_])'" }) -join '; '); the text of an error in it: $($errorText.Count)" `
    ($said['no connection'] -eq "$unreach | $unreach" -and $said['no answer in time'] -eq "$unreach | $unreach" -and
     $said['an error from GitHub'] -eq 'GitHub could not answer right now (error 503). Try again later. | GitHub could not answer right now (error 503). Try again later.' -and
     $said['not found'] -eq "The list was not found on GitHub, so the one you have stays in use. | No release has been published yet. You have version $ver." -and
     $said['a page instead of an answer'] -eq "The list on GitHub could not be read, so the one you have stays in use. | GitHub's answer could not be read. Try again later." -and
     ($said['an answer without a number'] -split ' \| ')[1] -eq "GitHub's answer could not be read. Try again later." -and $errorText.Count -eq 0)
  $logged = @(Get-Content -LiteralPath $netLog -ErrorAction SilentlyContinue | ForEach-Object { $_.Substring(13) })
  Check "the details go to the troubleshooting log ($($logged.Count) lines): '$($logged[0])' ... '$($logged[3])'" `
    ($logged.Count -eq 8 -and $logged[0] -like 'Fetching the category list failed: HttpRequestException: No such host is known. (raw.githubusercontent.com:443) (*)' -and
     $logged[3] -like 'Asking for the newest release failed: TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout*')
  $script:answer = { Answering '{ "tag_name": "v9.0.0" }' }; $newer = (Call $checkM $null @()).Result
  $script:answer = { Answering '{ "tag_name": "v0.0.1" }' }; $older = (Call $checkM $null @()).Result
  Check "a newer release: '$($newer.Item1)' ($($newer.Item2)); an older one: '$($older.Item1)' ($($older.Item2))" `
    ($newer.Item1 -eq "Version 9.0.0 is available (you have $ver)." -and $newer.Item2 -and $older.Item1 -eq "You have the newest version ($ver)." -and -not $older.Item2)
  $where = @($script:asked | Select-Object -Unique)
  Check "the addresses asked: $($where -join ', ') ($($script:asked.Count) asks), each one an https address at GitHub" `
    ($where.Count -eq 2 -and $where -contains $listUrl -and $where -contains $releaseApi -and @($where | Where-Object { $_ -notmatch '^https://(raw\.githubusercontent\.com|api\.github\.com)/' }).Count -eq 0)
  # the window: opening it and its Settings page asks nothing; the buttons say what they fetch and from where
  $script:asked.Clear()
  $win = New-Window; Call $select $win @($null, $true) | Out-Null; Pump 600
  $openedAsked = $script:asked.Count
  $tips = [ordered]@{}; foreach ($n in 'CategoryUpdateButton', 'UpdateButton', 'CategoryPageButton', 'ProjectPageButton', 'ReportButton') { $tips[$n] = "$($win.FindName($n).ToolTip)" -replace "`n", ' / ' }
  Check "opening the window asked GitHub $openedAsked times; the tooltips: $(($tips.Keys | ForEach-Object { "$($win.FindName($_).Content): '$($tips[$_])'" }) -join '; ')" `
    ($openedAsked -eq 0 -and $tips['CategoryUpdateButton'] -eq "Downloads one file, the shared list of app categories, from GitHub: / $listUrl / Nothing about your PC or your apps is sent." -and
     $tips['UpdateButton'] -eq "Asks GitHub for the number of the newest release: / $releaseApi / Nothing is downloaded or installed, and nothing about your PC is sent." -and
     $tips['CategoryPageButton'] -like 'Opens the shared list in your browser*https://github.com/*' -and $tips['ProjectPageButton'] -like 'Opens the project''s page in your browser: / https://github.com/*' -and
     $tips['ReportButton'] -eq 'Open a bug report form on GitHub')
  $report = M $infoT 'ReportUrl'
  $bug = Call $report $null @($false, $true, 150)
  $idea = Call $report $null @($true, $false, 150)
  Check "bug reports include only basic diagnostics and feedback can omit them" (
    $bug -like 'https://github.com/*/issues/new?template=bug_report.yml&version=*&windows=*&display=150%25' -and
    $idea.EndsWith('/issues/new?template=feature_request.yml'))
  foreach ($seg in 'IconSizeSeg', 'ColumnsSeg') {
    foreach ($b in $win.FindName($seg).Children) {
      Check "$seg $($b.Tag) has a fast tooltip" ($b.ToolTip -and [System.Windows.Controls.ToolTipService]::GetInitialShowDelay($b) -le 250)
    }
  }
  $script:answer = { Failing ([System.Net.Http.HttpRequestException]::new('No such host is known.')) }
  Raise $win.FindName('CategoryUpdateButton'); Raise $win.FindName('UpdateButton'); Pump 600
  $s1 = $win.FindName('CategoryStatus').Text; $s2 = $win.FindName('UpdateStatus').Text
  $script:answer = { Answering '{ "tag_name": "v9.0.0" }' }; $ub = $win.FindName('UpdateButton'); Raise $ub; Pump 600
  $win.FindName('UpdateStatus').BringIntoView(); Pump 400
  Render $win $win.ActualWidth $win.ActualHeight 1.25 (Join-Path $OutDir 'window-settings-online.png')
  Check "pressed without a connection, under the list: '$s1'; under the version: '$s2'; then with a newer release: '$($win.FindName('UpdateStatus').Text)', the button '$($ub.Content)': '$("$($ub.ToolTip)" -replace "`n", ' / ')' ($($script:asked.Count) asks, one per press)" `
    ($s1 -eq $unreach -and $s2 -eq $unreach -and $win.FindName('UpdateStatus').Text -eq "Version 9.0.0 is available (you have $ver)." -and $ub.Content -eq 'Open the download page' -and
     "$($ub.ToolTip)" -like 'Opens the page of the newest release in your browser:*https://github.com/*/releases/latest' -and $script:asked.Count -eq 3)
}
finally {
  if ($win) { $win.Close() }
  $fetchF.SetValue($null, $null); $logF.SetValue($null, $null)
}
Check "writes of a real tray switch tried since part T (all refused by the guard): $($script:realWrites.Count)" ($script:realWrites.Count -eq 0)

# ---------- W. a program's own icon, whatever its file is called ----------
"== W. a program's own icon, whatever its file is called"
# A tray program's file need not end in .exe. Windows' icon for such a file is the one of its type (a blank page for a
# .bin), which shows nothing of the app; the app takes the icon stored in the file. A Windows DLL, read where it is,
# stands in: it stores icons of its own, and Windows shows the plain icon of DLLs for it. Nothing is copied or written.
function Raw-Pixels($img) {
  $b = [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($img, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $buf = [byte[]]::new($b.PixelWidth * $b.PixelHeight * 4); $b.CopyPixels($buf, $b.PixelWidth * 4, 0); , $buf
}
function Pixels($img) {
  if (-not $img) { return $null }
  "$($img.PixelWidth)x$($img.PixelHeight) " + [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]](Raw-Pixels $img))).Substring(0, 12)
}
function Png-Bytes([int]$size) {
  $wb = [System.Windows.Media.Imaging.WriteableBitmap]::new($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Bgra32, $null)
  $px = [byte[]]::new($size * $size * 4); for ($i = 0; $i -lt $px.Length; $i += 4) { $px[$i] = 0x30; $px[$i + 1] = 0x90; $px[$i + 2] = 0xE0; $px[$i + 3] = 255 }
  $wb.WritePixels([System.Windows.Int32Rect]::new(0, 0, $size, $size), $px, $size * 4, 0)
  $enc = [System.Windows.Media.Imaging.PngBitmapEncoder]::new(); $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($wb))
  $ms = [IO.MemoryStream]::new(); $enc.Save($ms); , $ms.ToArray()
}
$exeIconM = M $gfx 'ExeIcon'; $ownIconM = M $gfx 'OwnIcon'; $typeIconM = M $gfx 'TypeIcon'; $pictureM = M $gfx 'Picture'; $pictureForM = M $gfx 'PictureFor'
$dll = Join-Path ([Environment]::SystemDirectory) 'shell32.dll'
$prog = Join-Path ([Environment]::GetFolderPath('Windows')) 'regedit.exe'
$plain = Join-Path $dataDir 'notes.bin'; Set-Content -LiteralPath $plain 'not a program'
$missing = Join-Path $dataDir 'gone.bin'
$own = Pixels (Call $ownIconM $null @($dll)); $type = Pixels (Call $typeIconM $null @($dll)); $shown = Pixels (Call $exeIconM $null @($dll))
Check "a file that is not an .exe and stores icons (shell32.dll) shows the first icon stored in it ($shown), not Windows' icon for its type ($type)" `
  ($own -and $type -and $shown -eq $own -and $own -ne $type)
# for a program named .exe nothing may change: the icon stored in it is the one Windows showed for it before (Windows
# hands that one over through its list of icons, which rounds a few colours: a shade of difference is allowed)
$progOwn = Call $ownIconM $null @($prog); $progType = Call $typeIconM $null @($prog); $large = (T 'Native').GetMethod('GetSystemMetrics', $BF).Invoke($null, @(11))
$far = -1; $alphaOff = -1
if ($progOwn -and $progType -and $progOwn.PixelWidth -eq $progType.PixelWidth -and $progOwn.PixelHeight -eq $progType.PixelHeight) {
  $a = [byte[]](Raw-Pixels $progOwn); $b = [byte[]](Raw-Pixels $progType); $far = 0; $alphaOff = 0
  for ($i = 0; $i -lt $a.Length; $i++) { $d = [Math]::Abs([int]$a[$i] - [int]$b[$i]); if ($i % 4 -eq 3) { if ($d -gt 8) { $alphaOff++ } } elseif ($d -gt 24) { $far++ } }
}
Check "a program named .exe shows the icon Windows showed for it before (regedit.exe: $(Pixels $progOwn) against $(Pixels $progType); colours off by more than a shade: $far, transparency off: $alphaOff), at the size of Windows' large icons (Windows says $large px)" `
  ($progOwn -and (Pixels (Call $exeIconM $null @($prog))) -eq (Pixels $progOwn) -and $progOwn.PixelWidth -eq $large -and $far -ge 0 -and $far -le $a.Length / 100 -and $alphaOff -eq 0)
$plainOwn = Call $ownIconM $null @($plain); $plainShown = Pixels (Call $exeIconM $null @($plain)); $plainType = Pixels (Call $typeIconM $null @($plain))
Check "a file that stores no icon has none of its own ($($null -eq $plainOwn)) and shows Windows' icon for its type ($plainShown)" ($null -eq $plainOwn -and $plainShown -and $plainShown -eq $plainType)
$missOwn = Call $ownIconM $null @($missing); $missShown = Call $exeIconM $null @($missing); $noted = $gfx.GetField('Missing', $BF).GetValue($null).Contains($missing)
Check "a file that is not there has no icon: own $($null -eq $missOwn), shown $($null -eq $missShown), noted as missing so Windows is asked once: $noted" `
  ($null -eq $missOwn -and $null -eq $missShown -and $noted)
# a tray record's picture: Explorer's snapshot when it is 20 px or more, else the program's own icon, else the snapshot
function Snap-Entry($key, $exe, $size) { $e = Reg-Entry $key $exe 'made up'; if ($size) { $entT.GetProperty('IconPng').SetValue($e, [byte[]](Png-Bytes $size)) }; $e }
$cases = @(
  @{ what = 'a 16 px snapshot of a DLL-like program'; e = (Snap-Entry 'w-small-dll' $dll 16); want = $own },
  @{ what = 'a 16 px snapshot of a file without an icon'; e = (Snap-Entry 'w-small-plain' $plain 16); want = (Pixels (Call (M $gfx 'DecodePng') $null @(, [byte[]](Png-Bytes 16)))) },
  @{ what = 'a 32 px snapshot of a DLL-like program'; e = (Snap-Entry 'w-big-dll' $dll 32); want = (Pixels (Call (M $gfx 'DecodePng') $null @(, [byte[]](Png-Bytes 32)))) },
  @{ what = 'no snapshot, a file without an icon'; e = (Snap-Entry 'w-none-plain' $plain 0); want = $plainType }
)
foreach ($c in $cases) {
  $got = Pixels (Call $pictureM $null @($c.e))
  Check "picture for $($c.what): $got" ($got -and $got -eq $c.want)
}
# an icon in a folder whose record Windows no longer has: the program's own icon
$it = [Activator]::CreateInstance($itemT); $it.RegKey = 'w-gone'; $it.ExePath = $dll; $it.Title = 'made up'
$noEntries = New-List $entT
$forItem = Pixels (Call $pictureForM $null @($it, $noEntries))
Check "an icon in a folder with no record left shows its program's own icon ($forItem)" ($forItem -eq $own)

# ---------- X. tools/suggest-categories.ps1 matches keywords the way the app does ----------
"== X. tools/suggest-categories.ps1 matches keywords the way the app does"
# The script carries a copy of Categorizer.Hay and Categorizer.Hit, and reads the fixed list of security software out
# of Categorizer.cs: both have to keep up with the app.
$suggest = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\tools\suggest-categories.ps1')
$copy = [regex]::Match($suggest, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@").Groups[1].Value
Check "suggest-categories.ps1 holds its copy of the matcher" ($copy -match 'class CategoryMatch')
if (-not ('CategoryMatch' -as [type])) { Add-Type -TypeDefinition $copy }
$catT = T 'Categorizer'; $hayM = M $catT 'Hay'; $hitM = M $catT 'Hit'
$texts = 'ShareX', 'AcPowerNotification', 'nordvpn | NordVPN', 'Steam Client WebHelper', 'obs64 | OBS Studio', 'AeroZoom',
  'preset manager', 'SignalRGB', 'Battle.net', 'cpu-z | CPU-Z', 'Ünïcode Ápp', ''
$keys = 'sharex', 'share', '=x', 'power', '*vpn', 'vpn', '=vpn', 'steam', 'webhelper', '=obs', 'obs', '=zoom', 'zoom', 'eset',
  '=eset', 'signal', '=signal', 'rgb', 'battle.net', 'net', 'cpu-z', '=z', 'ünïcode', '*ápp'
$differ = foreach ($t in $texts) {
  $hay = Call $hayM $null @($t)
  if ($hay -cne [CategoryMatch]::Hay($t)) { "Hay('$t')" }
  foreach ($k in $keys) { if ([bool](Call $hitM $null @($hay, $k)) -ne [CategoryMatch]::Hit($hay, $k)) { "Hit('$t', '$k')" } }
}
Check "the script's Hay and Hit agree with the app's for $($texts.Count) texts and $($keys.Count) keywords$(if ($differ) { ': differ in ' + ($differ -join ', ') })" (-not $differ)
$fixed = [string[]]$catT.GetField('SecuritySoftware', $BF).GetValue($null)
$code = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\TrayFolders\Categorizer.cs')
# with the pattern the script uses, taken out of the script
$pattern = [regex]::Match($suggest, "(?m)^\`$securityPattern = '([^']+)'").Groups[1].Value
$read = [string[]]@(if ($pattern) { [regex]::Matches([regex]::Match($code, $pattern).Groups[1].Value, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value } })
Check "the script reads the same $($fixed.Count) names of security software out of Categorizer.cs as the app holds" ($pattern -and ($read -join ',') -ceq ($fixed -join ','))
# and its copy of how leaveAlone is read leaves alone the icons the app leaves alone (made-up icon records, read
# by the app's own IdentityText: nothing is read from or written to the registry)
$identM = M $catT 'IdentityText'; $aloneM = M $catT 'ShouldLeaveAlone'
$leaveList = [string[]]$catsT.GetProperty('Current', $BF).GetValue($null).LeaveAlone
$cases = [ordered]@{
  'C:\TrayFoldersTest\TrafficMonitor\TrafficMonitor.exe' = 'TrafficMonitor'   # a plain keyword on the list
  'C:\TrayFoldersTest\Tools\mytrafficmonitorplus.exe' = 'Speed'               # a plain one counts anywhere, even inside a word
  'C:\TrayFoldersTest\Vendor\avgui.exe' = 'AVG'                               # "=avg" is a whole word here
  'C:\TrayFoldersTest\Avgas\avgas.exe' = 'Avgas Planner'                      # and not here
  'C:\TrayFoldersTest\Avira\avtray.exe' = 'Avira'                             # security software
  'C:\TrayFoldersTest\Preset\preset.exe' = 'Preset Manager'                   # "=eset" is not a word in "preset"
  'C:\TrayFoldersTest\Acme\timesheet.exe' = 'Acme Timesheet'                  # nothing to leave alone
}
$n = 0
$alike = foreach ($p in $cases.Keys) {
  $e = Reg-Entry "kx$n" $p $cases[$p]; $n++
  $title = $entT.GetProperty('Title').GetValue($e)
  [pscustomobject]@{ Exe = Split-Path -Leaf $p; App = [bool](Call $aloneM $null @($e))
    Mine = [CategoryMatch]::LeftAlone([CategoryMatch]::Hay((Call $identM $null @($p)) + ' | ' + $title), $leaveList, $read) }
}
$unlike = @($alike | Where-Object { $_.App -ne $_.Mine } | ForEach-Object Exe)
Check "the script leaves alone the same made-up icons as the app: $(@($alike | Where-Object App).Count) of $($alike.Count)$(if ($unlike) { '; not for ' + ($unlike -join ', ') })" `
  (-not $unlike -and @($alike | Where-Object App).Count -eq 4)

# ---------- Y. icons as their apps draw them now ----------
"== Y. icons as their apps draw them now"
# Live icons (LiveIcons) come from the window that stands in front of the taskbar while the setting is on. That window
# is not put up here (LiveIcons.NoStandIn): the requests an app would send to the taskbar are made by hand and handed to
# TrayChannels.Note as the window hands them over, with the answer the taskbar gave, and nothing is sent to Explorer
# (other than asking it where an icon is) or to any other program. They name the taskbar's own window, so they count as requests about icons 0xBEEF and so on of
# Explorer's, which has no such icons. The pictures are plain red and blue squares made here. Last, the window's own
# procedure is called by hand, with a window of this test playing the taskbar.
$liveT = T 'LiveIcons'; $nativeT = T 'Native'
$liveT.GetField('NoStandIn', $BF).SetValue($null, $true)
$listT = [Collections.Generic.IReadOnlyList`1].MakeGenericType($entT)
$noteM = (T 'TrayChannels').GetMethod('Note', $BF); $picM = (T 'Gfx').GetMethod('Picture', $BF, $null, [Type[]]@($entT), $null); $setLiveM = M $liveT 'Set'
$forM = $liveT.GetMethod('For', $BF, $null, [Type[]]@($entT), $null); $forAllM = $liveT.GetMethod('For', $BF, $null, [Type[]]@($entT, $listT), $null)
$stampM = M $liveT 'Stamp'
Add-Type -AssemblyName System.Drawing
function Square($color) { $b = [System.Drawing.Bitmap]::new(16, 16); $g = [System.Drawing.Graphics]::FromImage($b); $g.Clear($color); $g.Dispose(); $h = $b.GetHicon(); $b.Dispose(); $h }
function Lo32($v) { [BitConverter]::ToInt32([BitConverter]::GetBytes([long]$v), 0) }
# a Shell_NotifyIcon request as it reaches the taskbar's window: { signature, NIM_ message, NOTIFYICONDATA with 32-bit
# handles }, handed to $use as the WM_COPYDATA's lParam
function With-Request([uint32]$what, [IntPtr]$hwnd, [uint32]$uid, [uint32]$flags, [IntPtr]$icon, [scriptblock]$use, [uint32]$version = 0, [uint32]$callback = 0) {
  $size = 964; $data = [Runtime.InteropServices.Marshal]::AllocHGlobal($size); $cds = [Runtime.InteropServices.Marshal]::AllocHGlobal(24)
  try {
    [Runtime.InteropServices.Marshal]::Copy([byte[]]::new($size), 0, $data, $size)
    foreach ($f in @(@(0, 0x34753423), @(4, $what), @(8, 956), @(12, $hwnd.ToInt64()), @(16, $uid), @(20, $flags), @(24, $callback), @(28, $icon.ToInt64()), @(808, $version))) {
      [Runtime.InteropServices.Marshal]::WriteInt32($data, $f[0], (Lo32 $f[1])) }
    [Runtime.InteropServices.Marshal]::WriteInt64($cds, 0, 1); [Runtime.InteropServices.Marshal]::WriteInt32($cds, 8, $size)
    [Runtime.InteropServices.Marshal]::WriteIntPtr($cds, 16, $data)
    & $use $cds
  } finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($cds); [Runtime.InteropServices.Marshal]::FreeHGlobal($data) }
}
# as the window hands it over, with the taskbar's answer: Explorer turns down an add for an icon it has already
function Tray-Request([uint32]$what, [IntPtr]$hwnd, [uint32]$uid, [uint32]$flags, [IntPtr]$icon, [bool]$accepted = $false) {
  With-Request $what $hwnd $uid $flags $icon { param($cds) [bool](Call $noteM $null @($cds, $accepted)) }
}
$script:liveAll = New-List $entT   # the records the app knows of, for the pictures (filled below)
function Live-Of($e) { Call $forM $null @($e) }
function Stamp-Of($e) { [long](Call $stampM $null @($e, $script:liveAll)) }
# wait (at most 2 s) for the picture to be drawn on its own thread
function Wait-Stamp($e, [long]$after) { for ($i = 0; $i -lt 40 -and (Stamp-Of $e) -le $after; $i++) { Pump 50 }; Stamp-Of $e }
function Middle($bmp) { if (-not $bmp) { return 'none' }; $px = [byte[]]::new(4); $bmp.CopyPixels([System.Windows.Int32Rect]::new(8, 8, 1, 1), $px, 4, 0); "$($px[2]),$($px[1]),$($px[0])" }
$taskbar = Call (M $nativeT 'FindTopLevel') $null @('Shell_TrayWnd', $false)
if ($taskbar -eq [IntPtr]::Zero) { Check "live icons: no taskbar window to make requests about (no Explorer): skipped" $true }
else {
  $pidArgs = [object[]]@($taskbar, [uint32]0); [void]$nativeT.GetMethod('GetWindowThreadProcessId', $BF).Invoke($null, $pidArgs)
  $shellPath = Call (M $nativeT 'ProcessPath') $null @([uint32]$pidArgs[1])
  function Live-Entry($key, $exe, $tip, [uint32]$uid) { $e = Reg-Entry $key $exe $tip; $entT.GetProperty('Uid').SetValue($e, [Nullable[uint32]]$uid); $e }
  $le = Live-Entry 'live1' $shellPath 'Live test' 0xBEEF; $script:liveAll.Add($le)
  $red = Square ([System.Drawing.Color]::Red); $blue = Square ([System.Drawing.Color]::Blue)
  try {
    Call $setLiveM $null @($false) | Out-Null
    $offAnswer = Tray-Request 0 $taskbar 0xBEEF 0x3 $red; Pump 300
    Check "setting off: an icon's new picture is not kept: $(Middle (Live-Of $le)), stamp $(Stamp-Of $le); Explorer's answer is passed on (asked: $offAnswer)" `
      ($null -eq (Live-Of $le) -and (Stamp-Of $le) -eq 0 -and -not $offAnswer)

    Call $setLiveM $null @($true) | Out-Null
    $addAnswer = Tray-Request 0 $taskbar 0xBEEF 0x3 $red; $s1 = Wait-Stamp $le 0
    $shown = Call $picM $null @($le); $live1 = Live-Of $le
    Check "setting on, the app adds its icon in red: kept ($(Middle $live1), stamp $s1), and the pop-up shows that picture: $([object]::ReferenceEquals($shown, $live1)); Explorer's answer is passed on (asked: $addAnswer)" `
      ($s1 -gt 0 -and (Middle $live1) -eq '255,0,0' -and [object]::ReferenceEquals($shown, $live1) -and -not $addAnswer)
    [void](Tray-Request 1 $taskbar 0xBEEF 0x4 ([IntPtr]::Zero)); Pump 300; $s2 = Stamp-Of $le
    [void](Tray-Request 1 $taskbar 0xBEEF 0x2 $blue); $s3 = Wait-Stamp $le $s2
    Check "a change of its tooltip only keeps the picture (stamp $s1 -> $s2); a new picture in blue replaces it: $(Middle (Live-Of $le)), stamp $s3" `
      ($s2 -eq $s1 -and $s3 -gt $s2 -and (Middle (Live-Of $le)) -eq '0,0,255')
    $otherId = Live-Entry 'live2' $shellPath 'Live test' 0xBEF0
    $otherApp = Live-Entry 'live3' 'C:\TrayFoldersTest\Other\other.exe' 'Live test' 0xBEEF
    $guarded = Live-Entry 'live4' $shellPath 'Windows Security' 0xBEEF
    Check "another icon of the same program, the same id of another program, and an icon that is security software get nothing: $(Middle (Live-Of $otherId)), $(Middle (Live-Of $otherApp)), $(Middle (Live-Of $guarded))" `
      ($null -eq (Live-Of $otherId) -and $null -eq (Live-Of $otherApp) -and $null -eq (Live-Of $guarded))

    # A program whose icon id changes with every start: its record names an old id (0xB0B). Its one icon goes with
    # it, also when another record of the same icon (same name) names that icon's id, but not an icon whose id a
    # record of another icon of the program names, nor one of two.
    $moved = Live-Entry 'live6' $shellPath 'Live test' 0xB0B
    $named = Live-Entry 'live8' $shellPath 'Another icon' 0xBEEF
    $alone = New-List $entT; $alone.Add($moved)
    $both = New-List $entT; $both.Add($moved); $both.Add($named)
    $twin = New-List $entT; $twin.Add($moved); $twin.Add($le)
    $m1 = Call $forAllM $null @($moved, $alone); $m2 = Call $forAllM $null @($moved, $both); $m4 = Call $forAllM $null @($moved, $twin)
    $second = Live-Entry 'live7' $shellPath 'Live test' 0xBEF1
    [void](Tray-Request 0 $taskbar 0xBEF1 0x3 $red); for ($i = 0; $i -lt 40 -and $null -eq (Live-Of $second); $i++) { Pump 50 }
    $m3 = Call $forAllM $null @($moved, $alone)
    [void](Tray-Request 2 $taskbar 0xBEF1 0 ([IntPtr]::Zero)); Pump 300
    Check "an icon whose id changed since its record was made: its program's one icon $(Middle $m1), also with a record of it under that id: $(Middle $m4); not when another icon's record names that id: $(Middle $m2); not when the program has two icons: $(Middle $m3)" `
      ((Middle $m1) -eq '0,0,255' -and (Middle $m4) -eq '0,0,255' -and $null -eq $m2 -and $null -eq $m3)

    # a request about an icon of this program (the folder icons are ours) is not kept
    $own = [System.Windows.Interop.HwndSource]::new(0, 0, 0, 0, 0, 'live test', [IntPtr]::Zero)
    try {
      $ownPath = Call (M $nativeT 'ProcessPath') $null @([uint32][Environment]::ProcessId)
      $oe = Live-Entry 'live5' $ownPath 'Live test' 0xBEEF
      [void](Tray-Request 0 $own.Handle 0xBEEF 0x3 $red); Pump 300
      Check "a request about an icon of the app's own is not kept: $(Middle (Live-Of $oe))" ($null -eq (Live-Of $oe))
    } finally { $own.Dispose() }

    [void](Tray-Request 2 $taskbar 0xBEEF 0 ([IntPtr]::Zero)); Pump 300; $afterDelete = Live-Of $le
    [void](Tray-Request 0 $taskbar 0xBEEF 0x3 $red); $s4 = Wait-Stamp $le $s3; $live2 = Live-Of $le
    # many apps give the same picture again with each change of the tooltip: nothing to draw again
    [void](Tray-Request 1 $taskbar 0xBEEF 0x6 $red); Pump 500; $s5 = Stamp-Of $le; $same = [object]::ReferenceEquals((Live-Of $le), $live2)
    Call $setLiveM $null @($false) | Out-Null; $afterOff = Live-Of $le
    $fallback = Call $picM $null @($le)
    Check "the app takes its icon away: $(Middle $afterDelete); added again: kept (stamp $s4); the same picture again: stamp $s5, the same picture kept: $same; the setting off: $(Middle $afterOff), and the picture is Windows' again: $(-not [object]::ReferenceEquals($fallback, $live2))" `
      ($null -eq $afterDelete -and $s4 -gt $s3 -and $s5 -eq $s4 -and $same -and $null -eq $afterOff -and (Stamp-Of $le) -eq 0 -and
       $null -ne $live2 -and -not [object]::ReferenceEquals($fallback, $live2))
  }
  finally {
    Call $setLiveM $null @($false) | Out-Null
    [void](T 'Native').GetMethod('DestroyIcon', $BF).Invoke($null, @($red)); [void](T 'Native').GetMethod('DestroyIcon', $BF).Invoke($null, @($blue))
  }

  # The window's own procedure, with a window of this test as the taskbar (TrayChannels._real): what it answers to
  # icon requests decides what the app hears and how the icon is called from then on.
  if (-not ('PretendTaskbar' -as [type])) {
    Add-Type -ReferencedAssemblies ([System.Windows.Interop.HwndSource].Assembly.Location), ([System.Windows.Threading.DispatcherObject].Assembly.Location) -TypeDefinition @'
using System; using System.Windows.Interop;
public sealed class PretendTaskbar : IDisposable {
    public readonly HwndSource Window = new HwndSource(0, 0, 0, 0, 0, "pretend taskbar", IntPtr.Zero);
    public int Answer, Requests, Closes;
    public PretendTaskbar() { Window.AddHook(Hook); }
    public IntPtr Handle { get { return Window.Handle; } }
    private IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) {
        if (m != 0x4A && m != 0x10) return IntPtr.Zero;   // WM_COPYDATA, WM_CLOSE
        if (m == 0x4A) Requests++; else Closes++;
        handled = true;
        return m == 0x4A ? new IntPtr(Answer) : IntPtr.Zero;
    }
    public void Dispose() { Window.Dispose(); }
}
'@
  }
  $chT2 = T 'TrayChannels'; $realF = $chT2.GetField('_real', $BF); $oldReal = $realF.GetValue($null); $wndM = $chT2.GetMethod('WndProc', $BF)
  $channelsF = $chT2.GetField('Channels', $BF)
  function Channel([uint32]$uid) { @($channelsF.GetValue($null)) | Where-Object { $_.Uid -eq $uid -and $_.Hwnd -eq $taskbar } | Select-Object -First 1 }
  $pretend = [PretendTaskbar]::new(); $sink = [System.Windows.Interop.HwndSource]::new(0, 0, 0, 0, 0, 'stand-in test', [IntPtr]::Zero)
  function Through-Window([uint32]$what, [uint32]$uid, [int]$answer, [uint32]$version = 0) {
    $pretend.Answer = $answer
    With-Request $what $taskbar $uid 0x1 ([IntPtr]::Zero) { param($cds) (Call $wndM $null @($sink.Handle, [uint32]0x4A, [IntPtr]::Zero, $cds)).ToInt64() } $version 0x8123
  }
  try {
    $realF.SetValue($null, $pretend.Handle)
    $a1 = Through-Window 0 0xC0DE 1; [void](Through-Window 4 0xC0DE 1 4); $c = Channel 0xC0DE; $k1 = "$($c.Announced) v$($c.Version)"
    $a2 = Through-Window 0 0xC0DE 0; $k2 = "$($c.Announced) v$($c.Version)"
    $a3 = Through-Window 0 0xC0DE 1; $k3 = "$($c.Announced) v$($c.Version)"
    Check "an icon added and set to layout 4: answered $a1, $k1; added again and turned down (it is there): the app hears $a2, the layout stays: $k2; added and taken (a fresh start): $a3, $k3; all passed on: $($pretend.Requests)" `
      ($a1 -eq 1 -and $k1 -eq 'True v4' -and $a2 -eq 0 -and $k2 -eq 'True v4' -and $a3 -eq 1 -and $k3 -eq 'True v0' -and $pretend.Requests -eq 4)
    $a4 = Through-Window 0 0xC0DF 0; $d = Channel 0xC0DF
    Check "an add turned down for an icon not heard of before: the app hears $a4; its message is noted (0x$('{0:X}' -f $d.Callback)), its layout is left to the first right click: announced $($d.Announced), '$($d.Source)'" `
      ($a4 -eq 0 -and $null -ne $d -and $d.Callback -eq 0x8123 -and -not $d.Announced)

    $wp = [Runtime.InteropServices.Marshal]::AllocHGlobal(40)
    try {
      [Runtime.InteropServices.Marshal]::Copy([byte[]]::new(40), 0, $wp, 40); [Runtime.InteropServices.Marshal]::WriteIntPtr($wp, 0, $sink.Handle)
      [Runtime.InteropServices.Marshal]::WriteInt32($wp, 32, 0x43)   # SWP_SHOWWINDOW | SWP_NOMOVE | SWP_NOSIZE
      [void](Call $wndM $null @($sink.Handle, [uint32]0x46, [IntPtr]::Zero, $wp)); $shown = [Runtime.InteropServices.Marshal]::ReadInt32($wp, 32)
    } finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($wp) }
    $closed = (Call $wndM $null @($sink.Handle, [uint32]0x10, [IntPtr]::Zero, [IntPtr]::Zero)).ToInt64()
    $alive = [bool](Call (M $nativeT 'IsWindow') $null @($sink.Handle))
    # a close is not passed on: one meant for this app (ending it gently closes each of its windows) would make the
    # taskbar ask to shut Windows down
    Check "a program that shows 'the taskbar' does not show the stand-in: flags 0x43 -> 0x$('{0:X}' -f $shown); one that closes it does not reach the taskbar ($($pretend.Closes)) and the stand-in stays: $alive" `
      ($shown -eq 0x3 -and $closed -eq 0 -and $pretend.Closes -eq 0 -and $alive)
  }
  finally {
    $realF.SetValue($null, $oldReal); $pretend.Dispose(); $sink.Dispose()
    $list = $channelsF.GetValue($null)
    foreach ($c in @($list)) { if ($c.Hwnd -eq $taskbar) { [void]$list.Remove($c) } }
  }
}
$cfgXaml = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\TrayFolders\ManagerWindow.xaml')
$liveDefault = ([Activator]::CreateInstance($cfgT)).ShowLiveIcons
# a file of version 0.1.0 has no such setting: it is on there too
$oldFile = [System.Text.Json.JsonSerializer]::Deserialize('{ "Folders": [] }', $cfgT, [System.Text.Json.JsonSerializerOptions]$null)
Check "the setting is on unless the user unticks it (new settings: $liveDefault, a file without it: $($oldFile.ShowLiveIcons)), and the settings page has its box: $($cfgXaml -match 'x:Name="LiveBox"')" `
  ($liveDefault -eq $true -and $oldFile.ShowLiveIcons -eq $true -and $cfgXaml -match 'x:Name="LiveBox"')
# it acts only while a folder in the tray holds icons: before anything is grouped nothing stands in front of the taskbar
function Wants($folders, [bool]$on = $true) {
  $c = [Activator]::CreateInstance($cfgT); $c.ShowLiveIcons = $on
  foreach ($f in $folders) { $c.Folders.Add($f) }
  $c.WantsLiveIcons
}
function Test-Folder([int]$items, [bool]$hidden = $false, [bool]$single = $false) {
  $f = [Activator]::CreateInstance($folderT); $f.Name = 'live'; $f.Hidden = $hidden; $f.ShowSingleIcon = $single
  for ($i = 0; $i -lt $items; $i++) { $it = [Activator]::CreateInstance($itemT); $it.RegKey = "live$i"; $it.ExePath = "C:\TrayFoldersTest\live$i.exe"; $f.Items.Add($it) }
  $f
}
$wNone = Wants @(); $wEmpty = Wants @((Test-Folder 0)); $wHidden = Wants @((Test-Folder 2 $true)); $wSingle = Wants @((Test-Folder 1 $false $true))
$wFolder = Wants @((Test-Folder 0), (Test-Folder 2)); $wOff = Wants @((Test-Folder 2)) $false
$holdNothing = [bool](Call (M (T 'TrayChannels') 'Hold') $null @(0)); $holds = (T 'TrayChannels').GetField('_holds', $BF).GetValue($null)
Check "live icons act only while a folder in the tray holds icons: no folder $wNone, an empty one $wEmpty, a hidden one $wHidden, one that shows its single icon itself $wSingle, a folder of two $wFolder, unticked $wOff; and in these checks nothing is held in front of the taskbar ($holdNothing, holds $holds)" `
  (-not $wNone -and -not $wEmpty -and -not $wHidden -and -not $wSingle -and $wFolder -and -not $wOff -and -not $holdNothing -and $holds -eq 0)

# ---------- Z. tray records after an app update ----------
"== Z. versioned app paths"
$fakeRoot = "$testKey\Updates"
$rootF.SetValue($null, $fakeRoot)
try {
  $c = [Activator]::CreateInstance($cfgT); Set-Config $c
  $folder = $c.AddFolder('Updates')
  $chat = Example-Item 'chat'; $chat.Name = 'Work'; $chat.HideWhenClosed = $true
  $chat.ExePath = "$dataDir\WindowsApps\Example.Chat_1.2.3.0_x64__publisher\app\chat.exe"
  $mail = Example-Item 'mail'; $mail.ExePath = "$dataDir\Mail\app-1.2.3\mail.exe"
  $folder.Items.Add($chat); $folder.Items.Add($mail)
  $newChat = $chat.ExePath.Replace('1.2.3', '2.0.0')
  $newMail = $mail.ExePath.Replace('1.2.3', '1.2.4')
  function Updated-Record($key, $tip, $path, $uid = 1) {
    New-Record $key $tip $uid
    Set-ItemProperty -LiteralPath "HKCU:\$fakeRoot\$key" -Name ExecutablePath -Value $path
    New-Item -ItemType File -Path $path -Force | Out-Null
  }
  Updated-Record 'mail' 'New mail title' $newMail
  Updated-Record 'other' $chat.Title ($newChat.Replace('publisher', 'another'))
  Call $hide $null @() | Out-Null
  Check "a stable tray key follows the new program folder, a different publisher is ignored" `
    ($mail.ExePath -eq $newMail -and $mail.Title -eq 'New mail title' -and $chat.RegKey -eq 'chat' -and (Switches) -eq 'mail=0 other=1')
  Updated-Record 'new' $chat.Title $newChat
  Updated-Record 'second' $chat.Title $newChat 2
  Call $hide $null @() | Out-Null
  Check "two matching icons leave the old link alone" ($chat.RegKey -eq 'chat' -and (Kept $c) -eq 'mail')
  Set-ItemProperty -LiteralPath "HKCU:\$fakeRoot\second" -Name InitialTooltip -Value 'Other icon'
  Call $hide $null @() | Out-Null
  $savedChat = (Saved).Folders[0].Items[0]
  $again = Call (M $regT 'Relink') $null @($c, (Call (M $regT 'ReadAll') $null @()))
  Check "a new tray key is saved once, keeping the folder, name and eye setting, and only its icon is hidden" `
    ($savedChat.RegKey -eq 'new' -and $savedChat.ExePath -eq $newChat -and $savedChat.Name -eq 'Work' -and $savedChat.HideWhenClosed -and
     (Switches) -eq 'mail=0 new=0 other=1 second=1' -and -not $again)
}
finally { $rootF.SetValue($null, $realRoot) }
}
finally {
  $appT.GetField('ExitOverride', $BF).SetValue($null, $null); (T 'TrayRegistry').GetField('RefuseWrite', $BF).SetValue($null, $null)
  # the test folder and the test registry key go away again
  Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath "HKCU:\$testKey" -Recurse -Force -ErrorAction SilentlyContinue
  if ((Test-Path 'HKCU:\Software\TrayFoldersTest') -and -not (Get-ChildItem 'HKCU:\Software\TrayFoldersTest')) { Remove-Item 'HKCU:\Software\TrayFoldersTest' -Force }
  "removed the test settings folder and the test registry key"
}
"== $script:checks checks, $script:fails failed"
exit ([int]($script:fails -gt 0))
