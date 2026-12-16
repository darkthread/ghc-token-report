$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconBitmap([int]$Size) {
    $canvas = [System.Drawing.Bitmap]::new(1024, 1024)
    $graphics = [System.Drawing.Graphics]::FromImage($canvas)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.ScaleTransform(2, 2)
    $background = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#153D38'))
    $mint = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#69E0B0'))
    $gold = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#FFD166'))
    $white = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#F4FAF7'), 24)
    $white.LineJoin = 'Round'
    $shape = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $bubble = [System.Drawing.Drawing2D.GraphicsPath]::new()
    try {
        $shape.AddArc(16, 16, 112, 112, 180, 90)
        $shape.AddArc(384, 16, 112, 112, 270, 90)
        $shape.AddArc(384, 384, 112, 112, 0, 90)
        $shape.AddArc(16, 384, 112, 112, 90, 90)
        $shape.CloseFigure()
        $graphics.FillPath($background, $shape)
        $bubble.AddLines([System.Drawing.PointF[]]@(
            [System.Drawing.PointF]::new(104, 108),
            [System.Drawing.PointF]::new(408, 108),
            [System.Drawing.PointF]::new(408, 352),
            [System.Drawing.PointF]::new(228, 352),
            [System.Drawing.PointF]::new(160, 412),
            [System.Drawing.PointF]::new(160, 352),
            [System.Drawing.PointF]::new(104, 352)
        ))
        $bubble.CloseFigure()
        $graphics.DrawPath($white, $bubble)
        $graphics.FillRectangle($mint, 156, 244, 40, 56)
        $graphics.FillRectangle($mint, 236, 204, 40, 96)
        $graphics.FillRectangle($gold, 316, 156, 40, 144)
        $bitmap = [System.Drawing.Bitmap]::new($Size, $Size)
        $scaled = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $scaled.InterpolationMode = 'HighQualityBicubic'
            $scaled.PixelOffsetMode = 'HighQuality'
            $scaled.DrawImage($canvas, 0, 0, $Size, $Size)
        } finally { $scaled.Dispose() }
        return $bitmap
    } finally {
        $bubble.Dispose()
        $shape.Dispose()
        $white.Dispose()
        $gold.Dispose()
        $mint.Dispose()
        $background.Dispose()
        $graphics.Dispose()
        $canvas.Dispose()
    }
}

$preview = New-IconBitmap 512
try { $preview.Save((Join-Path $PSScriptRoot 'app-icon.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
finally { $preview.Dispose() }

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $stream = [System.IO.MemoryStream]::new()
    try {
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        ,$stream.ToArray()
    } finally { $stream.Dispose(); $bitmap.Dispose() }
}
$file = [System.IO.File]::Create((Join-Path $PSScriptRoot 'app-icon.ico'))
$writer = [System.IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($index = 0; $index -lt $sizes.Count; $index++) {
        $dimension = [byte]($sizes[$index] % 256)
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$index].Length)
        $writer.Write([uint32]$offset)
        $offset += $images[$index].Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image) }
} finally { $writer.Dispose() }

$icon = [System.Drawing.Icon]::new((Join-Path $PSScriptRoot 'app-icon.ico'), 32, 32)
try {
    if ($icon.Width -ne 32 -or $icon.Height -ne 32) { throw 'Invalid icon dimensions.' }
    "Created app-icon.png and app-icon.ico ($($sizes.Count) sizes)."
} finally { $icon.Dispose() }