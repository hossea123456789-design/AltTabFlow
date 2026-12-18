param([switch]$Published)
$ErrorActionPreference='Stop'
if($env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Expected disposable machine'}
$dest=Join-Path $env:LOCALAPPDATA CaptureFlow
if(Test-Path $dest){throw 'Unexpected existing installation'}
New-Item -ItemType Directory $dest | Out-Null
$primary=Join-Path $dest 'CaptureFlow.exe'
$stage=Join-Path $dest 'CaptureFlow.next.exe'
$helper=Join-Path $dest 'CaptureFlow.Updater.exe'
$settings=Join-Path $dest 'settings.json'
$wanted=(Get-FileHash ./CaptureFlow.exe).Hash
$v=([version](Get-Item ./CaptureFlow.exe).VersionInfo.FileVersion).ToString(3)
# Second build with a lower version only for exercising the new updater, never distributed.
dotnet publish CaptureFlow.csproj -c Release -p:Version=0.1.1.1 -o "$env:RUNNER_TEMP/fixture"
if($LASTEXITCODE){throw 'Could not build update fixture'}
$oldExe=Join-Path $env:RUNNER_TEMP 'fixture/CaptureFlow.exe'
$oldHash=(Get-FileHash $oldExe).Hash
@{AutoSave=$false;Update=[bool]$Published;Jpg=$true;Direct=$false;Notify=$false;Interval=650;Folder=$dest} | ConvertTo-Json | Set-Content $settings -Encoding utf8NoBOM
$before=(Get-FileHash $settings).Hash
Copy-Item $oldExe $primary
function Find-UpdatedProcess {
  Get-Process -Name CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $primary
}
function Stop-Fixture {
  foreach ($app in (Find-UpdatedProcess)) {$app.Kill();$app.WaitForExit()}
}
function Invoke-LocalUpdate([string]$hash) {
  Copy-Item $oldExe $helper -Force
  Copy-Item ./CaptureFlow.exe $stage -Force
  $ended=Start-Process cmd.exe -ArgumentList '/d /c exit 0' -PassThru -Wait
  $proc=Start-Process $helper -ArgumentList "--apply-update $($ended.Id) $hash $v" -WorkingDirectory $dest -PassThru
  if(!$proc.WaitForExit(60000)){throw 'Helper timeout'}
  return $proc.ExitCode
}
try {
  if($Published){
    $initial=Start-Process $primary -WorkingDirectory $dest -PassThru
    if(!$initial.WaitForExit(100000)){throw 'No automatic update on startup'}
    $end=[DateTime]::UtcNow.AddSeconds(55)
    do{
      Start-Sleep -Seconds 2
      $ready=(Test-Path "$dest/update.log") -and (Select-String -Path "$dest/update.log" -Pattern "-> $v ready" -Quiet)
    }while(!$ready -and [DateTime]::UtcNow -lt $end)
    if(!$ready){throw 'App did not signal readiness'}
  }else{
    $rc=Invoke-LocalUpdate ('0'*64)
    if($rc -ne 1 -or (Get-FileHash $primary).Hash -ne $oldHash){throw "Bad hash not rejected ($rc)"}
    Start-Sleep 3
    if(!(Find-UpdatedProcess)){throw 'Previous version did not restart'}
    Stop-Fixture
    Write-Host 'QA|bad-hash-rejected-and-restarted=PASS'
    $rc=Invoke-LocalUpdate $wanted
    if($rc -ne 0){throw "Helper failed ($rc)"}
  }
  Start-Sleep 3
  $active=Find-UpdatedProcess
  if(!$active -or !$active.Responding){throw 'No working replacement'}
  if ((Get-FileHash $primary).Hash -ne $wanted){throw 'Wrong installed executable'}
  if((Get-FileHash "$primary.bak").Hash -ne $oldHash){throw 'Backup missing'}
  if((Get-FileHash $settings).Hash -ne $before){throw 'Settings modified'}
  Write-Host "QA|using-public-release=$Published replacement=PASS ready=PASS backup=PASS settings=PASS"
}finally{
  if(Test-Path "$dest/update.log"){Get-Content "$dest/update.log" | ForEach-Object {Write-Host "QA|log $_"}}
  Stop-Fixture
}
