# Draws the Paradox Mods thumbnail (publish\Thumbnail.png). Original art, no game assets.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$size = 1024
$bmp = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$g.TextRenderingHint = 'AntiAliasGridFit'

function New-Color($hex, $alpha = 255) {
    [System.Drawing.Color]::FromArgb($alpha, [System.Drawing.ColorTranslator]::FromHtml($hex))
}
function New-Brush($hex, $alpha = 255) { New-Object System.Drawing.SolidBrush (New-Color $hex $alpha) }
function New-Pen($hex, $width) {
    $pen = New-Object System.Drawing.Pen (New-Color $hex), $width
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $pen
}
function Get-RoundedPath($x, $y, $w, $h, $r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}
function Set-Block($x, $y, $w, $h, $hex) { $g.FillPath((New-Brush $hex), (Get-RoundedPath $x $y $w $h 18)) }

# City blocks seen from above
$g.Clear((New-Color '#16202e'))
Set-Block 40 40 300 250 '#223047'
Set-Block 40 320 140 250 '#1f2b40'
Set-Block 200 320 140 250 '#26354d'
Set-Block 40 600 300 190 '#24412f'
Set-Block 684 30 140 90 '#26354d'
Set-Block 844 30 140 90 '#1f2b40'
Set-Block 684 290 300 280 '#223047'
Set-Block 684 600 300 190 '#26354d'

# Main road and cross street
$g.FillRectangle((New-Brush '#3a414d'), 372, 0, 280, $size)
$g.FillRectangle((New-Brush '#3a414d'), 652, 140, 372, 130)
$dash = New-Pen '#c9ced6' 8
foreach ($y in 20, 120, 220, 320, 420) { $g.DrawLine($dash, 512, $y, 512, ($y + 48)) }

# Turn arrows painted on the road: straight up to the junction, then right
$arrow = New-Pen '#38a8ff' 28
function Add-Chevron($x1, $y1, $tipX, $tipY, $x2, $y2) {
    $g.DrawLines($arrow, [System.Drawing.Point[]]@(
        (New-Object System.Drawing.Point $x1, $y1),
        (New-Object System.Drawing.Point $tipX, $tipY),
        (New-Object System.Drawing.Point $x2, $y2)))
}
foreach ($y in 290, 366) { Add-Chevron 540 ($y + 42) 582 $y 624 ($y + 42) }
foreach ($x in 700, 790, 880) { Add-Chevron $x 163 ($x + 42) 205 $x 247 }

# Car, heading up
$g.FillPath((New-Brush '#000000' 90), (Get-RoundedPath 456 450 150 290 50))
foreach ($x in 422, 572) { foreach ($y in 468, 646) { $g.FillPath((New-Brush '#0c0f14'), (Get-RoundedPath $x $y 30 70 12)) } }
$g.FillPath((New-Brush '#ff5a3c'), (Get-RoundedPath 437 430 150 300 52))
$g.FillPath((New-Brush '#1b2533'), (Get-RoundedPath 452 510 120 62 18))
$g.FillPath((New-Brush '#e8482c'), (Get-RoundedPath 454 578 116 74 14))
$g.FillPath((New-Brush '#1b2533'), (Get-RoundedPath 456 658 112 34 12))
foreach ($x in 456, 536) { $g.FillEllipse((New-Brush '#fff3c4'), $x, 440, 34, 18) }

# Minimap
$g.FillEllipse((New-Brush '#0e1520'), 56, 56, 260, 260)
$road = New-Pen '#9aa4b2' 12
$g.DrawLine($road, 100, 120, 272, 120)
$g.DrawLine($road, 120, 90, 120, 282)
$g.DrawLine($road, 96, 236, 280, 236)
$route = New-Pen '#38a8ff' 16
$g.DrawLines($route, [System.Drawing.Point[]]@(
    (New-Object System.Drawing.Point 186, 290),
    (New-Object System.Drawing.Point 186, 120),
    (New-Object System.Drawing.Point 262, 120)))
$g.FillPolygon((New-Brush '#ffffff'), [System.Drawing.Point[]]@(
    (New-Object System.Drawing.Point 186, 160),
    (New-Object System.Drawing.Point 210, 214),
    (New-Object System.Drawing.Point 186, 200),
    (New-Object System.Drawing.Point 162, 214)))
$g.FillEllipse((New-Brush '#ff4040'), 250, 108, 28, 28)
$g.DrawEllipse((New-Pen '#e6e9ee' 10), 56, 56, 260, 260)

# Title
$g.FillRectangle((New-Brush '#0b1119' 235), 0, 800, $size, 224)
$format = New-Object System.Drawing.StringFormat
$format.Alignment = 'Center'
$title = New-Object System.Drawing.Font 'Segoe UI', 118, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$sub = New-Object System.Drawing.Font 'Segoe UI', 40, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString('CityDriver', $title, (New-Brush '#ffffff'), (New-Object System.Drawing.RectangleF 0, 812, $size, 150), $format)
$g.DrawString('Drive the city you built', $sub, (New-Brush '#8fc9ff'), (New-Object System.Drawing.RectangleF 0, 948, $size, 60), $format)

$out = Join-Path (Split-Path $PSScriptRoot -Parent) 'publish\Thumbnail.png'
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Host "Wrote publish\Thumbnail.png ($([int]((Get-Item $out).Length / 1KB)) KB)"
