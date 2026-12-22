# Рисует иконку приложения. Запуск: powershell -File tools\New-AppIcon.ps1 [-PreviewPath preview.png]
param([string]$PreviewPath)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$iconPath = Join-Path $PSScriptRoot '..\src\PCUtils.App\Assets\PCUtils.ico'
$canvas = 1024

function New-Color([string]$hex) { [Drawing.ColorTranslator]::FromHtml($hex) }

function New-RoundPen([Drawing.Color]$color, [float]$width) {
    $pen = New-Object Drawing.Pen $color, $width
    $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $pen
}

function Get-Point([float]$cx, [float]$cy, [float]$radius, [float]$degrees) {
    $a = $degrees * [Math]::PI / 180
    New-Object Drawing.PointF ($cx + $radius * [Math]::Cos($a)), ($cy + $radius * [Math]::Sin($a))
}

function Get-ScaleColor([double]$t) {
    $stops = @('#35D6E8', '#4BE39A', '#FFC247', '#FF5A4F') | ForEach-Object { New-Color $_ }
    $position = $t * ($stops.Count - 1)
    $i = [Math]::Min([int][Math]::Floor($position), $stops.Count - 2)
    $f = $position - $i
    $mix = { param($a, $b) [int]($a + ($b - $a) * $f) }
    [Drawing.Color]::FromArgb((& $mix $stops[$i].R $stops[$i + 1].R), (& $mix $stops[$i].G $stops[$i + 1].G), (& $mix $stops[$i].B $stops[$i + 1].B))
}

function New-Artwork([bool]$isSmall) {
    $bitmap = New-Object Drawing.Bitmap $canvas, $canvas
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'

    # Корпус
    $tile = New-Object Drawing.Drawing2D.GraphicsPath
    $m = 24; $d = 440; $far = $canvas - $m - $d
    $tile.AddArc($m, $m, $d, $d, 180, 90); $tile.AddArc($far, $m, $d, $d, 270, 90)
    $tile.AddArc($far, $far, $d, $d, 0, 90); $tile.AddArc($m, $far, $d, $d, 90, 90)
    $tile.CloseFigure()
    $bounds = New-Object Drawing.Rectangle 0, 0, $canvas, $canvas
    $g.FillPath((New-Object Drawing.Drawing2D.LinearGradientBrush $bounds, (New-Color '#2B3A5E'), (New-Color '#0F1629'), 90), $tile)
    if (-not $isSmall) { $g.DrawPath((New-Object Drawing.Pen (New-Color '#4A5E8C'), 10), $tile) }

    # Шкала: 240 градусов с разрывом внизу
    $cx = 512; $cy = 570; $start = 150; $sweep = 240
    if ($isSmall) { $r = 335; $width = 150 } else { $r = 320; $width = 92 }
    for ($a = 0; $a -le $sweep; $a++) {
        $p = Get-Point $cx $cy $r ($start + $a)
        $brush = New-Object Drawing.SolidBrush (Get-ScaleColor ($a / $sweep))
        $g.FillEllipse($brush, $p.X - $width / 2, $p.Y - $width / 2, $width, $width)
        $brush.Dispose()
    }
    if (-not $isSmall) {
        $tick = New-RoundPen (New-Color '#7C8DB5') 14
        foreach ($a in 0, 40, 80, 120, 160, 200, 240) { $g.DrawLine($tick, (Get-Point $cx $cy 222 ($start + $a)), (Get-Point $cx $cy 244 ($start + $a))) }
    }

    # Стрелка в спокойной зоне
    $white = New-Color '#F4F7FF'
    if ($isSmall) { $needle = 100; $length = 215; $hub = 95 } else { $needle = 44; $length = 205; $hub = 62 }
    $center = New-Object Drawing.PointF $cx, $cy
    $g.DrawLine((New-RoundPen $white $needle), $center, (Get-Point $cx $cy $length 232))
    $g.FillEllipse((New-Object Drawing.SolidBrush $white), $cx - $hub, $cy - $hub, 2 * $hub, 2 * $hub)
    if (-not $isSmall) {
        $g.FillEllipse((New-Object Drawing.SolidBrush (New-Color '#1A2440')), $cx - 26, $cy - 26, 52, 52)

        # Искры чистоты в разрыве шкалы
        foreach ($s in @(512, 815, 105), @(655, 875, 50)) {
            $x, $y, $size = $s; $w = $size * 0.2
            $points = @(@(0, -$size), @($w, -$w), @($size, 0), @($w, $w), @(0, $size), @(-$w, $w), @(-$size, 0), @(-$w, -$w)) |
                ForEach-Object { New-Object Drawing.PointF ($x + $_[0]), ($y + $_[1]) }
            $g.FillPolygon((New-Object Drawing.SolidBrush (New-Color '#9FF3FF')), [Drawing.PointF[]]$points)
        }
    }
    $g.Dispose()
    $bitmap
}

function Resize-Artwork([Drawing.Bitmap]$source, [int]$size) {
    # Уменьшение вдвое за шаг: за один большой шаг мелкие детали теряются.
    $current = $source
    while ($current.Width -gt $size) {
        $next = [Math]::Max($size, [int]($current.Width / 2))
        $target = New-Object Drawing.Bitmap $next, $next
        $g = [Drawing.Graphics]::FromImage($target)
        $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
        $attributes = New-Object Drawing.Imaging.ImageAttributes
        $attributes.SetWrapMode('TileFlipXY')
        $area = New-Object Drawing.Rectangle 0, 0, $next, $next
        $g.DrawImage($current, $area, 0, 0, $current.Width, $current.Height, 'Pixel', $attributes)
        $g.Dispose()
        $current = $target
    }
    $current
}

$large = New-Artwork $false
$small = New-Artwork $true
$images = foreach ($size in 16, 20, 24, 32, 48, 64, 128, 256) {
    $source = if ($size -le 32) { $small } else { $large }
    $image = Resize-Artwork $source $size
    $stream = New-Object IO.MemoryStream
    $image.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $size; Image = $image; Bytes = $stream.ToArray() }
}

# Формат ICO: заголовок, таблица размеров, затем сами картинки PNG.
$writer = New-Object IO.BinaryWriter ([IO.File]::Create($iconPath))
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $dimension = [byte]($i.Size % 256)
    $writer.Write($dimension); $writer.Write($dimension); $writer.Write([uint16]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$i.Bytes.Length); $writer.Write([uint32]$offset)
    $offset += $i.Bytes.Length
}
foreach ($i in $images) { $writer.Write($i.Bytes) }
$writer.Dispose()

if ($PreviewPath) {
    $preview = New-Object Drawing.Bitmap 760, 560
    $g = [Drawing.Graphics]::FromImage($preview)
    $g.Clear((New-Color '#E8E8E8'))
    $g.FillRectangle((New-Object Drawing.SolidBrush (New-Color '#202020')), 0, 280, 760, 280)
    foreach ($top in 12, 292) {
        $x = 12
        foreach ($i in $images | Sort-Object Size -Descending) { $g.DrawImage($i.Image, $x, $top, $i.Size, $i.Size); $x += $i.Size + 14 }
    }
    $g.Dispose()
    $preview.Save($PreviewPath)
}
