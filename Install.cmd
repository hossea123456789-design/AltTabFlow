@echo off
setlocal
cd /d "%~dp0"
if not exist CaptureFlow.exe (
  if not exist CaptureFlow.csproj goto fail
  call build.cmd || goto fail
)
set "dest=%LOCALAPPDATA%\CaptureFlow"
if not exist "%dest%" mkdir "%dest%" || goto fail
copy /y "CaptureFlow.exe" "%dest%\CaptureFlow.exe" >nul || goto fail
copy /y "Remove.cmd" "%dest%\Remove.cmd" >nul || goto fail
copy /y "README.md" "%dest%\README.md" >nul || goto fail
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $s=New-Object -ComObject WScript.Shell; foreach($folder in @('Programs','Desktop')){$l=$s.CreateShortcut((Join-Path $s.SpecialFolders.Item($folder) 'CaptureFlow.lnk')); $l.TargetPath=Join-Path $env:dest 'CaptureFlow.exe';$l.WorkingDirectory=$env:dest;$l.Save()}" || goto fail
set "login=--setup-login"
if /i "%~1"=="/standard" set "login="
start "" "%dest%\CaptureFlow.exe" --welcome %login%
exit /b 0
:fail
echo Exit CaptureFlow first and extract all files. Source builds require .NET 10 SDK.
pause
exit /b 1
