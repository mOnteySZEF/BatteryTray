# Generates src\app.ico (exe / tray / Settings icon) and docs\logo.png:
# a mouse outline whose body is "filled" like a battery, on an indigo-violet tile.
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\src\app.ico'),
    [string]$Logo = (Join-Path $PSScriptRoot '..\docs\logo.png')
)
Add-Type -AssemblyName System.Drawing

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = [Math]::Min($r, [Math]::Min($w, $h) / 2)
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $s / 32.0

    # tile: indigo -> violet
    $tile = New-RoundedPath (0.5 * $k) (0.5 * $k) ($s - $k) ($s - $k) (7.5 * $k)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s), ([System.Drawing.Color]::FromArgb(255, 79, 104, 246)), ([System.Drawing.Color]::FromArgb(255, 147, 76, 240))
    $g.FillPath($grad, $tile)
    # soft top highlight
    $hl = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, -1), (New-Object System.Drawing.PointF 0, ($s * 0.6)), ([System.Drawing.Color]::FromArgb(40, 255, 255, 255)), ([System.Drawing.Color]::FromArgb(0, 255, 255, 255))
    $g.SetClip($tile)
    $g.FillRectangle($hl, 0, 0, $s, [float]($s * 0.6) - 0.5) # stay inside the gradient range (it would repeat below)
    $g.ResetClip()

    # mouse body
    $stroke = [Math]::Max(1.1, 2.1 * $k)
    $bx = 10.25 * $k; $by = 4.25 * $k; $bw = 11.5 * $k; $bh = 23.5 * $k
    $body = New-RoundedPath $bx $by $bw $bh (5.75 * $k)
    $glass = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(50, 255, 255, 255))
    $g.FillPath($glass, $body)

    # battery level inside the body (about 2/3 full)
    $levelTop = $by + $bh * 0.40
    $g.SetClip($body)
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, $levelTop), (New-Object System.Drawing.PointF 0, ($by + $bh)), ([System.Drawing.Color]::FromArgb(255, 110, 240, 160)), ([System.Drawing.Color]::FromArgb(255, 34, 197, 94))
    $g.FillRectangle($fill, $bx, $levelTop, $bw, $bh)
    $g.ResetClip()

    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $stroke
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawPath($pen, $body)
    # button split / scroll wheel
    $g.DrawLine($pen, (16 * $k), (8.2 * $k), (16 * $k), (11.6 * $k))

    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , @($s, $ms.ToArray())
}

$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $s = $img[0]; $data = $img[1]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$data.Length); $w.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $w.Write([byte[]]$img[1]) }
$w.Close()
Write-Output "Wrote $Out"

$logoBmp = New-IconBitmap 128
$logoBmp.Save($Logo, [System.Drawing.Imaging.ImageFormat]::Png)
$logoBmp.Dispose()
Write-Output "Wrote $Logo"
