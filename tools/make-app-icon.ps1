# Генератор иконки приложения SiB Mic.
# Рисует серый микрофон на тёмном фоне (как иконка Android-приложения)
# и собирает многоразмерный .ico с PNG-кадрами.
# Запуск: powershell -ExecutionPolicy Bypass -File tools\make-app-icon.ps1

param(
    [string]$Output = (Join-Path $PSScriptRoot '..\src\SiBMic.App\Assets\app.ico')
)

Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'

# Скруглённый прямоугольник.
function New-RoundedPath {
    param([float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $Radius * 2
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    # Запятая не даёт PowerShell «развернуть» GraphicsPath в массив точек.
    return ,$path
}

# Рисует микрофон в квадрате size x size. Если $Background — прозрачный фон для трея.
function Draw-MicIcon {
    param(
        [int]$Size,
        [System.Drawing.Color]$Color,
        [bool]$Background,
        [float]$Weight = 1.0
    )

    $bitmap = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$Size

    if ($Background) {
        # Фон занимает весь квадрат: от (0.5; 0.5) до (s - 0.5; s - 0.5).
        $bg = New-RoundedPath 0.5 0.5 ($s - 1.0) ($s - 1.0) (0.22 * $s)
        $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 45, 45, 45))
        $g.FillPath($bgBrush, $bg)
        $bgBrush.Dispose()

        if ($Size -ge 24) {
            $border = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 61, 61, 61), [Math]::Max(1.0, 0.01 * $s))
            $g.DrawPath($border, $bg)
            $border.Dispose()
        }

        $bg.Dispose()
    }

    $brush = New-Object System.Drawing.SolidBrush($Color)
    $penWidth = [Math]::Max(1.4, 0.072 * $s * $Weight)
    $pen = New-Object System.Drawing.Pen($Color, $penWidth)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    # Капсула микрофона.
    $capsule = New-RoundedPath (0.355 * $s) (0.195 * $s) (0.29 * $s) (0.40 * $s) (0.145 * $s)
    $g.FillPath($brush, $capsule)
    $capsule.Dispose()

    # Дужка (нижняя половина окружности).
    $bracket = New-Object System.Drawing.RectangleF((0.265 * $s), (0.335 * $s), (0.47 * $s), (0.36 * $s))
    $g.DrawArc($pen, $bracket, 0.0, 180.0)

    # Стойка и основание.
    $g.DrawLine($pen, (0.5 * $s), (0.685 * $s), (0.5 * $s), (0.795 * $s))
    $g.DrawLine($pen, (0.385 * $s), (0.80 * $s), (0.615 * $s), (0.80 * $s))

    $pen.Dispose()
    $brush.Dispose()
    $g.Dispose()

    return $bitmap
}

# Сохраняет кадр в PNG и возвращает байты.
function Get-PngBytes {
    param([System.Drawing.Bitmap]$Bitmap)
    $stream = New-Object System.IO.MemoryStream
    $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return $bytes
}

# Кодирует растровый кадр в DIB (BMP без файлового заголовка), как требует ICO.
function Get-DibBytes {
    param([System.Drawing.Bitmap]$Bitmap)

    $size = $Bitmap.Width
    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $data = $Bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $pixels = New-Object byte[] ($stride * $size)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length)
    $Bitmap.UnlockBits($data)

    $maskStride = [int]([Math]::Floor(($size + 31) / 32) * 4)
    $xorSize = $size * $size * 4
    $andSize = $maskStride * $size

    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($stream)

    # BITMAPINFOHEADER: высота удвоена (XOR-битмап + AND-маска).
    $writer.Write([UInt32]40)
    $writer.Write([Int32]$size)
    $writer.Write([Int32]($size * 2))
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]0)
    $writer.Write([UInt32]$xorSize)
    $writer.Write([Int32]0)
    $writer.Write([Int32]0)
    $writer.Write([UInt32]0)
    $writer.Write([UInt32]0)

    # Пиксели снизу вверх.
    for ($y = $size - 1; $y -ge 0; $y--) {
        $writer.Write($pixels, $y * $stride, $size * 4)
    }

    # AND-маска: 1 = прозрачный пиксель.
    $maskRow = New-Object byte[] $maskStride
    for ($y = $size - 1; $y -ge 0; $y--) {
        [Array]::Clear($maskRow, 0, $maskStride)
        for ($x = 0; $x -lt $size; $x++) {
            $alpha = $pixels[$y * $stride + $x * 4 + 3]
            if ($alpha -eq 0) {
                $index = [int][Math]::Floor($x / 8)
                $maskRow[$index] = [byte]($maskRow[$index] -bor (0x80 -shr ($x % 8)))
            }
        }
        $writer.Write($maskRow, 0, $maskStride)
    }

    $writer.Flush()
    $bytes = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()
    return $bytes
}

# Собирает ICO: маленькие кадры — DIB, крупные — PNG.
function Write-Ico {
    param([string]$Path, [object[]]$Frames)

    $directory = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [System.IO.Directory]::Exists($directory)) {
        [System.IO.Directory]::CreateDirectory($directory) | Out-Null
    }

    $file = [System.IO.File]::Create($Path)
    $writer = New-Object System.IO.BinaryWriter($file)

    $writer.Write([UInt16]0)                      # reserved
    $writer.Write([UInt16]1)                      # type: icon
    $writer.Write([UInt16]$Frames.Count)

    $offset = 6 + (16 * $Frames.Count)
    foreach ($frame in $Frames) {
        $size = [int]$frame[0]
        $bytes = [byte[]]$frame[1]
        $dimension = 0
        if ($size -lt 256) { $dimension = $size }

        $writer.Write([byte]$dimension)           # width (0 = 256)
        $writer.Write([byte]$dimension)           # height
        $writer.Write([byte]0)                    # palette
        $writer.Write([byte]0)                    # reserved
        $writer.Write([UInt16]1)                  # color planes
        $writer.Write([UInt16]32)                 # bits per pixel
        $writer.Write([UInt32]$bytes.Length)
        $writer.Write([UInt32]$offset)
        $offset += $bytes.Length
    }

    foreach ($frame in $Frames) {
        $writer.Write([byte[]]$frame[1])
    }

    $writer.Flush()
    $writer.Dispose()
    $file.Dispose()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()

foreach ($size in $sizes) {
    $bitmap = Draw-MicIcon -Size $size -Color ([System.Drawing.Color]::FromArgb(255, 204, 204, 204)) -Background $true
    if ($size -ge 128) {
        # Крупные кадры — PNG (так принято в Windows, файл меньше).
        $frames += ,@($size, (Get-PngBytes -Bitmap $bitmap))
    }
    else {
        # Мелкие кадры — DIB: их корректно читает System.Drawing.Icon.
        $frames += ,@($size, (Get-DibBytes -Bitmap $bitmap))
    }
    $bitmap.Dispose()
}

Write-Ico -Path $Output -Frames $frames
Write-Output ("Иконка сохранена: " + [System.IO.Path]::GetFullPath($Output))
