$ErrorActionPreference='Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Only disposable runners are permitted' }
$source = (Resolve-Path .).Path
$box = Join-Path $env:RUNNER_TEMP ('QA 테스트 '+[guid]::NewGuid())
$dest = Join-Path $env:LOCALAPPDATA CaptureFlow
if(Test-Path $dest){throw 'Unexpected existing installation'}
New-Item -ItemType Directory $box | Out-Null
Compress-Archive -Path CaptureFlow.exe,Install.cmd,Remove.cmd,README.md -DestinationPath "$box/setup.zip"
Set-Location $box
Expand-Archive setup.zip package
Set-Location package
$sha=(Get-FileHash CaptureFlow.exe).Hash
if($sha -ne (Get-FileHash "$source/CaptureFlow.exe").Hash){throw 'Unexpected EXE'}
Write-Host 'QA|hashes-verified'
# Only synthetic files in an empty working directory on the isolated runner.
'fixture' | Set-Content test.jpg
'fixture' | Set-Content test.png
$p=Start-Process ./CaptureFlow.exe -ArgumentList '--test' -Wait -PassThru
Write-Host "QA|self-test=$($p.ExitCode); fixtures remain: png=$(Test-Path test.png), jpg=$(Test-Path test.jpg)"
if($p.ExitCode -or !(Test-Path test.png) -or !(Test-Path test.jpg)) {throw 'Self-test fixture isolation failed'}
New-Item -ItemType Directory $dest | Out-Null
'{"Update":false,"AutoSave":false}' | Set-Content (Join-Path $dest 'settings.json')
cmd.exe /d /c 'Install.cmd <nul'
if ($LASTEXITCODE) {throw 'Install.cmd failed'}
$installed=Join-Path $dest 'CaptureFlow.exe'
if ((Get-FileHash $installed).Hash -ne $sha) {throw 'Unexpected installed EXE'}
$w = New-Object -ComObject WScript.Shell
foreach ($f in @('Programs','Desktop')) {
  $lnk=Join-Path $w.SpecialFolders.Item($f) 'CaptureFlow.lnk'
  if (!(Test-Path $lnk) -or $w.CreateShortcut($lnk).TargetPath -ne $installed) {throw "Shortcut failed $f"}
}
for($i=0;$i -lt 40;$i++){
  $app=Get-Process -Name CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $installed
  if ($app.MainWindowHandle) {break}
  Start-Sleep -Milliseconds 500
}
if (!$app) {throw 'No process'}
Write-Host "QA|installed-both-shortcuts, started=$($app.Responding), settings=$([bool]$app.MainWindowHandle)"
if ($app.MainWindowHandle) {
  $null=$app.CloseMainWindow()
  Start-Sleep -Milliseconds 600
  $app.Refresh()
  Write-Host "QA|tray-alive=$(!$app.HasExited)"
}
if(!$app.HasExited){$app.Kill();$app.WaitForExit()}
cmd.exe /d /c 'Remove.cmd <nul'
Write-Host "QA|remove exit=$LASTEXITCODE exe=$(Test-Path $installed) settings=$(Test-Path "$dest/settings.json")" 
if($LASTEXITCODE -or (Test-Path $installed) -or !(Test-Path "$dest/settings.json")){throw 'Uninstall failed'}
Write-Host 'QA|uninstall-keeps-settings'
