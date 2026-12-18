# Runs only after the first maintenance release, on a blank GitHub-hosted machine.
$ErrorActionPreference='Stop'
if($env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Expected GitHub-hosted machine'}
$dir=Join-Path $env:LOCALAPPDATA CaptureFlow
if(Test-Path $dir){throw 'Expected clean workspace'}
$base='https://github.com/hossea123456789-design/AltTabFlow/releases/download'
$zip=Join-Path $env:RUNNER_TEMP 'captureflow-old.zip'
Invoke-WebRequest "$base/captureflow-v0.1.0/CaptureFlow-Setup.zip" -OutFile $zip
if((Get-FileHash $zip).Hash -ne '5777b567961f92026fe6a027dee0e9cb3b182597d3a2b1857e243ee05bbc09f7'){throw 'Unexpected baseline'}
Expand-Archive $zip $dir
$exe=Join-Path $dir 'CaptureFlow.exe'
$old=(Get-FileHash $exe).Hash
if($old -ne 'd3d1a48467bc4b1470c5a5357876848c5ad10aa136f6a7d78d933b870cbd401f'){throw 'Wrong legacy executable'}
$published=(Get-FileHash ./CaptureFlow.exe).Hash
$zipNew=Join-Path $env:RUNNER_TEMP 'captureflow-current.zip'
Invoke-WebRequest "$base/captureflow-v0.1.1/CaptureFlow-Setup.zip" -OutFile $zipNew
Invoke-WebRequest "$base/captureflow-v0.1.1/CaptureFlow-Setup.zip.sha256" -OutFile "$zipNew.sha256"
$zipDigest=(Get-Content "$zipNew.sha256" -Raw).Trim()
if((Get-FileHash $zipNew).Hash -ne $zipDigest){throw 'Published archive checksum mismatch'}
Expand-Archive $zipNew "$dir/zip-check"
if((Get-FileHash "$dir/zip-check/CaptureFlow.exe").Hash -ne $published){throw 'Published EXE mismatch'}
Write-Host 'QA|download-hash-and-archive=PASS'
$settings=Join-Path $dir 'settings.json'
@{AutoSave=$false;Update=$true;Jpg=$true;Direct=$false;Notify=$false;Interval=650;Folder=$dir} | ConvertTo-Json | Set-Content $settings -Encoding utf8NoBOM
$originalSettings=(Get-FileHash $settings).Hash
$initial=Start-Process $exe -WorkingDirectory $dir -PassThru
$deadline=[DateTime]::UtcNow.AddSeconds(105)
do {
  Start-Sleep -Seconds 2
  $next=Get-Process -Name CaptureFlow -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.Id -ne $initial.Id }
} until ($next -or [DateTime]::UtcNow -gt $deadline)
if(!$next){throw 'Legacy update did not launch a replacement'}
Start-Sleep -Seconds 8
$next.Refresh()
if($next.HasExited -or !$next.Responding -or !$initial.HasExited){throw 'Replacement process not healthy'}
if((Get-FileHash $exe).Hash -ne $published){throw 'Unexpected upgraded executable'}
if((Get-FileHash "$exe.bak").Hash -ne $old){throw 'Backup mismatch'}
if((Get-FileHash $settings).Hash -ne $originalSettings){throw 'Settings modified'}
if((Get-FileHash "$dir/Remove.cmd").Hash -ne (Get-FileHash ./Remove.cmd).Hash){throw 'Uninstall script not upgraded'}
Write-Host 'QA|0.1.0-to-0.1.1=PASS backup=PASS settings=PASS legacy-uninstaller-refresh=PASS'
$next.Kill()
$next.WaitForExit()
