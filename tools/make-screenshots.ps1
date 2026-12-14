# Draws the pictures in docs\images (hero, folders, popups, settings) from the built app, with made-up folders.
# Build first (from TrayFolders\): dotnet build -c Release -r win-x64 --self-contained false
# Then: pwsh -NoProfile -File tools\make-screenshots.ps1    and copy what you want from tools\out to docs\images.
# Nothing is shown on screen and no click is sent. The app's settings go to a test folder that is removed at the end;
# the user's settings.json is never read or written, and every write of a tray switch is refused.
param([string]$Dll = (Join-Path $PSScriptRoot '..\TrayFolders\bin\Release\net8.0-windows\win-x64\TrayFolders.dll'),
      [string]$OutDir = (Join-Path $PSScriptRoot 'out'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$asm = [Reflection.Assembly]::LoadFrom($Dll)
$BF = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
function T($n) { $asm.GetType("TrayFolders.$n", $true) }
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
function Check($what, $ok) { "{0}  {1}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $what; if (-not $ok) { $script:fails++ } }
$script:fails = 0
$dataDir = Join-Path $OutDir "testdata-shots-$PID"
New-Item -ItemType Directory -Force $dataDir | Out-Null
$settings = Join-Path $dataDir 'settings.json'

$appT = T 'App'; $cfgT = T 'AppConfig'; $themesT = T 'Themes'; $folderT = T 'Folder'; $itemT = T 'FolderItem'
$cfgT.GetField('DirOverride', $BF).SetValue($null, $dataDir)
(T 'TrayChevron').GetField('KeyPath', $BF).SetValue($null, "Software\TrayFoldersTest\shots-$PID\TrayNotify")
# Windows' own icon records are read below for the example apps' pictures, and the example icons keep those programs'
# paths. No tray switch is ever written here: every write of one is refused, the way Windows refuses one.
(T 'TrayRegistry').GetField('RefuseWrite', $BF).SetValue($null, [Func[string, Exception]] { param($path) [UnauthorizedAccessException]::new("the screenshot script writes no tray switch: $path") })
$mgrT = T 'ManagerWindow'; $flyT = T 'FlyoutWindow'; $gfx = T 'Gfx'; $catsT = T 'Categories'; $catzT = T 'Categorizer'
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
function Set-Config($cfg) { Call $appT.GetProperty('Config', $BF).GetSetMethod($true) $null @($cfg) | Out-Null }
function Brush($key) { $app.Resources[$key] }

# ---------- pictures for the repository: example folders made of a few well-known apps, clean names ----------
$M = [System.Windows.Media.Brushes]; $C = [System.Windows.Media.Color]; $cv = [System.Windows.Media.ColorConverter]
function Col($hex) { $cv::ConvertFromString($hex) }
function Solid($hex) { $b = [System.Windows.Media.SolidColorBrush]::new((Col $hex)); $b.Freeze(); $b }
$entryT = T 'TrayRegEntry'; $rowT = T 'IconRow'; $chipT = T 'Chip'; $cardT = T 'FolderCard'
$real = (Call (M (T 'TrayRegistry') 'ReadAll') $null @())
$listT = [System.Collections.Generic.List`1].MakeGenericType($entryT); $demo = [Activator]::CreateInstance($listT)
$byName = @{}; $n = 0
function Demo($exe, $title) {
  $src = $real | Where-Object { $_.ExeName -eq $exe -and $_.IconPng } | Sort-Object { $_.IconPng.Length } -Descending | Select-Object -First 1
  if (-not $src) { throw "no stored icon for $exe" }
  $e = [Activator]::CreateInstance($entryT); $script:n++
  $entryT.GetProperty('Key').SetValue($e, "demo$($script:n)"); $entryT.GetProperty('ExePath').SetValue($e, $src.ExePath)
  $entryT.GetProperty('Tooltip').SetValue($e, $title); $entryT.GetProperty('IconPng').SetValue($e, $src.IconPng)
  $demo.Add($e); $byName[$title] = $e
}
$apps = @(
  @('steam.exe', 'Steam'), @('EpicGamesLauncher.exe', 'Epic Games Launcher'), @('Discord.exe', 'Discord'),
  @('flux.exe', 'f.lux'), @('SoundSwitch.exe', 'SoundSwitch'), @('Lightshot.exe', 'Lightshot'), @('PowerToys.exe', 'PowerToys'), @('wallpaper32.exe', 'Wallpaper Engine'),
  @('Docker Desktop.exe', 'Docker Desktop'), @('slack.exe', 'Slack'), @('ms-teams.exe', 'Microsoft Teams'), @('Cloudflare WARP.exe', 'Cloudflare One Client'),
  @('nvcontainer.exe', 'NVIDIA Settings'), @('DSATray.exe', 'Intel Driver & Support Assistant'), @('obs64.exe', 'OBS Studio'), @('vlc.exe', 'VLC media player'))
foreach ($a in $apps) { Demo $a[0] $a[1] }
"example apps: $($demo.Count)"
$gfxPicture = M $gfx 'Picture'; $gfxFor = M $gfx 'PictureFor'
function Pic($title) { (Call $gfxPicture $null @($byName[$title])) }
function Item($title) { $e = $byName[$title]; $it = [Activator]::CreateInstance($itemT); $it.RegKey = $e.Key; $it.ExePath = $e.ExePath; $it.Title = $title; $it }
function Demo-Config {
  $cfg = [Activator]::CreateInstance($cfgT); $cfg.HideGrouped = $false; $cfg.Theme = 'dark'
  $g = (Call (M $cfgT 'AddFolder') $cfg @('Games')); 'Steam', 'Epic Games Launcher', 'Discord' | ForEach-Object { $g.Items.Add((Item $_)) }
  $d = (Call (M $cfgT 'AddFolder') $cfg @('Desktop tools')); 'f.lux', 'SoundSwitch', 'Lightshot', 'PowerToys', 'Wallpaper Engine' | ForEach-Object { $d.Items.Add((Item $_)) }
  $w = (Call (M $cfgT 'AddFolder') $cfg @('Work')); 'Docker Desktop', 'Slack', 'Microsoft Teams', 'Cloudflare One Client' | ForEach-Object { $w.Items.Add((Item $_)) }
  $cfg
}
$apply = M $themesT 'Apply'
$runAll = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase); foreach ($e in $demo) { [void]$runAll.Add($e.ExePath) }
$dpi2 = [System.Windows.DpiScale]::new(2, 2)
$flyPicture = M $flyT 'Picture'
function Popup($folder, [scriptblock]$look) {
  & $look; Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
  $r = (Call $flyPicture $null @($folder, $demo, $runAll, $dpi2)); $r.Item1
}
$imgT = [System.Windows.Media.ImageSource]; $minisT = [System.Collections.Generic.List`1].MakeGenericType($imgT)
$preview = M $mgrT 'Preview'; $renderIcon = M $gfx 'RenderFolderIcon'
function Folder-Icon($folder, [int]$px) {
  $minis = [Activator]::CreateInstance($minisT); foreach ($i in $folder.Items) { $minis.Add((Call $gfxFor $null @($i, $demo))) }
  (Call $preview $null @((Call $renderIcon $null @($minis, $px, $false, $true, $null))))
}
function Text($dc, $text, $x, $y, $size, $brush, $font = 'Segoe UI', $weight = 'Normal', [switch]$Right) {
  $tf = [System.Windows.Media.Typeface]::new([System.Windows.Media.FontFamily]::new($font), [System.Windows.FontStyles]::Normal, [System.Windows.FontWeights]::$weight, [System.Windows.FontStretches]::Normal)
  $ft = [System.Windows.Media.FormattedText]::new($text, [Globalization.CultureInfo]::InvariantCulture, 'LeftToRight', $tf, $size, $brush, 2.0)
  if ($Right) { $x = $x - $ft.Width }
  $dc.DrawText($ft, [System.Windows.Point]::new($x, $y)); $ft.Width
}
# one taskbar strip, right end at $right: chevron, the given tray pictures, wifi, volume, clock. Returns the x of each picture.
function Taskbar($dc, [double]$left, [double]$right, [double]$top, $pictures) {
  $dc.DrawRoundedRectangle((Solid '#1C1C1F'), $null, [System.Windows.Rect]::new($left, $top, $right - $left, 48), 8, 8)
  $ink = Solid '#F2F2F2'; $x = $right - 14
  [void](Text $dc '12.12.2026' $x ($top + 25) 11 $ink -Right); [void](Text $dc '10:24' $x ($top + 9) 11 $ink -Right); $x -= 70
  [void](Text $dc ([string][char]0xE767) ($x - 16) ($top + 16) 15 $ink 'Segoe Fluent Icons'); $x -= 28
  [void](Text $dc ([string][char]0xE701) ($x - 16) ($top + 16) 15 $ink 'Segoe Fluent Icons'); $x -= 34
  $xs = @(); $list = @($pictures); [array]::Reverse($list)
  foreach ($p in $list) { $x -= 16; $dc.DrawImage($p, [System.Windows.Rect]::new($x, $top + 16, 16, 16)); $xs += $x; $x -= 10 }
  [void](Text $dc ([string][char]0xE70E) ($x - 14) ($top + 18) 11 $ink 'Segoe Fluent Icons')
  [array]::Reverse($xs); , $xs
}
function Save-Visual($dv, [double]$w, [double]$h, $path) {
  $r = [System.Windows.Media.Imaging.RenderTargetBitmap]::new([int]($w * 2), [int]($h * 2), 192, 192, [System.Windows.Media.PixelFormats]::Pbgra32)
  $r.Render($dv); Save-Png $r $path; "{0}: {1}x{2} px" -f (Split-Path $path -Leaf), $r.PixelWidth, $r.PixelHeight
}
function Backdrop($dc, [double]$w, [double]$h) {
  $g = [System.Windows.Media.LinearGradientBrush]::new((Col '#1B2438'), (Col '#33234A'), 35)
  $dc.DrawRoundedRectangle($g, $null, [System.Windows.Rect]::new(0, 0, $w, $h), 14, 14)
}

try {
$cfg = Demo-Config
$games, $tools, $work = $cfg.Folders[0], $cfg.Folders[1], $cfg.Folders[2]

# ---- 1. before and after
$cfg.Theme = 'dark'; $cfg.FlyoutTheme = ''; $cfg.ShowNames = $true; $cfg.IconSize = 24; $cfg.Columns = 3
$pop = Popup $tools { }
$W = 760; $H = 452
$dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen()
Backdrop $dc $W $H
$soft = Solid '#C8D0E0'; $white = Solid '#FFFFFF'
[void](Text $dc 'Before' 28 22 17 $white 'Segoe UI' 'SemiBold'); [void](Text $dc 'every app keeps its own icon in the tray' 92 26 13 $soft)
$all = 'Steam', 'Epic Games Launcher', 'Discord', 'f.lux', 'SoundSwitch', 'Lightshot', 'PowerToys', 'Wallpaper Engine', 'Docker Desktop', 'Slack', 'Microsoft Teams', 'Cloudflare One Client', 'NVIDIA Settings', 'OBS Studio' | ForEach-Object { Pic $_ }
[void](Taskbar $dc 190 ($W - 28) 58 $all)
[void](Text $dc 'After' 28 136 17 $white 'Segoe UI' 'SemiBold'); [void](Text $dc 'three folders; hover or click one to open it' 80 140 13 $soft)
$after = @((Folder-Icon $games 32), (Folder-Icon $tools 32), (Folder-Icon $work 32), (Pic 'NVIDIA Settings'), (Pic 'OBS Studio'))
$xs = Taskbar $dc 430 ($W - 28) ($H - 76) $after
$pw = $pop.Width; $ph = $pop.Height   # in 1/96 inch: the picture is drawn at twice that
$px = [Math]::Min($W - 28 - $pw + 10, $xs[1] + 8 - $pw / 2)
$dc.DrawImage($pop, [System.Windows.Rect]::new($px, $H - 76 - $ph + 8, $pw, $ph))
$dc.Close()
Save-Visual $dv $W $H (Join-Path $OutDir 'hero.png')

# ---- 2. three looks of the pop-up
$a = Popup $games { $cfg.Theme = 'dark'; $cfg.FlyoutTheme = ''; $cfg.ShowNames = $false; $cfg.IconSize = 16; $cfg.Columns = 0; $cfg.IconBackground = '' }
$b = Popup $tools { $cfg.FlyoutTheme = 'light'; $cfg.ShowNames = $true; $cfg.IconSize = 20; $cfg.Columns = 3 }
$c = Popup $work { $cfg.FlyoutTheme = 'custom'; $cfg.FlyoutColor = '#1B4D5C'; $cfg.ShowNames = $false; $cfg.IconSize = 24; $cfg.Columns = 4 }
$d = Popup $tools { $cfg.FlyoutTheme = 'rose'; $cfg.ShowNames = $false; $cfg.IconSize = 24; $cfg.Columns = 5; $cfg.IconBackground = '#C2416B' }
$shots = @(@($a, 'Small icons'), @($b, 'Light theme, names shown'), @($c, 'Your own colour, large icons'), @($d, 'Rose theme, own icon background'))
$gap = 26; $W = 28; foreach ($s in $shots) { $W += [Math]::Max($s[0].Width, 150) + $gap }; $W += 2
$H = (($shots | ForEach-Object { $_[0].Height } | Measure-Object -Maximum).Maximum) + 74
$dv = [System.Windows.Media.DrawingVisual]::new(); $dc = $dv.RenderOpen(); Backdrop $dc $W $H
$x = 28
foreach ($s in $shots) {
  $cell = [Math]::Max($s[0].Width, 150)
  $dc.DrawImage($s[0], [System.Windows.Rect]::new($x + ($cell - $s[0].Width) / 2, $H - 46 - $s[0].Height, $s[0].Width, $s[0].Height))
  $tw = Text $dc $s[1] -5000 0 12.5 $soft
  [void](Text $dc $s[1] ($x + ($cell - $tw) / 2) ($H - 36) 12.5 $soft)
  $x += $cell + $gap
}
$dc.Close(); Save-Visual $dv $W $H (Join-Path $OutDir 'popups.png')

# ---- 3. the window: Folders page, Settings page
$cfg = Demo-Config; Set-Config $cfg; Call $apply $null @($cfg) | Out-Null
$games, $tools, $work = $cfg.Folders[0], $cfg.Folders[1], $cfg.Folders[2]
$win = [Activator]::CreateInstance($mgrT)
$win.WindowStartupLocation = 'Manual'; $win.Left = -30000; $win.Top = -30000; $win.Width = 1080; $win.Height = 700
$win.ShowInTaskbar = $false; $win.ShowActivated = $false; $win.WindowStyle = 'ToolWindow'
$picker = $win.FindName('ColorPopup'); $picker.Child = $null
$win.Show(); Pump 3000
function New-Row($title, $badge, [bool]$inTray, $sub) {
  $r = [Activator]::CreateInstance($rowT); $e = $byName[$title]
  $rowT.GetProperty('Entry').SetValue($r, $e); $rowT.GetProperty('Picture').SetValue($r, (Pic $title)); $rowT.GetProperty('Badge').SetValue($r, $badge)
  $rowT.GetProperty('Sub').SetValue($r, $e.ExeName + $sub); $rowT.GetProperty('RowOpacity').SetValue($r, $(if ($inTray) { 1.0 } else { 0.55 }))
  $rowT.GetProperty('Group').SetValue($r, $(if ($inTray) { 'In the tray now' } else { 'Not in the tray now' })); $r
}
$folderOf = @{}; foreach ($f in $cfg.Folders) { foreach ($i in $f.Items) { $folderOf[$i.Title] = $f.Name } }
$closed = 'Epic Games Launcher', 'VLC media player'
$rows = [System.Collections.ArrayList]::new()
foreach ($t in 'Intel Driver & Support Assistant', 'NVIDIA Settings', 'OBS Studio') { [void]$rows.Add((New-Row $t '' $true '')) }
foreach ($t in ($folderOf.Keys | Where-Object { $_ -notin $closed } | Sort-Object)) { [void]$rows.Add((New-Row $t $folderOf[$t] $true '')) }
[void]$rows.Add((New-Row 'VLC media player' '' $false '  ·  not running')); [void]$rows.Add((New-Row 'Epic Games Launcher' 'Games' $false '  ·  not running'))
$view = [System.Windows.Data.ListCollectionView]::new($rows); $view.GroupDescriptions.Add([System.Windows.Data.PropertyGroupDescription]::new('Group'))
$iconList = $win.FindName('IconList'); $iconList.ItemsSource = $view
$cards = [System.Collections.ArrayList]::new()
foreach ($f in $cfg.Folders) {
  $chips = [Activator]::CreateInstance([System.Collections.Generic.List`1].MakeGenericType($chipT))
  foreach ($i in $f.Items) {
    $ch = [Activator]::CreateInstance($chipT); $chipT.GetProperty('Folder').SetValue($ch, $f); $chipT.GetProperty('Item').SetValue($ch, $i)
    $chipT.GetProperty('Picture').SetValue($ch, (Pic $i.Title)); $chipT.GetProperty('ChipOpacity').SetValue($ch, $(if ($i.Title -in $closed) { 0.55 } else { 1.0 }))
    $chips.Add($ch)
  }
  $card = [Activator]::CreateInstance($cardT); $cardT.GetProperty('Folder').SetValue($card, $f); $cardT.GetProperty('Items').SetValue($card, $chips)
  $cardT.GetProperty('Preview').SetValue($card, (Folder-Icon $f 48)); [void]$cards.Add($card)
}
$win.FindName('FolderList').ItemsSource = $cards
Pump 300
$iconList.SelectedItems.Add($rows[1]); $iconList.SelectedItems.Add($rows[2]); Pump 400
"folders page: add button reads '$($win.Resources['AddSelText'])'; banner $($win.FindName('Banner').Visibility)"
$win.FindName('Banner').Visibility = 'Collapsed'; Pump 200
$root = [System.Windows.Media.VisualTreeHelper]::GetChild($win, 0); $cw = [Math]::Floor($root.ActualWidth); $ch = [Math]::Floor($root.ActualHeight)
Render $win $cw $ch 1.5 (Join-Path $OutDir 'folders.png'); "folders.png: $([int]($cw * 1.5))x$([int]($ch * 1.5)) px"

$iconList.SelectedItems.Clear()
$win.Height = 950; Pump 300
SetF $win '_entries' $demo
$cfg.HideGrouped = $true; $win.FindName('HideBox').IsChecked = $true
Call (M $mgrT 'Select') $win @($null, $true) | Out-Null; Pump 900
[void](M $mgrT 'ShowPreview').Invoke($win, @($false)); Pump 900
$win.FindName('Banner').Visibility = 'Collapsed'; Pump 300
$root = [System.Windows.Media.VisualTreeHelper]::GetChild($win, 0); $cw = [Math]::Floor($root.ActualWidth); $ch = [Math]::Floor($root.ActualHeight)
Render $win $cw $ch 1.5 (Join-Path $OutDir 'settings.png'); "settings.png: $([int]($cw * 1.5))x$([int]($ch * 1.5)) px"
$win.Close()
}
finally {
  (T 'TrayRegistry').GetField('RefuseWrite', $BF).SetValue($null, $null)
  Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath "HKCU:\Software\TrayFoldersTest\shots-$PID" -Recurse -Force -ErrorAction SilentlyContinue
  "removed the test settings folder"
}
