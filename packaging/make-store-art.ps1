# Renders the Microsoft Store listing images (Store listings > Store logos) into .\store-art:
#   tile-300.png      1:1 app tile icon, 300 x 300 (also tile-150.png and tile-71.png)
#   box-2160.png      1:1 box art, 2160 x 2160
#   poster-1440.png   2:3 poster art, 1440 x 2160 (mark + name)
# Uses the website's mark (ribbonwin.yudee.dev header): a yellow focused column (#ffc233) between two
# narrower, half-strength columns, on the site's night navy.
# Run:  powershell -File packaging\make-store-art.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot 'store-art'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$yellow = [System.Drawing.Color]::FromArgb(0xFF, 0xC2, 0x33)
$side = [System.Drawing.Color]::FromArgb(150, 0xC9, 0xD0, 0xF0)
$bgTop = [System.Drawing.Color]::FromArgb(0x26, 0x30, 0x5E)
$bgBottom = [System.Drawing.Color]::FromArgb(0x0E, 0x14, 0x30)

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

function Fill-Rounded($g, $color, [float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $brush = New-Object System.Drawing.SolidBrush $color
    $path = New-RoundedRect $x $y $w $h $r
    $g.FillPath($brush, $path)
    $path.Dispose(); $brush.Dispose()
}

# The site's 22 x 20 mark, $height px tall, centred on ($cx, $cy).
function Draw-Mark($g, [float]$cx, [float]$cy, [float]$height) {
    $u = $height / 20
    $left = $cx - 11 * $u; $top = $cy - 10 * $u
    $r = 2 * $u
    Fill-Rounded $g $side ($left + 0 * $u) ($top + 2 * $u) (6 * $u) (16 * $u) $r
    Fill-Rounded $g $yellow ($left + 8 * $u) ($top + 0 * $u) (8 * $u) (20 * $u) $r
    Fill-Rounded $g $side ($left + 18 * $u) ($top + 2 * $u) (4 * $u) (16 * $u) $r
}

function New-Canvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $bgTop, $bgBottom, 90
    $g.FillRectangle($grad, $rect)
    $grad.Dispose()
    # A soft yellow glow behind the mark, like the dawn on the site.
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gw = $w * 1.1; $gh = $h * 0.9
    $glow.AddEllipse(($w - $gw) / 2, $h * 0.5 - $gh / 2, $gw, $gh)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(60, 0xFF, 0xC2, 0x33)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 0xFF, 0xC2, 0x33))
    $g.FillPath($pgb, $glow)
    $pgb.Dispose(); $glow.Dispose()
    return @($bmp, $g)
}

function Save-Square([string]$name, [int]$px, [double]$fraction) {
    $bmp, $g = New-Canvas $px $px
    Draw-Mark $g ($px / 2) ($px / 2) ($px * $fraction)
    $g.Dispose()
    $bmp.Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

Save-Square 'tile-300.png' 300 0.5
Save-Square 'tile-150.png' 150 0.52
Save-Square 'tile-71.png' 71 0.6
Save-Square 'box-2160.png' 2160 0.42

# Poster: mark a little above centre, the name under it.
$w = 1440; $h = 2160
$bmp, $g = New-Canvas $w $h
Draw-Mark $g ($w / 2) 900 600
$family = 'Segoe UI Variable Display'
if (-not ([System.Drawing.FontFamily]::Families | Where-Object Name -eq $family)) { $family = 'Segoe UI' }
$font = New-Object System.Drawing.Font $family, 150, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$fmt = New-Object System.Drawing.StringFormat
$fmt.Alignment = [System.Drawing.StringAlignment]::Center
$g.DrawString('RibbonWin', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, 1360, $w, 220), $fmt)
$font.Dispose(); $g.Dispose()
$bmp.Save((Join-Path $out 'poster-1440.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

Get-ChildItem -LiteralPath $out -Filter '*.png' | ForEach-Object { Write-Host $_.FullName }
