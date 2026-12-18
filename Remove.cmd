@echo off
setlocal
set "dest=%LOCALAPPDATA%\CaptureFlow"
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $exe=Join-Path $env:dest 'CaptureFlow.exe'; if(Get-Process CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $exe){Write-Host 'Exit CaptureFlow first.';exit 1}; $s=New-Object -ComObject WScript.Shell; foreach($folder in @('Programs','Desktop')){$p=Join-Path $s.SpecialFolders.Item($folder) 'CaptureFlow.lnk';if((Test-Path -LiteralPath $p) -and $s.CreateShortcut($p).TargetPath -eq $exe){Remove-Item -LiteralPath $p}}; $key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; $v=Get-ItemPropertyValue -Path $key -Name CaptureFlow -ErrorAction SilentlyContinue; if($v -and $v.Trim([char]34) -eq $exe){Remove-ItemProperty -Path $key -Name CaptureFlow}; exit 0"
if errorlevel 1 (pause & exit /b 1)
for %%F in (CaptureFlow.exe CaptureFlow.exe.bak CaptureFlow.next.exe README.md) do if exist "%dest%\%%F" del "%dest%\%%F"
if exist "%dest%\CaptureFlow.exe" (echo Removal failed. & pause & exit /b 1)
echo CaptureFlow removed. Settings and recordings kept.
if exist "%dest%\Remove.cmd" del "%dest%\Remove.cmd"
