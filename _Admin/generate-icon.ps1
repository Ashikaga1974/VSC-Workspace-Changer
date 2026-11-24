#Requires -Version 5.1
<#
.SYNOPSIS
    Erzeugt das App-Icon (app.ico) fuer die Exe aus Code heraus.
.DESCRIPTION
    Zeichnet ein abgerundetes Quadrat in VSCode-Blau (passend zum Tray-Icon, 0x007ACC)
    mit zwei weissen gegenlaeufigen Pfeilen als Wechsel-Symbol ("Changer"). Schreibt eine
    Multi-Resolution-ICO (16/20/24/32/40/48/64/128/256 px) als PNG-komprimierte Frames.
    Reproduzierbar: bei Design-Aenderung einfach erneut ausfuehren.
.PARAMETER OutPath
    Zielpfad der ICO. Standard: src\VSCodeWorkspaceSwitcher.App\app.ico neben dem Projekt.
#>
[CmdletBinding()]
param(
    [string]$OutPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutPath) {
    $OutPath = Join-Path $repoRoot 'src\VSCodeWorkspaceSwitcher.App\app.ico'
}

$baseColor = [System.Drawing.Color]::FromArgb(0x00, 0x7A, 0xCC)

# Zeichnet ein einzelnes Frame der gewuenschten Kantenlaenge als Bitmap.
function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)

        # Abgerundetes Quadrat (1 px Rand, Radius ~22 % der Kante wie im Tray-Icon).
        $inset = [math]::Max(1, [int]($size * 0.03))
        $rectSize = $size - 2 * $inset
        $radius = [int]($size * 0.22)
        $dia = $radius * 2
        $x = $inset; $y = $inset; $r = $x + $rectSize; $b = $y + $rectSize
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc($x, $y, $dia, $dia, 180, 90)
        $path.AddArc($r - $dia, $y, $dia, $dia, 270, 90)
        $path.AddArc($r - $dia, $b - $dia, $dia, $dia, 0, 90)
        $path.AddArc($x, $b - $dia, $dia, $dia, 90, 90)
        $path.CloseFigure()
        $brush = New-Object System.Drawing.SolidBrush($baseColor)
        $g.FillPath($brush, $path)
        $brush.Dispose(); $path.Dispose()

        # Zwei weisse gegenlaeufige Pfeile (Wechsel-Symbol).
        $stroke = [math]::Max(1.0, $size * 0.08)
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $stroke)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $cap = New-Object System.Drawing.Drawing2D.AdjustableArrowCap(2.2, 2.4)
        $pen.CustomEndCap = $cap

        $mx = $size * 0.5
        $leftX = $size * 0.26; $rightX = $size * 0.74
        $topY = $size * 0.37; $botY = $size * 0.63

        # Oberer Pfeil: nach rechts.
        $g.DrawLine($pen, [single]$leftX, [single]$topY, [single]$rightX, [single]$topY)
        # Unterer Pfeil: nach links.
        $g.DrawLine($pen, [single]$rightX, [single]$botY, [single]$leftX, [single]$botY)

        $pen.Dispose(); $cap.Dispose()
    }
    finally {
        $g.Dispose()
    }
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$pngBytes = @()
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes += , ($ms.ToArray())
    $ms.Dispose(); $bmp.Dispose()
}

# ICO-Datei zusammensetzen: 6-Byte-Header + 16-Byte-Directory je Bild + PNG-Daten.
$fs = [System.IO.File]::Create($OutPath)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    $count = $sizes.Count
    $bw.Write([uint16]0)   # reserved
    $bw.Write([uint16]1)   # type = icon
    $bw.Write([uint16]$count)

    $offset = 6 + 16 * $count
    for ($i = 0; $i -lt $count; $i++) {
        $s = $sizes[$i]
        $dim = if ($s -ge 256) { 0 } else { $s }  # 0 bedeutet 256 px
        $len = $pngBytes[$i].Length
        $bw.Write([byte]$dim)    # width
        $bw.Write([byte]$dim)    # height
        $bw.Write([byte]0)       # palette
        $bw.Write([byte]0)       # reserved
        $bw.Write([uint16]1)     # color planes
        $bw.Write([uint16]32)    # bits per pixel
        $bw.Write([uint32]$len)  # data size
        $bw.Write([uint32]$offset)
        $offset += $len
    }
    foreach ($bytes in $pngBytes) {
        $bw.Write($bytes)
    }
}
finally {
    $bw.Dispose(); $fs.Dispose()
}

Write-Host "Icon geschrieben: $OutPath ($($sizes.Count) Groessen)" -ForegroundColor Green
