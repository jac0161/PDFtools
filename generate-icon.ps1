Add-Type -AssemblyName System.Drawing

function Get-IconBitmap {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $Size / 256.0

    # ── Rounded-square background ──────────────────────────────────────
    $pad = [int][Math]::Max(1, 8 * $s)
    $rad = [int][Math]::Max(2, 36 * $s)
    $x1 = $pad; $y1 = $pad; $w1 = $Size - 2*$pad; $h1 = $Size - 2*$pad

    $bgPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $bgPath.AddArc($x1,            $y1,            $rad*2, $rad*2, 180, 90)
    $bgPath.AddArc($x1+$w1-$rad*2, $y1,            $rad*2, $rad*2, 270, 90)
    $bgPath.AddArc($x1+$w1-$rad*2, $y1+$h1-$rad*2, $rad*2, $rad*2,   0, 90)
    $bgPath.AddArc($x1,            $y1+$h1-$rad*2, $rad*2, $rad*2,  90, 90)
    $bgPath.CloseFigure()

    $pt1Coord = $pad;  $pt2Coord = $Size - $pad
    $pt1    = [System.Drawing.Point]::new($pt1Coord, $pt1Coord)
    $pt2    = [System.Drawing.Point]::new($pt2Coord, $pt2Coord)
    $col1   = [System.Drawing.Color]::FromArgb(255, 16, 28, 48)
    $col2   = [System.Drawing.Color]::FromArgb(255, 28, 50, 76)
    $bgGrad = [System.Drawing.Drawing2D.LinearGradientBrush]::new($pt1, $pt2, $col1, $col2)
    $g.FillPath($bgGrad, $bgPath)
    $bgGrad.Dispose()

    # ── White document shape ───────────────────────────────────────────
    $dX   = [int](66  * $s);  $dY   = [int](36 * $s)
    $dW   = [int](136 * $s);  $dH   = [int](182 * $s)
    $fold = [Math]::Max(4, [int](46 * $s))

    $docPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $docPath.AddLine($dX,          $dY,       $dX+$dW-$fold, $dY)
    $docPath.AddLine($dX+$dW-$fold,$dY,       $dX+$dW,       $dY+$fold)
    $docPath.AddLine($dX+$dW,      $dY+$fold, $dX+$dW,       $dY+$dH)
    $docPath.AddLine($dX+$dW,      $dY+$dH,   $dX,           $dY+$dH)
    $docPath.CloseFigure()

    $docBrush = New-Object System.Drawing.SolidBrush(
        [System.Drawing.Color]::FromArgb(240, 246, 255))
    $g.FillPath($docBrush, $docPath)
    $docBrush.Dispose()

    # ── Fold-corner triangle ───────────────────────────────────────────
    $foldPts = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new($dX+$dW-$fold, $dY),
        [System.Drawing.PointF]::new($dX+$dW,       $dY+$fold),
        [System.Drawing.PointF]::new($dX+$dW-$fold, $dY+$fold))
    $foldBrush = New-Object System.Drawing.SolidBrush(
        [System.Drawing.Color]::FromArgb(180, 198, 218))
    $g.FillPolygon($foldBrush, $foldPts)
    $foldBrush.Dispose()

    # ── Content-lines (only for ≥ 48 px) ──────────────────────────────
    if ($Size -ge 48) {
        $lb = New-Object System.Drawing.SolidBrush(
            [System.Drawing.Color]::FromArgb(170, 192, 212))
        $lX     = $dX + [int](16*$s)
        $lBaseY = $dY + [int](60*$s)
        $lH     = [Math]::Max(2, [int](8*$s))
        $lGap   = [Math]::Max(4, [int](18*$s))
        for ($i = 0; $i -lt 3; $i++) {
            $lW = if ($i -eq 2) { [int](62*$s) } else { [int](96*$s) }
            $lW = [Math]::Max(2, $lW)
            $g.FillRectangle($lb, $lX, $lBaseY + $i*$lGap, $lW, $lH)
        }
        $lb.Dispose()
    }

    # ── Blue "PDF" bar ─────────────────────────────────────────────────
    $barY = $dY + $dH - [int](44*$s)
    $barH = [Math]::Max(4, [int](36*$s))
    $barBrush = New-Object System.Drawing.SolidBrush(
        [System.Drawing.Color]::FromArgb(255, 0, 120, 215))
    $g.FillRectangle($barBrush, $dX, $barY, $dW, $barH)
    $barBrush.Dispose()

    # ── "PDF" label ────────────────────────────────────────────────────
    if ($Size -ge 32) {
        $fSz  = [float][Math]::Max(7, 23 * $s)
        $font = New-Object System.Drawing.Font(
            "Segoe UI", $fSz,
            [System.Drawing.FontStyle]::Bold,
            [System.Drawing.GraphicsUnit]::Pixel)
        $sf = New-Object System.Drawing.StringFormat
        $sf.Alignment     = [System.Drawing.StringAlignment]::Center
        $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
        $tBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
        $g.DrawString("PDF", $font, $tBrush,
            [System.Drawing.RectangleF]::new($dX, $barY, $dW, $barH), $sf)
        $font.Dispose(); $tBrush.Dispose()
    }

    $g.Dispose()
    return $bmp
}

$sizes  = @(16, 32, 48, 256)
$chunks = @()
foreach ($sz in $sizes) {
    $bmp = Get-IconBitmap -Size $sz
    $ms  = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $chunks += ,[System.Tuple]::Create([int]$sz, $ms.ToArray())
    $bmp.Dispose(); $ms.Dispose()
}

$assetsDir = Join-Path $PSScriptRoot "Assets"
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null
$icoPath = Join-Path $assetsDir "app.ico"

$fs = [System.IO.FileStream]::new($icoPath, [System.IO.FileMode]::Create)
$bw = [System.IO.BinaryWriter]::new($fs)

# ICO header
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$chunks.Count)

$offset = [uint32](6 + $chunks.Count * 16)
foreach ($t in $chunks) {
    $sz   = $t.Item1
    $data = $t.Item2
    $bw.Write($(if ($sz -eq 256) { [byte]0 } else { [byte]$sz }))
    $bw.Write($(if ($sz -eq 256) { [byte]0 } else { [byte]$sz }))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length)
    $bw.Write($offset)
    $offset += [uint32]$data.Length
}
foreach ($t in $chunks) { $bw.Write($t.Item2) }

$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Host "Icono generado: $icoPath"
