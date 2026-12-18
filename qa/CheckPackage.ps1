$ErrorActionPreference='Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Only disposable runners are permitted' }
$repo='https://github.com/hossea123456789-design/AltTabFlow/releases/download/captureflow-v0.1.0'
$box = Join-Path $env:RUNNER_TEMP ('QA 테스트 '+[guid]::NewGuid())
$dest = Join-Path $env:LOCALAPPDATA CaptureFlow
if(Test-Path $dest){throw 'Unexpected existing installation'}
New-Item -ItemType Directory $box | Out-Null
Set-Location $box
Invoke-WebRequest "$repo/CaptureFlow-Setup.zip" -OutFile setup.zip
if((Get-FileHash setup.zip).Hash -ne '5777b567961f92026fe6a027dee0e9cb3b182597d3a2b1857e243ee05bbc09f7'){throw 'Unexpected ZIP'}
Expand-Archive setup.zip package
Set-Location package
$sha=(Get-FileHash CaptureFlow.exe).Hash
if($sha -ne 'd3d1a48467bc4b1470c5a5357876848c5ad10aa136f6a7d78d933b870cbd401f'){throw 'Unexpected EXE'}
Write-Host 'QA|hashes-verified'
# Only synthetic files in an empty working directory on the isolated runner.
'fixture' | Set-Content test.jpg
'fixture' | Set-Content test.png
$p=Start-Process ./CaptureFlow.exe -ArgumentList '--test' -Wait -PassThru
Write-Host "QA|self-test=$($p.ExitCode); fixtures remain: png=$(Test-Path test.png), jpg=$(Test-Path test.jpg)"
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
if($LASTEXITCODE -or (Test-Path $installed) -or !(Test-Path "$dest/settings.json")){throw 'Uninstall failed'}
Write-Host 'QA|uninstall-keeps-settings'
