# Draws the app icon (a tile holding four smaller tiles) and writes TrayFolders\app.ico with the usual sizes.
# Run with PowerShell 7 on Windows:  pwsh -File tools\make-icon.ps1
# The drawing is plain shapes, so the icon can be changed here and made again.
param([string]$Out = (Join-Path $PSScriptRoot '..\TrayFolders\app.ico'), [string]$Preview = '')

Add-Type -AssemblyName PresentationCore, WindowsBase
$ErrorActionPreference = 'Stop'

function New-Brush([string]$hex) {
  $b = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b
}

function Get-IconPixels([int]$size) {
  $s = [double]$size
  $dv = [System.Windows.Media.DrawingVisual]::new()
  $dc = $dv.RenderOpen()
  # the tile
  $grad = [System.Windows.Media.LinearGradientBrush]::new(
    [System.Windows.Media.ColorConverter]::ConvertFromString('#FF3B8DF0'),
    [System.Windows.Media.ColorConverter]::ConvertFromString('#FF1B5FCB'), 90.0)
  $grad.Freeze()
  $r = $s * 0.22
  $dc.DrawRoundedRectangle($grad, $null, [System.Windows.Rect]::new(0, 0, $s, $s), $r, $r)
  # four small tiles; the last one is fainter ("and more")
  $pad = [Math]::Max(2, [Math]::Round($s * 0.19))
  $gap = [Math]::Max(1, [Math]::Round($s * 0.09))
  $cell = [Math]::Floor(($s - 2 * $pad - $gap) / 2)
  $pad = [Math]::Floor(($s - (2 * $cell + $gap)) / 2)
  $cr = [Math]::Max(1, $cell * 0.26)
  $solid = New-Brush '#FFFFFFFF'
  $faint = New-Brush '#8CFFFFFF'
  for ($i = 0; $i -lt 4; $i++) {
    $x = $pad + ($i % 2) * ($cell + $gap)
    $y = $pad + [Math]::Floor($i / 2) * ($cell + $gap)
    $dc.DrawRoundedRectangle($(if ($i -eq 3) { $faint } else { $solid }), $null, [System.Windows.Rect]::new($x, $y, $cell, $cell), $cr, $cr)
  }
  $dc.Close()
  $rtb = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
  $rtb.Render($dv)
  $conv = [System.Windows.Media.Imaging.FormatConvertedBitmap]::new($rtb, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $px = [byte[]]::new($size * $size * 4)
  $conv.CopyPixels($px, $size * 4, 0)
  return @{ Pixels = $px; Bitmap = $rtb }
}

function Get-Png($bitmap) {
  $enc = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
  $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
  $ms = [System.IO.MemoryStream]::new(); $enc.Save($ms); return ,$ms.ToArray()
}

# classic 32-bit entry: header, rows bottom-up, then an (empty) 1-bit mask
function Get-Dib([byte[]]$px, [int]$size) {
  $ms = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($ms)
  $w.Write([int]40); $w.Write([int]$size); $w.Write([int]($size * 2)); $w.Write([int16]1); $w.Write([int16]32)
  $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
  for ($y = $size - 1; $y -ge 0; $y--) { $w.Write($px, $y * $size * 4, $size * 4) }
  $maskRow = [byte[]]::new([int]([Math]::Ceiling($size / 32.0) * 4))
  for ($y = 0; $y -lt $size; $y++) { $w.Write($maskRow) }
  $w.Flush(); return ,$ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($n in $sizes) {
  $r = Get-IconPixels $n
  $data = if ($n -ge 256) { Get-Png $r.Bitmap } else { Get-Dib $r.Pixels $n }
  [pscustomobject]@{ Size = $n; Data = [byte[]]$data }
}

$ms = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($ms)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($im in $images) {
  $w.Write([byte]($im.Size % 256)); $w.Write([byte]($im.Size % 256)); $w.Write([byte]0); $w.Write([byte]0)
  $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$im.Data.Length); $w.Write([int]$offset)
  $offset += $im.Data.Length
}
foreach ($im in $images) { $w.Write($im.Data) }
$w.Flush()
$full = [System.IO.Path]::GetFullPath($Out)
[System.IO.File]::WriteAllBytes($full, $ms.ToArray())
"wrote $full ($($ms.Length) bytes, sizes $($sizes -join ', '))"

if ($Preview) {
  $r = Get-IconPixels 256
  [System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($Preview), (Get-Png $r.Bitmap))
  "wrote preview $Preview"
}
