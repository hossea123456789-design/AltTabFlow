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
cmd.exe /d /c 'Install.cmd /standard <nul'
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
# Exercise the installed program against the real Task Scheduler in this disposable VM.
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
$principal=[Security.Principal.WindowsPrincipal]::new($identity)
if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'QA needs the hosted admin runner'}
$sid=$identity.User.Value
$taskName='CaptureFlow.Elevated.'+$sid.Replace('-','_')
$protected=Join-Path $env:ProgramFiles "CaptureFlow\$sid\CaptureFlow.exe"
if((Test-Path $protected) -or (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue)){throw 'Unexpected prior registration'}
function Invoke-CaptureFlowCheck($arguments,$expected){
    $p=Start-Process $installed -ArgumentList $arguments -PassThru
    if(!$p.WaitForExit(30000)){$p.Kill();throw "Timed out checking $arguments"}
    if($p.ExitCode -ne $expected){throw "$arguments returned $($p.ExitCode), expected $expected"}
}
function Register-CaptureFlowFixture {
    Invoke-CaptureFlowCheck "--startup-task install $sid `"$installed`"" 0
    Invoke-CaptureFlowCheck '--login-status' 0
}
try{
    Invoke-CaptureFlowCheck '--login-status' 1
    Register-CaptureFlowFixture
    $t=Get-ScheduledTask -TaskName $taskName
    if($t.Principal.RunLevel -ne 'Highest' -or $t.Actions.Execute -ne $protected -or $t.Triggers.CimClass.CimClassName -ne 'MSFT_TaskLogonTrigger'){throw 'Unexpected task configuration'}
    if((Get-FileHash $protected).Hash -ne $sha){throw 'Protected copy differs'}
    Write-Host 'QA|admin-login-task=PASS'
    Disable-ScheduledTask -TaskName $taskName | Out-Null
    Invoke-CaptureFlowCheck '--login-status' 2
    Register-CaptureFlowFixture
    Remove-Item -LiteralPath $protected
    Invoke-CaptureFlowCheck '--login-status' 2
    Register-CaptureFlowFixture
    Write-Host 'QA|repair-disabled-and-missing=PASS'
    Start-ScheduledTask -TaskName $taskName
    for($i=0;$i -lt 40;$i++){
        Start-Sleep -Milliseconds 350
        $running=Get-Process CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $protected
        if($running){break}
    }
    if(!$running){throw 'Scheduled program never ran'}
    Start-Sleep -Seconds 2
    $running.Refresh()
    if($running.HasExited -or !$running.Responding){throw 'Scheduled app terminated or hung'}
    Write-Host 'QA|scheduled-launch=PASS'
}finally{
    Get-Process CaptureFlow -ErrorAction SilentlyContinue | Where-Object Path -eq $protected | ForEach-Object {$_.Kill();$_.WaitForExit()}
}
cmd.exe /d /c 'Remove.cmd <nul'
Write-Host "QA|remove exit=$LASTEXITCODE exe=$(Test-Path $installed) settings=$(Test-Path "$dest/settings.json")" 
if($LASTEXITCODE -or (Test-Path $installed) -or !(Test-Path "$dest/settings.json")){throw 'Uninstall failed'}
Write-Host 'QA|uninstall-keeps-settings'

if((Test-Path $protected) -or (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue)){throw "Elevated startup survived removal"}
Write-Host "QA|admin-removal=PASS"
