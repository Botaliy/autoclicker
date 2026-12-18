<# : batch part
@echo off
title WARDOGS autoclicker
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex (Get-Content -LiteralPath '%~f0' -Raw -Encoding UTF8)"
exit /b
#>

# ================= WARDOGS autoclicker =================
#  F7 - вкл/выкл автоклик (кликает туда, где сейчас курсор)
#  F9 - скрыть/показать окошко статуса
#  F8 - выход
#  Окошко статуса висит поверх всех окон, его можно таскать мышкой.
# =======================================================

$src = @"
using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public static class WinIn {
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);
    [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
}

// Окно, которое не забирает фокус у игры и висит поверх всего
public class Overlay : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (нет в таскбаре)
            cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
            return cp;
        }
    }
}
"@

Add-Type -AssemblyName System.Windows.Forms, System.Drawing

# ---------- Кэш скомпилированной DLL ----------
# Компиляция C# занимает несколько секунд, поэтому делаем её один раз
# и сохраняем DLL во временную папку. Имя зависит от хэша кода:
# если код поменяется, DLL пересоберётся сама.
$md5  = [System.Security.Cryptography.MD5]::Create()
$hash = [BitConverter]::ToString($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($src))).Replace('-', '').Substring(0, 12)
$dll  = Join-Path $env:TEMP "wardogs_clicker_$hash.dll"

if (-not ('WinIn' -as [type])) {
    $loaded = $false
    if (Test-Path $dll) {
        try { Add-Type -Path $dll; $loaded = $true }
        catch { Remove-Item $dll -Force -ErrorAction SilentlyContinue }
    }
    if (-not $loaded) {
        Get-ChildItem $env:TEMP -Filter 'wardogs_clicker_*.dll' -ErrorAction SilentlyContinue |
            Remove-Item -Force -ErrorAction SilentlyContinue
        try {
            Add-Type -TypeDefinition $src -ReferencedAssemblies System.Windows.Forms, System.Drawing `
                     -OutputAssembly $dll -OutputType Library
            if (-not ('WinIn' -as [type])) { Add-Type -Path $dll }
        } catch {
            # если в TEMP писать нельзя — компилируем в памяти, как раньше
            Add-Type -TypeDefinition $src -ReferencedAssemblies System.Windows.Forms, System.Drawing
        }
    }
}

# Прячем чёрное консольное окно — остаётся только окошко статуса
[void][WinIn]::ShowWindow([WinIn]::GetConsoleWindow(), 0)

$VK_F7 = 0x76
$VK_F8 = 0x77
$VK_F9 = 0x78
$LEFTDOWN = 0x0002
$LEFTUP   = 0x0004

function Pressed($vk) { ([WinIn]::GetAsyncKeyState($vk) -band 0x8000) -ne 0 }

# ---------- Окно ----------
$bg     = [System.Drawing.Color]::FromArgb(28, 30, 34)
$green  = [System.Drawing.Color]::FromArgb(80, 220, 110)
$red    = [System.Drawing.Color]::FromArgb(235, 85, 85)
$grey   = [System.Drawing.Color]::FromArgb(170, 175, 185)

$form = New-Object Overlay
$form.FormBorderStyle = 'None'
$form.BackColor = $bg
$form.Opacity = 0.92
$form.TopMost = $true
$form.ShowInTaskbar = $false
$form.Size = New-Object System.Drawing.Size(270, 134)
$form.StartPosition = 'Manual'
$wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$form.Location = New-Object System.Drawing.Point(($wa.Right - 290), ($wa.Top + 20))

$status = New-Object System.Windows.Forms.Label
$status.Font = New-Object System.Drawing.Font('Segoe UI', 15, [System.Drawing.FontStyle]::Bold)
$status.Location = New-Object System.Drawing.Point(12, 8)
$status.AutoSize = $true
$form.Controls.Add($status)

$info = New-Object System.Windows.Forms.Label
$info.Font = New-Object System.Drawing.Font('Segoe UI', 9)
$info.ForeColor = $grey
$info.Location = New-Object System.Drawing.Point(14, 42)
$info.AutoSize = $true
$form.Controls.Add($info)

$hint = New-Object System.Windows.Forms.Label
$hint.Font = New-Object System.Drawing.Font('Segoe UI', 9)
$hint.ForeColor = [System.Drawing.Color]::White
$hint.Location = New-Object System.Drawing.Point(14, 66)
$hint.AutoSize = $true
$hint.Text = "F7 — вкл/выкл (клик под курсором)`nF9 — скрыть/показать окошко`nF8 — выход"
$form.Controls.Add($hint)

$close = New-Object System.Windows.Forms.Label
$close.Text = '✕'
$close.Font = New-Object System.Drawing.Font('Segoe UI', 11)
$close.ForeColor = $grey
$close.Location = New-Object System.Drawing.Point(244, 4)
$close.AutoSize = $true
$close.Cursor = [System.Windows.Forms.Cursors]::Hand
$close.Add_Click({ $form.Close() })
$form.Controls.Add($close)

# Перетаскивание окна мышкой за любое место
$drag = {
    if ($_.Button -eq 'Left') {
        [void][WinIn]::ReleaseCapture()
        [void][WinIn]::SendMessage($form.Handle, 0xA1, 0x2, 0)
    }
}
$form.Add_MouseDown($drag)
$status.Add_MouseDown($drag)
$info.Add_MouseDown($drag)
$hint.Add_MouseDown($drag)

# ---------- Логика ----------
$script:on = $false
$script:prevF7 = $false
$script:prevF9 = $false
$script:clicks = 0
$script:nextClickAt = 0
$script:lastTopmost = 0
$sw = [System.Diagnostics.Stopwatch]::StartNew()

function Update-Ui {
    if ($script:on) {
        $status.Text = '● КЛИКАЮ'
        $status.ForeColor = $green
        $p = [System.Windows.Forms.Cursor]::Position
        $info.Text = "Кликов: $($script:clicks)    курсор: $($p.X), $($p.Y)"
    } else {
        $status.Text = '● ВЫКЛ'
        $status.ForeColor = $red
        $info.Text = "Наведи курсор на зелёную кнопку и жми F7"
    }
}

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 15
$timer.Add_Tick({
    if (Pressed $VK_F8) { $form.Close(); return }

    $f7 = Pressed $VK_F7
    if ($f7 -and -not $script:prevF7) {
        $script:on = -not $script:on
        if ($script:on) { $script:clicks = 0; [console]::Beep(1000, 60) }
        else            { [console]::Beep(500, 60) }
        Update-Ui
    }
    $script:prevF7 = $f7

    $f9 = Pressed $VK_F9
    if ($f9 -and -not $script:prevF9) {
        if ($form.Visible) { $form.Hide() }
        else { Update-Ui; $form.Show(); $form.TopMost = $true }
    }
    $script:prevF9 = $f9

    $now = $sw.ElapsedMilliseconds
    if ($script:on -and $now -ge $script:nextClickAt) {
        [WinIn]::mouse_event($LEFTDOWN, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 10
        [WinIn]::mouse_event($LEFTUP, 0, 0, 0, [UIntPtr]::Zero)
        $script:clicks++
        $script:nextClickAt = $now + (Get-Random -Minimum 50 -Maximum 100)
        if ($form.Visible -and $script:clicks % 5 -eq 0) { Update-Ui }
    }

    # Раз в пару секунд заново поднимаем окно наверх (игры любят перекрывать)
    if ($form.Visible -and $now - $script:lastTopmost -gt 2000) {
        $form.TopMost = $false; $form.TopMost = $true
        $script:lastTopmost = $now
    }
})

Update-Ui
$form.Add_Shown({ $timer.Start() })
$form.Add_FormClosed({ $timer.Stop() })
[System.Windows.Forms.Application]::Run($form)
