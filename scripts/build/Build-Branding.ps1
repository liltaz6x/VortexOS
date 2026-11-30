[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$brand = Join-Path $root 'assets/branding'
foreach ($folder in 'icons', 'banners', 'wallpapers') {
    [IO.Directory]::CreateDirectory((Join-Path $root "assets/$folder")) | Out-Null
}
$logo = [Drawing.Bitmap]::FromFile((Join-Path $brand 'AppLogo.png'))
$banner = [Drawing.Bitmap]::FromFile((Join-Path $brand 'LogoName.png'))

function New-Canvas([int]$Width, [int]$Height) {
    [Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
}
function Set-Quality($Graphics) {
    $Graphics.InterpolationMode = 'HighQualityBicubic'
    $Graphics.SmoothingMode = 'AntiAlias'
    $Graphics.PixelOffsetMode = 'HighQuality'
}
function Convert-IconPng([int]$Size) {
    $bitmap = New-Canvas $Size $Size
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        Set-Quality $graphics
        $graphics.DrawImage($logo, 0, 0, $Size, $Size)
        $memory = [IO.MemoryStream]::new()
        try {
            $bitmap.Save($memory, [Drawing.Imaging.ImageFormat]::Png)
            return ,$memory.ToArray()
        } finally { $memory.Dispose() }
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}
function New-Wallpaper([int]$Width, [int]$Height) {
    $image = New-Canvas $Width $Height
    $graphics = [Drawing.Graphics]::FromImage($image)
    $bounds = [Drawing.Rectangle]::new(0, 0, $Width, $Height)
    try {
        Set-Quality $graphics
        $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new($bounds, [Drawing.ColorTranslator]::FromHtml('#0C0912'),
            [Drawing.ColorTranslator]::FromHtml('#1E1038'), 25.0)
        try { $graphics.FillRectangle($gradient, $bounds) } finally { $gradient.Dispose() }
        $scale = $Width / 1920
        $graphics.ScaleTransform([single]$scale, [single]$scale)
        $center = [Drawing.PointF]::new(960, 514)
        for ($i = 14; $i -ge 1; $i--) {
            $diameter = [single](510 + ($i * 70))
            $pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb((12 + (14 - $i) * 2), 168, 85, 247), 1.2)
            try {
                $graphics.DrawEllipse($pen, [single]($center.X - $diameter / 2), [single]($center.Y - $diameter * .31),
                    $diameter, [single]($diameter * .62))
            } finally { $pen.Dispose() }
        }
        $artWidth = 790
        $artHeight = [int]($artWidth * $banner.Height / $banner.Width)
        $graphics.DrawImage($banner, [int](960 - $artWidth / 2), [int](514 - $artHeight / 2), $artWidth, $artHeight)
        $font = [Drawing.Font]::new('Segoe UI', 24, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#C4B5FD'))
        $align = [Drawing.StringFormat]::new()
        $align.Alignment = 'Center'
        try { $graphics.DrawString('Your system. Unleashed.', $font, $brush, [Drawing.PointF]::new(960, 657), $align) }
        finally { $align.Dispose(); $brush.Dispose(); $font.Dispose() }

        $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
        $parameters = [Drawing.Imaging.EncoderParameters]::new(1)
        try {
            $parameters.Param[0] = [Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality,[long]94)
            $image.Save((Join-Path $root "assets/wallpapers/Vortex-${Height}p.jpg"), $codec, $parameters)
        } finally { $parameters.Dispose() }
    } finally { $graphics.Dispose(); $image.Dispose() }
}
try {
    $iconSizes = 16, 24, 32, 48, 64, 128, 256
    $icons = foreach ($size in $iconSizes) { ,(Convert-IconPng $size) }
    [IO.File]::WriteAllBytes((Join-Path $root 'assets/icons/vortex-256.png'), $icons[-1])
    [IO.File]::WriteAllBytes((Join-Path $root 'assets/icons/vortex-64.png'), $icons[4])
    $stream = [IO.File]::Create((Join-Path $root 'assets/icons/vortex.ico'))
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$iconSizes.Length)
        $offset = 6 + 16 * $iconSizes.Length
        for ($i = 0; $i -lt $iconSizes.Length; $i++) {
            $size = [byte]($iconSizes[$i] % 256)
            $writer.Write($size); $writer.Write($size); $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([uint16]1); $writer.Write([uint16]32)
            $writer.Write([uint32]$icons[$i].Length); $writer.Write([uint32]$offset)
            $offset += $icons[$i].Length
        }
        foreach ($icon in $icons) { $writer.Write([byte[]]$icon) }
    } finally { $writer.Dispose(); $stream.Dispose() }
    $width = 1200
    $height = [int]($width * $banner.Height / $banner.Width)
    $preview = New-Canvas $width $height
    $graphics = [Drawing.Graphics]::FromImage($preview)
    try {
        Set-Quality $graphics
        $graphics.DrawImage($banner, 0, 0, $width, $height)
        $preview.Save((Join-Path $root 'assets/banners/vortex-wordmark.png'), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $preview.Dispose() }
    New-Wallpaper 1920 1080
    New-Wallpaper 2560 1440
    New-Wallpaper 3840 2160
} finally { $logo.Dispose(); $banner.Dispose() }
