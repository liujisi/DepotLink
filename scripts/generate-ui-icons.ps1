[CmdletBinding()]
param([string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $OutputDirectory = Join-Path $repoRoot 'GameData\DepotLink\Icons'
}
[void](New-Item -ItemType Directory -Force -Path $OutputDirectory)
Add-Type -AssemblyName System.Drawing

function New-Icon {
    param([string]$Name, [scriptblock]$Draw)
    $bitmap = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 2)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    & $Draw $graphics $pen $brush
    $path = Join-Path $OutputDirectory ($Name + '.png')
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $brush.Dispose(); $pen.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}

function New-OpticalIcon {
    param([string]$Name, [float]$StrokeWidth, [scriptblock]$Draw)
    $source = New-Object System.Drawing.Bitmap(64, 64, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $sourceGraphics = [System.Drawing.Graphics]::FromImage($source)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $StrokeWidth)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $target = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $targetGraphics = [System.Drawing.Graphics]::FromImage($target)
    try {
        $sourceGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $sourceGraphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $sourceGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $sourceGraphics.Clear([System.Drawing.Color]::Transparent)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        & $Draw $sourceGraphics $pen $brush

        $targetGraphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $targetGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $targetGraphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $targetGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $targetGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $targetGraphics.Clear([System.Drawing.Color]::Transparent)
        $targetGraphics.DrawImage($source, (New-Object System.Drawing.Rectangle(0, 0, 32, 32)),
            0, 0, 64, 64, [System.Drawing.GraphicsUnit]::Pixel)
        $path = Join-Path $OutputDirectory ($Name + '.png')
        $target.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $targetGraphics.Dispose(); $target.Dispose()
        $brush.Dispose(); $pen.Dispose(); $sourceGraphics.Dispose(); $source.Dispose()
    }
}

function Draw-TransferTray {
    param($g, $p)
    $g.DrawLine($p, 12, 43, 12, 57)
    $g.DrawLine($p, 12, 57, 52, 57)
    $g.DrawLine($p, 52, 57, 52, 43)
}

New-OpticalIcon 'import' 7.0 { param($g,$p,$b); Draw-TransferTray $g $p; $g.DrawLine($p, 32, 12, 32, 40); $g.DrawLine($p, 32, 40, 22, 30); $g.DrawLine($p, 32, 40, 42, 30) }
New-OpticalIcon 'export' 7.0 { param($g,$p,$b); Draw-TransferTray $g $p; $g.DrawLine($p, 32, 44, 32, 16); $g.DrawLine($p, 32, 16, 22, 26); $g.DrawLine($p, 32, 16, 42, 26) }
New-OpticalIcon 'settings' 5.8 { param($g,$p,$b); $g.DrawLine($p, 10, 14, 54, 14); $g.DrawLine($p, 10, 32, 54, 32); $g.DrawLine($p, 10, 50, 54, 50); $g.FillEllipse($b, 17, 9, 10, 10); $g.FillEllipse($b, 37, 27, 10, 10); $g.FillEllipse($b, 25, 45, 10, 10) }
New-OpticalIcon 'orbit' 7.0 { param($g,$p,$b); $g.FillPolygon($b, @([System.Drawing.Point]::new(24, 24), [System.Drawing.Point]::new(38, 20), [System.Drawing.Point]::new(44, 26), [System.Drawing.Point]::new(30, 32))); $g.DrawLine($p, 24, 24, 11, 11); $g.DrawLine($p, 38, 38, 53, 53); $g.DrawLine($p, 30, 32, 18, 44); $g.DrawLine($p, 32, 31, 32, 45); $g.FillEllipse($b, 29, 29, 7, 7) }
New-OpticalIcon 'surface' 7.0 { param($g,$p,$b); $g.FillPolygon($b, @([System.Drawing.Point]::new(22, 22), [System.Drawing.Point]::new(42, 22), [System.Drawing.Point]::new(45, 38), [System.Drawing.Point]::new(19, 38))); $g.DrawLine($p, 32, 22, 32, 10); $g.FillEllipse($b, 29, 7, 6, 6); $g.DrawLine($p, 22, 36, 13, 51); $g.DrawLine($p, 42, 36, 51, 51); $g.DrawLine($p, 9, 51, 19, 51); $g.DrawLine($p, 45, 51, 55, 51); $g.DrawLine($p, 19, 28, 10, 28); $g.DrawLine($p, 42, 28, 54, 28) }
New-Icon 'warning' { param($g,$p,$b); $g.DrawPolygon($p, @([System.Drawing.Point]::new(16, 3), [System.Drawing.Point]::new(29, 27), [System.Drawing.Point]::new(3, 27))); $g.DrawLine($p, 16, 10, 16, 19); $g.FillEllipse($b, 15, 22, 2, 2) }
New-OpticalIcon 'battery' 7.0 { param($g,$p,$b); $g.DrawRectangle($p, 8, 18, 42, 28); $g.DrawLine($p, 54, 26, 58, 26); $g.DrawLine($p, 58, 26, 58, 38); $g.DrawLine($p, 58, 38, 54, 38) }
New-Icon 'fulfilled' { param($g,$p,$b); $g.DrawEllipse($p, 4, 4, 24, 24); $g.DrawLine($p, 9, 16, 14, 21); $g.DrawLine($p, 14, 21, 24, 10) }
New-OpticalIcon 'back' 7.0 { param($g,$p,$b); $g.DrawLine($p, 48, 32, 16, 32); $g.DrawLine($p, 16, 32, 30, 18); $g.DrawLine($p, 16, 32, 30, 46) }
New-Icon 'close' { param($g,$p,$b); $g.DrawLine($p, 7, 7, 25, 25); $g.DrawLine($p, 25, 7, 7, 25) }
New-OpticalIcon 'expanded' 7.0 { param($g,$p,$b); $g.DrawLine($p, 18, 22, 32, 42); $g.DrawLine($p, 32, 42, 46, 22) }
New-OpticalIcon 'collapsed' 7.0 { param($g,$p,$b); $g.DrawLine($p, 22, 18, 42, 32); $g.DrawLine($p, 42, 32, 22, 46) }

Write-Output "Generated UI icons in $OutputDirectory"
