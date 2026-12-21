param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Assets\app.ico')
)

# Generates the executable icon (green disc with a check mark) as a PNG-compressed .ico file.
# Only needed when changing the application icon; the generated Assets\app.ico is checked in.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = New-Object System.Collections.ArrayList

foreach ($size in $sizes) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

        $k = $size / 32.0
        $circle = New-Object System.Drawing.RectangleF((2.0 * $k), (2.0 * $k), (28.0 * $k), (28.0 * $k))
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddEllipse($circle)

        $fillBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0.0, (2.0 * $k))),
            (New-Object System.Drawing.PointF(0.0, (30.0 * $k))),
            [System.Drawing.Color]::FromArgb(74, 222, 128),
            [System.Drawing.Color]::FromArgb(34, 197, 94))
        $graphics.FillPath($fillBrush, $path)

        $saved = $graphics.Save()
        $graphics.SetClip($path)
        $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $glowPath.AddEllipse((5.0 * $k), (3.5 * $k), (22.0 * $k), (11.0 * $k))
        $glowBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0.0, (3.5 * $k))),
            (New-Object System.Drawing.PointF(0.0, (14.5 * $k))),
            [System.Drawing.Color]::FromArgb(82, 255, 255, 255),
            [System.Drawing.Color]::FromArgb(0, 255, 255, 255))
        $graphics.FillPath($glowBrush, $glowPath)
        $graphics.Restore($saved)

        $edgePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(21, 128, 61), ([Math]::Max(1.0, 2.0 * $k)))
        $graphics.DrawPath($edgePen, $path)

        $checkPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, ([Math]::Max(1.2, 3.9 * $k)))
        $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $checkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $points = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF((9.2 * $k), (16.6 * $k))),
            (New-Object System.Drawing.PointF((13.9 * $k), (21.3 * $k))),
            (New-Object System.Drawing.PointF((23.0 * $k), (11.5 * $k)))
        )
        $graphics.DrawLines($checkPen, $points)

        $stream = New-Object System.IO.MemoryStream
        try {
            $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            [void]$frames.Add([pscustomobject]@{ Size = $size; Data = $stream.ToArray() })
        }
        finally {
            $stream.Dispose()
        }

        $checkPen.Dispose()
        $edgePen.Dispose()
        $glowBrush.Dispose()
        $glowPath.Dispose()
        $fillBrush.Dispose()
        $path.Dispose()
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

$directory = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $directory)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}

$file = [System.IO.File]::Create($OutputPath)
$writer = New-Object System.IO.BinaryWriter($file)
try {
    $writer.Write([uint16]0)                 # reserved
    $writer.Write([uint16]1)                 # type: icon
    $writer.Write([uint16]$frames.Count)     # image count

    $offset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -ge 256) { 0 } else { $frame.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)               # palette size
        $writer.Write([byte]0)               # reserved
        $writer.Write([uint16]1)             # colour planes
        $writer.Write([uint16]32)            # bits per pixel
        $writer.Write([uint32]$frame.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Data.Length
    }

    foreach ($frame in $frames) {
        $writer.Write([byte[]]$frame.Data)
    }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

Write-Host "Wrote $OutputPath"
