# Draws the Temp Monitor icon (a thermometer in front of a monitor) and writes TempMonitor\app.ico
# with every size Windows uses (16-256 px), plus a preview PNG.
# Usage (Windows PowerShell, from the TempMonitor folder):   .\tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function C([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

# Everything is drawn on a 256-unit grid and scaled; small sizes skip the fine details.
function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    $g.ScaleTransform($s, $s)
    $detail = $size -ge 32
    $outline = [Math]::Max(10, 1.6 / $s)   # dark edge that keeps the shapes apart at every size

    # --- monitor (behind) ---
    $frame = New-RoundRect 8 34 190 138 22
    $g.FillPath((New-Object System.Drawing.SolidBrush (C '#64707F')), $frame)
    $screen = New-RoundRect 22 48 162 108 10
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 48), (New-Object System.Drawing.PointF 0, 156), (C '#123049'), (C '#1F5E86')
    $g.FillPath($grad, $screen)
    if ($detail) {
        # temperature line on the screen
        $pen = New-Object System.Drawing.Pen (C '#60CDFF'), 9
        $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $pts = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF 38, 130), (New-Object System.Drawing.PointF 64, 112),
            (New-Object System.Drawing.PointF 86, 122), (New-Object System.Drawing.PointF 112, 86),
            (New-Object System.Drawing.PointF 132, 98))
        $g.DrawLines($pen, $pts)
    }
    # stand
    $g.FillRectangle((New-Object System.Drawing.SolidBrush (C '#64707F')), 88, 170, 30, 26)
    $g.FillPath((New-Object System.Drawing.SolidBrush (C '#64707F')), (New-RoundRect 56 192 94 18 9))

    # --- thermometer (in front) ---
    $cx = 196; $tubeW = 46; $top = 22; $bulbY = 204; $bulbR = 42
    $body = New-Object System.Drawing.Drawing2D.GraphicsPath
    $body.AddPath((New-RoundRect ($cx - $tubeW / 2) $top $tubeW ($bulbY - $top) ($tubeW / 2)), $false)
    $body.AddEllipse($cx - $bulbR, $bulbY - $bulbR, 2 * $bulbR, 2 * $bulbR)
    $edge = New-Object System.Drawing.Pen (C '#101418'), (2 * $outline)
    $edge.LineJoin = 'Round'
    $g.DrawPath($edge, $body)
    $g.FillPath((New-Object System.Drawing.SolidBrush (C '#F4F6F8')), $body)
    # union fill so the seam between tube and bulb disappears
    $g.FillRectangle((New-Object System.Drawing.SolidBrush (C '#F4F6F8')), $cx - $tubeW / 2, $bulbY - $bulbR, $tubeW, $bulbR)

    $red = New-Object System.Drawing.SolidBrush (C '#F0453A')
    $g.FillPath($red, (New-RoundRect ($cx - 10) 92 20 ($bulbY - 92) 10))
    $g.FillEllipse($red, $cx - 28, $bulbY - 28, 56, 56)
    if ($detail) {
        $tick = New-Object System.Drawing.Pen (C '#9AA3AD'), 6
        $tick.StartCap = 'Round'; $tick.EndCap = 'Round'
        foreach ($y in 50, 78, 106, 134) { $g.DrawLine($tick, $cx + 14, $y, $cx + 4, $y) }
        # small highlight on the bulb
        $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 255, 255, 255))), $cx - 18, $bulbY - 18, 14, 14)
    }
    $g.Dispose()
    return $bmp
}

# ICO frames: 32-bit DIB for the small sizes (read by every Windows API), PNG for 256.
function Get-Frame([System.Drawing.Bitmap]$bmp) {
    $size = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    if ($size -ge 256) { $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); return , $ms.ToArray() }
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([int]40); $w.Write([int]$size); $w.Write([int]($size * 2)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([Math]::Ceiling($size / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $size)))   # AND mask: all 0, alpha does the work
    $w.Flush()
    return , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = @()
foreach ($sz in $sizes) {
    $bmp = Draw-Icon $sz
    $frames += , (Get-Frame $bmp)
    if ($sz -eq 256) { $bmp.Save((Join-Path $root 'tools\icon-preview.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $w.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz }))); $w.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]$frames[$i].Length); $w.Write([int]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write($f) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $root 'app.ico'), $out.ToArray())
Write-Host "app.ico: $($sizes -join ', ') px"

