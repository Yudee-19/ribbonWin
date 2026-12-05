# Renders the MSIX logo assets in .\Images and the exe's icon (src\RibbonWin\app.ico) from the app's mark, the same
# yellow-on-navy mark as the website and the Store listing (packaging\make-store-art.ps1):
#   plated     the mark on a navy rounded square (the app icon): Square44x44 (scale-*, targetsize-* and the unplated
#              variants, since a plate reads on light and dark taskbars alike), StoreLogo and app.ico
#   full-bleed navy gradient over the whole image with a soft yellow glow: Square150x150, Wide310x150, SplashScreen
# The geometry mirrors RibbonWin.Core.Ui.BrandMark (Snapped, Centered, OnPlate and the plate constants) and the drawing
# mirrors Glyph in src/RibbonWin/Ui/TrayIcon.cs; keep the three in step.
# Run once after changing the mark, then commit the PNGs and app.ico:  powershell -File packaging\RibbonWin.Package\make-logos.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$yellow = [System.Drawing.Color]::FromArgb(0xFF, 0xC2, 0x33)
$side = [System.Drawing.Color]::FromArgb(150, 0xC9, 0xD0, 0xF0)
$navyTop = [System.Drawing.Color]::FromArgb(0x26, 0x30, 0x5E)
$navyBottom = [System.Drawing.Color]::FromArgb(0x0E, 0x14, 0x30)
$plateCorner = 0.22   # BrandMark.PlateCornerFraction
$plateMark = 0.62     # BrandMark.PlateMarkFraction

$out = Join-Path $PSScriptRoot 'Images'
New-Item -ItemType Directory -Force -Path $out | Out-Null
Get-ChildItem -LiteralPath $out -Filter '*.png' | Remove-Item

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    if ($r -le 0) { $path.AddRectangle((New-Object System.Drawing.RectangleF $x, $y, $w, $h)); return $path }
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Px([double]$v) { [Math]::Floor($v + 0.5) }

# BrandMark.Snapped: the 22 x 20 mark fitted (centred, aspect kept) in the box, every edge on a whole pixel,
# columns and gaps at least 1 px. Returns the three columns left to right as @(x, y, w, h, radius, focused).
function Get-Mark([double]$x, [double]$y, [double]$w, [double]$h) {
    $u = [Math]::Max(0.0, [Math]::Min($w / 22, $h / 20))
    $left = $x + ($w - 22 * $u) / 2; $top = $y + ($h - 20 * $u) / 2
    $e = @((Px $left), (Px ($left + 6 * $u)), (Px ($left + 8 * $u)), (Px ($left + 16 * $u)), (Px ($left + 18 * $u)), (Px ($left + 22 * $u)))
    for ($i = 1; $i -lt 6; $i++) { $e[$i] = [Math]::Max($e[$i], $e[$i - 1] + 1) }
    $limit = [Math]::Max((Px ($x + $w)), $e[0] + 5)
    $e[5] = [Math]::Min($e[5], $limit)
    for ($i = 4; $i -ge 0; $i--) { $e[$i] = [Math]::Min($e[$i], $e[$i + 1] - 1) }
    $fTop = Px $top; $fBottom = [Math]::Max((Px ($top + 20 * $u)), $fTop + 1)
    $sTop = Px ($top + 2 * $u); $sBottom = [Math]::Max((Px ($top + 18 * $u)), $sTop + 1)
    $cols = @(@($e[0], $e[1], $sTop, $sBottom, $false), @($e[2], $e[3], $fTop, $fBottom, $true), @($e[4], $e[5], $sTop, $sBottom, $false))
    foreach ($c in $cols) {
        $cw = $c[1] - $c[0]; $ch = $c[3] - $c[2]
        , @($c[0], $c[2], $cw, $ch, [Math]::Min(2 * $u, [Math]::Min($cw, $ch) / 2), $c[4])
    }
}

# BrandMark.Centered: the mark $height tall, centred on ($cx, $cy).
function Draw-Mark($g, [double]$cx, [double]$cy, [double]$height) {
    $w = $height * 22 / 20
    foreach ($c in (Get-Mark ($cx - $w / 2) ($cy - $height / 2) $w $height)) {
        $brush = New-Object System.Drawing.SolidBrush $(if ($c[5]) { $yellow } else { $side })
        $path = New-RoundedRect $c[0] $c[1] $c[2] $c[3] $c[4]
        $g.FillPath($brush, $path)
        $path.Dispose(); $brush.Dispose()
    }
}

function New-Canvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    return @($bmp, $g)
}

# The navy vertical gradient over the path; the brush rect overhangs a pixel so GDI+ doesn't wrap colours at the edge.
function Fill-Navy($g, $path, [int]$w, [int]$h) {
    $rect = New-Object System.Drawing.RectangleF 0, -1, $w, ($h + 2)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $navyTop, $navyBottom, ([System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $g.FillPath($grad, $path)
    $grad.Dispose()
}

# The app icon: a $px square navy plate (Glyph.DrawPlated).
function New-Plated([int]$px) {
    $bmp, $g = New-Canvas $px $px
    $plate = New-RoundedRect 0 0 $px $px ($px * $plateCorner)
    Fill-Navy $g $plate $px $px
    $plate.Dispose()
    Draw-Mark $g ($px / 2) ($px / 2) ($px * $plateMark)
    $g.Dispose()
    return $bmp
}

# A full-bleed tile: navy over the whole image, a soft yellow glow, the mark $fraction of the height.
function New-Tile([int]$w, [int]$h, [double]$fraction) {
    $bmp, $g = New-Canvas $w $h
    $all = New-Object System.Drawing.Drawing2D.GraphicsPath
    $all.AddRectangle((New-Object System.Drawing.Rectangle 0, 0, $w, $h))
    Fill-Navy $g $all $w $h
    $all.Dispose()
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gw = [Math]::Min($w, $h * 2) * 1.1; $gh = $h * 0.9
    $glow.AddEllipse(($w - $gw) / 2, $h * 0.5 - $gh / 2, $gw, $gh)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(60, 0xFF, 0xC2, 0x33)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 0xFF, 0xC2, 0x33))
    $g.FillPath($pgb, $glow)
    $pgb.Dispose(); $glow.Dispose()
    Draw-Mark $g ($w / 2) ($h / 2) ($h * $fraction)
    $g.Dispose()
    return $bmp
}

function Save([System.Drawing.Bitmap]$bmp, [string]$name) {
    $bmp.Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

# App list, taskbar, Start, File Explorer and the Startup apps list: the plated icon at every size.
foreach ($scale in 100, 125, 150, 200, 400) {
    Save (New-Plated ([int][Math]::Round(44 * $scale / 100))) "Square44x44Logo.scale-$scale.png"
}
foreach ($target in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    foreach ($suffix in '', '_altform-unplated', '_altform-lightunplated') {
        Save (New-Plated $target) "Square44x44Logo.targetsize-$target$suffix.png"
    }
}
foreach ($scale in 100, 125, 150, 200, 400) {
    $f = $scale / 100
    Save (New-Tile ([int](150 * $f)) ([int](150 * $f)) 0.5) "Square150x150Logo.scale-$scale.png"
    Save (New-Tile ([int](310 * $f)) ([int](150 * $f)) 0.5) "Wide310x150Logo.scale-$scale.png"
    Save (New-Plated ([int](50 * $f))) "StoreLogo.scale-$scale.png"
    Save (New-Tile ([int](620 * $f)) ([int](300 * $f)) 0.4) "SplashScreen.scale-$scale.png"
}

$count = (Get-ChildItem -LiteralPath $out -Filter '*.png').Count
Write-Host "Wrote $count logo files to $out"

# The exe's own icon (src\RibbonWin\app.ico): what the taskbar, Alt+Tab, Task Manager, File Explorer and shortcuts show.
# A multi-size .ico with PNG-compressed images (Windows Vista+), one per size Windows asks for at 100-300 % scaling.
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$images = foreach ($s in $sizes) {
    $bitmap = New-Plated $s
    $ms = New-Object System.IO.MemoryStream
    $bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $ms.ToArray()
}
$ico = Join-Path $PSScriptRoot '..\..\src\RibbonWin\app.ico'
$fs = [System.IO.File]::Create($ico)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)   # ICONDIR: reserved, type 1 = icon, count
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {                                  # ICONDIRENTRY per image
    $s = $sizes[$i]
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))                 # width (0 means 256)
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))                 # height
    $w.Write([byte]0); $w.Write([byte]0)                                     # palette count, reserved
    $w.Write([uint16]1); $w.Write([uint16]32)                                # colour planes, bits per pixel
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Dispose(); $fs.Dispose()
Write-Host "Wrote $ico ($($sizes.Count) sizes)"
