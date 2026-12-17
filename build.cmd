@echo off
cd /d "%~dp0"
dotnet publish CaptureFlow.csproj -c Release -o out || exit /b 1
copy /y out\CaptureFlow.exe . >nul
