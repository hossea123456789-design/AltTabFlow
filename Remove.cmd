@echo off
setlocal
set "dest=%LOCALAPPDATA%\CaptureFlow"
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop';if(Get-Process CaptureFlow -ErrorAction SilentlyContinue){Write-Host 'Exit CaptureFlow first.';exit 1};$s=New-Object -ComObject WScript.Shell; foreach($folder in @('Programs','Desktop')){$p=Join-Path $s.SpecialFolders.Item($folder) 'CaptureFlow.lnk';if((Test-Path -LiteralPath $p) -and $s.CreateShortcut($p).TargetPath -eq (Join-Path $env:dest 'CaptureFlow.exe')){Remove-Item -LiteralPath $p}};Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name CaptureFlow -ErrorAction SilentlyContinue"
if errorlevel 1 (pause & exit /b 1)
for %%F in (CaptureFlow.exe CaptureFlow.exe.bak CaptureFlow.next.exe README.md) do if exist "%dest%\%%F" del "%dest%\%%F"
echo CaptureFlow removed. Settings and recordings kept.
if exist "%dest%\Remove.cmd" del "%dest%\Remove.cmd"
