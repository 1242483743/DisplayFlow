$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16,20,24,32,48,64,128,256
$images = foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size, $size)
    $graphics = [Drawing.Graphics]::FromImage($bmp)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.ScaleTransform($size / 64.0, $size / 64.0)
    $frame = [Drawing.Drawing2D.GraphicsPath]::new()
    $frame.AddArc(2, 2, 24, 24, 180, 90)
    $frame.AddArc(38, 2, 24, 24, 270, 90)
    $frame.AddArc(38, 38, 24, 24, 0, 90)
    $frame.AddArc(2, 38, 24, 24, 90, 90)
    $frame.CloseFigure()
    $brush = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(23,23,23))
    $graphics.FillPath($brush, $frame)
    $pen = [Drawing.Pen]::new([Drawing.Color]::White, 3.6)
    $pen.StartCap = 'Round'
    $pen.EndCap = 'Round'
    $graphics.DrawEllipse($pen, 23.5, 23.5, 17, 17)
    for ($i = 0; $i -lt 8; $i++) {
        $angle = $i * [Math]::PI / 4
        $x = [Math]::Cos($angle)
        $y = [Math]::Sin($angle)
        $graphics.DrawLine($pen, [single](32 + 14 * $x), [single](32 + 14 * $y), [single](32 + 18 * $x), [single](32 + 18 * $y))
    }
    $stream = [IO.MemoryStream]::new()
    $bmp.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    ,$stream.ToArray()
    $stream.Dispose()
    $pen.Dispose()
    $brush.Dispose()
    $frame.Dispose()
    $graphics.Dispose()
    $bmp.Dispose()
}
$file = [IO.File]::Create((Join-Path $PSScriptRoot 'DisplayFlow.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = [byte]($sizes[$i] % 256)
        $writer.Write($size)
        $writer.Write($size)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image) }
} finally { $writer.Dispose() }
