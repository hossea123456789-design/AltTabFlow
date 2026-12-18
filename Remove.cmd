@echo off
setlocal
set "dest=%LOCALAPPDATA%\CaptureFlow"
if exist "%dest%\CaptureFlow.exe" (
  start "" /wait "%dest%\CaptureFlow.exe" --remove-startup
  if errorlevel 1 (echo Elevated startup removal cancelled. & pause & exit /b 1)
)
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $exe=Join-Path $env:dest 'CaptureFlow.exe'; if(Get-Process CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $exe){Write-Host 'Exit CaptureFlow first.';exit 1}; $s=New-Object -ComObject WScript.Shell; foreach($folder in @('Programs','Desktop')){$p=Join-Path $s.SpecialFolders.Item($folder) 'CaptureFlow.lnk';if((Test-Path -LiteralPath $p) -and $s.CreateShortcut($p).TargetPath -eq $exe){Remove-Item -LiteralPath $p}}; $key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run',$true); if($key){try{$v=$key.GetValue('CaptureFlow',$null); if($v -and $v.Trim([char]34) -eq $exe){$key.DeleteValue('CaptureFlow',$false)}}finally{$key.Dispose()}}; exit 0"
if errorlevel 1 (pause & exit /b 1)
for %%F in (CaptureFlow.exe CaptureFlow.exe.bak CaptureFlow.next.exe CaptureFlow.Updater.exe README.md) do if exist "%dest%\%%F" del "%dest%\%%F"
if exist "%dest%\CaptureFlow.exe" (echo Removal failed. & pause & exit /b 1)
echo CaptureFlow removed. Settings and recordings kept.
if exist "%dest%\Remove.cmd" del "%dest%\Remove.cmd"
