# Exercise the one-time in-place upgrade from the real 0.1.0 archive. The 0.1.0 updater is not used.
$ErrorActionPreference='Stop'
if($env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Expected disposable machine'}
$dir=Join-Path $env:LOCALAPPDATA CaptureFlow
if(Test-Path $dir){throw 'Expected clean workspace'}
$base='https://github.com/hossea123456789-design/AltTabFlow/releases/download'
$zip=Join-Path $env:RUNNER_TEMP 'captureflow-old.zip'
Invoke-WebRequest "$base/captureflow-v0.1.0/CaptureFlow-Setup.zip" -OutFile $zip
if((Get-FileHash $zip).Hash -ne '5777b567961f92026fe6a027dee0e9cb3b182597d3a2b1857e243ee05bbc09f7'){throw 'Unexpected baseline'}
Expand-Archive $zip $dir
$exe=Join-Path $dir 'CaptureFlow.exe'
$settings=Join-Path $dir 'settings.json'
@{AutoSave=$false;Update=$false;Jpg=$true;Direct=$false;Notify=$false;Interval=650;Folder=$dir} | ConvertTo-Json | Set-Content $settings -Encoding utf8NoBOM
$originalSettings=(Get-FileHash $settings).Hash
$fixture=Join-Path $dir 'Capture_keep.png'
'fixture'|Set-Content $fixture
$keep=(Get-FileHash $fixture).Hash
$published=(Get-FileHash ./CaptureFlow.exe).Hash
$v=([version](Get-Item ./CaptureFlow.exe).VersionInfo.FileVersion).ToString(3)
$zipNew=Join-Path $env:RUNNER_TEMP 'captureflow-current.zip'
Invoke-WebRequest "$base/captureflow-v$v/CaptureFlow-Setup.zip" -OutFile $zipNew
Invoke-WebRequest "$base/captureflow-v$v/CaptureFlow-Setup.zip.sha256" -OutFile "$zipNew.sha256"
if((Get-FileHash $zipNew).Hash -ne (Get-Content "$zipNew.sha256" -Raw).Trim()){throw 'Published archive checksum mismatch'}
$package=Join-Path $env:RUNNER_TEMP '설치 테스트'
Expand-Archive $zipNew $package
if((Get-FileHash "$package/CaptureFlow.exe").Hash -ne $published){throw 'Published EXE mismatch'}
Write-Host 'QA|download-hash-and-archive=PASS'
Set-Location $package
cmd.exe /d /c 'Install.cmd /standard <nul'
if ($LASTEXITCODE) {throw 'Install.cmd failed'}
for($i=0;$i -lt 40;$i++){
  $app=Get-Process -Name CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $exe
  if ($app.MainWindowHandle) {break}
  Start-Sleep -Milliseconds 500
}
if(!$app -or !$app.Responding -or !$app.MainWindowHandle){throw 'Replacement app did not open'}
if((Get-FileHash $exe).Hash -ne $published){throw 'Unexpected upgraded executable'}
if((Get-FileHash $settings).Hash -ne $originalSettings){throw 'Settings modified'}
if((Get-FileHash $fixture).Hash -ne $keep){throw 'Saved image changed'}
if((Get-FileHash "$dir/Remove.cmd").Hash -ne (Get-FileHash ./Remove.cmd).Hash){throw 'Uninstall script not upgraded'}
Write-Host "QA|in-place-install-0.1.0-to-$v=PASS settings=PASS saved-image=PASS uninstaller=PASS"
$app.Kill()
$app.WaitForExit()
