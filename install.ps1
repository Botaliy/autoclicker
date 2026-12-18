# WARDOGS autoclicker installer.
# Usage (Win+R):
#   powershell -c "irm https://raw.githubusercontent.com/Botaliy/autoclicker/main/install.ps1 | iex"
# ASCII only on purpose: irm | iex in Windows PowerShell 5.1 can garble non-ASCII text.

& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'

    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

        $url     = 'https://github.com/Botaliy/autoclicker/releases/latest/download/WardogsClicker.exe'
        $dir     = Join-Path $env:LOCALAPPDATA 'WardogsClicker'
        $exe     = Join-Path $dir 'WardogsClicker.exe'
        $tmp     = Join-Path $dir 'WardogsClicker.download.tmp'
        $lnkName = 'WARDOGS autoclicker.lnk'

        Write-Host 'Installing WARDOGS autoclicker...'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null

        $running = Get-Process -Name 'WardogsClicker' -ErrorAction SilentlyContinue
        if ($running) {
            Write-Host 'Closing the running autoclicker...'
            $running | Stop-Process -Force
            Start-Sleep -Milliseconds 800
        }

        Write-Host 'Downloading the latest release...'
        if (Test-Path $tmp) { Remove-Item $tmp -Force }
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing

        $size = (Get-Item $tmp).Length
        if ($size -lt 10KB) { throw "Downloaded file is too small ($size bytes)." }

        Move-Item -Path $tmp -Destination $exe -Force

        foreach ($old in @('WardogsClicker.old.exe', 'WardogsClicker.new.exe')) {
            $p = Join-Path $dir $old
            if (Test-Path $p) { Remove-Item $p -Force -ErrorAction SilentlyContinue }
        }

        $shell = New-Object -ComObject WScript.Shell
        foreach ($folder in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))) {
            if (-not $folder) { continue }
            $lnk = $shell.CreateShortcut((Join-Path $folder $lnkName))
            $lnk.TargetPath = $exe
            $lnk.WorkingDirectory = $dir
            $lnk.IconLocation = "$exe,0"
            $lnk.Description = 'WARDOGS autoclicker'
            $lnk.Save()
        }

        Start-Process -FilePath $exe -WorkingDirectory $dir

        Write-Host ''
        Write-Host 'Done! WARDOGS autoclicker is installed and running.' -ForegroundColor Green
        Write-Host "Shortcut 'WARDOGS autoclicker' is on your desktop and in the Start menu."
        Write-Host 'Look for the status window in the top right corner of the screen.'
    }
    catch {
        Write-Host ''
        Write-Host 'Installation failed:' -ForegroundColor Red
        Write-Host $_.Exception.Message -ForegroundColor Red
        Write-Host 'Check your internet connection or antivirus, then try again.'
        Write-Host 'You can also download WardogsClicker.exe manually: https://github.com/Botaliy/autoclicker/releases/latest'
        Read-Host 'Press Enter to close'
    }
}
