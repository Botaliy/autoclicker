# Smoke test for CI (windows-latest): starts the exe, presses hotkeys, takes screenshots.
# ASCII only. Usage: pwsh tools/smoke.ps1 -Exe out/WardogsClicker.exe -Out smoke-out
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Out
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class SmokeNative {
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    public delegate bool EnumProc(IntPtr h, IntPtr l);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    // Visible top-level windows of a process whose title starts with the prefix.
    public static IntPtr[] Windows(int pid, string prefix) {
        List<IntPtr> found = new List<IntPtr>();
        EnumWindows(delegate (IntPtr h, IntPtr l) {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid && IsWindowVisible(h)) {
                StringBuilder sb = new StringBuilder(256);
                GetWindowText(h, sb, 256);
                if (sb.ToString().StartsWith(prefix)) found.Add(h);
            }
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }

    public static string Title(IntPtr h) {
        StringBuilder sb = new StringBuilder(256);
        GetWindowText(h, sb, 256);
        return sb.ToString();
    }
}
"@
[void][SmokeNative]::SetProcessDPIAware()

$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$logFile = Join-Path $Out 'smoke.log'
$script:failed = 0

function Log($text) {
    Write-Host $text
    Add-Content -Path $logFile -Value $text -Encoding UTF8
}

function Check($name, $ok) {
    if ($ok) { Log "OK    $name" } else { Log "FAIL  $name"; $script:failed++ }
}

function Shot($name, $rect) {
    try {
        $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        if ($rect) {
            $m = 12
            $x = [Math]::Max($b.Left, $rect.Left - $m); $y = [Math]::Max($b.Top, $rect.Top - $m)
            $r = [Math]::Min($b.Right, $rect.Right + $m); $bt = [Math]::Min($b.Bottom, $rect.Bottom + $m)
            $b = New-Object System.Drawing.Rectangle($x, $y, ($r - $x), ($bt - $y))
        }
        $bmp = New-Object System.Drawing.Bitmap($b.Width, $b.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
        $g.Dispose()
        $bmp.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Log "shot  $name.png ($($b.Width)x$($b.Height))"
    } catch {
        Log "FAIL  screenshot $name : $($_.Exception.Message)"
        $script:failed++
    }
}

function Key($vk) {
    [SmokeNative]::keybd_event([byte]$vk, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 120
    [SmokeNative]::keybd_event([byte]$vk, 0, 2, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 120
}

function Click($x, $y) {
    [void][SmokeNative]::SetCursorPos($x, $y)
    Start-Sleep -Milliseconds 300
    [SmokeNative]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 60
    [SmokeNative]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}

function WaitWindows($proc, $count, $seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $w = [SmokeNative]::Windows($proc.Id, 'WARDOGS autoclicker')
        if ($w.Count -ge $count) { return ,$w }
        Start-Sleep -Milliseconds 200
    }
    return ,@()
}

function Rect($h) {
    $r = New-Object SmokeNative+RECT
    [void][SmokeNative]::GetWindowRect($h, [ref]$r)
    return $r
}

$VK_F7 = 0x76; $VK_F8 = 0x77; $VK_F9 = 0x78
$cfgDir = Join-Path $env:APPDATA 'WardogsClicker'
$cfg = Join-Path $cfgDir 'settings.ini'
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$scale = 1.0
try { $gfx = [System.Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $scale = $gfx.DpiX / 96.0; $gfx.Dispose() } catch { }
Log "screen $($screen.Width)x$($screen.Height), scale $scale, exe $((Get-Item $Exe).Length) bytes"

if (Test-Path $cfgDir) { Remove-Item $cfgDir -Recurse -Force }
# park the cursor on an empty part of the desktop: the clicker will click there
[void][SmokeNative]::SetCursorPos([int]($screen.Width / 3), [int]($screen.Height / 2))

# ---------- 1. first start, click mode ----------
$p = Start-Process -FilePath $Exe -PassThru
$w = WaitWindows $p 1 20
Check 'overlay window appears' ($w.Count -ge 1)
if ($w.Count -ge 1) {
    $overlay = $w[0]
    Start-Sleep -Milliseconds 800
    $r = Rect $overlay
    Log "overlay rect: $($r.Left),$($r.Top) $($r.Right - $r.Left)x$($r.Bottom - $r.Top)"
    Shot '0-desktop' $null
    Shot '1-off' $r

    Key $VK_F7
    Start-Sleep -Milliseconds 2000
    Shot '2-clicking' $r
    Key $VK_F7
    Start-Sleep -Milliseconds 400
    Shot '3-off-again' $r

    Key $VK_F9
    Start-Sleep -Milliseconds 500
    Check 'F9 hides the overlay' ([SmokeNative]::Windows($p.Id, 'WARDOGS autoclicker').Count -eq 0)
    Key $VK_F9
    Start-Sleep -Milliseconds 500
    Check 'F9 shows the overlay again' ([SmokeNative]::Windows($p.Id, 'WARDOGS autoclicker').Count -ge 1)

    # gear button: 26px buttons, 8px from the top right corner, gear is the left one
    $r = Rect $overlay
    $gx = $r.Right - [int]((8 + 26 + 2 + 13) * $scale)
    $gy = $r.Top + [int]((8 + 13) * $scale)
    Click $gx $gy
    $w2 = WaitWindows $p 2 8
    Check 'settings window opens' ($w2.Count -ge 2)
    foreach ($h in $w2) {
        if ($h -ne $overlay) {
            Start-Sleep -Milliseconds 700
            Shot '4-settings' (Rect $h)
        }
    }
    Shot '5-desktop-with-settings' $null
}
if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit(5000) | Out-Null }

# ---------- 2. hold mode with remapped keys, F8-style exit on a custom key ----------
New-Item -ItemType Directory -Force -Path $cfgDir | Out-Null
# toggle = F6 (0x75), hide = F9, exit = F10 (0x79), action = Space, hold
Set-Content -Path $cfg -Encoding UTF8 -Value @(
    'ToggleKey=117', 'HideKey=120', 'ExitKey=121', 'ActionKey=32', 'Mode=Hold', 'Sound=0', 'CheckUpdates=0'
)
$p = Start-Process -FilePath $Exe -PassThru
$w = WaitWindows $p 1 20
Check 'overlay appears with custom settings' ($w.Count -ge 1)
if ($w.Count -ge 1) {
    Start-Sleep -Milliseconds 800
    $r = Rect $w[0]
    Shot '6-hold-off' $r
    Key 0x75
    Start-Sleep -Milliseconds 2300
    Shot '7-holding' (Rect $w[0])
    Key 0x75
    Start-Sleep -Milliseconds 400
    Key 0x79
    Check 'custom exit key closes the app' ($p.WaitForExit(5000))
}
if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit(5000) | Out-Null }

# ---------- leftovers for diagnostics ----------
foreach ($f in @('settings.ini', 'error.log')) {
    $src = Join-Path $cfgDir $f
    if (Test-Path $src) {
        Log "----- $f -----"
        Get-Content $src -Encoding UTF8 | ForEach-Object { Log $_ }
    }
}
Check 'no error.log' (-not (Test-Path (Join-Path $cfgDir 'error.log')))

Log "failed checks: $script:failed"
if ($script:failed -gt 0) { exit 1 }
