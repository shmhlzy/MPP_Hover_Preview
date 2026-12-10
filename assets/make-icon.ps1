$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectangle([single]$x, [single]$y, [single]$width, [single]$height, [single]$radius) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 2 * $radius
    $path.AddArc($x, $y, $diameter, $diameter, 180, 90)
    $path.AddArc(($x + $width - $diameter), $y, $diameter, $diameter, 270, 90)
    $path.AddArc(($x + $width - $diameter), ($y + $height - $diameter), $diameter, $diameter, 0, 90)
    $path.AddArc($x, ($y + $height - $diameter), $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconFrame([int]$size) {
    $edge = $size * 4
    $master = [Drawing.Bitmap]::new($edge, $edge, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $canvas = [Drawing.Graphics]::FromImage($master)
    $tile = New-RoundedRectangle 2 2 60 60 14
    $shadow = New-RoundedRectangle 11.5 16.5 44 36 7
    $card = New-RoundedRectangle 10 14 44 36 7
    $thumbnail = New-RoundedRectangle 29 26 19 17 3.1
    $resources = [Collections.Generic.List[IDisposable]]::new()
    try {
        $canvas.Clear([Drawing.Color]::Transparent)
        $canvas.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $canvas.ScaleTransform([single]($edge / 64), [single]($edge / 64))

        $base = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(9, 0), [Drawing.PointF]::new(58, 65),
            [Drawing.Color]::FromArgb(112, 130, 247), [Drawing.Color]::FromArgb(69, 79, 196))
        $rim = [Drawing.Pen]::new([Drawing.Color]::FromArgb(170, 173, 187, 255), [single]1.25)
        $resources.Add($base)
        $resources.Add($rim)
        $canvas.FillPath($base, $tile)
        $canvas.DrawPath($rim, $tile)

        $shade = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(92, 31, 35, 107))
        $paper = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(250, 251, 255))
        $header = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(224, 231, 255))
        $rows = [Drawing.Pen]::new([Drawing.Color]::FromArgb(131, 145, 216), [single]3)
        $rows.StartCap = $rows.EndCap = [Drawing.Drawing2D.LineCap]::Round
        $mint = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(143, 234, 213))
        $ridge = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(36, 130, 127))
        @($shade, $paper, $header, $rows, $mint, $ridge) | ForEach-Object { $resources.Add($_) }

        # A compact split preview, with file rows next to a large thumbnail.
        $canvas.FillPath($shade, $shadow)
        $canvas.FillPath($paper, $card)
        $clip = $canvas.Save()
        $canvas.SetClip($card)
        $canvas.FillRectangle($header, [single]10, [single]14, [single]44, [single]8)
        $canvas.Restore($clip)
        $canvas.DrawLine($rows, [single]16.8, [single]30.5, [single]23.8, [single]30.5)
        $canvas.DrawLine($rows, [single]16.8, [single]37.5, [single]22.6, [single]37.5)
        $canvas.FillPath($mint, $thumbnail)
        $canvas.FillPolygon($ridge, [Drawing.PointF[]]@([Drawing.PointF]::new(31.5, 39.5),
            [Drawing.PointF]::new(37.3, 30.8), [Drawing.PointF]::new(41.6, 36.1),
            [Drawing.PointF]::new(44.1, 33.8), [Drawing.PointF]::new(46.1, 39.5)))

        $frame = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $resize = [Drawing.Graphics]::FromImage($frame)
        try {
            $resize.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
            $resize.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $resize.DrawImage($master, [Drawing.Rectangle]::new(0, 0, $size, $size))
        } finally { $resize.Dispose() }
        return $frame
    } finally {
        foreach ($resource in $resources) { $resource.Dispose() }
        $thumbnail.Dispose()
        $card.Dispose()
        $shadow.Dispose()
        $tile.Dispose()
        $canvas.Dispose()
        $master.Dispose()
    }
}

function Get-Dib([Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
    $stream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([int]40)
        $writer.Write([int]$size)
        $writer.Write([int]($size * 2))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]0)
        $writer.Write([int]($size * $size * 4 + $maskStride * $size))
        for ($field = 0; $field -lt 4; $field++) { $writer.Write([int]0) }

        $mask = [byte[]]::new($maskStride * $size)
        for ($y = $size - 1; $y -ge 0; $y--) {
            for ($x = 0; $x -lt $size; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                $writer.Write([byte]$pixel.B)
                $writer.Write([byte]$pixel.G)
                $writer.Write([byte]$pixel.R)
                $writer.Write([byte]$pixel.A)
                if ($pixel.A -eq 0) {
                    $index = ($size - 1 - $y) * $maskStride + [int][Math]::Floor($x / 8.0)
                    $mask[$index] = $mask[$index] -bor (0x80 -shr ($x % 8))
                }
            }
        }
        $writer.Write($mask)
        return ,$stream.ToArray()
    } finally { $writer.Dispose(); $stream.Dispose() }
}

$frames = foreach ($size in @(16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 128, 256)) {
    $frame = New-IconFrame $size
    try {
        if ($size -eq 256) {
            $png = Join-Path $PSScriptRoot 'SurfacePenPeek.png'
            $frame.Save($png, [Drawing.Imaging.ImageFormat]::Png)
            $payload = [IO.File]::ReadAllBytes($png)
        } else { $payload = Get-Dib $frame }
        [pscustomobject]@{ Size = $size; Payload = $payload }
    } finally { $frame.Dispose() }
}

$path = Join-Path $PSScriptRoot 'SurfacePenPeek.ico'
$file = [IO.File]::Create($path)
$ico = [IO.BinaryWriter]::new($file)
try {
    $ico.Write([uint16]0)
    $ico.Write([uint16]1)
    $ico.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = [byte]($frame.Size % 256)
        $ico.Write($dimension)
        $ico.Write($dimension)
        $ico.Write([byte]0)
        $ico.Write([byte]0)
        $ico.Write([uint16]1)
        $ico.Write([uint16]32)
        $ico.Write([int]$frame.Payload.Length)
        $ico.Write([int]$offset)
        $offset += $frame.Payload.Length
    }
    foreach ($frame in $frames) { $ico.Write([byte[]]$frame.Payload) }
} finally { $ico.Dispose(); $file.Dispose() }
