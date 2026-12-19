param(
    [string]$VideoUrl = "https://www.youtube.com/watch?v=q1X43lcU7Ck",
    [string]$Text = "PAUSA NOS REELS!!!"
)

$ErrorActionPreference = "SilentlyContinue"

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

# 1. Generate white PNG image matching the MS Paint canvas in the screenshot
$imgPath = Join-Path $env:TEMP "pausa_nos_reels.png"
$bmp = New-Object System.Drawing.Bitmap 960, 720
$gfx = [System.Drawing.Graphics]::FromImage($bmp)
$gfx.Clear([System.Drawing.Color]::White)
$gfx.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

$font = New-Object System.Drawing.Font "Candara", 54, ([System.Drawing.FontStyle]::Bold)
$brush = [System.Drawing.Brushes]::Black
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center

$rect = New-Object System.Drawing.RectangleF 30, 30, 900, 660
$gfx.DrawString($Text, $font, $brush, $rect, $sf)
$bmp.Save($imgPath, [System.Drawing.Imaging.ImageFormat]::Png)
$gfx.Dispose()
$bmp.Dispose()

# 2. Helper to snap windows to left/right 50% of primary monitor
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WinSnap {
    [DllImport("user32.dll")]
    public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);
}
"@

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$halfW = [int]($screen.Width / 2)
$fullH = $screen.Height

# 3. Launch MS Paint on right half
$paintProc = Start-Process -FilePath "mspaint.exe" -ArgumentList "`"$imgPath`"" -PassThru

# 4. Launch browser with YouTube video on left half
$browsers = @(
    "$env:LOCALAPPDATA\BraveSoftware\Brave-Browser\Application\brave.exe",
    "$env:ProgramFiles\BraveSoftware\Brave-Browser\Application\brave.exe",
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "$env:ProgramFiles(x86)\Microsoft\Edge\Application\msedge.exe"
)
$browserPath = $browsers | Where-Object { Test-Path $_ } | Select-Object -First 1

$browserProc = $null
if ($browserPath) {
    $browserProc = Start-Process -FilePath $browserPath -ArgumentList "--new-window", "--window-position=$($screen.X),$($screen.Y)", "--window-size=$halfW,$fullH", "`"$VideoUrl`"" -PassThru
} else {
    Start-Process $VideoUrl
}

# Wait briefly for windows to initialize and position them side-by-side
Start-Sleep -Milliseconds 1800

if ($paintProc) {
    for ($i = 0; $i -lt 10; $i++) {
        $paintProc.Refresh()
        if ($paintProc.MainWindowHandle -ne [IntPtr]::Zero) {
            [WinSnap]::ShowWindow($paintProc.MainWindowHandle, 9) | Out-Null
            [WinSnap]::MoveWindow($paintProc.MainWindowHandle, $screen.X + $halfW, $screen.Y, $halfW, $fullH, $true) | Out-Null
            break
        }
        Start-Sleep -Milliseconds 300
    }
}

if ($browserProc) {
    for ($i = 0; $i -lt 10; $i++) {
        $browserProc.Refresh()
        if ($browserProc.MainWindowHandle -ne [IntPtr]::Zero) {
            [WinSnap]::ShowWindow($browserProc.MainWindowHandle, 9) | Out-Null
            [WinSnap]::MoveWindow($browserProc.MainWindowHandle, $screen.X, $screen.Y, $halfW, $fullH, $true) | Out-Null
            break
        }
        Start-Sleep -Milliseconds 300
    }
}

Write-Output "OK"
