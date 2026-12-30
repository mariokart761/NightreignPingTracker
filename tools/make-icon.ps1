# 產生 src/NPT.App/Assets/app.ico（16～256 px 多尺寸，PNG 壓縮）。
# 圖案：深藍圓底、金色外環、三格上升的訊號柱。
# 用法：powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot '..\src\NPT.App\Assets\app.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function New-Frame([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $gold = [System.Drawing.Color]::FromArgb(255, 214, 178, 98)
    $navyTop = [System.Drawing.Color]::FromArgb(255, 36, 46, 78)
    $navyBottom = [System.Drawing.Color]::FromArgb(255, 14, 18, 34)

    # 背景圓
    $pad = [Math]::Max(0.5, $size * 0.03)
    $rect = New-Object System.Drawing.RectangleF $pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad)
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $navyTop, $navyBottom, 90
    $g.FillEllipse($bg, $rect)

    # 金色外環（小尺寸時省略以免糊掉）
    if ($size -ge 24) {
        $ringW = [Math]::Max(1, $size * 0.045)
        $ringRect = New-Object System.Drawing.RectangleF ($pad + $ringW / 2), ($pad + $ringW / 2), ($rect.Width - $ringW), ($rect.Height - $ringW)
        $pen = New-Object System.Drawing.Pen $gold, $ringW
        $g.DrawEllipse($pen, $ringRect)
        $pen.Dispose()
    }

    # 三格訊號柱
    $brush = New-Object System.Drawing.SolidBrush $gold
    $barW = $size * 0.15
    $gap = $size * 0.07
    $baseY = $size * 0.72
    $startX = ($size - (3 * $barW + 2 * $gap)) / 2
    $heights = @(0.18, 0.30, 0.44)
    for ($i = 0; $i -lt 3; $i++) {
        $h = $size * $heights[$i]
        $x = $startX + $i * ($barW + $gap)
        $g.FillRectangle($brush, [single]$x, [single]($baseY - $h), [single]$barW, [single]$h)
    }

    $brush.Dispose(); $bg.Dispose(); $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    if ($size -ge 256) {
        # 256px 用 PNG（Vista 以後的標準做法）。
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    } else {
        # 其餘尺寸用 32bpp DIB：BITMAPINFOHEADER + 由下而上的 BGRA 像素 + AND 遮罩。相容性最好。
        $bw = New-Object System.IO.BinaryWriter $ms
        $bw.Write([UInt32]40); $bw.Write([Int32]$size); $bw.Write([Int32]($size * 2))
        $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]0)
        $bw.Write([UInt32]($size * $size * 4)); $bw.Write([Int32]0); $bw.Write([Int32]0)
        $bw.Write([UInt32]0); $bw.Write([UInt32]0)
        $data = $bmp.LockBits((New-Object System.Drawing.Rectangle 0, 0, $size, $size),
            [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $row = New-Object byte[] ($size * 4)
        for ($y = $size - 1; $y -ge 0; $y--) {
            [System.Runtime.InteropServices.Marshal]::Copy([IntPtr]($data.Scan0.ToInt64() + $y * $data.Stride), $row, 0, $row.Length)
            $bw.Write($row)
        }
        $bmp.UnlockBits($data)
        $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
        $bw.Write((New-Object byte[] ($maskStride * $size)))
        $bw.Flush()
    }
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @($sizes | ForEach-Object { ,(New-Frame $_) })

$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$frames[$i].Length); $w.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write($f) }
$w.Close()
Write-Host "Wrote $out"
