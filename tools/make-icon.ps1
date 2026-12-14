# Makes app.ico, with frames at 16-256 px (PNG frames).
#   (no options)        the app's icon: Assets\app-icon-source.jpeg, cropped to a circle
#   -Source image.png   scales another picture (any size, ideally square, PNG for transparency) to every frame
#   -Square             keeps the whole square picture instead of cropping it to a circle
#   -Classic            draws the first icon instead: rounded accent tile with the Fluent calendar glyph
# Default output: the icon the app is built with
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\src\WorkAppsScheduler\Assets\app-icon-source.jpeg'),
    [switch]$Square,
    [switch]$Classic,
    [string]$Out = (Join-Path $PSScriptRoot '..\src\WorkAppsScheduler\Assets\app.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
if ($Classic) { $Source = $null }

if ($Source) {
    $img = [Drawing.Image]::FromFile((Resolve-Path $Source).Path)
    if ($img.Width -ne $img.Height) { Write-Warning "The picture is $($img.Width)x$($img.Height), not square: it is centred on a transparent square." }
    if ([Math]::Max($img.Width, $img.Height) -lt 256) { Write-Warning "The picture is smaller than 256 px, so the large frames will look soft." }
    # Edge pixels repeat outwards while scaling, so the border doesn't fade into a dark or half-transparent line
    $attr = New-Object Drawing.Imaging.ImageAttributes
    $attr.SetWrapMode([Drawing.Drawing2D.WrapMode]::TileFlipXY)
}

$frames = foreach ($s in $sizes) {
    $bmp = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($bmp)
    if ($Source) {
        $g.Clear([Drawing.Color]::Transparent)
        $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'HighQuality'
        $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
        $scale = $s / [Math]::Max($img.Width, $img.Height)
        $dw = [int][Math]::Round($img.Width * $scale); $dh = [int][Math]::Round($img.Height * $scale)
        $dest = New-Object Drawing.Rectangle ([int](($s - $dw) / 2)), ([int](($s - $dh) / 2)), $dw, $dh
        $g.DrawImage($img, $dest, 0, 0, $img.Width, $img.Height, [Drawing.GraphicsUnit]::Pixel, $attr)
        $g.Dispose()
        if (-not $Square) {
            # Keep only the circle that fills the frame; its edge is antialiased, the corners become transparent
            $round = New-Object Drawing.Bitmap $s, $s
            $rg = [Drawing.Graphics]::FromImage($round)
            $rg.Clear([Drawing.Color]::Transparent); $rg.SmoothingMode = 'AntiAlias'; $rg.PixelOffsetMode = 'HighQuality'
            $tex = New-Object Drawing.TextureBrush $bmp
            $rg.FillEllipse($tex, (New-Object Drawing.RectangleF 0, 0, $s, $s))
            $tex.Dispose(); $rg.Dispose(); $bmp.Dispose()
            $bmp = $round
        }
        $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        ,@($s, $ms.ToArray())
        continue
    }
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.Clear([Drawing.Color]::Transparent)
    $r = [Math]::Max(2, $s * 0.22); $pad = [Math]::Max(0, [Math]::Floor($s * 0.03))
    $rect = New-Object Drawing.RectangleF $pad, $pad, ($s - 2 * $pad), ($s - 2 * $pad)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90); $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90); $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $brush = New-Object Drawing.Drawing2D.LinearGradientBrush $rect, ([Drawing.Color]::FromArgb(255, 0x29, 0x98, 0xF0)), ([Drawing.Color]::FromArgb(255, 0x00, 0x5F, 0xB8)), 45
    $g.FillPath($brush, $path)
    $font = New-Object Drawing.Font 'Segoe Fluent Icons', ($s * 0.52), ([Drawing.FontStyle]::Regular), ([Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString([string][char]0xE787, $font, [Drawing.Brushes]::White, (New-Object Drawing.RectangleF 0, ($s * 0.02), $s, $s), $sf)
    $g.Dispose()
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    ,@($s, $ms.ToArray())
}
if ($Source) { $img.Dispose() }
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)  # relative to the current PowerShell folder
$fs = [IO.File]::Create($Out); $w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $s = $f[0]; $len = $f[1].Length
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($f in $frames) { $w.Write($f[1]) }
$w.Close()
"wrote $Out ($((Get-Item $Out).Length) bytes)"
