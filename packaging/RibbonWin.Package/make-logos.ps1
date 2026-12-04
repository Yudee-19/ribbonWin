# Renders the MSIX logo assets in .\Images from the strip glyph (three bars at full, 75 % and 50 % strength).
# The geometry mirrors Glyph.Draw in src/RibbonWin/Ui/TrayIcon.cs; keep the two in step.
# The tray icon follows the live accent, but Store and Start tiles can't: the assets use Windows' default blue.
# Run once after changing the glyph, then commit the PNGs:  powershell -File packaging\RibbonWin.Package\make-logos.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$color = [System.Drawing.Color]::FromArgb(0x00, 0x78, 0xD4)
$out = Join-Path $PSScriptRoot 'Images'
New-Item -ItemType Directory -Force -Path $out | Out-Null
Get-ChildItem -LiteralPath $out -Filter '*.png' | Remove-Item

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

# Draws the glyph in a $size square at ($left, $top).
function Draw-Glyph($g, [float]$left, [float]$top, [float]$size) {
    $unit = $size / 16
    $gap = [Math]::Max(1, [Math]::Round(2 * $unit))
    $inset = [Math]::Round($unit)
    $bar = ($size - 2 * $inset - 2 * $gap) / 3
    $radius = [Math]::Max(1, $unit * 1.2)
    $alpha = 255, 191, 128
    for ($i = 0; $i -lt 3; $i++) {
        $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($alpha[$i], $color))
        $path = New-RoundedRect ($left + $inset + $i * ($bar + $gap)) ($top + $inset) $bar ($size - 2 * $inset) $radius
        $g.FillPath($brush, $path)
        $path.Dispose()
        $brush.Dispose()
    }
}

# A $width x $height transparent PNG with the glyph centred, $fraction of the shorter side tall.
function Save-Logo([string]$name, [int]$width, [int]$height, [double]$fraction) {
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $size = [Math]::Round([Math]::Min($width, $height) * $fraction)
    Draw-Glyph $g ([Math]::Floor(($width - $size) / 2)) ([Math]::Floor(($height - $size) / 2)) $size
    $g.Dispose()
    $bitmap.Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

# App list, taskbar, Start (plated): the glyph with some room.
foreach ($scale in 100, 125, 150, 200, 400) {
    $px = [int][Math]::Round(44 * $scale / 100)
    Save-Logo "Square44x44Logo.scale-$scale.png" $px $px 0.8
}
# Exact pixel sizes for the taskbar, Start, File Explorer and the Startup apps list; unplated = no tile behind it.
foreach ($target in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    Save-Logo "Square44x44Logo.targetsize-$target.png" $target $target 1.0
    Save-Logo "Square44x44Logo.targetsize-${target}_altform-unplated.png" $target $target 1.0
    Save-Logo "Square44x44Logo.targetsize-${target}_altform-lightunplated.png" $target $target 1.0
}
foreach ($scale in 100, 125, 150, 200, 400) {
    $f = $scale / 100
    Save-Logo "Square150x150Logo.scale-$scale.png" ([int](150 * $f)) ([int](150 * $f)) 0.5
    Save-Logo "Wide310x150Logo.scale-$scale.png" ([int](310 * $f)) ([int](150 * $f)) 0.5
    Save-Logo "StoreLogo.scale-$scale.png" ([int](50 * $f)) ([int](50 * $f)) 0.9
    Save-Logo "SplashScreen.scale-$scale.png" ([int](620 * $f)) ([int](300 * $f)) 0.4
}

$count = (Get-ChildItem -LiteralPath $out -Filter '*.png').Count
Write-Host "Wrote $count logo files to $out"
