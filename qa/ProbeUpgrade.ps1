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
$published='b6ad9b3c777a3cf0d08c0322ce1535ba674f1176aedf7a62b05622852345fca5'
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
$refScript=(Get-FileHash "$dir/zip-check/Remove.cmd").Hash
$initial=Start-Process $exe -WorkingDirectory $dir -PassThru
$deadline=[DateTime]::UtcNow.AddSeconds(105)
do {
  Start-Sleep -Milliseconds 500
  $summary=(Get-ChildItem -Path "$dir/CaptureFlow*" -File | ForEach-Object { $_.Name + '=' + $_.Length }) -join ','
  if ($summary -ne $prev) { Write-Host "QA|files $summary";$prev=$summary }
  $next=Get-Process -Name CaptureFlow -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.Id -ne $initial.Id }
} until ($next -or [DateTime]::UtcNow -gt $deadline)
if(!$next){throw 'Legacy update did not launch a replacement'}
Start-Sleep -Seconds 8
$next.Refresh()
if($next.HasExited -or !$next.Responding -or !$initial.HasExited){throw 'Replacement process not healthy'}
$actual=(Get-FileHash $exe).Hash
Write-Host "QA|actual=$actual expected=$published"
$recovered=[bool]((Get-CimInstance Win32_Process -Filter "ProcessId=$($next.Id)").CommandLine -match '--recovered')
Write-Host "QA|recovered=$recovered"
Get-ChildItem -Path "$dir/CaptureFlow*" -File | ForEach-Object {Write-Host "QA|final $($_.Name) $($_.Length) $((Get-FileHash $_.FullName).Hash)"}
if($actual -ne $published){
    $next.Kill();$next.WaitForExit()
    if($actual -eq $old){
        $stage=Join-Path $dir 'CaptureFlow.next.exe'
        if(!(Test-Path $stage)){Copy-Item "$dir/zip-check/CaptureFlow.exe" $stage}
        $env:CF_STAGE=$stage;$env:CF_TARGET=$exe;$env:CF_HASH=$published
        powershell.exe -NoProfile -NonInteractive -Command '$ErrorActionPreference="Stop"; try { if((Get-FileHash -LiteralPath $env:CF_STAGE).Hash -ne $env:CF_HASH){throw "Hash mismatch"}; [IO.File]::Replace($env:CF_STAGE, $env:CF_TARGET, ($env:CF_TARGET+".bak")); Write-Host "QA|isolated replacement OK" } catch { Write-Host "QA|replacement error" $_.Exception.Message; exit 1 }'
        if((Get-FileHash $exe).Hash -eq $published){
            $app=Start-Process $exe -WorkingDirectory $dir -PassThru
            Start-Sleep 8
            Write-Host "QA|manual restart: Exited=$($app.HasExited) Responding=$($app.Responding)"
            if(!$app.HasExited){$app.Kill();$app.WaitForExit()}
        }
    }
    throw 'Auto-upgrade mismatch'
}
if((Get-FileHash "$exe.bak").Hash -ne $old){throw 'Backup mismatch'}
if((Get-FileHash $settings).Hash -ne $originalSettings){throw 'Settings modified'}
if((Get-FileHash "$dir/Remove.cmd").Hash -ne $refScript){throw 'Uninstall script not upgraded'}
Write-Host 'QA|0.1.0-to-0.1.1=PASS backup=PASS settings=PASS legacy-uninstaller-refresh=PASS'
$next.Kill()
$next.WaitForExit()
