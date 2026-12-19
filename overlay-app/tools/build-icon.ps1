# Builds app.ico (multi-size, PNG frames) from overlay-app/icon-source.(png|jpg|jpeg|bmp)
# or overlay-app/app-icon.png. Black background connected to the image border is made
# transparent (so the orb looks clean in the tray), then a placeholder orb is used if
# no source image exists, so the app can still be built.
param(
  [string]$Source = "",
  [string]$OutIco = "",
  [string]$OutPreview = "",
  [int]$ClearTolerance = 22
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;

public static class RlIconPrep {
    // Flood-fills near-black pixels connected to the image border and sets them transparent.
    // Then feathers the immediate rim (dark edge pixels become partially transparent) for a smooth outline.
    // px is a 32bpp BGRA buffer (stride * height bytes). Returns the processed copy.
    public static byte[] ClearBlack(byte[] src, int w, int h, int stride, int tol, int featherMax) {
        byte[] px = (byte[])src.Clone();
        bool[] bg = new bool[w * h];
        var q = new Queue<int>();
        for (int x = 0; x < w; x++) {
            if (IsDark(px, stride, x, 0, tol)) { bg[x] = true; q.Enqueue(x); }
            int bid = (h - 1) * w + x;
            if (!bg[bid] && IsDark(px, stride, x, h - 1, tol)) { bg[bid] = true; q.Enqueue(bid); }
        }
        for (int y = 0; y < h; y++) {
            int lid = y * w;
            if (!bg[lid] && IsDark(px, stride, 0, y, tol)) { bg[lid] = true; q.Enqueue(lid); }
            int rid = y * w + (w - 1);
            if (!bg[rid] && IsDark(px, stride, w - 1, y, tol)) { bg[rid] = true; q.Enqueue(rid); }
        }
        while (q.Count > 0) {
            int id = q.Dequeue();
            int x = id % w, y = id / w;
            if (x > 0) AddBg(px, stride, bg, q, w, x - 1, y, tol);
            if (x < w - 1) AddBg(px, stride, bg, q, w, x + 1, y, tol);
            if (y > 0) AddBg(px, stride, bg, q, w, x, y - 1, tol);
            if (y < h - 1) AddBg(px, stride, bg, q, w, x, y + 1, tol);
        }
        for (int y = 0; y < h; y++) {
            for (int x = 0; x < w; x++) {
                int id = y * w + x;
                int i = y * stride + x * 4;
                if (bg[id]) { px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 0; continue; }
                bool border = (x > 0 && bg[id - 1]) || (x < w - 1 && bg[id + 1]) || (y > 0 && bg[id - w]) || (y < h - 1 && bg[id + w]);
                if (border) {
                    int m = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i]));
                    if (m < featherMax) {
                        int a = (int)((m * 255) / featherMax);
                        if (a < px[i + 3]) px[i + 3] = (byte)a;
                    }
                }
            }
        }
        return px;
    }

    static bool IsDark(byte[] px, int stride, int x, int y, int tol) {
        int i = y * stride + x * 4;
        int m = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i]));
        return m <= tol;
    }

    static void AddBg(byte[] px, int stride, bool[] bg, Queue<int> q, int w, int x, int y, int tol) {
        int id = y * w + x;
        if (!bg[id] && IsDark(px, stride, x, y, tol)) { bg[id] = true; q.Enqueue(id); }
    }
}
"@

$overlayDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if (-not $OutIco) { $OutIco = Join-Path $overlayDir "app.ico" }
if (-not $OutPreview) { $OutPreview = Join-Path $overlayDir "icon-preview.png" }

function New-PlaceholderOrb {
  $bmp = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.Clear([System.Drawing.Color]::Black)

  # Outer sphere (deep blue orb, fades to black at the rim)
  $outer = New-Object System.Drawing.Drawing2D.GraphicsPath
  $outer.AddEllipse(10, 10, 236, 236)
  $pgOuter = New-Object System.Drawing.Drawing2D.PathGradientBrush $outer
  $pgOuter.CenterPoint = New-Object System.Drawing.PointF 118, 112
  $pgOuter.CenterColor = [System.Drawing.Color]::FromArgb(255, 44, 130, 235)
  $pgOuter.SurroundColors = @([System.Drawing.Color]::FromArgb(255, 3, 10, 34))
  $g.FillPath($pgOuter, $outer)
  $pgOuter.Dispose(); $outer.Dispose()

  # Brighter inner core
  $core = New-Object System.Drawing.Drawing2D.GraphicsPath
  $core.AddEllipse(52, 44, 152, 160)
  $pgCore = New-Object System.Drawing.Drawing2D.PathGradientBrush $core
  $pgCore.CenterPoint = New-Object System.Drawing.PointF 108, 96
  $pgCore.CenterColor = [System.Drawing.Color]::FromArgb(215, 120, 200, 255)
  $pgCore.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 20, 70, 170))
  $g.FillPath($pgCore, $core)
  $pgCore.Dispose(); $core.Dispose()

  # Soft rim light on the lower right
  $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(90, 120, 190, 255)), 3
  $g.DrawArc($pen, 24, 24, 208, 208, 15, 95)
  $pen.Dispose()

  # Bright sun reflection near the top
  $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
  $glow.AddEllipse(76, 34, 96, 84)
  $pgGlow = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
  $pgGlow.CenterColor = [System.Drawing.Color]::FromArgb(230, 235, 248, 255)
  $pgGlow.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 140, 200, 255))
  $g.FillPath($pgGlow, $glow)
  $pgGlow.Dispose(); $glow.Dispose()

  $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 252, 254, 255))
  $g.FillEllipse($white, 96, 48, 34, 30)

  # Lens-flare streak
  $streak = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 235, 248, 255))
  $g.FillEllipse($streak, 44, 61, 138, 4)
  $g.FillEllipse($streak, 111, 24, 4, 78)
  $streak.Dispose(); $white.Dispose()

  # Small specular dots
  $dot = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, 220, 240, 255))
  $g.FillEllipse($dot, 148, 116, 9, 9)
  $g.FillEllipse($dot, 166, 146, 5, 5)
  $g.FillEllipse($dot, 72, 128, 6, 6)
  $dot.Dispose()

  $g.Dispose()
  return $bmp
}

$isPlaceholder = $false
if (-not $Source) {
  foreach ($name in @("icon-source.png", "icon-source.jpg", "icon-source.jpeg", "icon-source.bmp", "app-icon.png", "app-icon.jpg", "app-icon.jpeg", "app-icon.bmp")) {
    $candidate = Join-Path $overlayDir $name
    if (Test-Path -LiteralPath $candidate) { $Source = $candidate; break }
  }
}

if ($Source) {
  if (-not (Test-Path -LiteralPath $Source)) { throw "Icon source not found: $Source" }
  $bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Source).Path)
  $msSrc = New-Object System.IO.MemoryStream (, $bytes)
  $loaded = [System.Drawing.Image]::FromStream($msSrc)
  $src = New-Object System.Drawing.Bitmap $loaded
  $loaded.Dispose(); $msSrc.Dispose()
  if ($src.PixelFormat -ne [System.Drawing.Imaging.PixelFormat]::Format32bppArgb) {
    $conv = New-Object System.Drawing.Bitmap $src.Width, $src.Height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $gc = [System.Drawing.Graphics]::FromImage($conv)
    $gc.DrawImage($src, 0, 0, $src.Width, $src.Height)
    $gc.Dispose(); $src.Dispose(); $src = $conv
  }
  $rectI = New-Object System.Drawing.Rectangle 0, 0, $src.Width, $src.Height
  $lockMode = [System.Drawing.Imaging.ImageLockMode]::ReadWrite
  $fmt = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
  $data = $src.LockBits($rectI, $lockMode, $fmt)
  $px = New-Object byte[] ($data.Stride * $src.Height)
  [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
  $outPx = [RlIconPrep]::ClearBlack($px, $src.Width, $src.Height, $data.Stride, $ClearTolerance, 90)
  [System.Runtime.InteropServices.Marshal]::Copy($outPx, 0, $data.Scan0, $outPx.Length)
  $src.UnlockBits($data)
  Write-Host "Using icon source: $Source ($($src.Width)x$($src.Height), black background cleared)"
} else {
  $isPlaceholder = $true
  $src = New-PlaceholderOrb
  Write-Host "No icon-source.(png|jpg|jpeg|bmp) found in $overlayDir - using placeholder blue orb."
}

$sx = 0; $sy = 0; $sw = 0
if ($src.Width -ge $src.Height) {
  $sw = $src.Height; $sx = [int](($src.Width - $sw) / 2); $sy = 0
} else {
  $sw = $src.Width; $sx = 0; $sy = [int](($src.Height - $sw) / 2)
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = New-Object System.Collections.ArrayList

foreach ($s in $sizes) {
  $b = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($b)
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
  $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
  $dstRect = New-Object System.Drawing.RectangleF 0, 0, ([float]$s), ([float]$s)
  $srcRect = New-Object System.Drawing.RectangleF ([float]$sx), ([float]$sy), ([float]$sw), ([float]$sw)
  $g.DrawImage($src, $dstRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
  $g.Dispose()
  $ms = New-Object System.IO.MemoryStream
  $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  [void]$frames.Add(@($s, $ms.ToArray()))
  if ($s -eq 256) { [System.IO.File]::WriteAllBytes($OutPreview, $ms.ToArray()) }
  $b.Dispose(); $ms.Dispose()
}
$src.Dispose()

$fs = [System.IO.File]::Create($OutIco)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0)                # reserved
$bw.Write([uint16]1)                # type: icon
$bw.Write([uint16]$frames.Count)    # image count
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
  $size = [int]$f[0]
  $data = [byte[]]$f[1]
  $dim = if ($size -ge 256) { 0 } else { $size }
  $bw.Write([byte]$dim)             # width
  $bw.Write([byte]$dim)             # height
  $bw.Write([byte]0)                # palette count
  $bw.Write([byte]0)                # reserved
  $bw.Write([uint16]1)              # color planes
  $bw.Write([uint16]32)             # bits per pixel
  $bw.Write([uint32]$data.Length)   # bytes in resource
  $bw.Write([uint32]$offset)        # offset
  $offset += $data.Length
}
foreach ($f in $frames) {
  $bw.Write([byte[]]$f[1])
}
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Host "Wrote $OutIco ($((Get-Item $OutIco).Length) bytes, placeholder=$isPlaceholder)"
